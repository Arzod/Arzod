using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace DeviceInfo
{
	public class Command
	{
		public Txt Title;

		public Txt Confirm;

		public string Text;

		public bool Admin;
	}

	public class CommandGroup
	{
		public Txt Title;

		public Command[] Items;
	}

	// The ready-made commands of the CMD and PowerShell pages. To add a button, add a line.
	// PowerShell lines must use single quotes only, because the whole line is passed inside double quotes.
	public static class Commands
	{
		public static readonly CommandGroup[] Cmd = new CommandGroup[3]
		{
			Group("الشبكة", "Network",
				Do("كل معلومات الشبكة", "All network details", "ipconfig /all"),
				Do("عناوين MAC", "MAC addresses", "getmac /v"),
				Do("فحص الاتصال بالإنترنت", "Test the internet", "ping -n 4 8.8.8.8"),
				Do("فحص DNS", "Test DNS", "nslookup google.com"),
				Do("تتبع المسار", "Trace the route", "tracert -d -h 20 -w 1500 8.8.8.8"),
				Do("الاتصالات المفتوحة", "Open connections", "netstat -ano"),
				Do("الأجهزة القريبة (ARP)", "Nearby devices (ARP)", "arp -a"),
				Do("جدول التوجيه", "Routing table", "route print"),
				Do("ذاكرة DNS", "DNS cache", "ipconfig /displaydns"),
				Do("مسح ذاكرة DNS", "Flush DNS", "ipconfig /flushdns"),
				Do("حالة الواي فاي", "Wi-Fi status", "netsh wlan show interfaces"),
				Do("شبكات الواي فاي المحفوظة", "Saved Wi-Fi networks", "netsh wlan show profiles"),
				Do("محركات الشبكة", "Network drives", "net use"),
				Do("المجلدات المشاركة", "Shared folders", "net share")),
			Group("النظام والمستخدمون", "System and users",
				Do("معلومات النظام", "System information", "systeminfo"),
				Do("إصدار ويندوز", "Windows version", "ver"),
				Do("حالة التفعيل", "Activation status", "cscript //nologo %windir%\\system32\\slmgr.vbs /xpr"),
				Do("المستخدم الحالي وصلاحياته", "Current user and rights", "whoami /all"),
				Do("مستخدمو الجهاز", "Local users", "net user"),
				Do("سياسة كلمات المرور", "Password policy", "net accounts"),
				Do("السياسات المطبقة", "Applied policies", "gpresult /r"),
				Do("تحديث السياسات", "Update policies", "gpupdate /force"),
				Do("البرامج العاملة", "Running programs", "tasklist"),
				Do("الخدمات العاملة", "Running services", "net start"),
				Do("التعريفات المثبتة", "Installed drivers", "driverquery"),
				Do("المهام المجدولة", "Scheduled tasks", "schtasks /query /fo table"),
				Do("خطط الطاقة", "Power plans", "powercfg /list"),
				Do("ما الذي أيقظ الجهاز", "What woke the computer", "powercfg /lastwake")),
			Group("الأقراص والتشغيل", "Disks and power",
				DoAdmin("حالة BitLocker", "BitLocker status", "manage-bde -status"),
				DoAdmin("فحص القرص C (بدون إصلاح)", "Check disk C (no repair)", "chkdsk C:"),
				DoAdmin("فحص صورة ويندوز", "Check Windows image", "dism /Online /English /Cleanup-Image /CheckHealth"),
				DoAdmin("حالة TRIM للـ SSD", "SSD TRIM status", "fsutil behavior query DisableDeleteNotify"),
				Ask("إعادة تشغيل بعد دقيقة", "Restart in one minute", "shutdown /r /t 60", false, "سيُعاد تشغيل الجهاز بعد دقيقة. احفظ عملك. يمكنك التراجع بزر «إلغاء إعادة التشغيل».", "The computer restarts in one minute. Save your work. Cancel restart undoes this."),
				Ask("إيقاف التشغيل بعد دقيقة", "Shut down in one minute", "shutdown /s /t 60", false, "سيُطفأ الجهاز بعد دقيقة. احفظ عملك. يمكنك التراجع بزر «إلغاء إعادة التشغيل».", "The computer shuts down in one minute. Save your work. Cancel restart undoes this."),
				Do("إلغاء إعادة التشغيل", "Cancel restart", "shutdown /a"))
		};

		public static readonly CommandGroup[] PowerShell = new CommandGroup[4]
		{
			Group("الشبكة", "Network",
				Do("إعدادات IP", "IP settings", "Get-NetIPConfiguration"),
				Do("كروت الشبكة وسرعتها", "Network adapters and speed", "Get-NetAdapter | Format-Table Name, Status, LinkSpeed, MacAddress, InterfaceDescription -AutoSize"),
				Do("فحص الاتصال بالإنترنت", "Test the internet", "Test-NetConnection 8.8.8.8"),
				Do("فحص منفذ HTTPS", "Test the HTTPS port", "Test-NetConnection google.com -Port 443"),
				Do("فحص DNS", "Test DNS", "Resolve-DnsName google.com"),
				Do("المنافذ المفتوحة وبرامجها", "Listening ports and programs", "Get-NetTCPConnection -State Listen | Sort-Object LocalPort | Select-Object LocalAddress, LocalPort, @{n='Program';e={(Get-Process -Id $_.OwningProcess).Name}} | Format-Table -AutoSize"),
				Do("حالة الجدار الناري", "Firewall status", "Get-NetFirewallProfile | Format-Table Name, Enabled, DefaultInboundAction, DefaultOutboundAction -AutoSize"),
				Do("المجلدات المشاركة", "Shared folders", "Get-SmbShare | Format-Table -AutoSize")),
			Group("النظام والمستخدمون", "System and users",
				Do("ملخص ويندوز", "Windows summary", "Get-CimInstance Win32_OperatingSystem | Format-List Caption, Version, BuildNumber, OSArchitecture, InstallDate, LastBootUpTime"),
				Do("آخر التحديثات", "Latest updates", "Get-HotFix | Sort-Object InstalledOn -Descending | Select-Object -First 20 HotFixID, Description, InstalledOn | Format-Table -AutoSize"),
				Do("البرامج المثبتة", "Installed programs", "Get-ItemProperty HKLM:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\*, HKLM:\\Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\* -ErrorAction SilentlyContinue | Where-Object DisplayName | Sort-Object DisplayName -Unique | Format-Table DisplayName, DisplayVersion, Publisher -AutoSize"),
				Do("برامج بدء التشغيل", "Startup programs", "Get-CimInstance Win32_StartupCommand | Format-List Name, Command, User"),
				Do("مستخدمو الجهاز", "Local users", "Get-LocalUser | Format-Table Name, Enabled, LastLogon, PasswordLastSet -AutoSize"),
				Do("أعضاء مجموعة المسؤولين", "Administrators group", "Get-LocalGroupMember -SID S-1-5-32-544 | Format-Table Name, ObjectClass, PrincipalSource -AutoSize"),
				DoAdmin("فحص الارتباط بالدومين", "Test the domain trust", "Test-ComputerSecureChannel -Verbose"),
				Do("الطابعات", "Printers", "Get-Printer | Format-Table Name, DriverName, PortName, PrinterStatus -AutoSize")),
			Group("الأداء والمشاكل", "Performance and problems",
				Do("الأكثر استهلاكاً للذاكرة", "Most memory used", "Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 15 Name, Id, @{n='MB';e={[int]($_.WorkingSet64/1MB)}} | Format-Table -AutoSize"),
				Do("الأكثر استهلاكاً للمعالج", "Most processor time", "Get-Process | Sort-Object CPU -Descending | Select-Object -First 15 Name, Id, @{n='CPU sec';e={[int]$_.CPU}} | Format-Table -AutoSize"),
				Do("خدمات تلقائية متوقفة", "Stopped automatic services", "Get-Service | Where-Object { $_.StartType -eq 'Automatic' -and $_.Status -ne 'Running' } | Format-Table Name, DisplayName, Status -AutoSize"),
				Do("أجهزة بها مشكلة", "Devices with problems", "Get-PnpDevice -PresentOnly | Where-Object Status -ne 'OK' | Format-Table Status, Class, FriendlyName -AutoSize"),
				Do("آخر أخطاء النظام", "Latest system errors", "Get-WinEvent -FilterHashtable @{LogName='System';Level=1,2} -MaxEvents 20 | Format-List TimeCreated, ProviderName, Id, Message"),
				Do("آخر أخطاء البرامج", "Latest program errors", "Get-WinEvent -FilterHashtable @{LogName='Application';Level=1,2} -MaxEvents 20 | Format-List TimeCreated, ProviderName, Id, Message")),
			Group("الأقراص والحماية", "Disks and protection",
				Do("صحة الأقراص", "Disk health", "Get-PhysicalDisk | Format-Table FriendlyName, MediaType, BusType, HealthStatus, @{n='GB';e={[int]($_.Size/1GB)}} -AutoSize"),
				Do("المساحات الفارغة", "Free space", "Get-Volume | Where-Object DriveLetter | Sort-Object DriveLetter | Format-Table DriveLetter, FileSystemLabel, FileSystem, HealthStatus, @{n='Free GB';e={[math]::Round($_.SizeRemaining/1GB,1)}}, @{n='Size GB';e={[math]::Round($_.Size/1GB,1)}} -AutoSize"),
				DoAdmin("حرارة الأقراص وعمرها", "Disk temperature and wear", "Get-PhysicalDisk | Get-StorageReliabilityCounter | Format-Table DeviceId, Temperature, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal -AutoSize"),
				DoAdmin("حالة BitLocker", "BitLocker status", "Get-BitLockerVolume | Format-Table MountPoint, VolumeStatus, EncryptionPercentage, ProtectionStatus -AutoSize"),
				Do("حالة Defender", "Defender status", "Get-MpComputerStatus | Format-List AntivirusEnabled, RealTimeProtectionEnabled, AntivirusSignatureLastUpdated, QuickScanEndTime"),
				DoAdmin("تحديث Defender", "Update Defender", "Update-MpSignature"),
				DoAdmin("فحص فيروسات سريع", "Quick virus scan", "Start-MpScan -ScanType QuickScan"),
				Ask("إعادة تشغيل خدمة الطباعة", "Restart the print service", "Restart-Service Spooler -PassThru", true, "ستتوقف الطباعة لحظات ثم تعود.", "Printing stops for a moment, then returns."),
				Ask("تفريغ سلة المحذوفات", "Empty the Recycle Bin", "Clear-RecycleBin -Force", false, "ستُحذف كل ملفات سلة المحذوفات نهائياً.", "Everything in the Recycle Bin is permanently deleted."))
		};

		private static CommandGroup Group(string ar, string en, params Command[] items)
		{
			return new CommandGroup { Title = new Txt(ar, en), Items = items };
		}

		private static Command Do(string ar, string en, string text)
		{
			return new Command { Title = new Txt(ar, en), Text = text };
		}

		private static Command DoAdmin(string ar, string en, string text)
		{
			return new Command { Title = new Txt(ar, en), Text = text, Admin = true };
		}

		private static Command Ask(string ar, string en, string text, bool admin, string arConfirm, string enConfirm)
		{
			return new Command { Title = new Txt(ar, en), Text = text, Admin = admin, Confirm = new Txt(arConfirm, enConfirm) };
		}

		public static int Run(bool powerShell, string text, Action<string> log, Action<Process> started)
		{
			if (!powerShell)
			{
				return Toolbox.Exec("cmd.exe", "/d /s /c \"" + text + "\"", log, null, started);
			}
			// UTF-8 keeps Arabic readable. The exit code is 1 only when there were errors and nothing to show.
			string script = "[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false; $ProgressPreference = 'SilentlyContinue'; $o = & { " + text + " } | Out-String -Width 200; $o; if ($Error.Count -and -not $o.Trim()) { exit 1 }";
			return Toolbox.Exec("WindowsPowerShell\\v1.0\\powershell.exe", "-NoLogo -NoProfile -NonInteractive -OutputFormat Text -Command \"" + script + "\"", log, new UTF8Encoding(false), started);
		}
	}
}
