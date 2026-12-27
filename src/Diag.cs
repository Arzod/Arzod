using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace DeviceInfo
{
	public enum Mark
	{
		None,
		Good,
		Warn,
		Bad
	}

	public class Finding
	{
		public Txt Label;

		public Txt Value;

		public Mark Mark;

		public Txt Fix;

		public string Action;

		public bool Private;
	}

	public class Check
	{
		public string Id;

		public string Icon;

		public Txt Title;

		public bool Failed;

		public List<Finding> Items = new List<Finding>();

		public Check(string id, string icon, string ar, string en)
		{
			Id = id;
			Icon = icon;
			Title = new Txt(ar, en);
		}

		public Finding Add(string ar, string en, string value, Mark mark)
		{
			return Add(new Txt(ar, en), new Txt(value, value), mark);
		}

		public Finding Add(Txt label, Txt value, Mark mark)
		{
			Finding finding = new Finding { Label = label, Value = value, Mark = mark };
			Items.Add(finding);
			return finding;
		}

		public Mark Worst
		{
			get
			{
				return (Items.Count == 0) ? Mark.None : Items.Max((Finding x) => x.Mark);
			}
		}
	}

	// The hardware checks. Each one is on its own, so one that fails does not stop the others.
	public static class Diag
	{
		private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

		private static readonly Txt NotAvailable = new Txt("غير متوفرة من هذا الجهاز", "Not reported by this computer");

		private static readonly Txt NeedsAdmin = new Txt("شغّل IT Core كمسؤول لقراءتها", "Run IT Core as administrator to read it");

		public static List<Func<Check>> All()
		{
			return new List<Func<Check>> { Disks, Heat, Use, Memory, Battery, Drivers, Usb, Board, Space, Stops, Errors };
		}

		public static Check Safe(Func<Check> work)
		{
			try
			{
				return work();
			}
			catch (Exception ex)
			{
				Check check = new Check(work.Method.Name.ToLowerInvariant(), "tools", "فحص لم يكتمل", "A check did not finish") { Failed = true };
				check.Add(work.Method.Name, work.Method.Name, ex.Message, Mark.None);
				return check;
			}
		}

		private static Mark Low(double value, double good, double warn)
		{
			return (value >= good) ? Mark.Good : ((value >= warn) ? Mark.Warn : Mark.Bad);
		}

		private static Mark High(double value, double warn, double bad)
		{
			return (value >= bad) ? Mark.Bad : ((value >= warn) ? Mark.Warn : Mark.Good);
		}

		// ---- Disks ----

		private static Check Disks()
		{
			Check check = new Check("disks", "Storage", "صحة الأقراص (SSD / HDD)", "Disk health (SSD / HDD)");
			Dictionary<string, Collector.Row> counters = Counters();
			Dictionary<int, Dictionary<int, long[]>> smart = new Dictionary<int, Dictionary<int, long[]>>();
			HashSet<int> failing = new HashSet<int>();
			ReadSmart(smart, failing);
			foreach (Collector.Row disk in Collector.PhysicalDisks())
			{
				string name = disk.S("FriendlyName");
				int number = (int)disk.N("DeviceId");
				bool ssd = disk.S("MediaType") == "4";
				Collector.Row counter;
				counters.TryGetValue(disk.S("DeviceId"), out counter);
				Dictionary<int, long[]> values;
				smart.TryGetValue(number, out values);
				check.Add(new Txt("القرص " + number, "Disk " + number), new Txt(name + "  ·  " + Collector.Size(disk.N("Size")) + "  ·  " + Collector.DiskKind(disk), name + "  ·  " + Collector.Size(disk.N("Size")) + "  ·  " + Collector.DiskKind(disk)), Mark.None);
				string state = disk.S("HealthStatus");
				bool bad = failing.Contains(number) || state == "2";
				Finding status = check.Add(new Txt("الحالة", "Status"), bad ? new Txt("القرص مهدد بالتلف", "The disk may fail soon") : ((state == "1") ? new Txt("تحذير من القرص", "The disk gives a warning") : new Txt("سليم", "Healthy")), bad ? Mark.Bad : ((state == "1") ? Mark.Warn : Mark.Good));
				if (status.Mark != Mark.Good)
				{
					status.Fix = new Txt("خذ نسخة احتياطية الآن، ثم بدّل القرص.", "Back up now, then replace the disk.");
					status.Action = "page:backup";
				}
				int? health = ssd ? SsdHealth(counter, values, disk.S("BusType") == "17") : HddHealth(values);
				if (health.HasValue)
				{
					Finding finding = check.Add(new Txt(ssd ? "نسبة الصحة (Health)" : "نسبة الصحة (تقديرية)", ssd ? "Health" : "Health (estimate)"), new Txt(health + "%", health + "%"), Low(health.Value, 70.0, 30.0));
					if (finding.Mark != Mark.Good)
					{
						finding.Fix = ssd ? new Txt("استُهلك جزء كبير من عمر القرص. خطط لتبديله.", "Much of the disk's life is used. Plan to replace it.") : new Txt("ظهرت قطاعات تالفة. انسخ بياناتك وبدّل القرص.", "Bad sectors were found. Copy your data and replace the disk.");
						finding.Action = "page:backup";
					}
				}
				else
				{
					check.Add(new Txt("نسبة الصحة (Health)", "Health"), Admin.IsAdmin ? NotAvailable : NeedsAdmin, Mark.None);
				}
				if (!ssd && values != null)
				{
					long sectors = Raw(values, 5) + Raw(values, 197);
					check.Add("القطاعات التالفة", "Bad sectors", sectors.ToString(Inv), (sectors == 0) ? Mark.Good : Mark.Warn);
				}
				if (counter != null)
				{
					double heat = counter.N("Temperature");
					if (heat > 0.0 && heat < 120.0)
					{
						check.Add("الحرارة", "Temperature", heat.ToString("0", Inv) + " °C", High(heat, 60.0, 70.0));
					}
					if (counter.N("PowerOnHours") > 0.0)
					{
						double hours = counter.N("PowerOnHours");
						check.Add(new Txt("ساعات العمل", "Hours used"), new Txt(hours.ToString("0", Inv) + " ساعة (" + (hours / 24.0).ToString("0", Inv) + " يوم)", hours.ToString("0", Inv) + " h (" + (hours / 24.0).ToString("0", Inv) + " days)"), Mark.None);
					}
				}
			}
			if (check.Items.Count == 0)
			{
				check.Add(new Txt("الأقراص", "Disks"), NotAvailable, Mark.None);
			}
			return check;
		}

		private static Dictionary<string, Collector.Row> Counters()
		{
			Dictionary<string, Collector.Row> found = new Dictionary<string, Collector.Row>();
			foreach (Collector.Row row in Collector.Wmi("root\\Microsoft\\Windows\\Storage", "SELECT * FROM MSFT_StorageReliabilityCounter"))
			{
				found[row.S("DeviceId")] = row;
			}
			if (found.Count > 0 || !Admin.IsAdmin)
			{
				return found;
			}
			// Some versions of Windows give the counters only through the disk they belong to.
			try
			{
				using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\Microsoft\\Windows\\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
				{
					foreach (ManagementObject disk in searcher.Get())
					{
						foreach (ManagementBaseObject counter in disk.GetRelated("MSFT_StorageReliabilityCounter"))
						{
							Collector.Row row = new Collector.Row();
							foreach (PropertyData property in counter.Properties)
							{
								row[property.Name] = property.Value;
							}
							found[Convert.ToString(disk["DeviceId"], Inv)] = row;
						}
					}
				}
			}
			catch (ManagementException)
			{
			}
			return found;
		}

		private static void ReadSmart(Dictionary<int, Dictionary<int, long[]>> smart, HashSet<int> failing)
		{
			Dictionary<string, int> numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			foreach (Collector.Row drive in Collector.Wmi("Win32_DiskDrive"))
			{
				numbers[drive.S("PNPDeviceID")] = (int)drive.N("Index");
			}
			Func<Collector.Row, int?> find = delegate(Collector.Row row)
			{
				// The instance is the device's id with "_0" after it.
				string id = row.S("InstanceName");
				int cut = id.LastIndexOf('_');
				int number;
				return numbers.TryGetValue((cut > 0) ? id.Substring(0, cut) : id, out number) ? number : (int?)null;
			};
			foreach (Collector.Row row in Collector.Wmi("root\\wmi", "SELECT * FROM MSStorageDriver_FailurePredictData"))
			{
				int? number = find(row);
				object data;
				if (number.HasValue && row.TryGetValue("VendorSpecific", out data) && data is byte[])
				{
					smart[number.Value] = ParseSmart((byte[])data);
				}
			}
			foreach (Collector.Row row in Collector.Wmi("root\\wmi", "SELECT * FROM MSStorageDriver_FailurePredictStatus"))
			{
				int? number = find(row);
				if (number.HasValue && row.S("PredictFailure") == "True")
				{
					failing.Add(number.Value);
				}
			}
		}

		// Attribute number to { normalised value, raw value }.
		public static Dictionary<int, long[]> ParseSmart(byte[] data)
		{
			Dictionary<int, long[]> found = new Dictionary<int, long[]>();
			for (int at = 2; at + 12 <= data.Length && at < 362; at += 12)
			{
				if (data[at] != 0)
				{
					found[data[at]] = new long[2] { data[at + 3], BitConverter.ToUInt32(data, at + 5) };
				}
			}
			return found;
		}

		private static long Raw(Dictionary<int, long[]> values, int id)
		{
			long[] value;
			return values.TryGetValue(id, out value) ? value[1] : 0L;
		}

		internal static int? SsdHealth(Collector.Row counter, Dictionary<int, long[]> values, bool nvme)
		{
			double wear = (counter == null) ? 0.0 : counter.N("Wear");
			if (counter != null && (wear > 0.0 || nvme))
			{
				return (int)Math.Max(0.0, 100.0 - wear);
			}
			if (values != null)
			{
				// Life left, by maker: general, Crucial, Samsung, Intel.
				foreach (int id in new int[4] { 231, 202, 177, 233 })
				{
					long[] value;
					if (values.TryGetValue(id, out value) && value[0] > 0 && value[0] <= 100)
					{
						return (int)value[0];
					}
				}
			}
			return null;
		}

		// Hard disks give no percentage, so it is worked out from the sectors that failed.
		public static int? HddHealth(Dictionary<int, long[]> values)
		{
			if (values == null || values.Count == 0)
			{
				return null;
			}
			long lost = Math.Min(60L, Raw(values, 5)) + Math.Min(60L, Raw(values, 197) * 2) + Math.Min(40L, Raw(values, 198) * 2);
			return (int)Math.Max(0L, 100L - lost);
		}

		// ---- Heat ----

		private static Check Heat()
		{
			Check check = new Check("heat", "hang", "درجات الحرارة", "Temperatures");
			double? cpu = CpuHeat();
			if (cpu.HasValue)
			{
				Finding finding = check.Add("المعالج CPU (تقريبية من اللوحة الأم)", "Processor (approximate, from the board)", cpu.Value.ToString("0", Inv) + " °C", High(cpu.Value, 80.0, 92.0));
				if (finding.Mark != Mark.Good)
				{
					finding.Fix = new Txt("نظّف المراوح وفتحات التهوية، وجدد المعجون الحراري.", "Clean the fans and vents, and renew the thermal paste.");
				}
			}
			else
			{
				check.Add(new Txt("المعالج CPU", "Processor"), Admin.IsAdmin ? NotAvailable : NeedsAdmin, Mark.None);
			}
			List<KeyValuePair<string, double>> cards = new List<KeyValuePair<string, double>>();
			try
			{
				cards = GpuHeat.Read();
			}
			catch (EntryPointNotFoundException)
			{
			}
			foreach (KeyValuePair<string, double> card in cards)
			{
				if (card.Value > 0.0)
				{
					Finding finding = check.Add("كرت الشاشة " + card.Key, "Graphics " + card.Key, card.Value.ToString("0", Inv) + " °C", High(card.Value, 83.0, 92.0));
					if (finding.Mark != Mark.Good)
					{
						finding.Fix = new Txt("نظّف مراوح الكرت وحسّن تهوية الجهاز.", "Clean the card's fans and improve airflow.");
					}
				}
				else
				{
					check.Add(new Txt("كرت الشاشة " + card.Key, "Graphics " + card.Key), NotAvailable, Mark.None);
				}
			}
			if (cards.Count == 0)
			{
				check.Add(new Txt("كرت الشاشة GPU", "Graphics"), NotAvailable, Mark.None);
			}
			return check;
		}

		private static double? CpuHeat()
		{
			List<double> kelvin = Collector.Wmi("root\\cimv2", "SELECT * FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation").Select((Collector.Row r) => (r.N("HighPrecisionTemperature") > 0.0) ? (r.N("HighPrecisionTemperature") / 10.0) : r.N("Temperature")).ToList();
			kelvin.AddRange(Collector.Wmi("root\\wmi", "SELECT * FROM MSAcpi_ThermalZoneTemperature").Select((Collector.Row r) => r.N("CurrentTemperature") / 10.0));
			return Hottest(kelvin);
		}

		// Boards without a sensor give zero or a nonsense number, which is left out.
		public static double? Hottest(IEnumerable<double> kelvin)
		{
			List<double> real = kelvin.Select((double k) => k - 273.15).Where((double c) => c > 10.0 && c < 120.0).ToList();
			return (real.Count == 0) ? (double?)null : real.Max();
		}

		// ---- Processor and memory use ----

		[DllImport("kernel32.dll")]
		private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

		private static Check Use()
		{
			Check check = new Check("use", "Processor", "استهلاك المعالج والرام", "Processor and memory use");
			long idle1, kernel1, user1, idle2, kernel2, user2;
			Dictionary<int, double> before = Times();
			GetSystemTimes(out idle1, out kernel1, out user1);
			Stopwatch watch = Stopwatch.StartNew();
			Thread.Sleep(1500);
			GetSystemTimes(out idle2, out kernel2, out user2);
			double span = watch.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
			double total = kernel2 + user2 - kernel1 - user1;
			double load = (total > 0.0) ? (100.0 * (1.0 - (idle2 - idle1) / total)) : 0.0;
			Finding cpu = check.Add("المعالج", "Processor", load.ToString("0", Inv) + "%", High(load, 80.0, 95.0));
			if (cpu.Mark != Mark.Good)
			{
				cpu.Fix = new Txt("راجع البرامج الأكثر استهلاكاً في الأسفل.", "See the busiest programs below.");
				cpu.Action = "taskmgr.exe";
			}
			Collector.Row system = Collector.Wmi("Win32_OperatingSystem").FirstOrDefault() ?? new Collector.Row();
			double all = system.N("TotalVisibleMemorySize");
			double free = system.N("FreePhysicalMemory");
			if (all > 0.0)
			{
				double used = 100.0 - free * 100.0 / all;
				Finding ram = check.Add("الرام", "Memory", used.ToString("0", Inv) + "%  (" + Collector.Size((all - free) * 1024.0) + " / " + Collector.Size(all * 1024.0) + ")", High(used, 85.0, 95.0));
				if (ram.Mark != Mark.Good)
				{
					ram.Fix = new Txt("أغلق البرامج الثقيلة وقلل برامج بدء التشغيل، أو زد الرام.", "Close heavy programs, trim startup programs, or add memory.");
					ram.Action = "taskmgr.exe";
				}
			}
			Dictionary<string, double> cpuBy = new Dictionary<string, double>();
			Dictionary<string, double> ramBy = new Dictionary<string, double>();
			foreach (Process process in Process.GetProcesses())
			{
				using (process)
				{
					try
					{
						if (process.Id == 0)
						{
							continue;
						}
						double old;
						Sum(ramBy, process.ProcessName, process.WorkingSet64);
						if (before.TryGetValue(process.Id, out old))
						{
							Sum(cpuBy, process.ProcessName, process.TotalProcessorTime.TotalMilliseconds - old);
						}
					}
					catch (Exception)
					{
					}
				}
			}
			string busy = string.Join("  ·  ", cpuBy.OrderByDescending((KeyValuePair<string, double> x) => x.Value).Take(5).Where((KeyValuePair<string, double> x) => x.Value * 100.0 / span >= 0.5).Select((KeyValuePair<string, double> x) => x.Key + " " + (x.Value * 100.0 / span).ToString("0", Inv) + "%"));
			check.Add("الأكثر استهلاكاً للمعالج", "Busiest programs", (busy == "") ? "-" : busy, Mark.None);
			check.Add("الأكثر استهلاكاً للرام", "Most memory used", string.Join("  ·  ", ramBy.OrderByDescending((KeyValuePair<string, double> x) => x.Value).Take(5).Select((KeyValuePair<string, double> x) => x.Key + " " + Collector.Size(x.Value))), Mark.None);
			return check;
		}

		private static Dictionary<int, double> Times()
		{
			Dictionary<int, double> times = new Dictionary<int, double>();
			foreach (Process process in Process.GetProcesses())
			{
				using (process)
				{
					try
					{
						times[process.Id] = process.TotalProcessorTime.TotalMilliseconds;
					}
					catch (Exception)
					{
						// Windows does not show the times of protected processes.
					}
				}
			}
			return times;
		}

		private static void Sum(Dictionary<string, double> sums, string key, double value)
		{
			double old;
			sums.TryGetValue(key, out old);
			sums[key] = old + value;
		}

		// ---- Memory ----

		private static Check Memory()
		{
			Check check = new Check("memory", "Memory (RAM)", "الرام RAM", "Memory (RAM)");
			List<Collector.Row> sticks = Collector.Wmi("Win32_PhysicalMemory");
			foreach (Collector.Row stick in sticks)
			{
				string slot = stick.S("DeviceLocator");
				check.Add("المنفذ " + slot, "Slot " + slot, string.Join("  ·  ", new string[4] { Collector.Size(stick.N("Capacity")), (stick.N("ConfiguredClockSpeed") > 0.0) ? (stick.N("ConfiguredClockSpeed").ToString("0", Inv) + " MT/s") : "", stick.S("Manufacturer").Trim(), stick.S("PartNumber").Trim() }.Where((string x) => x != "")), Mark.None);
			}
			double slots = Collector.Wmi("Win32_PhysicalMemoryArray").Sum((Collector.Row r) => r.N("MemoryDevices"));
			if (slots > 0.0 && sticks.Count > 0)
			{
				check.Add(new Txt("المنافذ المستخدمة", "Slots used"), new Txt(sticks.Count + " من " + slots, sticks.Count + " of " + slots), Mark.None);
			}
			try
			{
				LastMemoryTest(check);
			}
			catch (Exception)
			{
			}
			return check;
		}

		private static void LastMemoryTest(Check check)
		{
			using (EventLogReader reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results']]]") { ReverseDirection = true }))
			{
				using (EventRecord record = reader.ReadEvent())
				{
					if (record == null)
					{
						return;
					}
					bool errors = record.Id == 1102 || record.Id == 1202;
					string date = record.TimeCreated.HasValue ? record.TimeCreated.Value.ToString("yyyy-MM-dd", Inv) : "";
					Finding finding = check.Add(new Txt("آخر اختبار من ويندوز", "Last Windows memory test"), errors ? new Txt("وُجدت أخطاء في الرام " + date, "Errors were found " + date) : new Txt("بدون أخطاء " + date, "No errors " + date), errors ? Mark.Bad : Mark.Good);
					if (errors)
					{
						finding.Fix = new Txt("جرّب كل قطعة رام وحدها وبدّل التالفة.", "Try each stick alone and replace the faulty one.");
					}
				}
			}
		}

		// ---- Battery ----

		private static Check Battery()
		{
			Check check = new Check("battery", "Battery", "البطارية", "Battery");
			Section section = Collector.Battery();
			if (section.Items.Count == 0)
			{
				check.Add(new Txt("البطارية", "Battery"), new Txt("لا توجد بطارية في هذا الجهاز", "This computer has no battery"), Mark.None);
				return check;
			}
			foreach (Item item in section.Items.Where((Item x) => !x.IsGroup))
			{
				Finding finding = check.Add(item.Label, item.Value, Mark.None);
				finding.Private = item.Private;
				double health;
				if (item.Label.En == "Battery health" && double.TryParse(item.Value.En.TrimEnd('%'), NumberStyles.Float, Inv, out health))
				{
					finding.Mark = Low(health, 80.0, 60.0);
					finding.Fix = (finding.Mark == Mark.Good) ? null : ((finding.Mark == Mark.Warn) ? new Txt("البطارية ضعفت، وستحتاج تبديلاً لاحقاً.", "The battery is weaker and will need replacing later.") : new Txt("أنصح بتبديل البطارية.", "The battery should be replaced."));
				}
			}
			return check;
		}

		// ---- Devices ----

		private static Check Drivers()
		{
			Check check = new Check("drivers", "Devices", "أجهزة ينقصها تعريف (Driver)", "Devices that need a driver");
			foreach (Collector.Row device in Collector.Wmi("root\\cimv2", "SELECT Name, DeviceID, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
			{
				int code = (int)device.N("ConfigManagerErrorCode");
				// 45 is unplugged; 22 was turned off by someone.
				if (code == 45)
				{
					continue;
				}
				string name = (device.S("Name") == "") ? device.S("DeviceID") : device.S("Name");
				if (code == 22)
				{
					check.Add(new Txt(name, name), new Txt("معطّل يدوياً", "Turned off by hand"), Mark.None).Action = "devmgmt.msc";
					continue;
				}
				Fault fault = Faults.Device(code);
				object ids;
				string hardware = (device.TryGetValue("HardwareID", out ids) && ids is string[] && ((string[])ids).Length > 0) ? ((string[])ids)[0] : "";
				Finding finding = check.Add(new Txt(name, name), new Txt(fault.Means.Ar + " (" + code + ")", fault.Means.En + " (" + code + ")"), Mark.Bad);
				finding.Fix = (hardware == "") ? fault.Fix : new Txt(fault.Fix.Ar + "\n" + "للبحث عن التعريف: \u200e" + hardware + "\u200e", fault.Fix.En + "\nTo search for the driver: " + hardware);
				finding.Action = fault.Action;
			}
			if (check.Worst != Mark.Bad)
			{
				check.Items.Insert(0, new Finding { Label = new Txt("التعريفات", "Drivers"), Value = new Txt("كل الأجهزة معرّفة وتعمل", "Every device has a working driver"), Mark = Mark.Good });
			}
			return check;
		}

		private static Check Usb()
		{
			Check check = new Check("usb", "Devices", "أجهزة USB المتصلة", "Connected USB devices");
			List<Collector.Row> all = Collector.Wmi("root\\cimv2", "SELECT Name, DeviceID, Service, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB%'").Where((Collector.Row r) => r.S("ConfigManagerErrorCode") != "45").ToList();
			int hubs = 0;
			foreach (Collector.Row device in all)
			{
				string id = device.S("DeviceID");
				if (device.S("Service").StartsWith("usbhub", StringComparison.OrdinalIgnoreCase) || id.StartsWith("USB\\ROOT_HUB", StringComparison.OrdinalIgnoreCase))
				{
					hubs++;
					continue;
				}
				// "&MI_" marks one function of a device that is already listed.
				if (id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					continue;
				}
				int code = (int)device.N("ConfigManagerErrorCode");
				string name = (device.S("Name") == "") ? id : device.S("Name");
				Fault fault = Faults.Device(code);
				Finding finding = check.Add(new Txt(name, name), (code == 0) ? new Txt("يعمل", "Working") : fault.Means, (code == 0) ? Mark.Good : Mark.Bad);
				if (code != 0)
				{
					finding.Fix = fault.Fix;
					finding.Action = fault.Action;
				}
			}
			if (check.Items.Count == 0)
			{
				check.Add(new Txt("أجهزة USB", "USB devices"), new Txt("لا يوجد جهاز متصل", "None connected"), Mark.None);
			}
			check.Add(new Txt("موزعات USB الداخلية", "USB hubs"), new Txt(hubs.ToString(Inv), hubs.ToString(Inv)), Mark.None);
			return check;
		}

		private static Check Board()
		{
			Check check = new Check("board", "Motherboard & BIOS", "اللوحة الأم والـ BIOS", "Motherboard and BIOS");
			string group = "";
			string groupEn = "";
			foreach (Item item in Collector.Board().Items)
			{
				if (item.IsGroup)
				{
					group = item.Label.Ar + " - ";
					groupEn = item.Label.En + " - ";
					continue;
				}
				check.Add(new Txt(group + item.Label.Ar, groupEn + item.Label.En), item.Value, Mark.None).Private = item.Private;
			}
			return check;
		}

		private static Check Space()
		{
			Check check = new Check("space", "disks", "المساحة المستهلكة والملفات الكبيرة", "Space used and large files");
			foreach (DriveInfo drive in DriveInfo.GetDrives())
			{
				try
				{
					if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize == 0)
					{
						continue;
					}
					double free = drive.TotalFreeSpace * 100.0 / drive.TotalSize;
					string name = "\u200e" + drive.Name.TrimEnd('\\') + "\u200e";
					Finding finding = check.Add(new Txt("القرص " + name, "Drive " + name), new Txt("مستخدم \u200e" + (100.0 - free).ToString("0", Inv) + "%\u200e، والفارغ \u200e" + Collector.Size(drive.TotalFreeSpace) + "\u200e من \u200e" + Collector.Size(drive.TotalSize) + "\u200e", (100.0 - free).ToString("0", Inv) + "% used, " + Collector.Size(drive.TotalFreeSpace) + " free of " + Collector.Size(drive.TotalSize)), Low(free, 15.0, 7.0));
					if (finding.Mark != Mark.Good)
					{
						finding.Fix = new Txt("نظّف الملفات المؤقتة، وابحث عن الملفات الكبيرة بالزر في الأسفل.", "Clean temporary files, and look for large files with the button below.");
						finding.Action = "tool:temp";
					}
				}
				catch (IOException)
				{
				}
			}
			return check;
		}

		// ---- Blue screens and errors ----

		private static Check Stops()
		{
			Check check = new Check("stops", "Health check", "الشاشة الزرقاء (آخر 90 يوم)", "Blue screens (90 days)");
			List<KeyValuePair<DateTime, uint>> found = new List<KeyValuePair<DateTime, uint>>();
			using (EventLogReader reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001 and TimeCreated[timediff(@SystemTime) <= 7776000000]]]") { ReverseDirection = true }))
			{
				EventRecord record;
				while (found.Count < 15 && (record = reader.ReadEvent()) != null)
				{
					using (record)
					{
						uint code = (record.Properties.Count > 0) ? Faults.ParseStop(Convert.ToString(record.Properties[0].Value, Inv)) : 0u;
						if (code != 0 && record.TimeCreated.HasValue)
						{
							found.Add(new KeyValuePair<DateTime, uint>(record.TimeCreated.Value, code));
						}
					}
				}
			}
			AddStops(check, found);
			return check;
		}

		public static void AddStops(Check check, List<KeyValuePair<DateTime, uint>> found)
		{
			if (found.Count == 0)
			{
				check.Add(new Txt("الشاشة الزرقاء", "Blue screens"), new Txt("لم تحدث", "None"), Mark.Good);
				return;
			}
			foreach (IGrouping<uint, KeyValuePair<DateTime, uint>> group in found.GroupBy((KeyValuePair<DateTime, uint> x) => x.Value).OrderByDescending((IGrouping<uint, KeyValuePair<DateTime, uint>> g) => g.Max((KeyValuePair<DateTime, uint> x) => x.Key)))
			{
				Fault fault = Faults.Stop(group.Key);
				DateTime last = group.Max((KeyValuePair<DateTime, uint> x) => x.Key);
				string code = "0x" + group.Key.ToString("X", Inv);
				string date = last.ToString("yyyy-MM-dd HH:mm", Inv);
				Finding finding = check.Add(new Txt("الرمز \u200e" + code + "\u200e", "Code " + code), new Txt(fault.Means.Ar + "، " + group.Count() + " مرة، آخرها \u200e" + date + "\u200e", fault.Means.En + ", " + group.Count() + " times, last " + date), ((DateTime.Now - last).TotalDays <= 14.0) ? Mark.Bad : Mark.Warn);
				finding.Fix = fault.Fix;
				finding.Action = fault.Action;
			}
		}

		public class LogError
		{
			public string Provider;

			public int Id;

			public int Count;

			public DateTime Last;

			public string Text;
		}

		private static Check Errors()
		{
			Check check = new Check("errors", "Health check", "الأخطاء الموجودة وحلولها (آخر 7 أيام)", "Errors and how to fix them (7 days)");
			List<LogError> errors = new List<LogError>();
			ReadLog("System", errors);
			ReadLog("Application", errors);
			AddErrors(check, errors);
			return check;
		}

		private static void ReadLog(string log, List<LogError> errors)
		{
			Dictionary<string, LogError> found = new Dictionary<string, LogError>();
			using (EventLogReader reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 604800000]]]") { ReverseDirection = true }))
			{
				EventRecord record;
				for (int i = 0; i < 3000 && (record = reader.ReadEvent()) != null; i++)
				{
					using (record)
					{
						string key = record.ProviderName + "/" + record.Id;
						LogError error;
						if (!found.TryGetValue(key, out error))
						{
							string text = "";
							try
							{
								text = record.FormatDescription() ?? "";
							}
							catch (EventLogException)
							{
							}
							found[key] = error = new LogError { Provider = record.ProviderName, Id = record.Id, Last = record.TimeCreated ?? DateTime.Now, Text = text };
						}
						error.Count++;
					}
				}
			}
			errors.AddRange(found.Values);
		}

		public static void AddErrors(Check check, List<LogError> errors)
		{
			if (errors.Count == 0)
			{
				check.Add(new Txt("الأخطاء", "Errors"), new Txt("لا توجد أخطاء مسجلة", "No errors are logged"), Mark.Good);
				return;
			}
			foreach (LogError error in errors.OrderByDescending((LogError e) => (Faults.Event(e.Provider, e.Id) == null) ? 0 : 1).ThenByDescending((LogError e) => e.Count).Take(15))
			{
				Fault fault = Faults.Event(error.Provider, error.Id);
				string name = Faults.ShortName(error.Provider) + " " + error.Id.ToString(Inv);
				string text = string.Join(" ", (error.Text ?? "").Split(new char[3] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
				text = (text.Length > 220) ? (text.Substring(0, 220) + "…") : text;
				bool harmless = fault != null && error.Provider.EndsWith("DistributedCOM", StringComparison.OrdinalIgnoreCase);
				string times = " (" + error.Count.ToString(Inv) + ")";
				Finding finding = check.Add(new Txt("\u200e" + name + "\u200e", name), (fault != null) ? new Txt(fault.Means.Ar + times, fault.Means.En + times) : new Txt("خطأ متكرر" + times, "Logged error" + times), harmless ? Mark.None : Mark.Warn);
				finding.Fix = (fault != null) ? fault.Fix : new Txt("لا يوجد حل محفوظ له. ابحث عن الاسم والرقم مع النص التالي.", "No saved fix. Search for the name and number with this text.");
				if (text != "" && !harmless)
				{
					finding.Fix = new Txt(finding.Fix.Ar + "\n" + text, finding.Fix.En + "\n" + text);
				}
				finding.Action = (fault != null) ? fault.Action : "eventvwr.msc";
			}
		}
	}

	// Graphics temperature the way Task Manager reads it (Windows 10 1803 and later).
	public static class GpuHeat
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct AdapterInfo
		{
			public uint Handle;

			public uint LuidLow;

			public int LuidHigh;

			public uint Sources;

			public int Precise;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct EnumAdapters
		{
			public uint Count;

			public IntPtr Adapters;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct Query
		{
			public uint Handle;

			public uint Type;

			public IntPtr Data;

			public uint Size;
		}

		private const int NameInfo = 8;

		private const int KindInfo = 15;

		private const int PerfInfo = 62;

		[DllImport("gdi32.dll")]
		private static extern int D3DKMTEnumAdapters2(ref EnumAdapters e);

		[DllImport("gdi32.dll")]
		private static extern int D3DKMTQueryAdapterInfo(ref Query q);

		[DllImport("gdi32.dll")]
		private static extern int D3DKMTCloseAdapter(ref uint handle);

		public static List<KeyValuePair<string, double>> Read()
		{
			List<KeyValuePair<string, double>> found = new List<KeyValuePair<string, double>>();
			int size = Marshal.SizeOf(typeof(AdapterInfo));
			IntPtr list = Marshal.AllocHGlobal(size * 32);
			try
			{
				EnumAdapters all = new EnumAdapters { Count = 32, Adapters = list };
				if (D3DKMTEnumAdapters2(ref all) != 0)
				{
					return found;
				}
				for (int i = 0; i < all.Count && i < 32; i++)
				{
					AdapterInfo adapter = (AdapterInfo)Marshal.PtrToStructure(new IntPtr(list.ToInt64() + i * size), typeof(AdapterInfo));
					try
					{
						byte[] kind = Ask(adapter.Handle, KindInfo, 4);
						// Bit 2 marks a software adapter.
						if (kind == null || (kind[0] & 4) != 0)
						{
							continue;
						}
						byte[] name = Ask(adapter.Handle, NameInfo, 2080);
						byte[] perf = Ask(adapter.Handle, PerfInfo, 64);
						string text = (name == null) ? "GPU" : System.Text.Encoding.Unicode.GetString(name, 0, 520);
						int end = text.IndexOf('\0');
						double heat = (perf == null) ? 0.0 : (BitConverter.ToUInt32(perf, 56) / 10.0);
						text = (end >= 0) ? text.Substring(0, end) : text;
						if (!found.Any((KeyValuePair<string, double> x) => x.Key == text))
						{
							found.Add(new KeyValuePair<string, double>(text, (heat < 130.0) ? heat : 0.0));
						}
					}
					finally
					{
						uint handle = adapter.Handle;
						D3DKMTCloseAdapter(ref handle);
					}
				}
			}
			finally
			{
				Marshal.FreeHGlobal(list);
			}
			return found;
		}

		private static byte[] Ask(uint handle, uint type, int size)
		{
			IntPtr data = Marshal.AllocHGlobal(size);
			try
			{
				byte[] bytes = new byte[size];
				Marshal.Copy(bytes, 0, data, size);
				Query query = new Query { Handle = handle, Type = type, Data = data, Size = (uint)size };
				if (D3DKMTQueryAdapterInfo(ref query) != 0)
				{
					return null;
				}
				Marshal.Copy(data, bytes, 0, size);
				return bytes;
			}
			finally
			{
				Marshal.FreeHGlobal(data);
			}
		}
	}
}
