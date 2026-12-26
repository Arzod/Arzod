using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace DeviceInfo
{
	public class ConvertVm : INotifyPropertyChanged
	{
		private string target;

		private string status;

		private string kindText;

		private string tip;

		private Brush ink = Ui.Dark;

		public FileKind Kind;

		public bool Done;

		public string Made;

		public string Path { get; set; }

		public string Name
		{
			get
			{
				return System.IO.Path.GetFileName(Path);
			}
		}

		public ImageSource Picture
		{
			get
			{
				return Look.FileIcon(Path);
			}
		}

		public List<string> Targets { get; set; }

		public Visibility PickVis
		{
			get
			{
				if (Targets.Count != 0)
				{
					return Visibility.Visible;
				}
				return Visibility.Hidden;
			}
		}

		public string Target
		{
			get
			{
				return target;
			}
			set
			{
				if (!(target == value))
				{
					target = value;
					Done = false;
					Changed("Target");
				}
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

		public string KindText
		{
			get
			{
				return kindText;
			}
			set
			{
				kindText = value;
				Changed("KindText");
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
