using System.ComponentModel;
using System.IO;
using System.Windows.Media;

namespace DeviceInfo
{
	public class SetupVm : INotifyPropertyChanged
	{
		private bool selected;

		private string args = "";

		private string status;

		private string kind;

		private string tip;

		private Brush ink = Ui.Dark;

		public string Tech = "";

		public string Path { get; set; }

		public ImageSource Picture
		{
			get
			{
				return Look.FileIcon(Path);
			}
		}

		public string Name
		{
			get
			{
				return System.IO.Path.GetFileName(Path);
			}
		}

		public bool Selected
		{
			get
			{
				return selected;
			}
			set
			{
				selected = value;
				Changed("Selected");
			}
		}

		public string Args
		{
			get
			{
				return args;
			}
			set
			{
				args = value;
				Changed("Args");
			}
		}

		public string Status
		{
			get
			{
				return status;
			}
			set
			{
				status = value;
				Changed("Status");
			}
		}

		public string Kind
		{
			get
			{
				return kind;
			}
			set
			{
				kind = value;
				Changed("Kind");
			}
		}

		public string RemoveTip
		{
			get
			{
				return tip;
			}
			set
			{
				tip = value;
				Changed("RemoveTip");
			}
		}

		public Brush StatusInk
		{
			get
			{
				return ink;
			}
			set
			{
				ink = value;
				Changed("StatusInk");
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		private void Changed(string n)
		{
			PropertyChangedEventHandler propertyChanged = this.PropertyChanged;
			if (propertyChanged != null)
			{
				propertyChanged(this, new PropertyChangedEventArgs(n));
			}
		}
	}
}
