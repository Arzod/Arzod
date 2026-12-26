using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace DeviceInfo
{
	public static class Theme
	{
		private class Pair
		{
			public readonly Brush Dark;

			public readonly Brush Light;

			public Pair(string dark, string light)
			{
				Dark = Make(dark);
				Light = Make(light);
			}

			private static Brush Make(string hex)
			{
				SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
				solidColorBrush.Freeze();
				return solidColorBrush;
			}
		}

		private static readonly Dictionary<string, Pair> Colors = new Dictionary<string, Pair>
		{
			{
				"Back",
				new Pair("#0D1526", "#F2F5FA")
			},
			{
				"Side",
				new Pair("#080E1B", "#E5EBF4")
			},
			{
				"Panel",
				new Pair("#15203A", "#FFFFFF")
			},
			{
				"Ink",
				new Pair("#E8EEF8", "#15202E")
			},
			{
				"Muted",
				new Pair("#93A4C2", "#50627A")
			},
			{
				"Line",
				new Pair("#26345A", "#D3DCE7")
			},
			{
				"Accent",
				new Pair("#38D6F5", "#0A6C8C")
			},
			{
				"OnAccent",
				new Pair("#04222B", "#FFFFFF")
			},
			{
				"Tint",
				new Pair("#1A2D50", "#D2E6EE")
			},
			{
				"Edge",
				new Pair("#34466F", "#B4C2D2")
			},
			{
				"Row",
				new Pair("#1F2C4B", "#E7ECF2")
			},
			{
				"Hover",
				new Pair("#16233F", "#D9E2EC")
			},
			{
				"Danger",
				new Pair("#FF8F80", "#B3261E")
			},
			{
				"Warn",
				new Pair("#F5B85C", "#8A5200")
			},
			{
				"Grip",
				new Pair("#61759C", "#71849C")
			},
			{
				"Scroll",
				new Pair("#3B4E78", "#AEBCCC")
			},
			{
				"Dots",
				new Pair("#1A2745", "#D8E1EB")
			},
			{
				"Pick",
				new Pair("#234070", "#D2E6EE")
			}
		};

		private static readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ITCore", "theme.txt");

		public static bool Light { get; private set; }

		public static Brush B(string name)
		{
			Pair pair = Colors[name];
			if (!Light)
			{
				return pair.Dark;
			}
			return pair.Light;
		}

		public static Color Of(string name)
		{
			return ((SolidColorBrush)B(name)).Color;
		}

		public static Brush Now(Brush old)
		{
			foreach (Pair value in Colors.Values)
			{
				if (object.ReferenceEquals(value.Dark, old) || object.ReferenceEquals(value.Light, old))
				{
					return Light ? value.Light : value.Dark;
				}
			}
			return old;
		}

		public static void Apply(ResourceDictionary r)
		{
			foreach (string key in Colors.Keys)
			{
				r[key] = B(key);
			}
		}

		public static void Load()
		{
			try
			{
				Light = File.Exists(file) && File.ReadAllText(file).Trim() == "light";
			}
			catch (Exception)
			{
			}
		}

		public static void Switch()
		{
			Light = !Light;
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(file));
				File.WriteAllText(file, Light ? "light" : "dark");
			}
			catch (Exception)
			{
			}
		}
	}
}
