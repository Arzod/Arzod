using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;

namespace DeviceInfo
{
	public static class Disks
	{
		private class DiskException : Exception
		{
			public DiskException(string m)
				: base(m)
			{
			}
		}

		private const long MB = 1048576L;

		private const string Efi = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";

		private const string Msr = "{e3c9e316-0b5c-4db8-817d-f92df00215ae}";

		private const string Rec = "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}";

		private const string Basic = "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}";

		private static List<ManagementObject> Query(string cls)
		{
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\Microsoft\\Windows\\Storage", "SELECT * FROM " + cls))
			{
				return managementObjectSearcher.Get().Cast<ManagementObject>().ToList();
			}
		}

		private static string S(ManagementBaseObject o, string p)
		{
			return Convert.ToString(o[p], CultureInfo.InvariantCulture).Trim('\0', ' ');
		}

		private static long N(ManagementBaseObject o, string p)
		{
			if (o[p] != null)
			{
				return Convert.ToInt64(o[p], CultureInfo.InvariantCulture);
			}
			return 0L;
		}

		private static bool B(ManagementBaseObject o, string p)
		{
			if (o[p] != null)
			{
				return (bool)o[p];
			}
			return false;
		}

		public static List<DiskInfo> List()
		{
			List<ManagementObject> source = Query("MSFT_Partition");
			List<ManagementObject> source2 = Query("MSFT_Volume");
			List<DiskInfo> list = new List<DiskInfo>();
			foreach (ManagementObject item in Query("MSFT_Disk"))
			{
				DiskInfo disk = new DiskInfo
				{
					Number = (int)N(item, "Number"),
					Name = S(item, "FriendlyName"),
					UniqueId = Convert.ToString(item["UniqueId"], CultureInfo.InvariantCulture),
					Size = N(item, "Size"),
					Style = (int)N(item, "PartitionStyle"),
					Offline = B(item, "IsOffline"),
					ReadOnly = B(item, "IsReadOnly")
				};
				long num = N(item, "BusType");
				switch (num)
				{
				case 11L:
				case 12L:
				case 13L:
				case 14L:
				case 15L:
				case 16L:
				case 17L:
					switch (num - 11)
					{
					case 0L:
						disk.Bus = "SATA";
						break;
					case 6L:
						disk.Bus = "NVMe";
						break;
					case 1L:
						disk.Bus = "SD";
						break;
					case 4L:
						disk.Bus = "VHD";
						break;
					}
					break;
				case 7L:
					disk.Bus = "USB";
					break;
				}
				foreach (ManagementObject item2 in from x in source
					where N(x, "DiskNumber") == disk.Number
					orderby N(x, "Offset")
					select x)
				{
					long num2 = N(item2, "MbrType");
					if (disk.Style == 1 && (num2 == 5 || num2 == 15))
					{
						disk.HasExtended = true;
						continue;
					}
					Part part = new Part();
					part.Disk = disk;
					part.Number = (int)N(item2, "PartitionNumber");
					part.Offset = N(item2, "Offset");
					part.Size = N(item2, "Size");
					part.Letter = S(item2, "DriveLetter");
					Part part2 = part;
					string text = S(item2, "GptType").ToLowerInvariant();
					bool flag = ((disk.Style == 2) ? (text == "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}") : new long[5] { 6L, 7L, 11L, 12L, 14L }.Contains(num2));
					part2.Kind = (B(item2, "IsBoot") ? PartKind.Windows : ((text == "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}" || B(item2, "IsSystem")) ? PartKind.Efi : ((text == "{e3c9e316-0b5c-4db8-817d-f92df00215ae}") ? PartKind.Reserved : ((text == "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}" || num2 == 39) ? PartKind.Recovery : (flag ? PartKind.Data : PartKind.Other)))));
					string[] paths = (item2["AccessPaths"] as string[]) ?? new string[0];
					ManagementObject managementObject = source2.FirstOrDefault((ManagementObject x) => paths.Contains(S(x, "Path")));
					if (managementObject != null)
					{
						part2.Label = S(managementObject, "FileSystemLabel");
						part2.FileSystem = S(managementObject, "FileSystem");
						part2.Free = N(managementObject, "SizeRemaining");
					}
					disk.Parts.Add(part2);
				}
				if (disk.Style != 0)
				{
					AddGaps(disk);
				}
				list.Add(disk);
			}
			Bde.Fill(list.SelectMany((DiskInfo d) => d.Parts));
			return list.OrderBy((DiskInfo d) => d.Number).ToList();
		}

