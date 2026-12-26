using System;

namespace DeviceInfo
{
	public class ConvertException : Exception
	{
		public readonly Txt Text;

		public ConvertException(string ar, string en)
			: base(en)
		{
			Text = new Txt(ar, en);
		}
	}
}
