using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DeviceInfo
{
	public class Profile
	{
		public string Sid;

		public string Path;

		public string Name
		{
			get
			{
				return System.IO.Path.GetFileName(Path);
			}
		}
	}

	public class BackupItem
	{
		// "Desktop", "Extra", "Bookmarks"... decides where the item goes back to.
		public string Kind;

		public Txt Title;

		public string Source;

		// Folder or file name inside the backup.
		public string Name;

		public bool IsFile;

		public bool Picked = true;

		public long Size;

		public int Files;

		public long Largest;
	}

	// Copies a user's files before Windows is reinstalled, and puts them back after it.
	public class Backup
	{
		private const string ListName = "itcore-backup.txt";

		private const string Header = "IT Core backup 1";

		private static readonly string[,] Shell = new string[7, 4]
		{
			{ "Desktop", "Desktop", "سطح المكتب", "Desktop" },
			{ "Documents", "Personal", "المستندات", "Documents" },
			{ "Downloads", "{374DE290-123F-4565-9164-39C4925E467B}", "التنزيلات", "Downloads" },
			{ "Pictures", "My Pictures", "الصور", "Pictures" },
			{ "Videos", "My Video", "الفيديو", "Videos" },
			{ "Music", "My Music", "الموسيقى", "Music" },
			{ "Favorites", "Favorites", "المفضلة", "Favorites" }
		};

		public Action<string> Log = delegate
		{
		};

		public Action<string, int> Say = delegate
		{
		};

		private Process running;

		private volatile bool stop;

		[DllImport("kernel32.dll")]
		private static extern uint SetThreadExecutionState(uint flags);

		public static void KeepAwake(bool on)
		{
			SetThreadExecutionState(on ? 0x80000001u : 0x80000000u);
		}

		public static List<Profile> Profiles()
		{
			List<Profile> found = new List<Profile>();
			using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			using (RegistryKey list = machine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\ProfileList"))
			{
				foreach (string sid in (list == null) ? new string[0] : list.GetSubKeyNames())
				{
					// Local and domain accounts, then Microsoft Entra accounts.
					if (!sid.StartsWith("S-1-5-21-") && !sid.StartsWith("S-1-12-1-"))
					{
						continue;
					}
					using (RegistryKey key = list.OpenSubKey(sid))
					{
						string path = Convert.ToString(key.GetValue("ProfileImagePath"), CultureInfo.InvariantCulture);
						if (path != "" && Directory.Exists(path))
						{
							found.Add(new Profile { Sid = sid, Path = path });
						}
					}
				}
			}
			if (found.Count == 0)
			{
				found.Add(new Profile { Sid = "", Path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
			}
			return found;
		}

		private static string ShellFolder(Profile profile, int i)
		{
			string value = "";
			using (RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64))
			using (RegistryKey key = (profile.Sid == "") ? null : users.OpenSubKey(profile.Sid + "\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\User Shell Folders"))
			{
				if (key != null)
				{
					value = Convert.ToString(key.GetValue(Shell[i, 1], "", RegistryValueOptions.DoNotExpandEnvironmentNames), CultureInfo.InvariantCulture);
				}
			}
			return Expand(value, profile.Path, Shell[i, 0]);
		}

		// The user may not be the one IT Core runs as, so %USERPROFILE% is filled in by hand.
		public static string Expand(string value, string profile, string name)
		{
			int at = value.IndexOf("%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
			if (at >= 0)
			{
				value = value.Substring(0, at) + profile + value.Substring(at + 13);
			}
			return (value == "" || value.Contains("%")) ? Path.Combine(profile, name) : value.TrimEnd('\\');
		}

		public static List<BackupItem> Items(Profile profile)
		{
			List<BackupItem> items = new List<BackupItem>();
			for (int i = 0; i < Shell.GetLength(0); i++)
			{
				string path = ShellFolder(profile, i);
				if (Directory.Exists(path) && !items.Any((BackupItem x) => x.Source.Equals(path, StringComparison.OrdinalIgnoreCase)))
				{
					items.Add(new BackupItem { Kind = Shell[i, 0], Title = new Txt(Shell[i, 2], Shell[i, 3]), Source = path, Name = Shell[i, 0] });
				}
			}
			string signatures = Path.Combine(profile.Path, "AppData\\Roaming\\Microsoft\\Signatures");
			if (Directory.Exists(signatures))
			{
				items.Add(new BackupItem { Kind = "Signatures", Title = new Txt("تواقيع Outlook", "Outlook signatures"), Source = signatures, Name = "Outlook signatures" });
			}
			AddBookmarks(items, profile, "Chrome", "Google\\Chrome");
			AddBookmarks(items, profile, "Edge", "Microsoft\\Edge");
			return items;
		}

		private static void AddBookmarks(List<BackupItem> items, Profile profile, string browser, string folder)
		{
			string root = Path.Combine(profile.Path, "AppData\\Local", folder, "User Data");
			if (!Directory.Exists(root))
			{
				return;
			}
			foreach (string dir in Directory.GetDirectories(root))
			{
				string name = Path.GetFileName(dir);
				string file = Path.Combine(dir, "Bookmarks");
				if ((name == "Default" || name.StartsWith("Profile ")) && File.Exists(file))
				{
					items.Add(new BackupItem { Kind = browser + ":" + name, Title = new Txt("مفضلة " + browser + ((name == "Default") ? "" : (" (" + name + ")")), browser + " bookmarks" + ((name == "Default") ? "" : (" (" + name + ")"))), Source = file, Name = browser + " " + name + " Bookmarks", IsFile = true });
				}
			}
		}

		// Folders that hold files and would be lost, because they are not in the list.
		public static List<string> LeftOut(Profile profile, List<BackupItem> items, string system)
		{
			string[] usual = new string[24] { "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "Users", "PerfLogs", "Recovery", "System Volume Information", "Documents and Settings", "Intel", "AMD", "NVIDIA", "MSOCache", "AppData", "Contacts", "Links", "Searches", "Saved Games", "3D Objects", "inetpub", "OneDriveTemp", "ESD", "Config.Msi" };
			List<string> found = new List<string>();
			foreach (string root in new string[2] { system, profile.Path })
			{
				try
				{
					foreach (DirectoryInfo dir in new DirectoryInfo(root).GetDirectories())
					{
						string path = dir.FullName;
						if ((dir.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0 && !dir.Name.StartsWith("$") && !usual.Contains(dir.Name, StringComparer.OrdinalIgnoreCase) && !items.Any((BackupItem x) => x.Picked && (path.Equals(x.Source, StringComparison.OrdinalIgnoreCase) || x.Source.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase))) && dir.EnumerateFileSystemInfos().Any())
						{
							found.Add(path);
						}
					}
				}
				catch (UnauthorizedAccessException)
				{
				}
				catch (IOException)
				{
				}
			}
			return found;
		}

		public static void Measure(BackupItem item)
		{
			item.Size = 0L;
			item.Files = 0;
			item.Largest = 0L;
			if (item.IsFile)
			{
				item.Size = new FileInfo(item.Source).Length;
				item.Files = 1;
				return;
			}
			Stack<DirectoryInfo> stack = new Stack<DirectoryInfo>();
			stack.Push(new DirectoryInfo(item.Source));
			while (stack.Count > 0)
			{
				try
				{
					foreach (FileSystemInfo entry in stack.Pop().EnumerateFileSystemInfos())
					{
						DirectoryInfo dir = entry as DirectoryInfo;
						if (dir == null)
						{
							long length = ((FileInfo)entry).Length;
							item.Size += length;
							item.Largest = Math.Max(item.Largest, length);
							item.Files++;
						}
						else if ((dir.Attributes & FileAttributes.ReparsePoint) == 0)
						{
							stack.Push(dir);
						}
					}
				}
				catch (UnauthorizedAccessException)
				{
				}
				catch (IOException)
				{
				}
			}
		}

		public void Stop()
		{
			stop = true;
			Process process = running;
			if (process != null)
			{
				try
				{
					process.Kill();
				}
				catch (Exception)
				{
				}
			}
		}

		// Returns true only when every picked item was copied and checked.
		public bool Save(List<BackupItem> items, string folder, bool ar)
		{
			bool all = true;
			Directory.CreateDirectory(folder);
			List<string> lines = new List<string> { Header, "" };
			// Written first as unfinished, so a stopped backup is never taken for a whole one.
			File.WriteAllLines(Path.Combine(folder, ListName), new string[2] { Header, "incomplete" }, Encoding.UTF8);
			foreach (BackupItem item in items)
			{
				if (stop)
				{
					return false;
				}
				string target = Path.Combine(folder, item.Name);
				bool ok = Copy(item.Title.Get(ar), item.Source, target, item.IsFile, item.Size, false, ar);
				all = all && ok;
				lines.Add(item.Kind + "|" + item.Name + "|" + item.Source + "|" + (item.IsFile ? "file" : "folder"));
			}
			all = all && !stop;
			lines[1] = all ? "complete" : "incomplete";
			File.WriteAllLines(Path.Combine(folder, ListName), lines, Encoding.UTF8);
			return all;
		}

		// Null when the folder can hold the backup.
		public static Txt BadPlace(string folder, string system, List<BackupItem> items, long free, string format)
		{
			string full = folder.TrimEnd('\\') + "\\";
			if (full.StartsWith(system.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
			{
				return new Txt("هذا قرص ويندوز وسيُمسح عند الفورمات. اختر قرصاً خارجياً.", "This is the Windows disk and will be erased. Choose an external disk.");
			}
			if (items.Any((BackupItem x) => !x.IsFile && full.StartsWith(x.Source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
			{
				return new Txt("مكان الحفظ داخل مجلد سيُنسخ. اختر مكاناً آخر.", "This place is inside a folder being copied. Choose another.");
			}
			long size = items.Sum((BackupItem x) => x.Size);
			if (free >= 0 && free < size + size / 50 + 104857600L)
			{
				return new Txt("المساحة لا تكفي. المطلوب \u202a" + Collector.Size(size) + "\u202c والفارغ \u202a" + Collector.Size(free) + "\u202c", "Not enough space. " + Collector.Size(size) + " needed, " + Collector.Size(free) + " free");
			}
			if (format != null && format.StartsWith("FAT", StringComparison.OrdinalIgnoreCase) && items.Any((BackupItem x) => x.Largest > 4294967295L))
			{
				return new Txt("القرص بنظام FAT32 ولا يقبل ملفاً أكبر من 4GB، وعندك ملف أكبر. استخدم قرصاً بنظام NTFS أو exFAT.", "The disk is FAT32, which cannot hold a file over 4 GB, and you have one. Use an NTFS or exFAT disk.");
			}
			return null;
		}

		// True when formatting the whole disk of Windows would erase this folder too.
		public static bool SameDisk(string folder, string system)
		{
			Func<string, string> disk = (string path) => string.Join(",", Collector.Wmi("root\\cimv2", "ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + path.Substring(0, 2) + "'} WHERE ResultClass = Win32_DiskPartition").Select((Collector.Row r) => r.S("DiskIndex")).Distinct());
			string mine = (folder.Length > 1 && folder[1] == ':') ? disk(folder) : "";
			return mine != "" && mine == disk(system);
		}

		public static List<BackupItem> Open(string folder, out bool complete)
		{
			complete = false;
			string list = Path.Combine(folder, ListName);
			if (!File.Exists(list))
			{
				return null;
			}
			string[] lines = File.ReadAllLines(list, Encoding.UTF8);
			if (lines.Length < 2 || lines[0] != Header)
			{
				return null;
			}
			complete = lines[1] == "complete";
			List<BackupItem> items = new List<BackupItem>();
			foreach (string line in lines.Skip(2))
			{
				string[] part = line.Split('|');
				// The name must stay inside the backup folder.
				if (part.Length == 4 && part[1] == Path.GetFileName(part[1]) && part[1] != ".." && part[1] != ".")
				{
					items.Add(new BackupItem { Kind = part[0], Name = part[1], Source = part[2], IsFile = part[3] == "file", Title = new Txt(part[1], part[1]) });
				}
			}
			return items;
		}

		// Newer files already on the computer are kept.
		public bool Restore(List<BackupItem> items, string folder, Profile profile, bool ar)
		{
			bool all = true;
			foreach (BackupItem item in items)
			{
				if (stop)
				{
					return false;
				}
				string source = Path.Combine(folder, item.Name);
				string target = Target(item, profile);
				if (target == null || (item.IsFile ? !File.Exists(source) : !Directory.Exists(source)))
				{
					Log((ar ? "✗ لم أجد مكانه: " : "✗ No place for it: ") + item.Name);
					all = false;
					continue;
				}
				if (item.IsFile)
				{
					string browser = item.Kind.Split(':')[0];
					if (Process.GetProcessesByName((browser == "Edge") ? "msedge" : "chrome").Length > 0)
					{
						Log((ar ? "✗ أغلق المتصفح ثم أعد المحاولة: " : "✗ Close the browser and try again: ") + browser);
						all = false;
						continue;
					}
					if (File.Exists(target))
					{
						File.Copy(target, target + ".before-restore", true);
					}
				}
				all = Copy(item.Name, source, target, item.IsFile, 0L, true, ar) && all;
			}
			return all && !stop;
		}

		public static string Target(BackupItem item, Profile profile)
		{
			for (int i = 0; i < Shell.GetLength(0); i++)
			{
				if (Shell[i, 0] == item.Kind)
				{
					return ShellFolder(profile, i);
				}
			}
			if (item.Kind == "Signatures")
			{
				return Path.Combine(profile.Path, "AppData\\Roaming\\Microsoft\\Signatures");
			}
			if (item.Kind == "Extra")
			{
				return Path.IsPathRooted(item.Source) ? item.Source : null;
			}
			string[] part = item.Kind.Split(':');
			if (part.Length == 2 && (part[0] == "Chrome" || part[0] == "Edge") && part[1] == Path.GetFileName(part[1]))
			{
				string root = Path.Combine(profile.Path, "AppData\\Local", (part[0] == "Edge") ? "Microsoft\\Edge" : "Google\\Chrome", "User Data", part[1]);
				// The browser makes the other profiles itself; a folder made here would not show in it.
				return (part[1] == "Default" || Directory.Exists(root)) ? Path.Combine(root, "Bookmarks") : null;
			}
			return null;
		}

		private bool Copy(string title, string source, string target, bool isFile, long size, bool keepNewer, bool ar)
		{
			Say(title, -1);
			try
			{
				if (isFile)
				{
					Directory.CreateDirectory(Path.GetDirectoryName(target));
					File.Copy(source, target, true);
					if (new FileInfo(source).Length != new FileInfo(target).Length)
					{
						throw new IOException(target);
					}
					Log("✓ " + title);
					return true;
				}
				Directory.CreateDirectory(target);
				List<string> errors = new List<string>();
				Func<long> free = delegate
				{
					try
					{
						return new DriveInfo(target.Substring(0, 1)).AvailableFreeSpace;
					}
					catch (Exception)
					{
						return 0L;
					}
				};
				long before = free();
				int code;
				bool backupRight = false;
				using (new Timer(delegate
				{
					if (size > 0)
					{
						Say(title, (int)Math.Max(0L, Math.Min(99L, (before - free()) * 100 / size)));
					}
				}, null, 1500, 1500))
				{
					code = Robocopy(source, target, keepNewer, false, false, errors);
					// Closed folders are read with the backup right, which only an administrator has. It is a second try
					// and not the first, because cloud files such as OneDrive's cannot be read that way.
					if (!stop && Admin.IsAdmin && (code & 24) != 0)
					{
						backupRight = true;
						errors.Clear();
						code = Robocopy(source, target, keepNewer, false, true, errors);
					}
				}
				if (stop)
				{
					Log((ar ? "أُوقف: " : "Stopped: ") + title);
					return false;
				}
				// A second pass that only lists: anything left to copy means the copy is not complete.
				int left = Robocopy(source, target, keepNewer, true, backupRight, new List<string>());
				if (code >= 0 && (code & 28) == 0 && left >= 0 && (left & 29) == 0)
				{
					Log("✓ " + title);
					return true;
				}
				Log((ar ? "✗ لم يُنسخ كاملاً: " : "✗ Not copied in full: ") + title + " (robocopy " + code.ToString(CultureInfo.InvariantCulture) + "/" + left.ToString(CultureInfo.InvariantCulture) + ")");
				foreach (string line in errors.Where((string x) => x.Trim() != "").Take(12))
				{
					Log("   " + line.Trim());
				}
				return false;
			}
			catch (Exception ex)
			{
				Log("✗ " + title + ": " + ex.Message);
				return false;
			}
		}

		private int Robocopy(string source, string target, bool keepNewer, bool listOnly, bool backupRight, List<string> lines)
		{
			return Toolbox.Exec("robocopy.exe", Args(source, target, keepNewer, listOnly, backupRight), delegate(string line)
			{
				lock (lines)
				{
					lines.Add(line);
				}
			}, null, delegate(Process p)
			{
				running = p;
			});
		}

		public static string Args(string source, string target, bool keepNewer, bool listOnly, bool backupRight)
		{
			// A backslash before the closing quote would escape it, so a drive's root gets a dot.
			Func<string, string> quote = (string p) => "\"" + (p.EndsWith("\\") ? (p + ".") : p) + "\"";
			// Permissions are left out: the accounts of the old Windows mean nothing in the new one.
			return quote(source) + " " + quote(target) + " /E /COPY:DAT /DCOPY:T /FFT /XJ /R:1 /W:1 /NP /NFL /NDL /NJH /NJS /XF desktop.ini Thumbs.db /XD \"$RECYCLE.BIN\" \"System Volume Information\"" + (backupRight ? " /B" : "") + (keepNewer ? " /XO" : "") + (listOnly ? " /L" : "");
		}
	}
}
