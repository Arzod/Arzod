using System.Security.Principal;

namespace DeviceInfo
{
	public static class Admin
	{
		public static bool IsAdmin
		{
			get
			{
				using (WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent())
				{
					return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
				}
			}
		}
	}
}
