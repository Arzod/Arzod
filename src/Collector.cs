using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.Win32;

namespace DeviceInfo
{
	public static class Collector
	{
		internal class Row : Dictionary<string, object>
		{
			public Row()
				: base((IEqualityComparer<string>)StringComparer.OrdinalIgnoreCase)
			{
			}

			public string S(string k)
			{
				object value;
				if (!TryGetValue(k, out value) || value == null)
				{
					return "";
				}
				return Clean(Convert.ToString(value, Inv));
			}

			public double N(string k)
			{
				double result;
				if (!double.TryParse(S(k), NumberStyles.Any, Inv, out result))
				{
					return 0.0;
				}
				return result;
			}
		}

		private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

		private static readonly Txt Yes = new Txt("نعم", "Yes");

		private static readonly Txt No = new Txt("لا", "No");

		public static List<Section> CollectAll()
		{
			Func<Section>[] work = new Func<Section>[14]
			{
				Overview, Health, Windows, Cpu, Memory, Gpu, Displays, Storage, Board, Network,
				Battery, Devices, Startup, Programs
			};
			Section[] results = new Section[work.Length];
			Parallel.For(0, work.Length, delegate(int i)
			{
				results[i] = work[i]();
			});
			return results.Where((Section s) => s.Items.Any((Item x) => !x.IsGroup)).ToList();
		}

		private static string Clean(string s)
		{
			return new string(s.Where((char ch) => ch != '\u200e' && ch != '\u200f' && (ch < '\u202a' || ch > '\u202e')).ToArray()).Trim();
		}

		internal static List<Row> Wmi(string cls)
		{
			return Wmi("root\\cimv2", "SELECT * FROM " + cls);
		}

