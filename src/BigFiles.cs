using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeviceInfo
{
	public class BigFiles
	{
		public readonly List<KeyValuePair<string, long>> Files = new List<KeyValuePair<string, long>>();

		public readonly List<KeyValuePair<string, long>> Folders = new List<KeyValuePair<string, long>>();

		public volatile bool Stop;

		public long Count;

		public int Closed;

		public Action<long, string> Progress = delegate
		{
		};

		private readonly long smallFile;

		private readonly long smallFolder;

		public BigFiles(long smallFile, long smallFolder)
		{
			this.smallFile = smallFile;
			this.smallFolder = smallFolder;
		}

		public void Run(string root)
		{
			Measure(new DirectoryInfo(root), 0);
			Files.Sort((KeyValuePair<string, long> a, KeyValuePair<string, long> b) => b.Value.CompareTo(a.Value));
			Folders.Sort((KeyValuePair<string, long> a, KeyValuePair<string, long> b) => b.Value.CompareTo(a.Value));
		}

		private long Measure(DirectoryInfo folder, int depth)
		{
			long total = 0L;
			long largest = 0L;
			try
			{
				foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos())
				{
					if (Stop)
					{
						break;
					}
					// Links lead to files that are counted elsewhere.
					if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
					{
						continue;
					}
					DirectoryInfo child = item as DirectoryInfo;
					if (child != null)
					{
						long size = Measure(child, depth + 1);
						total += size;
						largest = Math.Max(largest, size);
						continue;
					}
					FileInfo file = (FileInfo)item;
					long length = file.Length;
					total += length;
					if (length >= smallFile)
					{
						Files.Add(new KeyValuePair<string, long>(file.FullName, length));
					}
					if (++Count % 5000 == 0)
					{
						Progress(Count, folder.FullName);
					}
				}
			}
			catch (UnauthorizedAccessException)
			{
				Closed++;
			}
			catch (IOException)
			{
				Closed++;
			}
			// A folder that is big only because of one folder inside it says nothing new.
			if (depth > 0 && total >= smallFolder && largest < total * 0.7)
			{
				Folders.Add(new KeyValuePair<string, long>(folder.FullName, total));
			}
			return total;
		}

		public static Txt Note(string path)
		{
			switch (Path.GetFileName(path).ToLowerInvariant())
			{
			case "pagefile.sys":
			case "swapfile.sys":
				return new Txt("ذاكرة ويندوز الاحتياطية، لا تحذفه", "Windows virtual memory, do not delete it");
			case "hiberfil.sys":
				return new Txt("ملف الإسبات، يُلغى بالأمر powercfg /h off", "Hibernation file, removed by powercfg /h off");
			case "memory.dmp":
				return new Txt("تفاصيل شاشة زرقاء، يمكن حذفه", "Blue screen details, safe to delete");
			}
			string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			if (windows != "" && path.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase))
			{
				return new Txt("خاص بويندوز، لا تحذفه", "Belongs to Windows, do not delete it");
			}
			return new Txt("", "");
		}
	}
}
