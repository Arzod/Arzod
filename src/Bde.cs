using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace DeviceInfo
{
	// BitLocker state is read from WMI, because manage-bde prints in the language of Windows.
	public static class Bde
	{
		public const int Locked = -2;

		public const int Unknown = -1;

		public const int Off = 0;

		public const int On = 1;

		public const int Encrypting = 2;

		public const int Decrypting = 3;

		public const int EncryptPaused = 4;

		public const int DecryptPaused = 5;

		private const uint LockedVolume = 0x80310000u;

		// Fills Crypt and CryptLeft. Needs administrator rights; without them the state stays unknown.
		public static void Fill(IEnumerable<Part> parts)
		{
			List<Part> list = parts.Where((Part p) => p.Letter != "").ToList();
			foreach (Part part in list)
			{
				part.Crypt = Unknown;
				part.CryptLeft = 0;
			}
			if (!Admin.IsAdmin || list.Count == 0)
			{
				return;
			}
			try
			{
				using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\cimv2\\Security\\MicrosoftVolumeEncryption", "SELECT * FROM Win32_EncryptableVolume"))
				{
					foreach (ManagementObject volume in searcher.Get())
					{
						string letter = Convert.ToString(volume["DriveLetter"], CultureInfo.InvariantCulture).TrimEnd(':');
						Part part = list.FirstOrDefault((Part p) => string.Equals(p.Letter, letter, StringComparison.OrdinalIgnoreCase));
						if (part != null)
						{
							try
							{
								Read(volume, part);
							}
							catch (ManagementException)
							{
							}
						}
					}
				}
			}
			catch (ManagementException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
			catch (COMException)
			{
			}
		}

		private static void Read(ManagementObject volume, Part part)
		{
			ManagementBaseObject result = volume.InvokeMethod("GetConversionStatus", volume.GetMethodParameters("GetConversionStatus"), null);
			uint code = Convert.ToUInt32(result["ReturnValue"], CultureInfo.InvariantCulture);
			if (code == LockedVolume)
			{
				part.Crypt = Locked;
			}
			else if (code == 0)
			{
				part.Crypt = Convert.ToInt32(result["ConversionStatus"], CultureInfo.InvariantCulture);
				part.CryptLeft = Convert.ToInt32(result["EncryptionPercentage"], CultureInfo.InvariantCulture);
			}
		}

		// Same as typing "manage-bde -off C:". Windows then decrypts in the background, even across restarts.
		public static bool TurnOff(Part p, out string error)
		{
			error = "";
			Part now = new Part { Letter = p.Letter };
			Part[] one = new Part[1] { now };
			Fill(one);
			if (now.Crypt == Locked)
			{
				error = "BDE_LOCKED";
				return false;
			}
			if (now.Crypt == Off || now.Crypt == Decrypting)
			{
				return true;
			}
			List<string> lines = new List<string>();
			int code = Toolbox.Exec("manage-bde.exe", ((now.Crypt == DecryptPaused) ? "-resume " : "-off ") + p.Letter + ":", delegate(string line)
			{
				lock (lines)
				{
					if (line.Trim() != "")
					{
						lines.Add(line.Trim());
					}
				}
			});
			for (int i = 0; i < 10; i++)
			{
				Fill(one);
				if (now.Crypt == Off || now.Crypt == Decrypting)
				{
					return true;
				}
				if (code != 0)
				{
					break;
				}
				Thread.Sleep(500);
			}
			lock (lines)
			{
				error = "manage-bde (" + code + ")\n" + string.Join("\n", lines.Skip(Math.Max(0, lines.Count - 4)));
			}
			return false;
		}
	}
}