		private static void AddGaps(DiskInfo d)
		{
			List<Part> list = new List<Part>();
			long num = 1048576L;
			long offset = d.Size - 1048576;
			foreach (Part item in d.Parts.Concat(new Part[1]
			{
				new Part
				{
					Offset = offset
				}
			}).ToList())
			{
				long num2 = (num + 1048576 - 1) / 1048576 * 1048576;
				long num3 = item.Offset / 1048576 * 1048576;
				if (num3 - num2 >= 16777216)
				{
					list.Add(new Part
					{
						Disk = d,
						Kind = PartKind.Free,
						Offset = num2,
						Size = num3 - num2
					});
				}
				if (item.Disk != null)
				{
					list.Add(item);
					num = Math.Max(num, item.Offset + item.Size);
				}
			}
			d.Parts = list;
		}

		public static Part GapAfter(Part p)
		{
			int num = p.Disk.Parts.IndexOf(p);
			if (num < 0 || num + 1 >= p.Disk.Parts.Count || p.Disk.Parts[num + 1].Kind != PartKind.Free)
			{
				return null;
			}
			return p.Disk.Parts[num + 1];
		}

		// The partition right after this one, looking past unused space. Null when it cannot give space.
		public static Part Giver(Part p)
		{
			if (p.Disk.HasExtended || (p.Kind != PartKind.Windows && p.Kind != PartKind.Data) || p.FileSystem != "NTFS" || p.Letter == "")
			{
				return null;
			}
			Part next = p.Disk.Parts.Skip(p.Disk.Parts.IndexOf(p) + 1).FirstOrDefault((Part x) => x.Kind != PartKind.Free);
			if (next == null || next.Kind != PartKind.Data || next.FileSystem != "NTFS" || next.Letter == "")
			{
				return null;
			}
			return next;
		}

		public static Part Taker(Part p)
		{
			return p.Disk.Parts.FirstOrDefault((Part x) => x.Kind != PartKind.Free && Giver(x) == p);
		}

		public static long RegionEnd(Part p)
		{
			Part gap = GapAfter(p);
			return (gap == null) ? (p.Offset + p.Size) : (gap.Offset + gap.Size);
		}

		public static void CheckMove(Part first, Part second, long end)
		{
			Fresh(first, false);
			Fresh(second, true);
			if (Query("MSFT_Partition").Any((ManagementObject x) => N(x, "DiskNumber") == first.Disk.Number && N(x, "Offset") != second.Offset && N(x, "Offset") < end && N(x, "Offset") + N(x, "Size") > first.Offset + first.Size))
			{
				throw new DiskException("DISK_CHANGED");
			}
		}

		public static void DeleteNow(Part p)
		{
			Call(Fresh(p, true), "DeleteObject");
		}

		public static void GrowTo(Part p, long end)
		{
			long max = 0L;
			for (int i = 0; i < 20; i++)
			{
				max = N(Call(Fresh(p, false), "GetSupportedSize"), "SizeMax");
				if (max > p.Size)
				{
					break;
				}
				Thread.Sleep(500);
			}
			long size = Math.Min(end - p.Offset, max) / 1048576 * 1048576;
			if (size <= p.Size)
			{
				throw new DiskException("MOVE_GROW");
			}
			Call(Fresh(p, false), "Resize", "Size", (ulong)size);
		}

		public static long EndOf(Part p)
		{
			ManagementObject o = At(p.Disk, p.Offset);
			if (o == null)
			{
				throw new DiskException("DISK_CHANGED");
			}
			return (p.Offset + N(o, "Size") + 1048576 - 1) / 1048576 * 1048576;
		}

		public static void MakeAt(Part like, long offset, long size)
		{
			Make(like.Disk, offset, size / 1048576 * 1048576, like.Letter, like.Label, "NTFS");
		}

