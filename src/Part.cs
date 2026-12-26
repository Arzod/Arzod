namespace DeviceInfo
{
	public class Part
	{
		public DiskInfo Disk;

		public PartKind Kind;

		public int Number;

		public long Offset;

		public long Size;

		public long Free = -1L;

		public string Letter = "";

		public string Label = "";

		public string FileSystem = "";

		public int Crypt = Bde.Unknown;

		public int CryptLeft;

		public bool Protected
		{
			get
			{
				if (Kind != PartKind.Free && Kind != PartKind.Data)
				{
					return Kind != PartKind.Other;
				}
				return false;
			}
		}
	}
}
