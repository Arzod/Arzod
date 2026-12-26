using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace DeviceInfo
{
	// Gives space from a partition to the one before it. Windows cannot move a partition, so the second one is
	// copied to the first, deleted, and made again further along. The copy is never deleted from here.
	public class Mover
	{
		public const long Smallest = 1073741824L;

		protected readonly Part First;

		protected readonly Part Second;

		protected readonly long End;

		protected readonly long Take;

		protected readonly bool Keep;

		protected readonly string Backup;

		// Step 1 to 5, and how much of a copy is done (0 to 100, or -1).
		public Action<int, int> Say = delegate
		{
		};

		public bool Erased { get; private set; }

		public Mover(Part first, Part second, long take, bool keep, string backup)
		{
			First = first;
			Second = second;
			End = Disks.RegionEnd(second);
			Take = take;
			Keep = keep;
			Backup = backup;
		}

		public static long Total(Part first, Part second)
		{
			return Disks.RegionEnd(second) - first.Offset - first.Size;
		}

		public static long Used(Part p)
		{
			return Math.Max(0L, p.Size - Math.Max(0L, p.Free));
		}

		// Room the files need on the first partition while they wait there.
		public static long RoomToCopy(Part p)
		{
			return Used(p) + Used(p) / 20 + 5 * 1073741824L;
		}

		// Smallest new size for the second partition that still holds its files.
		public static long RoomToReturn(Part p)
		{
			return Used(p) + Used(p) / 20 + 2 * 1073741824L;
		}

		public bool Run(out string error)
		{
			error = "";
			try
			{
				Check();
				if (Keep)
				{
					Say(1, 0);
					CheckFiles();
					Copy(Root(Second), Backup, 1);
					Check();
				}
				Say(2, -1);
				Delete();
				Erased = true;
				string problem = "";
				Say(3, -1);
				try
				{
					Grow(First.Offset + First.Size + Take);
				}
				catch (Exception ex)
				{
					problem = ex.Message;
				}
				// If the first one did not grow, this puts the second one back where it was.
				long start = EndOfFirst();
				if (End - start >= Smallest)
				{
					Say(4, -1);
					Create(start, End - start);
					if (Keep)
					{
						Say(5, 0);
						Copy(Backup, Root(Second), 5);
					}
				}
				error = problem;
				return problem == "";
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
		}

		protected static string Root(Part p)
		{
			return p.Letter + ":\\";
		}

		protected virtual void Check()
		{
			Disks.CheckMove(First, Second, End);
		}

		protected virtual void CheckFiles()
		{
			if (new DriveInfo(First.Letter).AvailableFreeSpace < RoomToCopy(Second))
			{
				throw new IOException("MOVE_ROOM");
			}
			string link = FindLink(new DirectoryInfo(Root(Second)));
			if (link != null)
			{
				throw new IOException("MOVE_LINK " + link);
			}
		}

		// robocopy cannot be trusted to bring folder links back, so their presence stops the work early.
		private static string FindLink(DirectoryInfo top)
		{
			Stack<DirectoryInfo> stack = new Stack<DirectoryInfo>();
			stack.Push(top);
			while (stack.Count > 0)
			{
				DirectoryInfo[] children;
				try
				{
					children = stack.Pop().GetDirectories();
				}
				catch (UnauthorizedAccessException)
				{
					continue;
				}
				catch (IOException)
				{
					continue;
				}
				foreach (DirectoryInfo child in children)
				{
					if (child.Name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) || child.Name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
					{
						return child.FullName;
					}
					stack.Push(child);
				}
			}
			return null;
		}

		protected virtual void Copy(string from, string to, int step)
		{
			for (int i = 0; i < 40 && !Directory.Exists(from.StartsWith(Backup) ? to : from); i++)
			{
				Thread.Sleep(250);
			}
			Directory.CreateDirectory(to);
			DriveInfo drive = new DriveInfo(to.Substring(0, 1));
			long before = drive.AvailableFreeSpace;
			long used = Math.Max(1L, Used(Second));
			using (new Timer(delegate
			{
				try
				{
					Say(step, (int)Math.Max(0L, Math.Min(99L, (before - drive.AvailableFreeSpace) * 100 / used)));
				}
				catch (IOException)
				{
				}
			}, null, 2000, 2000))
			{
				Robocopy(from, to, false);
			}
			// A second pass that only lists: anything left to copy means the copy is not complete.
			Robocopy(from, to, true);
			if (to == Backup)
			{
				// The root of a drive is hidden, and robocopy hands that to the folder.
				File.SetAttributes(to, FileAttributes.Directory);
			}
		}

		private static void Robocopy(string from, string to, bool listOnly)
		{
			List<string> lines = new List<string>();
			string args = from + " " + to + " /E /COPYALL /DCOPY:DAT /B /SL /XJD /R:1 /W:1 /NP /NFL /NDL /NJH /NJS /XD \"" + from.TrimEnd('\\') + "\\System Volume Information\" \"" + from.TrimEnd('\\') + "\\$RECYCLE.BIN\"" + (listOnly ? " /L" : "");
			int code = Toolbox.Exec("robocopy.exe", args, delegate(string line)
			{
				lock (lines)
				{
					lines.Add(line);
				}
			});
			// Bits: 1 copied, 2 extra files in the target, 4 mismatched, 8 failed, 16 fatal.
			if (code < 0 || (code & (listOnly ? 29 : 28)) != 0)
			{
				lock (lines)
				{
					throw new IOException("MOVE_COPY robocopy " + code.ToString(CultureInfo.InvariantCulture) + "\n" + string.Join("\n", lines.Skip(Math.Max(0, lines.Count - 3))));
				}
			}
		}

		protected virtual void Delete()
		{
			Disks.DeleteNow(Second);
		}

		protected virtual void Grow(long end)
		{
			Disks.GrowTo(First, end);
		}

		protected virtual long EndOfFirst()
		{
			return Disks.EndOf(First);
		}

		protected virtual void Create(long offset, long size)
		{
			Disks.MakeAt(Second, offset, size);
		}
	}
}