		public static List<string> FreeLetters()
		{
			List<char> used = (from d in DriveInfo.GetDrives()
				select d.Name[0]).ToList();
			return (from c in Enumerable.Range(68, 23)
				select (char)c into c
				where !used.Contains(c)
				select c.ToString()).ToList();
		}

		private static ManagementObject Fresh(DiskInfo d)
		{
			ManagementObject managementObject = Query("MSFT_Disk").FirstOrDefault((ManagementObject x) => N(x, "Number") == d.Number);
			if (managementObject == null || Convert.ToString(managementObject["UniqueId"], CultureInfo.InvariantCulture) != d.UniqueId || N(managementObject, "Size") != d.Size)
			{
				throw new DiskException("DISK_CHANGED");
			}
			return managementObject;
		}

		private static ManagementObject At(DiskInfo d, long offset)
		{
			return Query("MSFT_Partition").FirstOrDefault((ManagementObject x) => N(x, "DiskNumber") == d.Number && N(x, "Offset") == offset);
		}

		private static ManagementObject Fresh(Part p, bool destructive)
		{
			Fresh(p.Disk);
			ManagementObject managementObject = At(p.Disk, p.Offset);
			if (managementObject == null || N(managementObject, "Size") != p.Size)
			{
				throw new DiskException("DISK_CHANGED");
			}
			string text = S(managementObject, "GptType").ToLowerInvariant();
			if (destructive)
			{
				if (!p.Protected && !B(managementObject, "IsBoot") && !B(managementObject, "IsSystem"))
				{
					switch (text)
					{
					case "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}":
					case "{e3c9e316-0b5c-4db8-817d-f92df00215ae}":
					case "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}":
						break;
					default:
						goto IL_00a7;
					}
				}
				throw new DiskException("PROTECTED");
			}
			goto IL_00a7;
			IL_00a7:
			return managementObject;
		}

		private static ManagementBaseObject Call(ManagementObject o, string method, params object[] args)
		{
			ManagementBaseObject managementBaseObject = null;
			if (args.Length > 0)
			{
				managementBaseObject = o.GetMethodParameters(method);
				for (int i = 0; i < args.Length; i += 2)
				{
					managementBaseObject[(string)args[i]] = args[i + 1];
				}
			}
			ManagementBaseObject managementBaseObject2 = o.InvokeMethod(method, managementBaseObject, null);
			long num = ((managementBaseObject2 == null) ? 0 : N(managementBaseObject2, "ReturnValue"));
			if (num == 0)
			{
				return managementBaseObject2;
			}
			string text = "";
			try
			{
				ManagementBaseObject managementBaseObject3 = managementBaseObject2["ExtendedStatus"] as ManagementBaseObject;
				if (managementBaseObject3 != null)
				{
					text = Convert.ToString(managementBaseObject3["Message"], CultureInfo.InvariantCulture);
				}
			}
			catch (ManagementException)
			{
			}
			throw new DiskException((text + " (" + method + " " + num + ")").Trim());
		}

		private static ManagementObject VolumeOf(DiskInfo d, long offset)
		{
			for (int i = 0; i < 40; i++)
			{
				ManagementObject managementObject = At(d, offset);
				string[] paths = ((managementObject == null) ? null : (managementObject["AccessPaths"] as string[]));
				if (paths != null)
				{
					ManagementObject managementObject2 = Query("MSFT_Volume").FirstOrDefault((ManagementObject x) => paths.Contains(S(x, "Path")));
					if (managementObject2 != null)
					{
						return managementObject2;
					}
				}
				Thread.Sleep(250);
			}
			throw new DiskException("VOLUME_MISSING");
		}

		private static void Make(DiskInfo d, long offset, long size, string letter, string label, string fs)
		{
			ManagementObject o = Fresh(d);
			if (d.Style == 2)
			{
				Call(o, "CreatePartition", "Size", (ulong)size, "Offset", (ulong)offset, "GptType", "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}");
			}
			else
			{
				Call(o, "CreatePartition", "Size", (ulong)size, "Offset", (ulong)offset, "MbrType", (ushort)7);
			}
			Call(VolumeOf(d, offset), "Format", "FileSystem", fs, "FileSystemLabel", label, "Full", false, "Force", true);
			if (letter != "")
			{
				Call(At(d, offset), "AddAccessPath", "AccessPath", letter + ":\\");
			}
		}

