using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Management;

namespace DeviceInfo
{
	public static class Setup
	{
		// Null when the name is good for a computer.
		public static Txt BadName(string name)
		{
			if (name.Length == 0 || name.Length > 15)
			{
				return new Txt("اسم الجهاز من 1 إلى 15 حرفاً", "The name must be 1 to 15 characters");
			}
			if (!name.All((char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-') || name.StartsWith("-") || name.EndsWith("-"))
			{
				return new Txt("استخدم حروفاً إنجليزية وأرقاماً وشرطة (-) في الوسط فقط", "Use English letters, digits, and hyphens inside the name only");
			}
			return name.All(char.IsDigit) ? new Txt("لا يصح أن يكون الاسم أرقاماً فقط", "The name cannot be only digits") : null;
		}

		private static ManagementObject Computer()
		{
			ConnectionOptions options = new ConnectionOptions { EnablePrivileges = true, Authentication = AuthenticationLevel.PacketPrivacy };
			ManagementObject computer = new ManagementObject(new ManagementScope("root\\cimv2", options), new ManagementPath("Win32_ComputerSystem.Name='" + Environment.MachineName + "'"), null);
			computer.Get();
			return computer;
		}

		private static void Call(ManagementObject target, string method, params object[] args)
		{
			ManagementBaseObject input = target.GetMethodParameters(method);
			for (int i = 0; i < args.Length; i += 2)
			{
				input[(string)args[i]] = args[i + 1];
			}
			ManagementBaseObject result = target.InvokeMethod(method, input, null);
			int code = Convert.ToInt32(result["ReturnValue"], CultureInfo.InvariantCulture);
			if (code != 0)
			{
				throw new Win32Exception(code, new Win32Exception(code).Message + " (" + code + ")");
			}
		}

		public static void Rename(string name)
		{
			using (ManagementObject computer = Computer())
			{
				Call(computer, "Rename", "Name", name);
			}
		}

		public static string FullUser(string user, string domain)
		{
			return (user.Contains("\\") || user.Contains("@")) ? user : (domain + "\\" + user);
		}

		public static void Join(string domain, string user, string password, bool renamed)
		{
			using (ManagementObject computer = Computer())
			{
				// 1 join, 2 make the account, 1024 use the name that was set just now.
				Call(computer, "JoinDomainOrWorkgroup", "Name", domain, "UserName", FullUser(user, domain), "Password", password, "FJoinOptions", (uint)(renamed ? 1027 : 3));
			}
		}
	}
}
