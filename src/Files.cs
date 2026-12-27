using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DeviceInfo
{
	// Files over a remote visit. Both computers run the same thing: one file at a time each way.
	public class FileLane
	{
		public const byte Open = 30;

		public const byte Data = 31;

		public const byte Done = 32;

		// The receiver took a piece, so the sender may send another.
		public const byte Took = 33;

		public const byte Saved = 34;

		// The sender gave up.
		public const byte Stopped = 35;

		// The receiver will not or cannot go on.
		public const byte Refused = 36;

		public const int Cancelled = 1;

		public const int NoSpace = 2;

		public const int Failed = 3;

		private const int Piece = 65536;

		private const int Ahead = 16;

		private readonly Action<byte, byte[]> send;

		private readonly string folder;

		private readonly object gate = new object();

		private readonly Queue<string> waiting = new Queue<string>();

		private bool working;

		private bool closed;

		// Sending.
		private int number;

		private int untaken;

		private int ending;

		private bool saved;

		// Receiving.
		private readonly object receiving = new object();

		private FileStream file;

		private string part;

		private string name;

		private int current;

		private long size;

		private long got;

		// Name, sending or not, bytes so far, all bytes.
		public Action<string, bool, long, long> Progress = delegate
		{
		};

		// Name, sending or not, zero or the reason it failed, and the path of a received file.
		public Action<string, bool, int, string> Finished = delegate
		{
		};

		public FileLane(Action<byte, byte[]> send, string folder)
		{
			this.send = send;
			this.folder = folder;
		}

		public static string Folder
		{
			get
			{
				string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
				string downloads = null;
				try
				{
					using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\User Shell Folders"))
					{
						downloads = (key == null) ? null : (key.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string);
					}
				}
				catch (Exception)
				{
				}
				if (string.IsNullOrEmpty(downloads) || !Path.IsPathRooted(downloads))
				{
					downloads = Path.Combine(home, "Downloads");
				}
				return Path.Combine(downloads, "IT Core");
			}
		}

		public bool Busy
		{
			get
			{
				lock (gate)
				{
					if (working)
					{
						return true;
					}
				}
				lock (receiving)
				{
					return file != null;
				}
			}
		}

		public void Send(IEnumerable<string> paths)
		{
			lock (gate)
			{
				if (closed)
				{
					return;
				}
				foreach (string path in paths)
				{
					waiting.Enqueue(path);
				}
				if (working || waiting.Count == 0)
				{
					return;
				}
				working = true;
			}
			new Thread(Work) { IsBackground = true }.Start();
		}

		// Stops whatever is moving, either way.
		public void Cancel()
		{
			lock (gate)
			{
				waiting.Clear();
				if (working && ending == 0)
				{
					ending = Cancelled;
				}
				Monitor.PulseAll(gate);
			}
			lock (receiving)
			{
				if (file != null)
				{
					Refuse(Cancelled);
				}
			}
		}

		// The visit is over.
		public void Close()
		{
			lock (gate)
			{
				closed = true;
				waiting.Clear();
				if (ending == 0)
				{
					ending = Failed;
				}
				Monitor.PulseAll(gate);
			}
			lock (receiving)
			{
				if (file != null)
				{
					Drop(Failed);
				}
			}
		}

		private void Work()
		{
			while (true)
			{
				string path;
				lock (gate)
				{
					if (closed || waiting.Count == 0)
					{
						working = false;
						return;
					}
					path = waiting.Dequeue();
					number++;
					untaken = 0;
					ending = 0;
					saved = false;
				}
				int result;
				try
				{
					result = One(path);
				}
				catch (Exception)
				{
					// The file cannot be read, or the line broke.
					result = Failed;
					Try(delegate
					{
						send(Stopped, BitConverter.GetBytes(number));
					});
				}
				Finished(Path.GetFileName(path), true, result, null);
			}
		}

		private int One(string path)
		{
			byte[] mark = BitConverter.GetBytes(number);
			using (FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			{
				long all = source.Length;
				long sent = 0L;
				string shown = Path.GetFileName(path);
				send(Open, mark.Concat(BitConverter.GetBytes(all)).Concat(Encoding.UTF8.GetBytes(shown)).ToArray());
				Progress(shown, true, 0L, all);
				byte[] piece = new byte[Piece + 4];
				Buffer.BlockCopy(mark, 0, piece, 0, 4);
				while (sent < all)
				{
					int stop = Hold(() => untaken < Ahead);
					if (stop != 0)
					{
						return stop;
					}
					int read = source.Read(piece, 4, (int)Math.Min(Piece, all - sent));
					if (read == 0)
					{
						// Somebody made the file shorter meanwhile.
						throw new EndOfStreamException();
					}
					lock (gate)
					{
						untaken++;
					}
					send(Data, piece.Take(read + 4).ToArray());
					sent += read;
					Progress(shown, true, sent, all);
				}
				send(Done, mark);
				return Hold(() => saved);
			}
		}

		// Waits for the other side. Zero to go on, or the reason to stop.
		private int Hold(Func<bool> ready)
		{
			int reason;
			lock (gate)
			{
				while (ending == 0 && !ready())
				{
					Monitor.Wait(gate);
				}
				reason = ready() ? 0 : ending;
			}
			if (reason != 0)
			{
				Try(delegate
				{
					send(Stopped, BitConverter.GetBytes(number));
				});
			}
			return reason;
		}

		// Gives every packet of a visit a look. Runs on the thread that reads the line.
		public void Handle(Packet packet)
		{
			byte[] body = packet.Body;
			if (packet.Type < Open || packet.Type > Refused || body.Length < 4)
			{
				return;
			}
			int which = BitConverter.ToInt32(body, 0);
			if (packet.Type == Took || packet.Type == Saved || packet.Type == Refused)
			{
				lock (gate)
				{
					if (which != number)
					{
						return;
					}
					if (packet.Type == Took)
					{
						untaken--;
					}
					else if (packet.Type == Saved)
					{
						saved = true;
					}
					else if (ending == 0)
					{
						int reason = (body.Length == 8) ? BitConverter.ToInt32(body, 4) : Failed;
						ending = (reason == Cancelled || reason == NoSpace) ? reason : Failed;
					}
					Monitor.PulseAll(gate);
				}
				return;
			}
			lock (receiving)
			{
				if (packet.Type == Open)
				{
					Begin(which, body);
				}
				else if (file != null && which == current)
				{
					Next(packet.Type, body);
				}
			}
		}

		private void Begin(int which, byte[] body)
		{
			if (file != null)
			{
				Drop(Failed);
			}
			current = which;
			size = (body.Length >= 12) ? BitConverter.ToInt64(body, 4) : (-1L);
			got = 0L;
			name = CleanName((body.Length > 12) ? Encoding.UTF8.GetString(body, 12, body.Length - 12) : "");
			lock (gate)
			{
				if (closed)
				{
					return;
				}
			}
			int reason = Failed;
			try
			{
				if (size >= 0)
				{
					Directory.CreateDirectory(folder);
					if (!Room(size))
					{
						reason = NoSpace;
						throw new IOException();
					}
					part = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part");
					file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None);
					Progress(name, false, 0L, size);
					return;
				}
			}
			catch (Exception)
			{
			}
			Answer(Refused, reason);
			Finished(name, false, reason, null);
		}

		private void Next(byte type, byte[] body)
		{
			if (type == Stopped)
			{
				Drop(Cancelled);
				return;
			}
			try
			{
				if (type == Data)
				{
					int count = body.Length - 4;
					if (got + count > size)
					{
						throw new InvalidDataException();
					}
					file.Write(body, 4, count);
					got += count;
					send(Took, BitConverter.GetBytes(current));
					Progress(name, false, got, size);
					return;
				}
				if (got != size)
				{
					throw new InvalidDataException();
				}
				file.Close();
				file = null;
				string path = Place(part, name);
				send(Saved, BitConverter.GetBytes(current));
				Finished(name, false, 0, path);
			}
			catch (Exception)
			{
				Refuse(Room(size - got) ? Failed : NoSpace);
			}
		}

		private bool Room(long need)
		{
			try
			{
				return new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace > need;
			}
			catch (Exception)
			{
				// A network folder does not say. Writing will tell.
				return true;
			}
		}

		private void Refuse(int reason)
		{
			Answer(Refused, reason);
			Drop(reason);
		}

		private void Answer(byte type, int reason)
		{
			Try(delegate
			{
				send(type, Remote.Numbers(current, reason));
			});
		}

		// Leaves no half of a file behind.
		private void Drop(int reason)
		{
			Try(delegate
			{
				if (file != null)
				{
					file.Close();
				}
			});
			file = null;
			Try(delegate
			{
				File.Delete(part);
			});
			Finished(name, false, reason, null);
		}

		// Never replaces a file that is already there.
		private string Place(string from, string wanted)
		{
			for (int i = 1; ; i++)
			{
				string path = Path.Combine(folder, (i == 1) ? wanted : (Path.GetFileNameWithoutExtension(wanted) + " (" + i + ")" + Path.GetExtension(wanted)));
				if (File.Exists(path) || Directory.Exists(path))
				{
					continue;
				}
				try
				{
					File.Move(from, path);
					return path;
				}
				catch (IOException)
				{
					if (!File.Exists(path) || i > 10000)
					{
						throw;
					}
				}
			}
		}

		// The name comes from the other computer: it may neither leave the folder nor look like another kind of file.
		public static string CleanName(string wanted)
		{
			wanted = wanted.Substring(wanted.LastIndexOfAny(new char[2] { '\\', '/' }) + 1);
			StringBuilder text = new StringBuilder();
			foreach (char c in wanted)
			{
				bool hidden = c < ' ' || (c >= '\u007f' && c <= '\u009f') || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format;
				if (!hidden)
				{
					text.Append(("<>:\"|?*".IndexOf(c) >= 0) ? '_' : c);
				}
			}
			string clean = text.ToString().Trim().TrimEnd('.', ' ');
			string ending = Path.GetExtension(clean);
			if (ending.Length > 20)
			{
				ending = "";
			}
			string start = clean.Substring(0, clean.Length - ending.Length);
			if (start.Length > 120)
			{
				start = start.Substring(0, 120);
			}
			string first = start.Split('.')[0].Trim().ToUpperInvariant();
			bool device = first == "CON" || first == "PRN" || first == "AUX" || first == "NUL" || (first.Length == 4 && (first.StartsWith("COM") || first.StartsWith("LPT")) && char.IsDigit(first[3]));
			if (device || start.Length == 0)
			{
				start = "_" + start;
			}
			return start + ending;
		}

		private static void Try(Action work)
		{
			try
			{
				work();
			}
			catch (Exception)
			{
			}
		}
	}
}