		private static bool Go(Action work, out string error)
		{
			error = "";
			try
			{
				work();
				return true;
			}
			catch (DiskException ex)
			{
				error = ex.Message;
			}
			catch (ManagementException ex2)
			{
				error = ex2.Message.Trim();
			}
			return false;
		}

		public static bool Limits(Part p, out long min, out long max, out string error)
		{
			long a = 0L;
			long b = 0L;
			bool result = Go(delegate
			{
				ManagementBaseObject o = Call(Fresh(p, false), "GetSupportedSize");
				a = N(o, "SizeMin");
				b = N(o, "SizeMax");
			}, out error);
			min = a;
			max = b;
			return result;
		}

		public static bool Resize(Part p, long size, out string error)
		{
			return Go(delegate
			{
				Call(Fresh(p, false), "Resize", "Size", (ulong)(size / 1048576 * 1048576));
			}, out error);
		}

		public static bool Split(Part p, long newSize, string letter, string label, string fs, out string error)
		{
			return Go(delegate
			{
				Call(Fresh(p, false), "Resize", "Size", (ulong)((p.Size - newSize) / 1048576 * 1048576));
				long num = (p.Offset + N(At(p.Disk, p.Offset), "Size") + 1048576 - 1) / 1048576 * 1048576;
				Make(p.Disk, num, (p.Offset + p.Size - num) / 1048576 * 1048576, letter, label, fs);
			}, out error);
		}

		public static bool Create(Part gap, long size, string letter, string label, string fs, out string error)
		{
			return Go(delegate
			{
				Fresh(gap.Disk);
				if (Query("MSFT_Partition").Any((ManagementObject x) => N(x, "DiskNumber") == gap.Disk.Number && N(x, "Offset") < gap.Offset + gap.Size && N(x, "Offset") + N(x, "Size") > gap.Offset))
				{
					throw new DiskException("DISK_CHANGED");
				}
				Make(gap.Disk, gap.Offset, Math.Min(size, gap.Size) / 1048576 * 1048576, letter, label, fs);
			}, out error);
		}

		public static bool Format(Part p, string label, string fs, out string error)
		{
			return Go(delegate
			{
				Fresh(p, true);
				Call(VolumeOf(p.Disk, p.Offset), "Format", "FileSystem", fs, "FileSystemLabel", label, "Full", false, "Force", true);
			}, out error);
		}

		public static bool Delete(Part p, out string error)
		{
			return Go(delegate
			{
				Call(Fresh(p, true), "DeleteObject");
			}, out error);
		}

		public static bool SetLetter(Part p, string letter, out string error)
		{
			return Go(delegate
			{
				ManagementObject o = Fresh(p, true);
				if (p.Letter != "")
				{
					Call(o, "RemoveAccessPath", "AccessPath", p.Letter + ":\\");
				}
				try
				{
					Call(At(p.Disk, p.Offset), "AddAccessPath", "AccessPath", letter + ":\\");
				}
				catch (Exception)
				{
					if (p.Letter != "")
					{
						Call(At(p.Disk, p.Offset), "AddAccessPath", "AccessPath", p.Letter + ":\\");
					}
					throw;
				}
			}, out error);
		}

		public static bool Rename(Part p, string label, out string error)
		{
			return Go(delegate
			{
				Fresh(p, false);
				Call(VolumeOf(p.Disk, p.Offset), "SetFileSystemLabel", "FileSystemLabel", label);
			}, out error);
		}

		public static bool Initialize(DiskInfo d, out string error)
		{
			return Go(delegate
			{
				ManagementObject o = Fresh(d);
				if (N(o, "PartitionStyle") != 0)
				{
					throw new DiskException("DISK_CHANGED");
				}
				Call(o, "Initialize", "PartitionStyle", (ushort)2);
			}, out error);
		}

		public static bool Online(DiskInfo d, out string error)
		{
			return Go(delegate
			{
				Call(Fresh(d), "Online");
				ManagementObject o = Fresh(d);
				if (B(o, "IsReadOnly"))
				{
					Call(o, "SetAttributes", "IsReadOnly", false);
				}
			}, out error);
		}
	}
}
