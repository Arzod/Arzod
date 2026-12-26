using System;

namespace DeviceInfo
{
	public class Tool
	{
		public string Id;

		public Txt Title;

		public Txt About;

		public Txt Confirm;

		public bool NeedsAdmin;

		public bool NeedsFolder;

		public Func<Action<string>, string, bool, bool> Run;
	}
}
