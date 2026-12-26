using System.Collections.Generic;

namespace DeviceInfo
{
	public class DiskInfo
	{
		public int Number;

		public int Style;

		public string Name = "";

		public string UniqueId = "";

		public string Bus = "";

		public long Size;

		public bool Offline;

		public bool ReadOnly;

		public bool HasExtended;

		public List<Part> Parts = new List<Part>();
	}
}
