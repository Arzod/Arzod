using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace DeviceInfo
{
	public static class Installer
	{
		public static readonly string[] Extensions = new string[3] { ".exe", ".msi", ".msu" };

		public static string Detect(string path, out string args)
		{
			args = "";
			switch (Path.GetExtension(path).ToLowerInvariant())
			{
			case ".msi":
				args = "/qn /norestart";
				return "MSI";
			case ".msu":
				args = "/quiet /norestart";
				return "Windows Update";
			default:
			{
				FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(path);
				string text = versionInfo.ProductName + "|" + versionInfo.FileDescription + "|" + versionInfo.CompanyName;
				if (text.StartsWith("7-Zip"))
				{
					args = "/S";
					return "7-Zip";
				}
				if (text.StartsWith("WinRAR"))
				{
					args = "/S";
					return "WinRAR";
				}
				if (text.StartsWith("Firefox") && text.Contains("Mozilla"))
				{
					args = "/S";
					return "Firefox";
				}
				if (text.StartsWith("Google Installer") || text.StartsWith("Google Chrome Installer"))
				{
					args = "/silent /install";
					return "Google Chrome";
				}
				string text2;
				try
				{
					using (FileStream fileStream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
					{
						byte[] array = new byte[(int)Math.Min(fileStream.Length, 4194304L)];
						int num;
						for (int i = 0; i < array.Length; i += num)
						{
							if ((num = fileStream.Read(array, i, array.Length - i)) <= 0)
							{
								break;
							}
						}
						text2 = Encoding.GetEncoding(28591).GetString(array.Where((byte b) => b != 0).ToArray());
					}
				}
				catch (IOException)
				{
					return "";
				}
				catch (UnauthorizedAccessException)
				{
					return "";
				}
				if (text2.IndexOf(".wixburn", StringComparison.Ordinal) >= 0)
				{
					args = "/quiet /norestart";
					return "WiX";
				}
				if (text2.IndexOf("Inno Setup", StringComparison.Ordinal) >= 0)
				{
					args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
					return "Inno Setup";
				}
				if (text2.IndexOf("Nullsoft", StringComparison.Ordinal) >= 0)
				{
					args = "/S";
					return "NSIS";
				}
				if (text2.IndexOf("InstallShield", StringComparison.Ordinal) >= 0)
				{
					args = "/s /v\"/qn /norestart\"";
					return "InstallShield";
				}
				return "";
			}
			}
		}

		public static int Run(string path, string args)
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo();
			processStartInfo.UseShellExecute = true;
			processStartInfo.WorkingDirectory = Path.GetDirectoryName(path);
			ProcessStartInfo processStartInfo2 = processStartInfo;
			string text = Path.GetExtension(path).ToLowerInvariant();
			if (text == ".msi" || text == ".msu")
			{
				processStartInfo2.FileName = Path.Combine(Environment.SystemDirectory, (text == ".msi") ? "msiexec.exe" : "wusa.exe");
				processStartInfo2.Arguments = ((text == ".msi") ? "/i " : "") + "\"" + path + "\" " + args;
				if (!Admin.IsAdmin)
				{
					processStartInfo2.Verb = "runas";
				}
			}
			else
			{
				processStartInfo2.FileName = path;
				processStartInfo2.Arguments = args;
			}
			using (Process process = Process.Start(processStartInfo2))
			{
				if (process == null)
				{
					return 0;
				}
				process.WaitForExit();
				return process.ExitCode;
			}
		}

		public static Txt Explain(int code)
		{
			switch (code)
			{
			case 0:
				return new Txt("تم التثبيت", "Installed");
			case 1641:
			case 3010:
				return new Txt("تم، يحتاج إعادة تشغيل", "Installed, restart needed");
			case 1602:
				return new Txt("أُلغي", "Cancelled");
			case 1618:
				return new Txt("تثبيت آخر يعمل الآن", "Another install is running");
			case 1638:
				return new Txt("نسخة أخرى مثبتة", "Another version is installed");
			case 5:
			case 1925:
				return new Txt("يحتاج صلاحية مسؤول", "Needs administrator");
			default:
				return new Txt("فشل (رمز " + code + ")", "Failed (code " + code + ")");
			}
		}

		public static void SaveList(string file, IEnumerable<KeyValuePair<string, string>> items)
		{
			string dir = Path.GetDirectoryName(Path.GetFullPath(file)).TrimEnd('\\') + "\\";
			File.WriteAllLines(file, items.Select((KeyValuePair<string, string> i) => (i.Key.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ? i.Key.Substring(dir.Length) : i.Key) + "\t" + i.Value), new UTF8Encoding(true));
		}

		public static List<KeyValuePair<string, string>> LoadList(string file)
		{
			string dir = Path.GetDirectoryName(Path.GetFullPath(file));
			return (from l in File.ReadAllLines(file)
				where l.Trim() != ""
				select l).Select(delegate(string l)
			{
				string[] array = l.Split(new char[1] { '\t' }, 2);
				return new KeyValuePair<string, string>(Path.GetFullPath(Path.Combine(dir, array[0].Trim())), (array.Length > 1) ? array[1].Trim() : "");
			}).ToList();
		}
	}
}
