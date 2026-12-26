using System.Windows;
using System.Windows.Media;

namespace DeviceInfo
{
	public class NavVm
	{
		public Section Section;

		public string Page = "PInfo";

		public string Id;

		public string Icon
		{
			get
			{
				if (Id != null)
				{
					return Look.Glyph(Id);
				}
				return null;
			}
		}

		public Brush Tile
		{
			get
			{
				if (Id != null)
				{
					return Look.Tile(Id);
				}
				return null;
			}
		}

		public Brush Hue
		{
			get
			{
				if (Id != null)
				{
					return Look.Ink(Id);
				}
				return null;
			}
		}

		public string Title { get; set; }

		public bool Selectable
		{
			get
			{
				return Id != null;
			}
		}

		public Visibility IconVis
		{
			get
			{
				if (Icon != null)
				{
					return Visibility.Visible;
				}
				return Visibility.Collapsed;
			}
		}
	}
}
