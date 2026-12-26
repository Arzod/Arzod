using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DeviceInfo
{
	public class RowVm
	{
		public string Heading { get; set; }

		public string Group { get; set; }

		public string Label { get; set; }

		public string Value { get; set; }

		public string CopyTip { get; set; }

		public Brush Ink { get; set; }

		public Visibility HeadingVis
		{
			get
			{
				return Vis(Heading);
			}
		}

		public Visibility GroupVis
		{
			get
			{
				return Vis(Group);
			}
		}

		public Visibility ItemVis
		{
			get
			{
				return Vis(Label);
			}
		}

		public FlowDirection Flow
		{
			get
			{
				if (Value == null || !Value.Any((char c) => c >= '؀' && c <= 'ۿ'))
				{
					return FlowDirection.LeftToRight;
				}
				return FlowDirection.RightToLeft;
			}
		}

		private static Visibility Vis(string s)
		{
			if (s != null)
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}
}
