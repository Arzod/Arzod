using System.Windows.Media;

namespace DeviceInfo
{
	public class AppVm
	{
		public AppWindow Window;

		public ImageSource Picture
		{
			get
			{
				return Look.FileIcon(Window.File);
			}
		}

		public string Name { get; set; }

		public string Title { get; set; }

		public string State { get; set; }

		public Brush Ink { get; set; }

		public string FixText { get; set; }

		public string KillText { get; set; }
	}
}
