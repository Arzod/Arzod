using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeviceInfo
{
	// Pictures of a screen, sending only the parts that changed.
	public sealed class ScreenSource : IDisposable
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct CursorInfo
		{
			public int Size;

			public int Flags;

			public IntPtr Handle;

			public int X;

			public int Y;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct IconInfo
		{
			public int IsIcon;

			public int HotX;

			public int HotY;

			public IntPtr Mask;

			public IntPtr Colour;
		}

		private const int Tile = 128;

		private Bitmap now;

		private Bitmap last;

		private bool fresh;

		[DllImport("user32.dll")]
		private static extern bool GetCursorInfo(ref CursorInfo info);

		[DllImport("user32.dll")]
		private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

		[DllImport("user32.dll")]
		private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);

		[DllImport("gdi32.dll")]
		private static extern bool DeleteObject(IntPtr o);

		[DllImport("ntdll.dll")]
		private static extern UIntPtr RtlCompareMemory(IntPtr a, IntPtr b, UIntPtr length);

		public Rectangle Area { get; private set; }

		public static int Count
		{
			get
			{
				return Screen.AllScreens.Length;
			}
		}

		// Points at a screen. True when its size or place is not what it was.
		public bool Aim(int index)
		{
			Screen[] all = Screen.AllScreens;
			Rectangle area = all[(index >= 0 && index < all.Length) ? index : 0].Bounds;
			if (area == Area && now != null)
			{
				return false;
			}
			Dispose();
			Area = area;
			now = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
			last = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
			fresh = true;
			return true;
		}

		// Null when nothing changed. Throws Win32Exception while Windows shows a protected screen.
		public byte[] Next()
		{
			using (Graphics g = Graphics.FromImage(now))
			{
				g.CopyFromScreen(Area.Location, Point.Empty, Area.Size, CopyPixelOperation.SourceCopy);
				DrawCursor(g);
			}
			List<Rectangle> changed = Changed(now, last, fresh);
			if (changed.Count == 0)
			{
				return null;
			}
			byte[] data = Pack(now, changed);
			Bitmap old = last;
			last = now;
			now = old;
			fresh = false;
			return data;
		}

		private void DrawCursor(Graphics g)
		{
			CursorInfo cursor = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
			IconInfo icon;
			if (!GetCursorInfo(ref cursor) || (cursor.Flags & 1) == 0 || !GetIconInfo(cursor.Handle, out icon))
			{
				return;
			}
			if (icon.Mask != IntPtr.Zero)
			{
				DeleteObject(icon.Mask);
			}
			if (icon.Colour != IntPtr.Zero)
			{
				DeleteObject(icon.Colour);
			}
			IntPtr dc = g.GetHdc();
			try
			{
				DrawIconEx(dc, cursor.X - Area.X - icon.HotX, cursor.Y - Area.Y - icon.HotY, cursor.Handle, 0, 0, 0, IntPtr.Zero, 3);
			}
			finally
			{
				g.ReleaseHdc(dc);
			}
		}

		// Changed squares, with neighbours in a row joined into one strip.
		public static List<Rectangle> Changed(Bitmap a, Bitmap b, bool all)
		{
			List<Rectangle> found = new List<Rectangle>();
			Rectangle whole = new Rectangle(0, 0, a.Width, a.Height);
			BitmapData x = a.LockBits(whole, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
			try
			{
				BitmapData y = b.LockBits(whole, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
				try
				{
					for (int top = 0; top < a.Height; top += Tile)
					{
						int high = Math.Min(Tile, a.Height - top);
						int start = -1;
						for (int left = 0; left < a.Width; left += Tile)
						{
							int wide = Math.Min(Tile, a.Width - left);
							bool differs = all;
							for (int line = top; line < top + high && !differs; line++)
							{
								long at = (long)line * x.Stride + left * 4;
								differs = RtlCompareMemory(new IntPtr(x.Scan0.ToInt64() + at), new IntPtr(y.Scan0.ToInt64() + at), new UIntPtr((uint)(wide * 4))).ToUInt64() != (ulong)(wide * 4);
							}
							if (differs && start < 0)
							{
								start = left;
							}
							if (!differs && start >= 0)
							{
								found.Add(new Rectangle(start, top, left - start, high));
								start = -1;
							}
						}
						if (start >= 0)
						{
							found.Add(new Rectangle(start, top, a.Width - start, high));
						}
					}
				}
				finally
				{
					b.UnlockBits(y);
				}
			}
			finally
			{
				a.UnlockBits(x);
			}
			return found;
		}

		public static byte[] Pack(Bitmap picture, List<Rectangle> parts)
		{
			ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First((ImageCodecInfo c) => c.FormatID == ImageFormat.Jpeg.Guid);
			using (EncoderParameters quality = new EncoderParameters(1))
			using (MemoryStream data = new MemoryStream())
			{
				quality.Param[0] = new EncoderParameter(Encoder.Quality, 78L);
				BinaryWriter writer = new BinaryWriter(data);
				writer.Write(parts.Count);
				foreach (Rectangle part in parts)
				{
					using (Bitmap piece = picture.Clone(part, PixelFormat.Format24bppRgb))
					using (MemoryStream image = new MemoryStream())
					{
						piece.Save(image, jpeg, quality);
						writer.Write(part.X);
						writer.Write(part.Y);
						writer.Write((int)image.Length);
						writer.Write(image.ToArray());
					}
				}
				writer.Flush();
				return data.ToArray();
			}
		}

		public class Piece
		{
			public Rectangle Area;

			public int Stride;

			public byte[] Pixels;
		}

		public static List<Piece> Unpack(byte[] data, int width, int height)
		{
			List<Piece> pieces = new List<Piece>();
			using (BinaryReader reader = new BinaryReader(new MemoryStream(data)))
			{
				int count = reader.ReadInt32();
				for (int i = 0; i < count; i++)
				{
					int x = reader.ReadInt32();
					int y = reader.ReadInt32();
					using (MemoryStream image = new MemoryStream(reader.ReadBytes(Math.Max(0, reader.ReadInt32()))))
					using (Bitmap piece = new Bitmap(image))
					{
						Rectangle area = new Rectangle(x, y, piece.Width, piece.Height);
						if (!new Rectangle(0, 0, width, height).Contains(area))
						{
							throw new InvalidDataException("REMOTE_SIZE");
						}
						BitmapData bits = piece.LockBits(new Rectangle(0, 0, piece.Width, piece.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
						try
						{
							byte[] pixels = new byte[bits.Stride * bits.Height];
							Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
							pieces.Add(new Piece { Area = area, Stride = bits.Stride, Pixels = pixels });
						}
						finally
						{
							piece.UnlockBits(bits);
						}
					}
				}
			}
			return pieces;
		}

		public void Dispose()
		{
			if (now != null)
			{
				now.Dispose();
				last.Dispose();
				now = null;
				last = null;
			}
		}
	}

	// Moves the mouse and presses keys on this computer for the person helping.
	public class RemoteInput
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct MouseData
		{
			public int X;

			public int Y;

			public int Data;

			public int Flags;

			public int Time;

			public IntPtr Extra;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct KeyData
		{
			public ushort Key;

			public ushort Scan;

			public int Flags;

			public int Time;

			public IntPtr Extra;
		}

		[StructLayout(LayoutKind.Explicit)]
		private struct Either
		{
			[FieldOffset(0)]
			public MouseData Mouse;

			[FieldOffset(0)]
			public KeyData Key;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct Input
		{
			public int Type;

			public Either Data;
		}

		public const int Move = 0;

		public const int Down = 1;

		public const int Up = 2;

		public const int Wheel = 3;

		// Left, right, middle: the flag for down, then for up.
		private static readonly int[,] Buttons = new int[3, 2] { { 2, 4 }, { 8, 16 }, { 32, 64 } };

		private readonly HashSet<byte> keys = new HashSet<byte>();

		private readonly HashSet<int> buttons = new HashSet<int>();

		[DllImport("user32.dll", SetLastError = true)]
		private static extern uint SendInput(uint count, Input[] inputs, int size);

		[DllImport("user32.dll")]
		private static extern uint MapVirtualKey(uint code, uint kind);

		// From a place on the shown screen (0 to 65535) to the same place across all screens.
		public static Point Place(int x, int y, Rectangle screen, Rectangle all)
		{
			double px = screen.X + x / 65535.0 * (screen.Width - 1) - all.X;
			double py = screen.Y + y / 65535.0 * (screen.Height - 1) - all.Y;
			return new Point((int)Math.Round((Math.Round(px) + 0.5) * 65536.0 / all.Width), (int)Math.Round((Math.Round(py) + 0.5) * 65536.0 / all.Height));
		}

		public void Mouse(int action, int detail, int x, int y, Rectangle screen)
		{
			Point place = Place(x, y, screen, SystemInformation.VirtualScreen);
			// Move, to an absolute place, counted over every screen.
			int flags = 0x0001 | 0x8000 | 0x4000;
			int data = 0;
			if ((action == Down || action == Up) && detail >= 0 && detail < 3)
			{
				flags |= Buttons[detail, (action == Down) ? 0 : 1];
				if (action == Down)
				{
					buttons.Add(detail);
				}
				else
				{
					buttons.Remove(detail);
				}
			}
			else if (action == Wheel)
			{
				flags |= 0x0800;
				data = Math.Max(-1200, Math.Min(1200, detail));
			}
			Send(new Input { Type = 0, Data = new Either { Mouse = new MouseData { X = place.X, Y = place.Y, Data = data, Flags = flags } } });
		}

		public static bool Extended(byte key)
		{
			// Page keys, End, Home, arrows, Insert, Delete, Windows keys, menu key, keypad divide, Num Lock, right Ctrl and Alt.
			return (key >= 0x21 && key <= 0x28) || key == 0x2D || key == 0x2E || (key >= 0x5B && key <= 0x5D) || key == 0x6F || key == 0x90 || key == 0xA3 || key == 0xA5;
		}

		public void Key(byte key, bool down)
		{
			if (down)
			{
				keys.Add(key);
			}
			else
			{
				keys.Remove(key);
			}
			Send(new Input { Type = 1, Data = new Either { Key = new KeyData { Key = key, Scan = (ushort)MapVirtualKey(key, 0u), Flags = (Extended(key) ? 1 : 0) | (down ? 0 : 2) } } });
		}

		// Nothing may stay pressed when the helper leaves.
		public void ReleaseAll()
		{
			foreach (byte key in keys.ToList())
			{
				Key(key, false);
			}
			foreach (int button in buttons.ToList())
			{
				buttons.Remove(button);
				Send(new Input { Type = 0, Data = new Either { Mouse = new MouseData { Flags = Buttons[button, 1] } } });
			}
		}

		private static void Send(Input input)
		{
			SendInput(1u, new Input[1] { input }, Marshal.SizeOf(typeof(Input)));
		}
	}
}
