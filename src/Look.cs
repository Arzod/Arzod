using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeviceInfo
{
	public static class Look
	{
		private const string Teal = "#2DD4BF";

		private const string Blue = "#5AA9FF";

		private const string Violet = "#A78BFA";

		private const string Amber = "#F5B85C";

		private const string Rose = "#FB7E93";

		private const string Green = "#5DD68A";

		private const string Sky = "#4CC9F0";

		public static readonly System.Windows.Media.FontFamily Glyphs = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

		private static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>
		{
			{
				"home",
				new string[2] { "\ue80f", "#4CC9F0" }
			},
			{
				"info",
				new string[2] { "\ue7f8", "#2DD4BF" }
			},
			{
				"copy",
				new string[2] { "\ue8c8", "#2DD4BF" }
			},
			{
				"save",
				new string[2] { "\ue74e", "#5DD68A" }
			},
			{
				"disks",
				new string[2] { "\ueb05", "#F5B85C" }
			},
			{
				"install",
				new string[2] { "\ue896", "#2DD4BF" }
			},
			{
				"hang",
				new string[2] { "\ue945", "#F5B85C" }
			},
			{
				"tools",
				new string[2] { "\ue90f", "#5AA9FF" }
			},
			{
				"convert",
				new string[2] { "\ue8ab", "#FB7E93" }
			},
			{
				"nettest",
				new string[2] { "\uec05", "#4CC9F0" }
			},
			{
				"keys",
				new string[2] { "\ue8d7", "#A78BFA" }
			},
			{
				"links",
				new string[2] { "\ue71d", "#FB7E93" }
			},
			{
				"diag",
				new string[2] { "\ue9d9", "#5DD68A" }
			},
			{
				"setup",
				new string[2] { "\ue7f8", "#A78BFA" }
			},
			{
				"backup",
				new string[2] { "\ue8f1", "#5AA9FF" }
			},
			{
				"monitor",
				new string[2] { "\ue9d2", "#5DD68A" }
			},
			{
				"remote",
				new string[2] { "\ue8af", "#FB7E93" }
			},
			{
				"cmds",
				new string[2] { "\ue756", "#2DD4BF" }
			},
			{
				"pscmds",
				new string[2] { "\ue943", "#5AA9FF" }
			},
			{
				"all",
				new string[2] { "\ue8fd", "#2DD4BF" }
			},
			{
				"Overview",
				new string[2] { "\ue7f8", "#2DD4BF" }
			},
			{
				"Health check",
				new string[2] { "\ue95e", "#FB7E93" }
			},
			{
				"Windows",
				new string[2] { "\ue770", "#5AA9FF" }
			},
			{
				"Processor",
				new string[2] { "\ue950", "#A78BFA" }
			},
			{
				"Memory (RAM)",
				new string[2] { "\ue964", "#5DD68A" }
			},
			{
				"Graphics",
				new string[2] { "\ue7fc", "#FB7E93" }
			},
			{
				"Displays",
				new string[2] { "\ue7f4", "#4CC9F0" }
			},
			{
				"Storage",
				new string[2] { "\ueda2", "#F5B85C" }
			},
			{
				"Motherboard & BIOS",
				new string[2] { "\ue9f5", "#A78BFA" }
			},
			{
				"Network",
				new string[2] { "\ue774", "#5AA9FF" }
			},
			{
				"Battery",
				new string[2] { "\ue83f", "#5DD68A" }
			},
			{
				"Devices",
				new string[2] { "\ue772", "#4CC9F0" }
			},
			{
				"Startup programs",
				new string[2] { "\ue7e8", "#F5B85C" }
			},
			{
				"Installed programs",
				new string[2] { "\uecaa", "#2DD4BF" }
			},
			{
				"dns",
				new string[2] { "\ue774", "#4CC9F0" }
			},
			{
				"ip",
				new string[2] { "\ue72c", "#5AA9FF" }
			},
			{
				"net",
				new string[2] { "\ue839", "#A78BFA" }
			},
			{
				"spool",
				new string[2] { "\ue749", "#2DD4BF" }
			},
			{
				"explorer",
				new string[2] { "\ue7f4", "#5AA9FF" }
			},
			{
				"temp",
				new string[2] { "\ue74d", "#FB7E93" }
			},
			{
				"gp",
				new string[2] { "\ue902", "#A78BFA" }
			},
			{
				"time",
				new string[2] { "\ue823", "#F5B85C" }
			},
			{
				"sfc",
				new string[2] { "\ue90f", "#5DD68A" }
			},
			{
				"dism",
				new string[2] { "\ue7b8", "#2DD4BF" }
			},
			{
				"chkdsk",
				new string[2] { "\ueda2", "#F5B85C" }
			},
			{
				"restore",
				new string[2] { "\ue81c", "#4CC9F0" }
			},
			{
				"drivers",
				new string[2] { "\ue896", "#5AA9FF" }
			},
			{
				"devmgmt.msc",
				new string[2] { "\ue772", "#4CC9F0" }
			},
			{
				"diskmgmt.msc",
				new string[2] { "\ueda2", "#F5B85C" }
			},
			{
				"taskmgr.exe",
				new string[2] { "\ue9d9", "#5DD68A" }
			},
			{
				"services.msc",
				new string[2] { "\ue713", "#5AA9FF" }
			},
			{
				"eventvwr.msc",
				new string[2] { "\ue7c3", "#A78BFA" }
			},
			{
				"taskschd.msc",
				new string[2] { "\ue787", "#F5B85C" }
			},
			{
				"compmgmt.msc",
				new string[2] { "\ue7f8", "#2DD4BF" }
			},
			{
				"netplwiz.exe",
				new string[2] { "\ue716", "#4CC9F0" }
			},
			{
				"regedit.exe",
				new string[2] { "\ue74c", "#FB7E93" }
			},
			{
				"gpedit.msc",
				new string[2] { "\ue902", "#A78BFA" }
			},
			{
				"appwiz.cpl",
				new string[2] { "\uecaa", "#2DD4BF" }
			},
			{
				"ncpa.cpl",
				new string[2] { "\ue839", "#5AA9FF" }
			},
			{
				"wf.msc",
				new string[2] { "\uea18", "#FB7E93" }
			},
			{
				"ms-settings:printers",
				new string[2] { "\ue749", "#2DD4BF" }
			},
			{
				"ms-settings:windowsupdate",
				new string[2] { "\ue895", "#5AA9FF" }
			},
			{
				"mstsc.exe",
				new string[2] { "\ue8af", "#4CC9F0" }
			},
			{
				"sysdm.cpl",
				new string[2] { "\ue770", "#A78BFA" }
			},
			{
				"rstrui.exe",
				new string[2] { "\ue81c", "#5DD68A" }
			},
			{
				"msinfo32.exe",
				new string[2] { "\ue946", "#5AA9FF" }
			},
			{
				"resmon.exe",
				new string[2] { "\ue9d2", "#5DD68A" }
			},
			{
				"msconfig.exe",
				new string[2] { "\ue7e8", "#F5B85C" }
			},
			{
				"cmd.exe",
				new string[2] { "\ue756", "#2DD4BF" }
			},
			{
				"powershell.exe",
				new string[2] { "\ue943", "#5AA9FF" }
			},
			{
				"cleanmgr.exe",
				new string[2] { "\ue74d", "#FB7E93" }
			}
		};

		private static readonly Dictionary<string, string> OnWhite = new Dictionary<string, string>
		{
			{ "#2DD4BF", "#0B766B" },
			{ "#5AA9FF", "#1D63C4" },
			{ "#A78BFA", "#6D46D6" },
			{ "#F5B85C", "#9A5800" },
			{ "#FB7E93", "#C2294A" },
			{ "#5DD68A", "#1B7A3D" },
			{ "#4CC9F0", "#0B6E92" }
		};

		private static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

		public static string Glyph(string id)
		{
			if (!Map.ContainsKey(id))
			{
				return "\ue950";
			}
			return Map[id][0];
		}

		public static System.Windows.Media.Color Hue(string id)
		{
			string text = (Map.ContainsKey(id) ? Map[id][1] : "#2DD4BF");
			return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Theme.Light ? OnWhite[text] : text);
		}

		public static System.Windows.Media.Brush Ink(string id)
		{
			return Frozen(new SolidColorBrush(Hue(id)));
		}

		public static System.Windows.Media.Brush Tile(string id)
		{
			System.Windows.Media.Color color = Hue(id);
			return Frozen(new LinearGradientBrush(System.Windows.Media.Color.FromArgb(74, color.R, color.G, color.B), System.Windows.Media.Color.FromArgb(26, color.R, color.G, color.B), 45.0));
		}

		private static System.Windows.Media.Brush Frozen(System.Windows.Media.Brush b)
		{
			b.Freeze();
			return b;
		}

		public static UIElement Badge(string id, double size)
		{
			Border border = new Border();
			border.Width = size;
			border.Height = size;
			border.CornerRadius = new CornerRadius(size * 0.26);
			border.Background = Tile(id);
			border.Child = new TextBlock
			{
				Text = Glyph(id),
				FontFamily = Glyphs,
				FontSize = size * 0.5,
				Foreground = Ink(id),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			return border;
		}

		public static ImageSource FileIcon(string path)
		{
			if (string.IsNullOrEmpty(path))
			{
				return null;
			}
			ImageSource value;
			if (icons.TryGetValue(path, out value))
			{
				return value;
			}
			try
			{
				using (Icon icon = Icon.ExtractAssociatedIcon(path))
				{
					value = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
					value.Freeze();
				}
			}
			catch (Exception)
			{
			}
			icons[path] = value;
			return value;
		}

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

		public static void PaintTitle(Window w)
		{
			IntPtr handle = new WindowInteropHelper(w).Handle;
			if (handle == IntPtr.Zero)
			{
				w.SourceInitialized += delegate
				{
					PaintTitle(w);
				};
				return;
			}
			System.Windows.Media.Color color = Theme.Of("Side");
			int v = ((!Theme.Light) ? 1 : 0);
			int v2 = color.R | (color.G << 8) | (color.B << 16);
			DwmSetWindowAttribute(handle, 20, ref v, 4);
			DwmSetWindowAttribute(handle, 35, ref v2, 4);
		}
	}
}
