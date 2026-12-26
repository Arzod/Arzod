using System.Windows;

namespace DeviceInfo
{
	public class KeyVm
	{
		public string Key;

		public string Label { get; set; }

		public string Shown { get; set; }

		public string Note { get; set; }

		public string CopyText { get; set; }

		public Visibility KeyVis
		{
			get
			{
				if (Key != null)
				{
					return Visibility.Visible;
				}
				return Visibility.Collapsed;
			}
		}
	}
}
