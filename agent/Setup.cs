using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeviceInfo
{
	// One copy for the whole computer, which Windows starts for everybody who signs in.
	public static class Setup
	{
		public const string Install = "--install";

		public const string Uninstall = "--uninstall";

		private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

		private const string RunName = "IT Core Agent";

		// Only administrators can change what lies here, the settings too.
		public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "IT Core Agent");

		public static readonly string Exe = Path.Combine(Home, "ITCoreAgent.exe");

		private static RegistryKey Machine
		{
			get
			{
				return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32);
			}
		}

		public static bool ForAll
		{
			get
			{
				try
				{
					using (RegistryKey machine = Machine)
					using (RegistryKey key = machine.OpenSubKey(RunKey))
					{
						return key != null && key.GetValue(RunName) != null;
					}
				}
				catch (Exception)
				{
					return false;
				}
			}
		}

		// Run as administrator and without a window, so that it also serves for many computers at once.
		public static int Run(string what)
		{
			try
			{
				if (what == Install)
				{
					Copy();
				}
				using (RegistryKey machine = Machine)
				using (RegistryKey key = machine.CreateSubKey(RunKey))
				{
					if (what == Install)
					{
						key.SetValue(RunName, "\"" + Exe + "\" " + Tray.Quiet);
					}
					else
					{
						key.DeleteValue(RunName, false);
					}
				}
				return 0;
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine(ex.Message);
				return 1;
			}
		}

		private static void Copy()
		{
			string mine = Application.ExecutablePath;
			if (string.Equals(mine, Exe, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			Directory.CreateDirectory(Home);
			string old = Exe + ".old";
			try
			{
				File.Copy(mine, Exe, true);
			}
			catch (IOException)
			{
				// It is running for somebody. Windows lets it be renamed, and they get the new one next time.
				if (File.Exists(old))
				{
					File.Delete(old);
				}
				File.Move(Exe, old);
				File.Copy(mine, Exe);
			}
			string from = Path.ChangeExtension(mine, ".txt");
			string to = Path.ChangeExtension(Exe, ".txt");
			// Settings that are there stay, unless the new ones name an engineer.
			if (File.Exists(from) && (!File.Exists(to) || File.ReadAllLines(from).Any((string line) => line.Replace(" ", "").StartsWith("engineer=", StringComparison.OrdinalIgnoreCase) && line.Split('=')[1].Trim().Length > 0)))
			{
				File.Copy(from, to, true);
			}
		}
	}
}