		internal static List<Row> Wmi(string scope, string query)
		{
			List<Row> list = new List<Row>();
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(scope, query))
				{
					using (ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get())
					{
						foreach (ManagementBaseObject item in managementObjectCollection)
						{
							Row row = new Row();
							foreach (PropertyData property in item.Properties)
							{
								row[property.Name] = property.Value;
							}
							list.Add(row);
							item.Dispose();
						}
					}
				}
			}
			catch (Exception)
			{
			}
			return list;
		}

		private static List<Row> WindowsLicence()
		{
			int num = 0;
			List<Row> list;
			while (true)
			{
				list = Wmi("root\\cimv2", "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
				if (list.Count > 0 || num == 2)
				{
					break;
				}
				Thread.Sleep(700);
				num++;
			}
			return list;
		}

		private static string Reg(string path, string name)
		{
			try
			{
				using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
				{
					using (RegistryKey registryKey2 = registryKey.OpenSubKey(path))
					{
						object obj = ((registryKey2 == null) ? null : registryKey2.GetValue(name));
						return (obj == null) ? "" : Convert.ToString(obj, Inv);
					}
				}
			}
			catch
			{
				return "";
			}
		}

		internal static string Size(double bytes)
		{
			if (bytes <= 0.0)
			{
				return "";
			}
			string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
			int num = 0;
			while (bytes >= 1024.0 && num < array.Length - 1)
			{
				bytes /= 1024.0;
				num++;
			}
			return bytes.ToString((bytes >= 100.0) ? "0" : "0.##", Inv) + " " + array[num];
		}

		private static string Unit(double n, string unit)
		{
			if (!(n > 0.0))
			{
				return "";
			}
			return n.ToString("0.##", Inv) + " " + unit;
		}

		private static DateTime? Date(string wmiDate)
		{
			try
			{
				return string.IsNullOrEmpty(wmiDate) ? ((DateTime?)null) : new DateTime?(ManagementDateTimeConverter.ToDateTime(wmiDate));
			}
			catch
			{
				return null;
			}
		}

		private static string Fmt(DateTime? d, bool time)
		{
			if (d.HasValue)
			{
				return d.Value.ToString(time ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd", Inv);
			}
			return "";
		}

		private static string Real(string s)
		{
			string l = (s ?? "").Trim().ToLowerInvariant();
			string[] source = new string[8] { "to be filled", "default string", "system serial", "system product", "system manufacturer", "not applicable", "not specified", "o.e.m" };
			if (l == "" || l == "none" || l == "unknown" || l.Trim('0') == "" || source.Any((string j) => l.Contains(j)))
			{
				return "";
			}
			return s.Trim();
		}

		private static string CleanName(string s)
		{
			return string.Join(" ", (s ?? "").Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
		}

		private static string Lookup(string key, string pairs)
		{
			string[] array = pairs.Split(';');
			foreach (string text in array)
			{
				string[] array2 = text.Split('=');
				if (array2[0] == key)
				{
					return array2[1];
				}
			}
			return "";
		}

		private static string RamType(string code)
		{
			return Lookup(code, "20=DDR;21=DDR2;24=DDR3;26=DDR4;27=LPDDR;28=LPDDR2;29=LPDDR3;30=LPDDR4;34=DDR5;35=LPDDR5");
		}

		internal static List<Row> PhysicalDisks()
		{
			return (from d in Wmi("root\\Microsoft\\Windows\\Storage", "SELECT * FROM MSFT_PhysicalDisk")
				orderby d.N("DeviceId")
				select d).ToList();
		}

		internal static string DiskKind(Row d)
		{
			string text = Lookup(d.S("MediaType"), "3=HDD;4=SSD;5=SCM");
			string text2 = Lookup(d.S("BusType"), "1=SCSI;3=ATA;7=USB;8=RAID;10=SAS;11=SATA;12=SD;13=MMC;17=NVMe;19=UFS");
			return (text + " " + text2).Trim();
		}

		private static Section Overview()
		{
			Section section = new Section("\ue7f4", "ملخص الجهاز", "Overview");
			Row row = Wmi("Win32_ComputerSystem").FirstOrDefault() ?? new Row();
			Row row2 = Wmi("Win32_BIOS").FirstOrDefault() ?? new Row();
			Row row3 = Wmi("Win32_OperatingSystem").FirstOrDefault() ?? new Row();
			List<Row> list = Wmi("Win32_PhysicalMemory");
			section.Add("اسم الجهاز", "Computer name", Environment.MachineName, true);
			// The signed-in user, even when IT Core runs as another administrator.
			string user = row.S("UserName");
			section.Add("اسم المستخدم", "User name", (user != "") ? user : Environment.UserName, true);
			section.Add("الشركة المصنعة", "Manufacturer", Real(row.S("Manufacturer")));
			section.Add("الموديل", "Model", Real(row.S("Model")));
			section.Add("الرقم التسلسلي", "Serial number", Real(row2.S("SerialNumber")), true);
			section.Add("نظام التشغيل", "Operating system", (row3.S("Caption") + " " + Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "DisplayVersion")).Trim());
			section.Add("معرف المنتج", "Product ID", row3.S("SerialNumber"), true);
			AddUptime(section, Date(row3.S("LastBootUpTime")));
			foreach (Row item in Wmi("Win32_Processor"))
			{
				section.Add("المعالج", "Processor", CleanName(item.S("Name")));
			}
			double num = list.Sum((Row m) => m.N("Capacity"));
			if (num <= 0.0)
			{
				num = row.N("TotalPhysicalMemory");
			}
			string text2 = ((list.Count > 0) ? RamType(list[0].S("SMBIOSMemoryType")) : "");
			section.Add("الذاكرة (RAM)", "Memory (RAM)", (Size(num) + " " + text2).Trim());
			foreach (Row item3 in PhysicalDisks())
			{
				section.Add("قرص التخزين", "Storage", (Size(item3.N("Size")) + " " + DiskKind(item3)).Trim() + " - " + item3.S("FriendlyName"));
			}
			AddAddresses(section);
			return section;
		}

		private static void AddUptime(Section section, DateTime? boot)
		{
			if (boot.HasValue)
			{
				TimeSpan timeSpan = DateTime.Now - boot.Value;
				section.Add("مدة التشغيل", "Uptime", new Txt(string.Format(Inv, "{0} يوم و {1} ساعة و {2} دقيقة", (int)timeSpan.TotalDays, timeSpan.Hours, timeSpan.Minutes), string.Format(Inv, "{0}d {1}h {2}m", (int)timeSpan.TotalDays, timeSpan.Hours, timeSpan.Minutes)));
			}
		}

		// MAC and IPv4 of the connection in use: the connected adapter that has a router comes first.
		private static void AddAddresses(Section section)
		{
			try
			{
				NetworkInterface adapter = (from x in NetworkInterface.GetAllNetworkInterfaces()
					where x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback && x.NetworkInterfaceType != NetworkInterfaceType.Tunnel && IPv4(x).Any()
					orderby x.GetIPProperties().GatewayAddresses.Any((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) ? 0 : 1
					select x).FirstOrDefault();
				if (adapter == null)
				{
					NetworkInterface offline = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault((NetworkInterface x) => (x.NetworkInterfaceType == NetworkInterfaceType.Ethernet || x.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) && x.GetPhysicalAddress().GetAddressBytes().Length == 6);
					section.Add("عنوان MAC", "MAC address", (offline == null) ? "" : Mac(offline), true);
					section.Add("عنوان IPv4", "IPv4 address", new Txt("غير متصل بالشبكة", "Not connected"));
					return;
				}
				section.Add("عنوان MAC", "MAC address", Mac(adapter), true);
				section.Add("عنوان IPv4", "IPv4 address", string.Join(", ", IPv4(adapter)), true);
			}
			catch (NetworkInformationException)
			{
			}
		}

		private static string Mac(NetworkInterface adapter)
		{
			return string.Join("-", adapter.GetPhysicalAddress().GetAddressBytes().Select((byte b) => b.ToString("X2")));
		}

		private static List<string> IPv4(NetworkInterface adapter)
		{
			return (from a in adapter.GetIPProperties().UnicastAddresses
				where a.Address.AddressFamily == AddressFamily.InterNetwork
				select a.Address.ToString()).ToList();
		}

		private static Section Windows()
		{
			Section section = new Section("\ue770", "نظام ويندوز", "Windows");
			Row row = Wmi("Win32_OperatingSystem").FirstOrDefault() ?? new Row();
			section.Add("الإصدار", "Edition", row.S("Caption"));
			section.Add("النسخة", "Version", Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "DisplayVersion"));
			string text = Reg("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "UBR");
			section.Add("رقم البناء", "Build", row.S("BuildNumber") + ((text == "") ? "" : ("." + text)));
			section.Add("معمارية النظام", "Architecture", Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit");
			section.Add("تاريخ التثبيت", "Installed on", Fmt(Date(row.S("InstallDate")), true));
			DateTime? d = Date(row.S("LastBootUpTime"));
			section.Add("آخر تشغيل", "Last boot", Fmt(d, true));
			AddUptime(section, d);
			section.Add("اسم المستخدم", "User name", Environment.UserName, true);
			section.Add("مجلد النظام", "System folder", row.S("WindowsDirectory"));
			section.Add("لغة النظام", "System language", CultureInfo.InstalledUICulture.Name);
			section.Add("المنطقة الزمنية", "Time zone", TimeZoneInfo.Local.DisplayName);
			section.Add("معرف المنتج", "Product ID", row.S("SerialNumber"), true);
			List<Row> list = WindowsLicence();
			if (list.Count > 0)
			{
				section.Add("ويندوز مفعّل", "Windows activated", list.Any((Row l) => l.S("LicenseStatus") == "1") ? Yes : No);
			}
			string text2 = Reg("SYSTEM\\CurrentControlSet\\Control\\SecureBoot\\State", "UEFISecureBootEnabled");
			if (text2 != "")
			{
				section.Add("الإقلاع الآمن (Secure Boot)", "Secure Boot", (text2 == "1") ? Yes : No);
			}
			foreach (string item in (from x in Wmi("root\\SecurityCenter2", "SELECT * FROM AntiVirusProduct")
				select x.S("displayName")).Distinct())
			{
				section.Add("برنامج الحماية", "Antivirus", item);
			}
			return section;
		}

		private static Section Cpu()
		{
			Section section = new Section("\ue950", "المعالج", "Processor");
			List<Row> list = Wmi("Win32_Processor");
			bool flag = (Wmi("Win32_ComputerSystem").FirstOrDefault() ?? new Row()).S("HypervisorPresent") == "True";
			for (int i = 0; i < list.Count; i++)
			{
				Row row = list[i];
				if (list.Count > 1)
				{
					section.Group("معالج " + (i + 1), "Processor " + (i + 1));
				}
				section.Add("الاسم", "Name", CleanName(row.S("Name")));
				section.Add("الشركة", "Vendor", row.S("Manufacturer"));
				section.Add("عدد الأنوية", "Cores", row.S("NumberOfCores"));
				section.Add("عدد المسارات (Threads)", "Threads", row.S("NumberOfLogicalProcessors"));
				section.Add("السرعة الأساسية", "Base speed", Unit(row.N("MaxClockSpeed") / 1000.0, "GHz"));
				section.Add("كاش L2", "L2 cache", Size(row.N("L2CacheSize") * 1024.0));
				section.Add("كاش L3", "L3 cache", Size(row.N("L3CacheSize") * 1024.0));
				section.Add("المقبس", "Socket", Real(row.S("SocketDesignation")));
				section.Add("الوصف التقني", "Description", row.S("Description"));
				section.Add("المحاكاة الافتراضية مفعّلة", "Virtualization enabled", (flag || row.S("VirtualizationFirmwareEnabled") == "True") ? Yes : No);
			}
			return section;
		}

		private static Section Memory()
		{
			Section section = new Section("\ue964", "الذاكرة (RAM)", "Memory (RAM)");
			Row row = Wmi("Win32_OperatingSystem").FirstOrDefault() ?? new Row();
			List<Row> list = Wmi("Win32_PhysicalMemory");
			section.Add("الحجم المركّب", "Installed", Size(list.Sum((Row m) => m.N("Capacity"))));
			section.Add("المتاح للنظام", "Usable", Size(row.N("TotalVisibleMemorySize") * 1024.0));
			section.Add("الفارغ حالياً", "Free now", Size(row.N("FreePhysicalMemory") * 1024.0));
			double num = Wmi("Win32_PhysicalMemoryArray").Sum((Row a) => a.N("MemoryDevices"));
			if (num > 0.0)
			{
				section.Add("المنافذ المستخدمة", "Slots used", new Txt(list.Count + " من " + num, list.Count + " of " + num));
			}
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				Row row2 = list[num2];
				section.Group("القطعة " + (num2 + 1), "Module " + (num2 + 1));
				section.Add("الحجم", "Size", Size(row2.N("Capacity")));
				section.Add("النوع", "Type", RamType(row2.S("SMBIOSMemoryType")));
				section.Add("السرعة", "Speed", Unit((row2.N("ConfiguredClockSpeed") > 0.0) ? row2.N("ConfiguredClockSpeed") : row2.N("Speed"), "MT/s"));
				section.Add("الشركة", "Manufacturer", Real(row2.S("Manufacturer")));
				section.Add("رقم القطعة", "Part number", Real(row2.S("PartNumber")));
				section.Add("المنفذ", "Slot", (row2.S("DeviceLocator") + " " + row2.S("BankLabel")).Trim());
				section.Add("الرقم التسلسلي", "Serial number", Real(row2.S("SerialNumber")), true);
			}
			return section;
		}

		private static double VideoMemory(string name, double fallback)
		{
			for (int i = 0; i < 20; i++)
			{
				string path = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}\\" + i.ToString("0000", Inv);
				double result;
				if (Reg(path, "DriverDesc") == name && double.TryParse(Reg(path, "HardwareInformation.qwMemorySize"), NumberStyles.Any, Inv, out result) && result > 0.0)
				{
					return result;
				}
			}
			return fallback;
		}

		private static Section Gpu()
		{
			Section section = new Section("\ue7fc", "كرت الشاشة", "Graphics");
			List<Row> list = Wmi("Win32_VideoController");
			for (int i = 0; i < list.Count; i++)
			{
				Row row = list[i];
				if (list.Count > 1)
				{
					section.Group("كرت " + (i + 1), "Adapter " + (i + 1));
				}
				section.Add("الاسم", "Name", row.S("Name"));
				section.Add("ذاكرة الكرت", "Video memory", Size(VideoMemory(row.S("Name"), row.N("AdapterRAM"))));
				section.Add("إصدار التعريف", "Driver version", row.S("DriverVersion"));
				section.Add("تاريخ التعريف", "Driver date", Fmt(Date(row.S("DriverDate")), false));
				if (row.N("CurrentHorizontalResolution") > 0.0)
				{
					section.Add("الدقة الحالية", "Current resolution", row.S("CurrentHorizontalResolution") + " x " + row.S("CurrentVerticalResolution"));
					section.Add("معدل التحديث", "Refresh rate", Unit(row.N("CurrentRefreshRate"), "Hz"));
				}
			}
			return section;
		}

		private static string Chars(Row r, string k)
		{
			object value;
			ushort[] array = (r.TryGetValue(k, out value) ? (value as ushort[]) : null);
			if (array != null)
			{
				return new string((from c in array
					where c != 0
					select (char)c).ToArray()).Trim();
			}
			return "";
		}

		private static Section Displays()
		{
			Section section = new Section("\ue7f8", "الشاشات", "Displays");
			List<Row> list = Wmi("root\\wmi", "SELECT * FROM WmiMonitorID");
			List<Row> source = Wmi("root\\wmi", "SELECT * FROM WmiMonitorBasicDisplayParams");
			for (int i = 0; i < list.Count; i++)
			{
				Row m = list[i];
				section.Group("شاشة " + (i + 1), "Display " + (i + 1));
				section.Add("الاسم", "Name", Chars(m, "UserFriendlyName"));
				section.Add("رمز الشركة", "Manufacturer code", Chars(m, "ManufacturerName"));
				section.Add("رمز الموديل", "Product code", Chars(m, "ProductCodeID"));
				Row row = source.FirstOrDefault((Row x) => x.S("InstanceName") == m.S("InstanceName"));
				if (row != null)
				{
					double num = row.N("MaxHorizontalImageSize");
					double num2 = row.N("MaxVerticalImageSize");
					double num3 = Math.Sqrt(num * num + num2 * num2) / 2.54;
					if (num3 > 0.0)
					{
						section.Add("المقاس", "Size", new Txt(num3.ToString("0.0", Inv) + " بوصة تقريباً", num3.ToString("0.0", Inv) + " inch (approx.)"));
					}
				}
				if (m.N("YearOfManufacture") > 1990.0)
				{
					section.Add("سنة الصنع", "Year made", m.S("YearOfManufacture"));
				}
				section.Add("الرقم التسلسلي", "Serial number", Real(Chars(m, "SerialNumberID")), true);
			}
			return section;
		}

		private static Section Storage()
		{
			Section section = new Section("\ueda2", "التخزين", "Storage");
			List<Row> list = PhysicalDisks();
			for (int i = 0; i < list.Count; i++)
			{
				Row row = list[i];
				section.Group("القرص " + (i + 1), "Disk " + (i + 1));
				section.Add("الموديل", "Model", row.S("FriendlyName"));
				section.Add("النوع", "Type", DiskKind(row));
				section.Add("الحجم", "Size", Size(row.N("Size")));
				switch (row.S("HealthStatus"))
				{
				case "0":
					section.Add("الحالة الصحية", "Health", new Txt("سليم", "Healthy"));
					break;
				case "1":
					section.Add("الحالة الصحية", "Health", new Txt("تحذير", "Warning"));
					break;
				case "2":
					section.Add("الحالة الصحية", "Health", new Txt("غير سليم", "Unhealthy"));
					break;
				}
				section.Add("إصدار الفيرموير", "Firmware", row.S("FirmwareVersion"));
				section.Add("الرقم التسلسلي", "Serial number", Real(row.S("SerialNumber")), true);
			}
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				try
				{
					if (driveInfo.DriveType != DriveType.Network && driveInfo.IsReady)
					{
						string text = driveInfo.Name.TrimEnd('\\');
						section.Group("القسم " + text, "Volume " + text);
						section.Add("الاسم", "Label", driveInfo.VolumeLabel);
						section.Add("نظام الملفات", "File system", driveInfo.DriveFormat);
						section.Add("الحجم الكلي", "Total", Size(driveInfo.TotalSize));
						section.Add("المستخدم", "Used", Size(driveInfo.TotalSize - driveInfo.TotalFreeSpace) + " (" + ((double)(driveInfo.TotalSize - driveInfo.TotalFreeSpace) * 100.0 / (double)driveInfo.TotalSize).ToString("0", Inv) + "%)");
						section.Add("الفارغ", "Free", Size(driveInfo.TotalFreeSpace));
					}
				}
				catch (Exception)
				{
				}
			}
			return section;
		}

		internal static Section Board()
		{
			Section section = new Section("\ue9f5", "اللوحة الأم والبايوس", "Motherboard & BIOS");
			Row row = Wmi("Win32_BaseBoard").FirstOrDefault() ?? new Row();
			Row row2 = Wmi("Win32_BIOS").FirstOrDefault() ?? new Row();
			Row row3 = Wmi("Win32_ComputerSystemProduct").FirstOrDefault() ?? new Row();
			section.Group("اللوحة الأم", "Motherboard");
			section.Add("الشركة", "Manufacturer", Real(row.S("Manufacturer")));
			section.Add("الموديل", "Model", Real(row.S("Product")));
			section.Add("الإصدار", "Version", Real(row.S("Version")));
			section.Add("الرقم التسلسلي", "Serial number", Real(row.S("SerialNumber")), true);
			section.Group("البايوس", "BIOS");
			section.Add("الشركة", "Vendor", row2.S("Manufacturer"));
			section.Add("الإصدار", "Version", row2.S("SMBIOSBIOSVersion"));
			section.Add("التاريخ", "Date", Fmt(Date(row2.S("ReleaseDate")), false));
			section.Add("المعرف UUID", "UUID", row3.S("UUID"), true);
			return section;
		}

		private static Section Network()
		{
			Section section = new Section("\ue774", "الشبكة", "Network");
			NetworkInterface[] allNetworkInterfaces;
			try
			{
				allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			}
			catch
			{
				return section;
			}
			foreach (NetworkInterface item in from x in allNetworkInterfaces
				where x.NetworkInterfaceType != NetworkInterfaceType.Loopback && x.NetworkInterfaceType != NetworkInterfaceType.Tunnel
				orderby (x.OperationalStatus != OperationalStatus.Up) ? 1 : 0
				select x)
			{
				try
				{
					bool flag = item.OperationalStatus == OperationalStatus.Up;
					if (!flag && item.Description.Contains("Wi-Fi Direct Virtual"))
					{
						continue;
					}
					section.Group(Clean(item.Name), Clean(item.Name));
					section.Add("المحوّل", "Adapter", item.Description);
					section.Add("الحالة", "Status", flag ? new Txt("متصل", "Connected") : new Txt("غير متصل", "Disconnected"));
					string value = string.Join("-", from x in item.GetPhysicalAddress().GetAddressBytes()
						select x.ToString("X2"));
					section.Add("عنوان MAC", "MAC address", value, true);
					if (!flag)
					{
						continue;
					}
					section.Add("السرعة", "Link speed", Unit((double)item.Speed / 1000000.0, "Mbps"));
					IPInterfaceProperties iPProperties = item.GetIPProperties();
					foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
					{
						if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork)
						{
							section.Add("عنوان IPv4", "IPv4 address", unicastAddress.Address.ToString(), true);
						}
						else if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetworkV6)
						{
							section.Add("عنوان IPv6", "IPv6 address", unicastAddress.Address.ToString(), true);
						}
					}
					foreach (GatewayIPAddressInformation gatewayAddress in iPProperties.GatewayAddresses)
					{
						section.Add("البوابة (الراوتر)", "Gateway", gatewayAddress.Address.ToString(), true);
					}
					section.Add("خوادم DNS", "DNS servers", string.Join(", ", iPProperties.DnsAddresses.Select((IPAddress x) => x.ToString())), true);
				}
				catch (Exception)
				{
				}
			}
			return section;
		}

		internal static Section Battery()
		{
			Section section = new Section("\ue83f", "البطارية", "Battery");
			List<Row> list = Wmi("Win32_Battery");
			if (list.Count == 0)
			{
				return section;
			}
			section.Add("نسبة الشحن", "Charge", list[0].S("EstimatedChargeRemaining") + "%");
			string text = Path.Combine(Path.GetTempPath(), "devinfo_" + Guid.NewGuid().ToString("N") + ".xml");
			try
			{
				ProcessStartInfo processStartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/batteryreport /xml /output \"" + text + "\"");
				processStartInfo.UseShellExecute = false;
				processStartInfo.CreateNoWindow = true;
				ProcessStartInfo startInfo = processStartInfo;
				using (Process process = Process.Start(startInfo))
				{
					if (!process.WaitForExit(15000))
					{
						process.Kill();
						process.WaitForExit();
					}
				}
				if (File.Exists(text))
				{
					XmlDocument xmlDocument = new XmlDocument();
					xmlDocument.Load(text);
					XmlNodeList xmlNodeList = xmlDocument.SelectNodes("//*[local-name()='Batteries']/*[local-name()='Battery']");
					for (int i = 0; i < xmlNodeList.Count; i++)
					{
						XmlNode n = xmlNodeList[i];
						if (xmlNodeList.Count > 1)
						{
							section.Group("بطارية " + (i + 1), "Battery " + (i + 1));
						}
						double num = Num(n, "DesignCapacity");
						double num2 = Num(n, "FullChargeCapacity");
						section.Add("الموديل", "Model", Node(n, "Id"));
						section.Add("الشركة", "Manufacturer", Node(n, "Manufacturer"));
						section.Add("النوع", "Chemistry", Node(n, "Chemistry"));
						section.Add("السعة الأصلية", "Design capacity", Unit(num / 1000.0, "Wh"));
						section.Add("السعة الحالية القصوى", "Full charge capacity", Unit(num2 / 1000.0, "Wh"));
						if (num > 0.0 && num2 > 0.0)
						{
							section.Add("صحة البطارية", "Battery health", (num2 * 100.0 / num).ToString("0", Inv) + "%");
						}
						if (Num(n, "CycleCount") > 0.0)
						{
							section.Add("دورات الشحن", "Charge cycles", Node(n, "CycleCount"));
						}
						section.Add("الرقم التسلسلي", "Serial number", Real(Node(n, "SerialNumber")), true);
					}
				}
			}
			catch (Exception)
			{
			}
			finally
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
			return section;
		}

		private static string Node(XmlNode n, string name)
		{
			XmlNode xmlNode = n.SelectSingleNode("*[local-name()='" + name + "']");
			if (xmlNode != null)
			{
				return xmlNode.InnerText.Trim();
			}
			return "";
		}

		private static double Num(XmlNode n, string name)
		{
			double result;
			if (!double.TryParse(Node(n, name), NumberStyles.Any, Inv, out result))
			{
				return 0.0;
			}
			return result;
		}

		private static Section Devices()
		{
			Section section = new Section("\ue772", "الأجهزة الملحقة", "Devices");
			List<Row> pnp = (from p in Wmi("root\\cimv2", "SELECT Name, PNPClass, Present, DeviceID FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image' OR PNPClass='Bluetooth' OR PNPClass='Keyboard' OR PNPClass='Mouse' OR PNPClass='Biometric' OR PNPClass='MEDIA'")
				where p.S("Present") != "False" && !p.S("DeviceID").StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
				select p).ToList();
			AddClass(section, pnp, "الصوت", "Audio", "MEDIA");
			AddClass(section, pnp, "الكاميرا", "Camera", "Camera", "Image");
			AddClass(section, pnp, "البلوتوث", "Bluetooth", "Bluetooth");
			AddClass(section, pnp, "البصمة / الوجه", "Biometric", "Biometric");
			AddClass(section, pnp, "لوحة المفاتيح", "Keyboard", "Keyboard");
			AddClass(section, pnp, "الماوس", "Mouse", "Mouse");
			foreach (string item in (from x in Wmi("Win32_Printer")
				select x.S("Name")).Distinct())
			{
				section.Add("الطابعة", "Printer", item);
			}
			return section;
		}

		private static void AddClass(Section s, List<Row> pnp, string ar, string en, params string[] classes)
		{
			foreach (string item in (from p in pnp
				where classes.Contains(p.S("PNPClass"), StringComparer.OrdinalIgnoreCase)
				select p.S("Name")).Distinct())
			{
				s.Add(ar, en, item);
			}
		}

		private static bool RegHas(string path)
		{
			try
			{
				using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
				{
					using (RegistryKey registryKey2 = registryKey.OpenSubKey(path))
					{
						return registryKey2 != null;
					}
				}
			}
			catch
			{
				return false;
			}
		}

		private static void Check(Section s, string ar, string en, bool ok, Txt good, Txt bad)
		{
			s.Items.Add(new Item
			{
				Label = new Txt(ar, en),
				Value = (ok ? good : bad),
				Warn = !ok
			});
		}

		private static Section Health()
		{
			Section section = new Section("\ue9d9", "فحص الجهاز", "Health check");
			Txt good = new Txt("سليم", "OK");
			Row row = Wmi("Win32_OperatingSystem").FirstOrDefault() ?? new Row();
			Check(section, "إعادة تشغيل معلقة", "Pending restart", !RegHas("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending") && !RegHas("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired"), new Txt("لا يوجد", "None"), new Txt("ويندوز ينتظر إعادة تشغيل لإكمال التحديثات", "Windows is waiting for a restart to finish updates"));
			DateTime? dateTime = Date(row.S("LastBootUpTime"));
			if (dateTime.HasValue)
			{
				int num = (int)(DateTime.Now - dateTime.Value).TotalDays;
				Check(section, "مدة التشغيل المتواصل", "Time since restart", num < 14, good, new Txt(num + " يوم بدون إعادة تشغيل", num + " days without a restart"));
			}
			try
			{
				DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
				double num2 = (double)driveInfo.TotalFreeSpace * 100.0 / (double)driveInfo.TotalSize;
				string text = Size(driveInfo.TotalFreeSpace) + " (" + num2.ToString("0", Inv) + "%)";
				Check(section, "المساحة الفارغة في قرص النظام", "Free space on system disk", num2 >= 10.0, new Txt(text, text), new Txt("المساحة قليلة، المتبقي " + num2.ToString("0", Inv) + "%", "Low space: " + text));
			}
			catch (IOException)
			{
			}
			foreach (Row item in PhysicalDisks())
			{
				Check(section, "صحة القرص " + item.S("FriendlyName"), "Disk health " + item.S("FriendlyName"), item.S("HealthStatus") == "0", good, new Txt("القرص يبلّغ عن مشكلة، خذ نسخة احتياطية الآن", "The disk reports a problem. Back it up now"));
			}
			double num3 = row.N("TotalVisibleMemorySize");
			double num4 = row.N("FreePhysicalMemory");
			if (num3 > 0.0)
			{
				string text2 = (100.0 - num4 * 100.0 / num3).ToString("0", Inv) + "%";
				Check(section, "استخدام الذاكرة", "Memory use", num4 / num3 > 0.1, new Txt(text2, text2), new Txt("ممتلئة تقريباً: " + text2, "Almost full: " + text2));
			}
			List<Row> list = (from p in Wmi("root\\cimv2", "SELECT Name, DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
				where p.S("ConfigManagerErrorCode") != "22" && p.S("ConfigManagerErrorCode") != "45"
				select p).ToList();
			if (list.Count == 0)
			{
				Check(section, "تعريفات الأجهزة", "Device drivers", true, new Txt("كلها تعمل", "All working"), null);
			}
			foreach (Row item2 in list)
			{
				string text3 = ((item2.S("Name") == "") ? item2.S("DeviceID") : item2.S("Name")) + " (" + item2.S("ConfigManagerErrorCode") + ")";
				Check(section, "تعريف به مشكلة", "Driver problem", false, null, new Txt(text3, text3));
			}
			List<string> list2 = (from a in Wmi("root\\SecurityCenter2", "SELECT * FROM AntiVirusProduct")
				where (((int)a.N("productState") >> 12) & 0xF) == 1
				select a.S("displayName")).Distinct().ToList();
			if (list2.Count > 0 || Wmi("root\\SecurityCenter2", "SELECT * FROM AntiVirusProduct").Count > 0)
			{
				string text4 = string.Join(", ", list2);
				Check(section, "الحماية من الفيروسات", "Virus protection", list2.Count == 1, new Txt(text4, text4), (list2.Count == 0) ? new Txt("لا يوجد برنامج حماية يعمل", "No protection is running") : new Txt("أكثر من برنامج يعمل معاً وقد يبطئ الجهاز: " + text4, "Several run together and may slow the computer: " + text4));
			}
			List<Row> list3 = WindowsLicence();
			if (list3.Count > 0)
			{
				Check(section, "تفعيل ويندوز", "Windows activation", list3.Any((Row l) => l.S("LicenseStatus") == "1"), new Txt("مفعّل", "Activated"), new Txt("غير مفعّل", "Not activated"));
			}
			CheckEvents(section);
			return section;
		}

		private static void CheckEvents(Section s)
		{
			try
			{
				int num = 0;
				int num2 = 0;
				Dictionary<string, int> dictionary = new Dictionary<string, int>();
				using (EventLogReader eventLogReader = new EventLogReader(new EventLogQuery("System", PathType.LogName, "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 604800000]]]")))
				{
					EventRecord eventRecord = eventLogReader.ReadEvent();
					while (eventRecord != null && num < 3000)
					{
						using (eventRecord)
						{
							num++;
							string text = (eventRecord.ProviderName ?? "").Replace("Microsoft-Windows-", "");
							if (text == "Kernel-Power" && eventRecord.Id == 41)
							{
								num2++;
							}
							int value;
							dictionary.TryGetValue(text, out value);
							dictionary[text] = value + 1;
						}
						eventRecord = eventLogReader.ReadEvent();
					}
				}
				Check(s, "انطفاء مفاجئ (آخر 7 أيام)", "Unexpected shutdowns (7 days)", num2 == 0, new Txt("لا يوجد", "None"), new Txt(num2 + " مرة", num2 + " times"));
				string text2 = string.Join(", ", from x in dictionary.OrderByDescending((KeyValuePair<string, int> x) => x.Value).Take(3)
					select x.Key + " " + x.Value);
				if (num > 0)
				{
					s.Add("أخطاء النظام (آخر 7 أيام)", "System errors (7 days)", num + " (" + text2 + ")");
				}
			}
			catch (Exception)
			{
			}
		}

		private static Section Startup()
		{
			Section section = new Section("\ue768", "برامج بدء التشغيل", "Startup programs");
			foreach (Row item in from x in Wmi("Win32_StartupCommand")
				group x by x.S("Name") + x.S("Command") into g
				select g.First() into x
				orderby x.S("Name")
				select x)
			{
				section.Add(item.S("Name"), item.S("Name"), item.S("Command").Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%"));
			}
			return section;
		}

		private static Section Programs()
		{
			Section section = new Section("\ue71d", "البرامج المثبتة", "Installed programs");
			SortedDictionary<string, string> sortedDictionary = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
			ReadPrograms(sortedDictionary, RegistryHive.LocalMachine, RegistryView.Registry64);
			ReadPrograms(sortedDictionary, RegistryHive.LocalMachine, RegistryView.Registry32);
			ReadPrograms(sortedDictionary, RegistryHive.CurrentUser, RegistryView.Default);
			foreach (KeyValuePair<string, string> item in sortedDictionary)
			{
				section.Add(item.Key, item.Key, (item.Value == "") ? "-" : item.Value);
			}
			return section;
		}

		private static void ReadPrograms(IDictionary<string, string> found, RegistryHive hive, RegistryView view)
		{
			try
			{
				using (RegistryKey registryKey = RegistryKey.OpenBaseKey(hive, view))
				{
					using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall"))
					{
						if (registryKey2 == null)
						{
							return;
						}
						string[] subKeyNames = registryKey2.GetSubKeyNames();
						foreach (string name in subKeyNames)
						{
							using (RegistryKey registryKey3 = registryKey2.OpenSubKey(name))
							{
								if (registryKey3 != null)
								{
									string text = Convert.ToString(registryKey3.GetValue("DisplayName"), Inv).Trim();
									if (!(text == "") && !(Convert.ToString(registryKey3.GetValue("SystemComponent"), Inv) == "1") && registryKey3.GetValue("ParentKeyName") == null)
									{
										found[text] = Convert.ToString(registryKey3.GetValue("DisplayVersion"), Inv).Trim();
									}
								}
							}
						}
					}
				}
			}
			catch (Exception)
			{
			}
		}
	}
}
