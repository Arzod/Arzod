namespace DeviceInfo
{
	public class Item
	{
		public Txt Label;

		public Txt Value;

		public bool Private;

		public bool Warn;

		public bool IsGroup
		{
			get
			{
				return Value == null;
			}
		}
	}
}
