using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	public static class Toolbox
	{
		public static readonly List<Tool> All = new List<Tool>
		{
			Cmd("dns", true, "مسح ذاكرة DNS", "Flush DNS", "يحل مشكلة موقع لا يفتح بعد تغيير عنوانه.", "Fixes sites that stop opening after their address changed.", null, "ipconfig.exe /flushdns"),
			Cmd("ip", true, "تجديد عنوان IP", "Renew IP address", "يطلب عنواناً جديداً من الراوتر.", "Asks the router for a new address.", new Txt("سينقطع الاتصال بالشبكة لثوانٍ. إذا كنت متصلاً بالجهاز عن بُعد فقد تفقد الاتصال.", "The network drops for a few seconds. If you are connected remotely you may lose the session."), "ipconfig.exe /release", "ipconfig.exe /renew"),
			Cmd("net", true, "إعادة ضبط الشبكة", "Reset network stack", "يصلح إعدادات Winsock و TCP/IP التالفة.", "Repairs damaged Winsock and TCP/IP settings.", new Txt("سيعيد إعدادات الشبكة للوضع الأصلي، ومنها عناوين IP الثابتة، ويحتاج إعادة تشغيل الجهاز بعدها.", "This returns network settings to default, including static IP addresses, and needs a restart afterwards."), "netsh.exe winsock reset", "netsh.exe int ip reset"),
			new Tool
			{
				Id = "spool",
				NeedsAdmin = true,
				Title = new Txt("إصلاح الطابعة المعلقة", "Fix stuck printing"),
				About = new Txt("يفرغ قائمة الطباعة ويعيد تشغيل خدمتها.", "Clears the print queue and restarts its service."),
				Confirm = new Txt("سيتم حذف كل أوامر الطباعة المنتظرة على هذا الجهاز.", "All print jobs waiting on this computer will be deleted."),
				Run = FixSpooler
			},
			new Tool
			{
				Id = "explorer",
				Title = new Txt("إعادة تشغيل سطح المكتب", "Restart desktop shell"),
				About = new Txt("يحل تعليق شريط المهام وقائمة ابدأ.", "Fixes a frozen taskbar or Start menu."),
				Confirm = new Txt("ستُغلق نوافذ المجلدات المفتوحة ويختفي شريط المهام لحظات. برامجك تبقى مفتوحة.", "Open folder windows will close and the taskbar disappears briefly. Your programs stay open."),
				Run = RestartExplorer
			},
			new Tool
			{
				Id = "temp",
				Title = new Txt("تنظيف الملفات المؤقتة", "Clean temporary files"),
				About = new Txt("يحذف الملفات المؤقتة الأقدم من 7 أيام.", "Deletes temporary files older than 7 days."),
				Confirm = new Txt("سيتم حذف الملفات المؤقتة الأقدم من 7 أيام نهائياً. الملفات المستخدمة لا تُحذف.", "Temporary files older than 7 days will be permanently deleted. Files in use are kept."),
				Run = CleanTemp
			},
			Cmd("gp", false, "تحديث سياسات الشركة", "Update group policy", "يطبق سياسات الدومين فوراً (gpupdate).", "Applies domain policies now (gpupdate).", null, "gpupdate.exe /force"),
			Cmd("time", true, "مزامنة الوقت", "Sync the clock", "يصحح الساعة التي تسبب فشل تسجيل الدخول والشهادات.", "Corrects a clock that breaks sign-ins and certificates.", null, "sc.exe start w32time", "w32tm.exe /resync"),
			Cmd("sfc", true, "إصلاح ملفات ويندوز (SFC)", "Repair Windows files (SFC)", "يفحص ملفات النظام ويصلح التالف. قد يأخذ 15 دقيقة.", "Checks system files and repairs damage. May take 15 minutes.", null, "sfc.exe /scannow"),
			Cmd("dism", true, "إصلاح صورة ويندوز (DISM)", "Repair Windows image (DISM)", "استخدمه إذا لم ينجح SFC. يحتاج إنترنت وقد يأخذ 30 دقيقة.", "Use it when SFC is not enough. Needs internet, may take 30 minutes.", null, "dism.exe /Online /Cleanup-Image /RestoreHealth"),
			Cmd("chkdsk", true, "فحص القرص C", "Check disk C", "يبحث عن أخطاء القرص بدون إعادة تشغيل.", "Looks for disk errors without restarting.", null, "chkdsk.exe C: /scan"),
			Cmd("restore", true, "إنشاء نقطة استعادة", "Create restore point", "نسخة رجوع قبل أي تعديل كبير.", "A way back before big changes.", null, "WindowsPowerShell\\v1.0\\powershell.exe -NoProfile -Command \"$ErrorActionPreference='Stop'; Checkpoint-Computer -Description 'IT Core' -RestorePointType MODIFY_SETTINGS\""),
			new Tool
			{
				Id = "drivers",
				NeedsAdmin = true,
				NeedsFolder = true,
				Title = new Txt("نسخ احتياطي للتعريفات", "Back up drivers"),
				About = new Txt("يحفظ كل تعريفات الجهاز في مجلد قبل الفورمات.", "Saves all drivers to a folder before a reinstall."),
				Run = (Action<string> log, string folder, bool ar) => Exec("dism.exe", "/Online /Export-Driver /Destination:\"" + folder.TrimEnd('\\') + "\"", log) == 0
			}
		};

		[DllImport("kernel32.dll")]
		private static extern int GetOEMCP();

		public static int Exec(string exe, string args, Action<string> log)
		{
			return Exec(exe, args, delegate(string line)
			{
				if (!string.IsNullOrWhiteSpace(line))
				{
					log(line.Trim('\0', '\r', ' '));
				}
			}, null, null);
		}

		// Gives every line as it is, so tables keep their columns.
		public static int Exec(string exe, string args, Action<string> log, Encoding encoding, Action<Process> started)
		{
			try
			{
				encoding = encoding ?? ((exe == "sfc.exe") ? Encoding.Unicode : Encoding.GetEncoding(GetOEMCP()));
			}
			catch (Exception)
			{
				encoding = Encoding.Default;
			}
			string text = Path.Combine(Environment.SystemDirectory, exe);
			ProcessStartInfo processStartInfo = new ProcessStartInfo(File.Exists(text) ? text : exe, args);
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.RedirectStandardOutput = true;
			processStartInfo.RedirectStandardError = true;
			processStartInfo.StandardOutputEncoding = encoding;
			processStartInfo.StandardErrorEncoding = encoding;
			ProcessStartInfo startInfo = processStartInfo;
			Process process = new Process();
			process.StartInfo = startInfo;
			using (Process process2 = process)
			{
				DataReceivedEventHandler value = delegate(object s, DataReceivedEventArgs e)
				{
					if (e.Data != null)
					{
						log(e.Data);
					}
				};
				process2.OutputDataReceived += value;
				process2.ErrorDataReceived += value;
				process2.Start();
				if (started != null)
				{
					started(process2);
				}
				process2.BeginOutputReadLine();
				process2.BeginErrorReadLine();
				process2.WaitForExit();
				return process2.ExitCode;
			}
		}

		private static Tool Cmd(string id, bool admin, string ar, string en, string arAbout, string enAbout, Txt confirm, params string[] commands)
		{
			Tool tool = new Tool();
			tool.Id = id;
			tool.NeedsAdmin = admin;
			tool.Title = new Txt(ar, en);
			tool.About = new Txt(arAbout, enAbout);
			tool.Confirm = confirm;
			tool.Run = delegate(Action<string> log, string folder, bool arabic)
			{
				bool flag = true;
				string[] array = commands;
				foreach (string text in array)
				{
					string[] array2 = text.Split(new char[1] { ' ' }, 2);
					log("> " + text);
					flag = Exec(array2[0], (array2.Length > 1) ? array2[1] : "", log) == 0 && flag;
				}
				return flag;
			};
			return tool;
		}

		private static bool FixSpooler(Action<string> log, string folder, bool ar)
		{
			log("> net stop spooler");
			Exec("net.exe", "stop spooler /y", log);
			int num = 0;
			string path = Path.Combine(Environment.SystemDirectory, "spool\\PRINTERS");
			if (Directory.Exists(path))
			{
				string[] files = Directory.GetFiles(path);
				foreach (string path2 in files)
				{
					try
					{
						File.Delete(path2);
						num++;
					}
					catch (Exception ex)
					{
						log(ex.Message);
					}
				}
			}
			log((ar ? "ملفات طباعة محذوفة: " : "Print files removed: ") + num);
			log("> net start spooler");
			return Exec("net.exe", "start spooler", log) == 0;
		}

		private static bool RestartExplorer(Action<string> log, string folder, bool ar)
		{
			int session = Process.GetCurrentProcess().SessionId;
			foreach (Process item in from x in Process.GetProcessesByName("explorer")
				where x.SessionId == session
				select x)
			{
				try
				{
					item.Kill();
					item.WaitForExit(5000);
				}
				catch (Exception ex)
				{
					log(ex.Message);
				}
			}
			for (int num = 0; num < 10; num++)
			{
				Thread.Sleep(500);
				if (Process.GetProcessesByName("explorer").Any((Process x) => x.SessionId == session))
				{
					return true;
				}
			}
			Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
			return true;
		}

		private static bool CleanTemp(Action<string> log, string folder, bool ar)
		{
			long bytes = 0L;
			int files = 0;
			int kept = 0;
			List<string> list = new List<string>();
			list.Add(Path.GetTempPath());
			List<string> list2 = list;
			if (Admin.IsAdmin)
			{
				list2.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"));
			}
			foreach (string item in list2)
			{
				CleanDir(new DirectoryInfo(item), DateTime.Now.AddDays(-7.0), ref bytes, ref files, ref kept);
			}
			log(ar ? string.Format("حُذف {0} ملف، والمساحة المحررة {1:0.#} MB. ملفات مستخدمة تُركت: {2}", files, (double)bytes / 1048576.0, kept) : string.Format("Deleted {0} files, freed {1:0.#} MB. Files in use left alone: {2}", files, (double)bytes / 1048576.0, kept));
			return true;
		}

		private static void CleanDir(DirectoryInfo d, DateTime before, ref long bytes, ref int files, ref int kept)
		{
			FileSystemInfo[] fileSystemInfos;
			try
			{
				fileSystemInfos = d.GetFileSystemInfos();
			}
			catch (Exception)
			{
				return;
			}
			FileSystemInfo[] array = fileSystemInfos;
			foreach (FileSystemInfo fileSystemInfo in array)
			{
				try
				{
					if ((fileSystemInfo.Attributes & FileAttributes.ReparsePoint) != 0)
					{
						continue;
					}
					DirectoryInfo directoryInfo = fileSystemInfo as DirectoryInfo;
					if (directoryInfo != null)
					{
						CleanDir(directoryInfo, before, ref bytes, ref files, ref kept);
						if (directoryInfo.LastWriteTime < before && !directoryInfo.EnumerateFileSystemInfos().Any())
						{
							directoryInfo.Delete();
						}
						continue;
					}
					FileInfo fileInfo = (FileInfo)fileSystemInfo;
					if (!(fileInfo.LastWriteTime > before) && !(fileInfo.CreationTime > before))
					{
						long length = fileInfo.Length;
						fileInfo.Delete();
						bytes += length;
						files++;
					}
				}
				catch (Exception)
				{
					kept++;
				}
			}
		}
	}
}
