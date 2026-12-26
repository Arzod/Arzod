namespace DeviceInfo
{
	public class Txt
	{
		public readonly string Ar;

		public readonly string En;

		public Txt(string ar, string en)
		{
			Ar = ar;
			En = en;
		}

		public string Get(bool arabic)
		{
			if (!arabic)
			{
				return En;
			}
			return Ar;
		}
	}
}
