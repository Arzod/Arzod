using System.Windows.Media;

namespace DeviceInfo
{
	public class ToolVm
	{
		public Tool Tool;

		public string Icon
		{
			get
			{
				return Look.Glyph(Tool.Id);
			}
		}

		public Brush Tile
		{
			get
			{
				return Look.Tile(Tool.Id);
			}
		}

		public Brush Hue
		{
			get
			{
				return Look.Ink(Tool.Id);
			}
		}

		public string Title { get; set; }

		public string About { get; set; }

		public string AdminText { get; set; }

		public string RunText { get; set; }

		public bool Ready { get; set; }
	}
}
