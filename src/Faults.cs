using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeviceInfo
{
	public class Fault
	{
		public Txt Means;

		public Txt Fix;

		public string Action;
	}

	// What an error means and what to do about it. To teach IT Core a new error, add a line.
	public static class Faults
	{
		// Actions: "tool:<id>" runs a repair tool, "page:<id>" opens a page, anything else is started by Windows.
		private static readonly Dictionary<uint, Fault> Stops = new Dictionary<uint, Fault>
		{
			{ 0x0A, F("تعريف استخدم الذاكرة بشكل خاطئ", "A driver misused memory", "حدّث التعريفات، خصوصاً الشبكة والشاشة، ثم اختبر الرام.", "Update drivers, network and graphics first, then test the memory.", "ms-settings:windowsupdate") },
			{ 0x1A, F("خلل في إدارة الذاكرة", "A memory management error", "اختبر الرام، وجرّب كل قطعة وحدها.", "Test the memory, one stick at a time.", "mdsched.exe") },
			{ 0x1E, F("خطأ لم يعالجه تعريف أو النظام", "A driver or Windows error was not handled", "حدّث التعريفات وأزل آخر برنامج أو قطعة أضفتها.", "Update drivers and remove the last program or part you added.", "ms-settings:windowsupdate") },
			{ 0x24, F("خلل في نظام ملفات القرص", "A disk file system error", "افحص القرص C وصحة القرص، وخذ نسخة احتياطية.", "Check disk C and the disk's health, and take a backup.", "tool:chkdsk") },
			{ 0x3B, F("خطأ أثناء تنفيذ خدمة نظام", "A system service failed", "حدّث تعريف الشاشة وويندوز، ثم أصلح ملفات النظام.", "Update graphics and Windows, then repair system files.", "tool:sfc") },
			{ 0x50, F("قراءة من مكان غير موجود في الذاكرة", "Memory that does not exist was read", "اختبر الرام، ثم حدّث التعريفات وبرنامج الحماية.", "Test the memory, then update drivers and antivirus.", "mdsched.exe") },
			{ 0x7A, F("تعذرت قراءة بيانات من القرص", "Data could not be read from the disk", "خذ نسخة احتياطية الآن، ثم افحص القرص والكيبل.", "Back up now, then check the disk and its cable.", "tool:chkdsk") },
			{ 0x7B, F("ويندوز لا يصل إلى قرص الإقلاع", "Windows cannot reach the boot disk", "راجع وضع SATA/RAID في BIOS وكيبل القرص.", "Check the SATA/RAID mode in BIOS and the disk cable.", null) },
			{ 0x7E, F("تعطل تعريف في النظام", "A system driver crashed", "حدّث التعريفات والبايوس.", "Update drivers and BIOS.", "ms-settings:windowsupdate") },
			{ 0x7F, F("خطأ من العتاد أو تعريف", "A hardware or driver fault", "اختبر الرام وراجع الحرارة وكسر السرعة.", "Test the memory, and check heat and overclocking.", "mdsched.exe") },
			{ 0x9F, F("تعريف تعطل عند السكون أو الاستيقاظ", "A driver failed during sleep or wake", "حدّث تعريفات الشبكة والشاشة وعطّل بدء التشغيل السريع.", "Update network and graphics drivers and turn off Fast Startup.", "powercfg.cpl") },
			{ 0xA0, F("خلل في إدارة الطاقة", "A power management error", "حدّث البايوس وتعريف الشريحة (Chipset).", "Update the BIOS and chipset driver.", null) },
			{ 0xBE, F("تعريف حاول الكتابة في ذاكرة محمية", "A driver wrote to protected memory", "حدّث آخر تعريف ثبّته أو أزله.", "Update or remove the last driver you installed.", "devmgmt.msc") },
			{ 0xC2, F("تعريف طلب الذاكرة بشكل خاطئ", "A driver asked for memory wrongly", "حدّث التعريفات وبرنامج الحماية.", "Update drivers and antivirus.", "devmgmt.msc") },
			{ 0xC4, F("مدقق التعريفات وجد تعريفاً معيباً", "Driver Verifier found a bad driver", "عطّل المدقق بالأمر verifier /reset ثم حدّث التعريف.", "Turn it off with verifier /reset, then update the driver.", "devmgmt.msc") },
			{ 0xC5, F("تعريف أفسد ذاكرة النظام", "A driver damaged system memory", "حدّث التعريفات، ثم اختبر الرام.", "Update drivers, then test the memory.", "mdsched.exe") },
			{ 0xD1, F("تعريف استخدم الذاكرة بشكل خاطئ", "A driver misused memory", "حدّث تعريف الشبكة والواي فاي أولاً.", "Update the network and Wi-Fi driver first.", "devmgmt.msc") },
			{ 0xEF, F("توقفت عملية أساسية في ويندوز", "A critical Windows process stopped", "أصلح ملفات ويندوز بأداتي SFC و DISM وافحص القرص.", "Repair Windows with SFC and DISM, and check the disk.", "tool:sfc") },
			{ 0xF4, F("توقفت عملية أساسية، وغالباً بسبب القرص", "A critical process stopped, often a disk fault", "افحص صحة القرص والكيبل.", "Check the disk's health and cable.", "tool:chkdsk") },
			{ 0x101, F("نواة في المعالج لم تستجب", "A processor core did not respond", "ألغِ كسر السرعة وراجع الحرارة وحدّث البايوس.", "Remove overclocking, check heat and update the BIOS.", null) },
			{ 0x109, F("تغيّرت بيانات محمية في النظام", "Protected system data changed", "اختبر الرام، وافحص الفيروسات.", "Test the memory and scan for malware.", "mdsched.exe") },
			{ 0x116, F("تعريف كرت الشاشة توقف عن الاستجابة", "The graphics driver stopped responding", "أعد تثبيت تعريف الشاشة وراجع حرارة الكرت.", "Reinstall the graphics driver and check the card's heat.", "devmgmt.msc") },
			{ 0x119, F("خلل في جدولة كرت الشاشة", "A graphics scheduler error", "حدّث تعريف الشاشة وراجع حرارة الكرت.", "Update the graphics driver and check the card's heat.", "devmgmt.msc") },
			{ 0x124, F("خطأ من العتاد نفسه (WHEA)", "The hardware reported an error (WHEA)", "راجع الحرارة ومزود الطاقة وكسر السرعة، ثم اختبر الرام.", "Check heat, power supply and overclocking, then test the memory.", "mdsched.exe") },
			{ 0x133, F("تعريف أخّر النظام أكثر من المسموح", "A driver held the system too long", "حدّث تعريف قرص SSD وبرنامجه الداخلي (Firmware).", "Update the SSD driver and firmware.", "devmgmt.msc") },
			{ 0x139, F("تلف في بيانات أساسية للنظام", "Core system data was damaged", "حدّث التعريفات وأصلح ملفات ويندوز.", "Update drivers and repair Windows files.", "tool:sfc") },
			{ 0x154, F("خلل في مخزن الذاكرة على القرص", "A memory store error on the disk", "افحص صحة القرص والرام.", "Check the disk's health and the memory.", "tool:chkdsk") }
		};

		private static readonly Dictionary<int, Fault> Devices = new Dictionary<int, Fault>
		{
			{ 1, F("غير مضبوط بشكل صحيح", "Not configured correctly", "حدّث التعريف من إدارة الأجهزة.", "Update its driver in Device Manager.", "devmgmt.msc") },
			{ 3, F("التعريف تالف", "The driver is damaged", "أزل الجهاز من إدارة الأجهزة ثم أعد التشغيل.", "Uninstall the device in Device Manager, then restart.", "devmgmt.msc") },
			{ 10, F("لا يستطيع البدء", "It cannot start", "أعد تثبيت التعريف من موقع الشركة المصنعة.", "Reinstall the driver from the maker's site.", "devmgmt.msc") },
			{ 12, F("لا توجد موارد كافية له", "Not enough free resources", "عطّل جهازاً آخر أو حدّث البايوس.", "Disable another device or update the BIOS.", "devmgmt.msc") },
			{ 14, F("يحتاج إعادة تشغيل", "It needs a restart", "أعد تشغيل الجهاز.", "Restart the computer.", null) },
			{ 18, F("يحتاج إعادة تثبيت التعريف", "Its driver must be reinstalled", "أعد تثبيت التعريف.", "Reinstall the driver.", "devmgmt.msc") },
			{ 19, F("إعداداته في الريجستري تالفة", "Its registry settings are damaged", "أزل الجهاز ثم أعد التشغيل.", "Uninstall the device, then restart.", "devmgmt.msc") },
			{ 24, F("غير موجود أو لا يعمل", "Missing or not working", "تأكد من توصيله، ثم حدّث التعريف.", "Check its connection, then update the driver.", "devmgmt.msc") },
			{ 28, F("بدون تعريف", "It has no driver", "نزّل التعريف من موقع الشركة، أو من التحديثات الاختيارية في ويندوز.", "Get the driver from the maker, or from optional updates in Windows.", "ms-settings:windowsupdate") },
			{ 31, F("لا يعمل لأن ويندوز لم يحمّل تعريفه", "Windows could not load its driver", "حدّث التعريف.", "Update the driver.", "devmgmt.msc") },
			{ 32, F("خدمة تعريفه معطلة", "Its driver service is disabled", "أعد تثبيت التعريف.", "Reinstall the driver.", "devmgmt.msc") },
			{ 37, F("التعريف فشل عند البدء", "The driver failed to start", "ثبّت إصداراً متوافقاً مع نسخة ويندوز.", "Install a version made for this Windows.", "devmgmt.msc") },
			{ 39, F("التعريف مفقود أو تالف", "The driver is missing or damaged", "أعد تثبيت التعريف.", "Reinstall the driver.", "devmgmt.msc") },
			{ 43, F("أبلغ الجهاز عن مشكلة فتوقف", "It reported a problem and stopped", "افصله ووصّله بمنفذ آخر، ثم أعد تثبيت التعريف. إن استمر فقد يكون تالفاً.", "Try another port, then reinstall the driver. If it stays, the device may be faulty.", "devmgmt.msc") },
			{ 48, F("ويندوز منع تعريفه لأنه يسبب مشاكل", "Windows blocked its driver", "نزّل إصداراً أحدث من الشركة.", "Get a newer version from the maker.", "devmgmt.msc") },
			{ 52, F("التعريف غير موقّع رقمياً", "The driver is not signed", "ثبّت التعريف الرسمي الموقّع.", "Install the maker's signed driver.", "devmgmt.msc") }
		};

		private static readonly Dictionary<string, Fault> Events = new Dictionary<string, Fault>(StringComparer.OrdinalIgnoreCase)
		{
			{ "Kernel-Power/41", F("انطفأ الجهاز فجأة", "The computer lost power suddenly", "راجع الكهرباء والبطارية ومزود الطاقة والحرارة.", "Check power, battery, power supply and heat.", null) },
			{ "EventLog/6008", F("الإغلاق السابق لم يكن طبيعياً", "The last shutdown was unexpected", "راجع الكهرباء، وتجنب الإطفاء بالضغط المطوّل.", "Check power, and avoid holding the power button.", null) },
			{ "disk/7", F("قطاع تالف في القرص", "The disk has a bad sector", "خذ نسخة احتياطية فوراً وخطط لتبديل القرص.", "Back up now and plan to replace the disk.", "page:backup") },
			{ "disk/11", F("خطأ في الاتصال بالقرص", "The disk connection failed", "بدّل الكيبل أو المنفذ وافحص صحة القرص.", "Change the cable or port and check the disk.", "tool:chkdsk") },
			{ "disk/51", F("خطأ أثناء القراءة أو الكتابة على القرص", "An error while using the disk", "خذ نسخة احتياطية وافحص القرص.", "Back up and check the disk.", "tool:chkdsk") },
			{ "disk/153", F("القرص تأخر وأعيدت المحاولة", "The disk was slow and was retried", "راجع الكيبل وتعريف القرص وصحته.", "Check the cable, disk driver and health.", "tool:chkdsk") },
			{ "Ntfs/55", F("نظام ملفات القرص تالف", "The disk's file system is damaged", "افحص القرص.", "Check the disk.", "tool:chkdsk") },
			{ "Ntfs/98", F("القرص يحتاج فحصاً", "The disk needs a check", "افحص القرص.", "Check the disk.", "tool:chkdsk") },
			{ "volmgr/161", F("لم يُحفظ ملف تفاصيل الشاشة الزرقاء", "Blue screen details could not be saved", "راجع المساحة الفارغة وصحة القرص.", "Check free space and disk health.", null) },
			{ "volmgr/46", F("تعذر تجهيز ملف تفاصيل الأعطال", "The crash dump could not be set up", "فعّل ملف الصفحات (Page file) على القرص C.", "Turn on the page file on drive C.", "sysdm.cpl") },
			{ "Service Control Manager/7000", F("خدمة لم تبدأ", "A service did not start", "افتح الخدمات وراجع الخدمة المذكورة.", "Open Services and check the one named.", "services.msc") },
			{ "Service Control Manager/7001", F("خدمة لم تبدأ لأن خدمة أخرى متوقفة", "A service depends on a stopped one", "شغّل الخدمة التي تعتمد عليها.", "Start the service it depends on.", "services.msc") },
			{ "Service Control Manager/7009", F("خدمة تأخرت في البدء", "A service took too long to start", "إن تكرر، حدّث البرنامج صاحب الخدمة.", "If it repeats, update the program that owns it.", "services.msc") },
			{ "Service Control Manager/7011", F("خدمة لم تستجب", "A service did not respond", "راجع بطء القرص والبرنامج صاحب الخدمة.", "Check for a slow disk, and the owning program.", "services.msc") },
			{ "Service Control Manager/7023", F("خدمة توقفت بخطأ", "A service stopped with an error", "شغّلها من الخدمات، وأصلح ملفات ويندوز إن تكرر.", "Start it in Services. Repair Windows files if it repeats.", "services.msc") },
			{ "Service Control Manager/7031", F("خدمة توقفت فجأة", "A service stopped suddenly", "حدّث البرنامج صاحب الخدمة.", "Update the program that owns it.", "services.msc") },
			{ "Service Control Manager/7034", F("خدمة توقفت فجأة", "A service stopped suddenly", "حدّث البرنامج صاحب الخدمة.", "Update the program that owns it.", "services.msc") },
			{ "DistributedCOM/10010", F("مكوّن في ويندوز لم يستجب في الوقت", "A Windows component was late", "غالباً غير مؤثر، تجاهله إن لم تلاحظ مشكلة.", "Usually harmless. Ignore it unless you see a problem.", null) },
			{ "DistributedCOM/10016", F("صلاحية ناقصة لمكوّن في ويندوز", "A Windows component lacks a permission", "غير مؤثر، ومايكروسوفت تنصح بتجاهله.", "Harmless. Microsoft advises ignoring it.", null) },
			{ "WindowsUpdateClient/20", F("فشل تثبيت تحديث", "An update failed to install", "أعد التشغيل ثم حاول، وإن تكرر شغّل أداة DISM.", "Restart and retry. If it repeats, run DISM.", "tool:dism") },
			{ "Application Error/1000", F("برنامج توقف عن العمل", "A program crashed", "حدّث البرنامج المذكور أو أعد تثبيته.", "Update or reinstall the program named.", "appwiz.cpl") },
			{ "Application Hang/1002", F("برنامج تجمّد", "A program froze", "حدّث البرنامج، وراجع بطء القرص والذاكرة.", "Update it, and check for a slow disk or full memory.", null) },
			{ ".NET Runtime/1026", F("برنامج توقف بخطأ من ‎.NET", "A .NET program crashed", "حدّث البرنامج المذكور.", "Update the program named.", "appwiz.cpl") },
			{ "WHEA-Logger/18", F("المعالج أو اللوحة أبلغ عن خطأ في العتاد", "The processor or board reported a fault", "راجع الحرارة وكسر السرعة وحدّث البايوس.", "Check heat and overclocking, and update the BIOS.", null) },
			{ "WHEA-Logger/1", F("خطأ في العتاد", "A hardware error", "راجع الحرارة ومزود الطاقة، واختبر الرام.", "Check heat and power supply, and test the memory.", "mdsched.exe") },
			{ "Display/4101", F("تعريف الشاشة توقف ثم عاد", "The graphics driver stopped and recovered", "حدّث تعريف الشاشة وراجع حرارة الكرت.", "Update the graphics driver and check the card's heat.", "devmgmt.msc") },
			{ "NETLOGON/5719", F("لم يصل الجهاز إلى الدومين", "The domain could not be reached", "راجع الشبكة و DNS، وتأكد أنه يشير إلى خادم الدومين.", "Check the network, and that DNS points to the domain server.", "page:nettest") },
			{ "NETLOGON/3210", F("انقطع ارتباط الجهاز بالدومين", "The trust with the domain is broken", "أعد ضم الجهاز إلى الدومين.", "Join the computer to the domain again.", "page:setup") },
			{ "GroupPolicy/1129", F("لم تُطبق سياسات الدومين بسبب الشبكة", "Domain policies failed: no network", "راجع الاتصال ثم حدّث السياسات.", "Check the connection, then update policies.", "tool:gp") },
			{ "GroupPolicy/1058", F("تعذر قراءة سياسة من الدومين", "A domain policy could not be read", "راجع DNS والوصول إلى خادم الدومين.", "Check DNS and access to the domain server.", "tool:gp") },
			{ "Time-Service/36", F("الوقت لم يُزامن منذ مدة", "The clock has not synced for a while", "زامن الوقت.", "Sync the clock.", "tool:time") },
			{ "Dhcp-Client/1001", F("لم يحصل الجهاز على عنوان IP", "No IP address was received", "راجع الكيبل والراوتر، ثم جدد العنوان.", "Check the cable and router, then renew the address.", "tool:ip") },
			{ "Tcpip/4199", F("تعارض في عنوان IP مع جهاز آخر", "Another device has the same IP address", "غيّر العنوان الثابت أو جدده من الراوتر.", "Change the static address, or renew it.", "tool:ip") },
			{ "PrintService/372", F("فشلت طباعة مستند", "A document failed to print", "أصلح الطابعة المعلقة.", "Fix stuck printing.", "tool:spool") }
		};

		private static Fault F(string ar, string en, string arFix, string enFix, string action)
		{
			return new Fault { Means = new Txt(ar, en), Fix = new Txt(arFix, enFix), Action = action };
		}

		public static Fault Stop(uint code)
		{
			Fault fault;
			// The low bits are the code; 0x1000007E is 0x7E seen by another path.
			if (Stops.TryGetValue(code, out fault) || Stops.TryGetValue(code & 0xFFFFFFFu, out fault))
			{
				return fault;
			}
			return F("عطل غير معروف في القائمة", "Not in the list", "ابحث عن الرمز، وحدّث التعريفات واختبر الرام.", "Search for the code, update drivers and test the memory.", null);
		}

		public static Fault Device(int code)
		{
			Fault fault;
			return Devices.TryGetValue(code, out fault) ? fault : F("به مشكلة، رمز " + code, "It has a problem, code " + code, "حدّث التعريف من إدارة الأجهزة.", "Update its driver in Device Manager.", "devmgmt.msc");
		}

		public static string ShortName(string provider)
		{
			return (provider ?? "").Replace("Microsoft-Windows-", "");
		}

		// Null when the event is not known.
		public static Fault Event(string provider, int id)
		{
			Fault fault;
			return Events.TryGetValue(ShortName(provider) + "/" + id.ToString(CultureInfo.InvariantCulture), out fault) ? fault : null;
		}

		// "0x0000009f (0x03, ...)" gives 0x9F.
		public static uint ParseStop(string text)
		{
			text = (text ?? "").Trim();
			int end = text.IndexOf(' ');
			text = ((end > 0) ? text.Substring(0, end) : text);
			if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			{
				text = text.Substring(2);
			}
			uint code;
			return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code) ? code : 0u;
		}
	}
}
