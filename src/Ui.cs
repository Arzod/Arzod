using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeviceInfo
{
	public partial class Ui
	{
		private class Owner : System.Windows.Forms.IWin32Window
		{
			private readonly IntPtr h;

			public IntPtr Handle
			{
				get
				{
					return h;
				}
			}

			public Owner(Window w)
			{
				h = new WindowInteropHelper(w).Handle;
			}
		}

		[StructLayout(LayoutKind.Sequential)]
		private class MemStatus
		{
			public int Size = 64;

			public int Load;

			public ulong Total;

			public ulong Free;

			public ulong a;

			public ulong b;

			public ulong c;

			public ulong d;

			public ulong e;
		}

		private class Form
		{
			public readonly StackPanel Panel = new StackPanel
			{
				Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
			};

			private readonly Brush muted;

			public Form(Brush muted)
			{
				this.muted = muted;
			}

			public T Add<T>(string label, T field) where T : FrameworkElement
			{
				Panel.Children.Add(new TextBlock
				{
					Text = label,
					Foreground = muted,
					Margin = new Thickness(0.0, 6.0, 0.0, 5.0)
				});
				AutomationProperties.SetName(field, label);
				Panel.Children.Add(field);
				return field;
			}
		}

		private delegate bool DiskWork(out string error);

		private const double GB = 1073741824.0;

		private readonly Window win;

		private readonly TextBlock pageTitle;

		private readonly TextBlock searchHint;

		private readonly TextBlock status;

		private readonly TextBlock empty;

		private readonly System.Windows.Controls.Button langBtn;

		private readonly System.Windows.Controls.Button refreshBtn;

		private readonly System.Windows.Controls.Button copySecBtn;

		private readonly System.Windows.Controls.Button saveBtn;

		private readonly System.Windows.Controls.Button copyAllBtn;

		private readonly System.Windows.Controls.ListBox nav;

		private readonly System.Windows.Controls.ListBox sections;

		private readonly System.Windows.Controls.ListBox rows;

		private readonly System.Windows.Controls.TextBox search;

		private readonly System.Windows.Controls.CheckBox hide;

		private readonly DispatcherTimer statusTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(4.0)
		};

		private List<Section> data = new List<Section>();

		private bool ar = true;

		private bool loading;

		private static readonly string[] PageNames = new string[16] { "PHome", "PInfo", "PInstall", "PHang", "PTools", "PNet", "PKeys", "PLinks", "PDisks", "PConvert", "PCommands", "PDiag", "PBackup", "PMonitor", "PSetup", "PRemote" };

		private readonly ObservableCollection<SetupVm> setups = new ObservableCollection<SetupVm>();

		private readonly DispatcherTimer appTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};

		private string page = "PHome";

		private string wanted = "home";

		private string appSignature = "";

		private bool installing;

		private bool stopInstall;

		private bool fixing;

		private bool toolBusy;

		private bool netBusy;

		private bool cmdBusy;

		private Process cmdProcess;

		private bool stopAsked;

		private bool keysShown;

		private bool listing;

		private bool logUsed;

		private List<KeyRow> keys;

		private static readonly string[] LinkDefs = new string[24]
		{
			"إدارة الأجهزة|Device Manager|devmgmt.msc", "إدارة الأقراص|Disk Management|diskmgmt.msc", "مدير المهام|Task Manager|taskmgr.exe", "الخدمات|Services|services.msc", "عارض الأحداث|Event Viewer|eventvwr.msc", "جدولة المهام|Task Scheduler|taskschd.msc", "إدارة الكمبيوتر|Computer Management|compmgmt.msc", "المستخدمون|User accounts|netplwiz.exe", "محرر الريجستري|Registry Editor|regedit.exe", "سياسة المجموعة|Group Policy|gpedit.msc",
			"البرامج والميزات|Programs and Features|appwiz.cpl", "اتصالات الشبكة|Network Connections|ncpa.cpl", "الجدار الناري|Firewall|wf.msc", "الطابعات|Printers|ms-settings:printers", "تحديث ويندوز|Windows Update|ms-settings:windowsupdate", "سطح المكتب البعيد|Remote Desktop|mstsc.exe", "خصائص النظام والدومين|System and domain|sysdm.cpl", "استعادة النظام|System Restore|rstrui.exe", "معلومات النظام|System Information|msinfo32.exe", "مراقب الموارد|Resource Monitor|resmon.exe",
			"إعدادات الإقلاع|Boot settings|msconfig.exe", "موجه الأوامر|Command Prompt|cmd.exe", "PowerShell|PowerShell|powershell.exe", "تنظيف القرص|Disk Cleanup|cleanmgr.exe"
		};

		private readonly Gauge cpuGauge = new Gauge("Processor");

		private readonly Gauge ramGauge = new Gauge("Memory (RAM)");

		private readonly Gauge diskGauge = new Gauge("Storage");

		private readonly Gauge batteryGauge = new Gauge("Battery");

		private readonly DispatcherTimer gaugeTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.5)
		};

		private long lastIdle;

		private long lastBusy;

		private double cpuLoad;

		private List<DiskInfo> disks;

		private Part picked;

		private bool diskBusy;

		private bool diskLoading;

		private bool bdeReading;

		private readonly DispatcherTimer bdeTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};

		private string wantedSection = "Overview";

		private string loadError;

		private readonly ObservableCollection<ConvertVm> converts = new ObservableCollection<ConvertVm>();

		private bool converting;

		private bool stopConvert;

		private bool matching;

		private string convertFolder;

		private string lastMade;

		public Window Window
		{
			get
			{
				return win;
			}
		}

		private bool Hiding
		{
			get
			{
				return hide.IsChecked == true;
			}
		}

		private Section Current
		{
			get
			{
				NavVm navVm = sections.SelectedItem as NavVm;
				if (navVm != null)
				{
					return navVm.Section;
				}
				return null;
			}
		}

		public static Brush Dark
		{
			get
			{
				return Theme.B("Ink");
			}
		}

		public static Brush Amber
		{
			get
			{
				return Theme.B("Warn");
			}
		}

		public static Brush Red
		{
			get
			{
				return Theme.B("Danger");
			}
		}

		public static Brush Green
		{
			get
			{
				return Theme.B("Accent");
			}
		}

		public Ui()
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = executingAssembly.GetManifestResourceStream("MainWindow.xaml"))
			{
				win = (Window)XamlReader.Load(stream);
			}
			Theme.Load();
			Theme.Apply(win.Resources);
			using (Stream bitmapStream = executingAssembly.GetManifestResourceStream("app.ico"))
			{
				ReadOnlyCollection<BitmapFrame> frames = BitmapDecoder.Create(bitmapStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
				win.Icon = frames[0];
				F<Image>("Logo").Source = frames.OrderBy((BitmapFrame x) => x.PixelWidth).Last();
			}
			pageTitle = F<TextBlock>("PageTitle");
			searchHint = F<TextBlock>("SearchHint");
			status = F<TextBlock>("Status");
			empty = F<TextBlock>("Empty");
			langBtn = F<System.Windows.Controls.Button>("LangBtn");
			refreshBtn = F<System.Windows.Controls.Button>("RefreshBtn");
			copySecBtn = F<System.Windows.Controls.Button>("CopySecBtn");
			saveBtn = F<System.Windows.Controls.Button>("SaveBtn");
			copyAllBtn = F<System.Windows.Controls.Button>("CopyAllBtn");
			nav = F<System.Windows.Controls.ListBox>("Nav");
			sections = F<System.Windows.Controls.ListBox>("Sections");
			rows = F<System.Windows.Controls.ListBox>("Rows");
			search = F<System.Windows.Controls.TextBox>("Search");
			hide = F<System.Windows.Controls.CheckBox>("Hide");
			nav.SelectionChanged += delegate
			{
				if (nav.SelectedItem != null)
				{
					ShowPage();
				}
			};
			sections.SelectionChanged += delegate
			{
				NavVm navVm = sections.SelectedItem as NavVm;
				if (navVm != null)
				{
					wantedSection = navVm.Id;
					ShowRows();
				}
			};
			search.TextChanged += delegate
			{
				ShowRows();
			};
			hide.Checked += delegate
			{
				ShowRows();
			};
			hide.Unchecked += delegate
			{
				ShowRows();
			};
			langBtn.Click += delegate
			{
				ar = !ar;
				ApplyLanguage();
			};
			refreshBtn.Click += delegate
			{
				Load();
			};
			copyAllBtn.Click += delegate
			{
				CopyAll();
			};
			copySecBtn.Click += delegate
			{
				CopySection();
			};
			saveBtn.Click += delegate
			{
				Save();
			};
			rows.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(RowCopyClicked));
			statusTimer.Tick += delegate
			{
				statusTimer.Stop();
				TextBlock textBlock = status;
				string text = (F<TextBlock>("HomeStatus").Text = "");
				textBlock.Text = text;
			};
			win.PreviewKeyDown += OnKey;
			win.Loaded += delegate
			{
				Load();
			};
			InitPages();
			InitTheme();
			ApplyLanguage();
		}

		private T F<T>(string name) where T : class
		{
			return (T)win.FindName(name);
		}

		private string T(string a, string e)
		{
			if (!ar)
			{
				return e;
			}
			return a;
		}

		private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
		{
			if (page != "PInfo" && page != "PHome")
			{
				return;
			}
			if (e.Key == Key.F5 && !loading)
			{
				Load();
				e.Handled = true;
			}
			if (Keyboard.Modifiers == ModifierKeys.Control)
			{
				if (e.Key == Key.S && !loading)
				{
					Save();
					e.Handled = true;
				}
				if (e.Key == Key.F && page == "PInfo")
				{
					search.Focus();
					e.Handled = true;
				}
			}
		}

		private void ApplyLanguage()
		{
			win.FlowDirection = (ar ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight);
			win.Title = "IT Core";
			langBtn.Content = T("English", "العربية");
			searchHint.Text = T("بحث في كل المعلومات", "Search everything");
			hide.Content = T("إخفاء البيانات الخاصة (الأسماء، السيريال، IP)", "Hide private details (names, serials, IP)");
			refreshBtn.Content = T("تحديث", "Refresh");
			copySecBtn.Content = T("نسخ هذا القسم", "Copy this section");
			saveBtn.Content = T("حفظ كملف نصي", "Save as text");
			copyAllBtn.Content = T("نسخ الكل", "Copy all");
			TextBlock textBlock = status;
			string text = (F<TextBlock>("HomeStatus").Text = "");
			textBlock.Text = text;
			PagesLanguage();
			BuildNav();
		}

		private void BuildNav()
		{
			List<NavVm> list = new List<NavVm>();
			list.Add(new NavVm
			{
				Title = T("مركز القيادة", "Command centre"),
				Page = "PHome",
				Id = "home"
			});
			list.Add(new NavVm
			{
				Title = T("معلومات الجهاز", "Device information"),
				Id = "info"
			});
			list.Add(new NavVm
			{
				Title = T("فحص الجهاز وحالته", "Hardware check"),
				Page = "PDiag",
				Id = "diag"
			});
			list.Add(new NavVm
			{
				Title = T("تثبيت البرامج", "Install programs"),
				Page = "PInstall",
				Id = "install"
			});
			list.Add(new NavVm
			{
				Title = T("تجهيز جهاز جديد", "Set up a new computer"),
				Page = "PSetup",
				Id = "setup"
			});
			list.Add(new NavVm
			{
				Title = T("الدعم عن بُعد", "Remote support"),
				Page = "PRemote",
				Id = "remote"
			});
			list.Add(new NavVm
			{
				Title = T("نسخ ملفات المستخدم", "Back up user files"),
				Page = "PBackup",
				Id = "backup"
			});
			list.Add(new NavVm
			{
				Title = T("فك تعليق البرامج", "Unfreeze programs"),
				Page = "PHang",
				Id = "hang"
			});
			list.Add(new NavVm
			{
				Title = T("صيانة وإصلاح", "Repair tools"),
				Page = "PTools",
				Id = "tools"
			});
			list.Add(new NavVm
			{
				Title = T("تقسيم الأقراص", "Disk partitions"),
				Page = "PDisks",
				Id = "disks"
			});
			list.Add(new NavVm
			{
				Title = T("تحويل صيغ الملفات", "Convert files"),
				Page = "PConvert",
				Id = "convert"
			});
			list.Add(new NavVm
			{
				Title = T("فحص الشبكة", "Network tests"),
				Page = "PNet",
				Id = "nettest"
			});
			list.Add(new NavVm
			{
				Title = T("مراقبة الاتصال", "Watch the connection"),
				Page = "PMonitor",
				Id = "monitor"
			});
			list.Add(new NavVm
			{
				Title = T("مفاتيح ويندوز وأوفيس", "Windows & Office keys"),
				Page = "PKeys",
				Id = "keys"
			});
			list.Add(new NavVm
			{
				Title = T("أدوات ويندوز", "Windows admin tools"),
				Page = "PLinks",
				Id = "links"
			});
			list.Add(new NavVm
			{
				Title = T("أوامر CMD جاهزة", "Ready CMD commands"),
				Page = "PCommands",
				Id = "cmds"
			});
			list.Add(new NavVm
			{
				Title = T("أوامر PowerShell جاهزة", "Ready PowerShell commands"),
				Page = "PCommands",
				Id = "pscmds"
			});
			List<NavVm> list2 = list;
			List<NavVm> list3 = new List<NavVm>();
			list3.Add(new NavVm
			{
				Title = T("كل المعلومات", "Everything"),
				Id = "all"
			});
			List<NavVm> list4 = list3;
			list4.AddRange(data.Select((Section s) => new NavVm
			{
				Title = s.Title.Get(ar),
				Section = s,
				Id = s.Title.En
			}));
			string want = wanted;
			string part = wantedSection;
			sections.ItemsSource = list4;
			sections.SelectedItem = list4.FirstOrDefault((NavVm n) => n.Id == part) ?? list4[0];
			wantedSection = part;
			nav.ItemsSource = list2;
			nav.SelectedItem = list2.FirstOrDefault((NavVm n) => n.Id == want) ?? list2[0];
			DrawHome();
		}

		private async void Load()
		{
			loading = true;
			SetButtons();
			rows.ItemsSource = null;
			empty.Text = T("جارٍ قراءة معلومات الجهاز…", "Reading device information…");
			DrawHome();
			string error = null;
			try
			{
				data = await Task.Run(() => Collector.CollectAll());
			}
			catch (Exception ex)
			{
				error = ex.GetBaseException().Message;
			}
			loading = false;
			loadError = error;
			SetButtons();
			BuildNav();
			if (error != null)
			{
				empty.Text = T("تعذرت قراءة المعلومات: ", "Could not read the information: ") + error;
			}
		}

		private void SetButtons()
		{
			System.Windows.Controls.Button button = refreshBtn;
			bool isEnabled = (langBtn.IsEnabled = !loading);
			button.IsEnabled = isEnabled;
			System.Windows.Controls.Button button2 = copySecBtn;
			System.Windows.Controls.Button button3 = saveBtn;
			bool flag2 = (copyAllBtn.IsEnabled = !loading);
			bool isEnabled2 = (button3.IsEnabled = flag2);
			button2.IsEnabled = isEnabled2;
		}

		private void ShowRows()
		{
			if (loading || page != "PInfo")
			{
				return;
			}
			string text = search.Text.Trim();
			searchHint.Visibility = ((!(search.Text == "")) ? Visibility.Hidden : Visibility.Visible);
			bool flag = text != "";
			Section current = Current;
			pageTitle.Text = (flag ? T("نتائج البحث", "Search results") : ((current == null) ? T("كل المعلومات", "Everything") : current.Title.Get(ar)));
			copySecBtn.IsEnabled = !flag && current != null;
			ShowHeader((current == null) ? "all" : current.Title.En);
			List<RowVm> list = new List<RowVm>();
			List<Section> list3;
			if (!flag && current != null)
			{
				List<Section> list2 = new List<Section>();
				list2.Add(current);
				list3 = list2;
			}
			else
			{
				list3 = data;
			}
			foreach (Section item in list3)
			{
				List<RowVm> list4 = new List<RowVm>();
				RowVm rowVm = null;
				foreach (Item item2 in item.Items)
				{
					if (item2.IsGroup)
					{
						RowVm rowVm2 = new RowVm();
						rowVm2.Group = item2.Label.Get(ar);
						rowVm = rowVm2;
						continue;
					}
					string text2 = Report.Value(item2, ar, Hiding);
					if (!flag || Has(item2.Label.Ar, text) || Has(item2.Label.En, text) || Has(text2, text) || Has(item.Title.Get(ar), text) || (rowVm != null && Has(rowVm.Group, text)))
					{
						if (rowVm != null && !list4.Contains(rowVm))
						{
							list4.Add(rowVm);
						}
						list4.Add(new RowVm
						{
							Label = item2.Label.Get(ar),
							Value = text2,
							Ink = (item2.Warn ? Amber : Dark),
							CopyTip = T("نسخ ", "Copy ") + item2.Label.Get(ar)
						});
					}
				}
				if (list4.Count != 0)
				{
					if (flag || current == null)
					{
						list.Add(new RowVm
						{
							Heading = item.Title.Get(ar)
						});
					}
					list.AddRange(list4);
				}
			}
			rows.ItemsSource = list;
			if (list.Count > 0)
			{
				rows.ScrollIntoView(list[0]);
			}
			empty.Text = ((list.Count > 0) ? "" : (flag ? T("لا توجد نتائج مطابقة", "No matches") : ""));
		}

		private static bool Has(string text, string q)
		{
			return text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
		}

		private void RowCopyClicked(object sender, RoutedEventArgs e)
		{
			System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
			RowVm rowVm = ((button == null) ? null : (button.Tag as RowVm));
			if (rowVm != null)
			{
				Copy(rowVm.Value, T("تم نسخ: ", "Copied: ") + rowVm.Label);
			}
		}

		private void CopyAll()
		{
			Copy(Report.Build(data, ar, Hiding), T("تم نسخ كل المعلومات", "Everything copied"));
		}

		private void CopySection()
		{
			Section current = Current;
			if (current != null)
			{
				Copy(Report.Build(current, ar, Hiding), T("تم نسخ قسم: ", "Section copied: ") + current.Title.Get(ar));
			}
		}

		private void Copy(string text, string done)
		{
			for (int i = 0; i < 6; i++)
			{
				try
				{
					System.Windows.Clipboard.SetDataObject(text, true);
					Say(done);
					return;
				}
				catch (COMException)
				{
					Thread.Sleep(60);
				}
			}
			Say(T("الحافظة مشغولة، حاول مرة ثانية", "The clipboard is busy, try again"));
		}

		private void Save()
		{
			Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
			saveFileDialog.FileName = (Hiding ? "ITCore" : ("ITCore_" + Environment.MachineName)) + "_" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt";
			saveFileDialog.Filter = T("ملف نصي", "Text file") + " (*.txt)|*.txt";
			saveFileDialog.DefaultExt = ".txt";
			saveFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
			if (saveFileDialog2.ShowDialog(win) != true)
			{
				return;
			}
			try
			{
				File.WriteAllText(saveFileDialog2.FileName, Report.Build(data, ar, Hiding), new UTF8Encoding(true));
				Say(T("تم الحفظ: ", "Saved: ") + Path.GetFileName(saveFileDialog2.FileName));
			}
			catch (Exception ex)
			{
				Tell(T("لم يتم حفظ الملف. جرّب مكاناً آخر.", "The file was not saved. Try another location.") + "\n\n" + ex.Message);
			}
		}

		private void Say(string text)
		{
			TextBlock textBlock = status;
			string text2 = (F<TextBlock>("HomeStatus").Text = text);
			textBlock.Text = text2;
			statusTimer.Stop();
			statusTimer.Start();
		}

		private void InitPages()
		{
			InitDisks();
			InitConvert();
			InitExtra();
			F<System.Windows.Controls.ListBox>("Setups").ItemsSource = setups;
			setups.CollectionChanged += delegate
			{
				SetupsChanged();
			};
			F<System.Windows.Controls.Button>("AddFiles").Click += delegate
			{
				PickFiles();
			};
			F<System.Windows.Controls.Button>("AddFolder").Click += delegate
			{
				PickFolder();
			};
			F<System.Windows.Controls.Button>("LoadList").Click += delegate
			{
				OpenList();
			};
			F<System.Windows.Controls.Button>("SaveList").Click += delegate
			{
				KeepList();
			};
			F<System.Windows.Controls.Button>("ClearList").Click += delegate
			{
				setups.Clear();
			};
			F<System.Windows.Controls.Button>("InstallBtn").Click += delegate
			{
				InstallSelected();
			};
			F<System.Windows.Controls.Button>("StopInstall").Click += delegate
			{
				stopInstall = true;
				F<System.Windows.Controls.Button>("StopInstall").IsEnabled = false;
			};
			F<System.Windows.Controls.CheckBox>("PickAll").Checked += delegate
			{
				foreach (SetupVm setup in setups)
				{
					setup.Selected = true;
				}
			};
			F<System.Windows.Controls.CheckBox>("PickAll").Unchecked += delegate
			{
				foreach (SetupVm setup2 in setups)
				{
					setup2.Selected = false;
				}
			};
			F<System.Windows.Controls.ListBox>("Setups").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)delegate(object o, RoutedEventArgs e)
			{
				System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
				if (button != null && !installing)
				{
					setups.Remove((SetupVm)button.Tag);
				}
			});
			F<System.Windows.Controls.ListBox>("Apps").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)delegate(object o, RoutedEventArgs e)
			{
				System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
				if (button != null)
				{
					if ((string)button.CommandParameter == "fix")
					{
						FixApp((AppVm)button.Tag);
					}
					else
					{
						KillApp((AppVm)button.Tag);
					}
				}
			});
			appTimer.Tick += delegate
			{
				ListApps();
			};
			F<System.Windows.Controls.ListBox>("ToolList").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)delegate(object o, RoutedEventArgs e)
			{
				System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
				if (button != null)
				{
					RunTool(((ToolVm)button.Tag).Tool);
				}
			});
			F<System.Windows.Controls.Button>("NetDiag").Click += delegate
			{
				RunNet(delegate(Action<string> log)
				{
					NetTools.Diagnose(log, ar);
				});
			};
			F<System.Windows.Controls.Button>("NetPing").Click += delegate
			{
				NetHost((string h) => delegate(Action<string> log)
				{
					Toolbox.Exec("ping.exe", "-n 4 " + h, log);
				});
			};
			F<System.Windows.Controls.Button>("NetTrace").Click += delegate
			{
				NetHost((string h) => delegate(Action<string> log)
				{
					Toolbox.Exec("tracert.exe", "-d -h 20 -w 1500 " + h, log);
				});
			};
			F<System.Windows.Controls.Button>("NetDns").Click += delegate
			{
				NetHost((string h) => delegate(Action<string> log)
				{
					Lookup(h, log);
				});
			};
			F<System.Windows.Controls.Button>("NetPort").Click += delegate
			{
				TestPort();
			};
			F<System.Windows.Controls.Button>("NetCopy").Click += delegate
			{
				CopyTo(F<System.Windows.Controls.TextBox>("NetLog").Text, "NetStatus", T("تم النسخ", "Copied"));
			};
			F<System.Windows.Controls.Button>("CmdCopy").Click += delegate
			{
				CopyTo(F<System.Windows.Controls.TextBox>("CmdLog").Text, "CmdStatus", T("تم نسخ النتيجة", "Result copied"));
			};
			F<System.Windows.Controls.Button>("CmdStop").Click += delegate
			{
				StopCommand();
			};
			F<System.Windows.Controls.Button>("ShowKeys").Click += delegate
			{
				keysShown = !keysShown;
				ShowKeyRows();
			};
			F<System.Windows.Controls.ListBox>("KeyList").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)delegate(object o, RoutedEventArgs e)
			{
				System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
				if (button != null)
				{
					CopyTo(((KeyVm)button.Tag).Key, "KeyStatus", T("تم نسخ المفتاح", "Key copied"));
				}
			});
			F<System.Windows.Controls.Button>("HealthBtn").Click += delegate
			{
				OpenSection("Health check");
			};
			F<System.Windows.Controls.Button>("DetailsBtn").Click += delegate
			{
				OpenSection("Overview");
			};
			F<System.Windows.Controls.Button>("AdminBtn").Click += delegate
			{
				RestartAsAdmin();
			};
			F<System.Windows.Controls.Button>("AdminBtn").Visibility = (Admin.IsAdmin ? Visibility.Collapsed : Visibility.Visible);
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if ((installing || toolBusy || cmdBusy) && !Ask(T("هناك عملية تعمل الآن. إغلاق IT Core لن يوقفها لكنك لن ترى نتيجتها. هل تريد الإغلاق؟", "Something is still running. Closing IT Core does not stop it, but you will not see the result. Close anyway?")))
				{
					e.Cancel = true;
				}
			};
		}

		private void PagesLanguage()
		{
			Translate(win);
			F<System.Windows.Controls.RadioButton>(Theme.Light ? "LightBtn" : "DarkBtn").IsChecked = true;
			AutomationProperties.SetName(F<System.Windows.Controls.RadioButton>("DarkBtn"), T("المظهر الداكن", "Dark theme"));
			AutomationProperties.SetName(F<System.Windows.Controls.RadioButton>("LightBtn"), T("المظهر الفاتح", "Light theme"));
			F<TextBlock>("AdminState").Text = (Admin.IsAdmin ? T("يعمل بصلاحية مسؤول", "Running as administrator") : T("يعمل بصلاحية عادية", "Running with normal rights"));
			F<System.Windows.Controls.CheckBox>("PickAll").ToolTip = T("تحديد الكل", "Select all");
			if (!logUsed)
			{
				F<System.Windows.Controls.TextBox>("HangLog").Text = T("ستظهر هنا خطوات المحاولة وسبب التعليق.", "The steps taken and the cause appear here.");
			}
			if (!toolBusy && F<System.Windows.Controls.TextBox>("ToolLog").Text == "")
			{
				F<TextBlock>("ToolStatus").Text = T("ستظهر نتيجة الأداة هنا", "The tool's result appears here");
			}
			foreach (SetupVm setup in setups)
			{
				Describe(setup);
			}
			SetupsChanged();
			appSignature = "";
			if (page == "PHang")
			{
				ListApps();
			}
			ShowTools();
			ShowKeyRows();
			BuildLinks();
			ExtraLanguage();
			foreach (ConvertVm convert in converts)
			{
				DescribeConvert(convert);
			}
			if (!converting)
			{
				F<TextBlock>("ConvertStatus").Text = "";
			}
			ConvertsChanged();
			DrawDisks();
		}

		private void Translate(DependencyObject o)
		{
			FrameworkElement frameworkElement = o as FrameworkElement;
			string text = ((frameworkElement == null) ? null : (frameworkElement.Tag as string));
			if (text != null && text.Contains("|"))
			{
				string text2 = text.Split('|')[(!ar) ? 1u : 0u];
				TextBlock textBlock = frameworkElement as TextBlock;
				if (textBlock != null)
				{
					textBlock.Text = text2;
				}
				else
				{
					((ContentControl)frameworkElement).Content = text2;
				}
			}
			foreach (DependencyObject item in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().ToList())
			{
				Translate(item);
			}
		}

		private void ShowPage()
		{
			NavVm navVm = (NavVm)nav.SelectedItem;
			page = navVm.Page;
			wanted = navVm.Id;
			string[] pageNames = PageNames;
			foreach (string text in pageNames)
			{
				F<FrameworkElement>(text).Visibility = ((!(text == page)) ? Visibility.Collapsed : Visibility.Visible);
			}
			F<FrameworkElement>("SearchBox").Visibility = ((!(page == "PInfo")) ? Visibility.Collapsed : Visibility.Visible);
			if (page == "PHang")
			{
				appTimer.Start();
				ListApps();
			}
			else
			{
				appTimer.Stop();
			}
			pageTitle.Text = navVm.Title;
			ShowHeader(navVm.Id);
			if (page == "PInfo")
			{
				ShowRows();
				return;
			}
			if (page == "PCommands")
			{
				BuildCommands();
			}
			ShowExtra();
			if (page == "PKeys" && keys == null)
			{
				LoadKeys();
			}
			if (page == "PDisks" && !diskBusy)
			{
				LoadDisks(null);
			}
		}

		private bool Ask(string text)
		{
			return Dialog(text, true);
		}

		private void Tell(string text)
		{
			Dialog(text, false);
		}

		public void Problem(string text)
		{
			Tell(T("حدث خطأ غير متوقع: ", "Something went wrong: ") + text);
		}

		private void CopyTo(string text, string statusName, string done)
		{
			if (!string.IsNullOrEmpty(text))
			{
				Copy(text, done);
				F<TextBlock>(statusName).Text = status.Text;
			}
		}

		private void RestartAsAdmin()
		{
			if (installing || toolBusy || cmdBusy || diskBusy || converting || backupBusy || setupBusy || watching || visitor != null || helper != null || notice != null)
			{
				Tell(T("انتظر حتى تنتهي العملية الحالية.", "Wait for the current operation to finish."));
				return;
			}
			string text = "--page " + wanted.Replace(" ", "_") + (ar ? "" : " --en");
			if (setups.Count > 0)
			{
				string text2 = Path.Combine(Path.GetTempPath(), "itcore_" + Guid.NewGuid().ToString("N") + ".itcore");
				Installer.SaveList(text2, setups.Select((SetupVm s) => new KeyValuePair<string, string>(s.Path, s.Args)));
				text = text + " --list \"" + text2 + "\"";
			}
			try
			{
				ProcessStartInfo processStartInfo = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, text);
				processStartInfo.UseShellExecute = true;
				processStartInfo.Verb = "runas";
				Process.Start(processStartInfo);
			}
			catch (Win32Exception)
			{
				return;
			}
			// The new copy goes on with the scheduled notices.
			reopening = true;
			win.Close();
			reopening = false;
		}

		public void Restore(string[] args)
		{
			for (int i = 0; i < args.Length; i++)
			{
				if (args[i] == "--en")
				{
					ar = false;
				}
				if (args[i] == "--page" && i + 1 < args.Length)
				{
					wanted = args[i + 1].Replace("_", " ");
				}
				if (!(args[i] == "--list") || i + 1 >= args.Length)
				{
					continue;
				}
				try
				{
					foreach (KeyValuePair<string, string> item in Installer.LoadList(args[i + 1]))
					{
						AddSetup(item.Key, item.Value, true);
					}
					File.Delete(args[i + 1]);
				}
				catch (Exception)
				{
				}
			}
			ApplyLanguage();
		}

		private void AddSetup(string path, string args, bool selected)
		{
			if (Installer.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()) && !setups.Any((SetupVm s) => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase)) && !string.Equals(path, Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase))
			{
				string args2 = "";
				string tech = (File.Exists(path) ? Installer.Detect(path, out args2) : "");
				SetupVm setupVm = new SetupVm();
				setupVm.Path = path;
				setupVm.Tech = tech;
				setupVm.Args = args ?? args2;
				setupVm.Selected = selected;
				SetupVm setupVm2 = setupVm;
				Describe(setupVm2);
				setups.Add(setupVm2);
			}
		}

		private void Describe(SetupVm s)
		{
			s.RemoveTip = T("إزالة من القائمة", "Remove from list");
			s.Kind = ((!File.Exists(s.Path)) ? T("الملف غير موجود", "File not found") : ((s.Tech != "") ? (s.Tech + T(" - تثبيت صامت", " - silent install")) : ((s.Args != "") ? T("أمر مخصص", "Custom command") : T("نوع غير معروف: ستفتح نافذة التثبيت العادية", "Unknown type: its normal setup window will open"))));
		}

		private void SetupsChanged()
		{
			F<TextBlock>("SetupsEmpty").Visibility = ((setups.Count != 0) ? Visibility.Hidden : Visibility.Visible);
			string[] array = new string[2] { "SaveList", "ClearList" };
			foreach (string name in array)
			{
				F<System.Windows.Controls.Button>(name).IsEnabled = setups.Count > 0 && !installing;
			}
			string[] array2 = new string[3] { "AddFiles", "AddFolder", "LoadList" };
			foreach (string name2 in array2)
			{
				F<System.Windows.Controls.Button>(name2).IsEnabled = !installing;
			}
			System.Windows.Controls.ListBox listBox = F<System.Windows.Controls.ListBox>("Setups");
			bool isEnabled = (F<System.Windows.Controls.CheckBox>("PickAll").IsEnabled = !installing);
			listBox.IsEnabled = isEnabled;
			F<System.Windows.Controls.Button>("InstallBtn").IsEnabled = setups.Count > 0 && !installing;
			F<System.Windows.Controls.Button>("InstallBtn").Content = T("تثبيت المحدد", "Install selected");
			F<System.Windows.Controls.Button>("StopInstall").Visibility = ((!installing) ? Visibility.Collapsed : Visibility.Visible);
		}

		private void PickFiles()
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog();
			openFileDialog.Multiselect = true;
			openFileDialog.Filter = T("ملفات التثبيت", "Installers") + "|*.exe;*.msi;*.msu";
			Microsoft.Win32.OpenFileDialog openFileDialog2 = openFileDialog;
			if (openFileDialog2.ShowDialog(win) == true)
			{
				string[] fileNames = openFileDialog2.FileNames;
				foreach (string path in fileNames)
				{
					AddSetup(path, null, true);
				}
			}
		}

		private string AskFolder(string title)
		{
			FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog();
			folderBrowserDialog.Description = title;
			using (FolderBrowserDialog folderBrowserDialog2 = folderBrowserDialog)
			{
				return (folderBrowserDialog2.ShowDialog(new Owner(win)) == DialogResult.OK) ? folderBrowserDialog2.SelectedPath : null;
			}
		}

		private void PickFolder()
		{
			string text = AskFolder(T("اختر المجلد الذي يحتوي ملفات التثبيت", "Choose the folder that holds the installers"));
			if (text == null)
			{
				return;
			}
			int count = setups.Count;
			try
			{
				foreach (string item in from x in Directory.GetFiles(text)
					orderby x
					select x)
				{
					AddSetup(item, null, false);
				}
			}
			catch (Exception ex)
			{
				Tell(ex.Message);
			}
			F<TextBlock>("InstallStatus").Text = T("أُضيف ", "Added ") + (setups.Count - count) + T(" ملف. حدد ما تريد تثبيته.", " files. Tick the ones to install.");
		}

		private void OpenList()
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog();
			openFileDialog.Filter = "IT Core|*.itcore";
			Microsoft.Win32.OpenFileDialog openFileDialog2 = openFileDialog;
			if (openFileDialog2.ShowDialog(win) != true)
			{
				return;
			}
			try
			{
				foreach (KeyValuePair<string, string> item in Installer.LoadList(openFileDialog2.FileName))
				{
					AddSetup(item.Key, item.Value, true);
				}
			}
			catch (Exception ex)
			{
				Tell(T("تعذر فتح القائمة.", "The list could not be opened.") + "\n\n" + ex.Message);
			}
		}

		private void KeepList()
		{
			Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
			saveFileDialog.Filter = "IT Core|*.itcore";
			saveFileDialog.FileName = T("برامج الجهاز الجديد", "New computer programs") + ".itcore";
			Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
			if (saveFileDialog2.ShowDialog(win) != true)
			{
				return;
			}
			try
			{
				Installer.SaveList(saveFileDialog2.FileName, setups.Select((SetupVm s) => new KeyValuePair<string, string>(s.Path, s.Args)));
				F<TextBlock>("InstallStatus").Text = T("تم حفظ القائمة. ضعها مع ملفات البرامج في نفس المجلد لتعمل من الفلاش.", "List saved. Keep it in the same folder as the installers to use it from a USB stick.");
			}
			catch (Exception ex)
			{
				Tell(T("لم يتم حفظ القائمة.", "The list was not saved.") + "\n\n" + ex.Message);
			}
		}

		private async void InstallSelected()
		{
			List<SetupVm> todo = setups.Where((SetupVm setupVm) => setupVm.Selected).ToList();
			TextBlock say = F<TextBlock>("InstallStatus");
			if (todo.Count == 0)
			{
				say.Text = T("حدد برنامجاً واحداً على الأقل.", "Tick at least one program.");
				return;
			}
			string names = string.Join("\n", from setupVm in todo.Take(12)
				select "• " + setupVm.Name) + ((todo.Count > 12) ? "\n…" : "");
			string tip = (Admin.IsAdmin ? "" : ("\n\n" + T("سيسألك ويندوز عن الصلاحية مع كل برنامج. لتجنب ذلك شغّل IT Core كمسؤول.", "Windows will ask for permission for each program. Run IT Core as administrator to avoid that.")));
			if (!Ask(T("تثبيت ", "Install ") + todo.Count + T(" برنامج؟ ثبّت فقط الملفات التي تثق بمصدرها.", " program(s)? Only install files you trust.") + "\n\n" + names + tip))
			{
				return;
			}
			installing = true;
			stopInstall = false;
			F<System.Windows.Controls.Button>("StopInstall").IsEnabled = true;
			SetupsChanged();
			foreach (SetupVm item in todo)
			{
				item.Status = T("في الانتظار", "Waiting");
				item.StatusInk = Dark;
			}
			int good = 0;
			int done = 0;
			bool restart = false;
			foreach (SetupVm s in todo)
			{
				if (stopInstall)
				{
					s.Status = T("لم يُثبت", "Skipped");
					continue;
				}
				done++;
				say.Text = T("جارٍ تثبيت ", "Installing ") + done + T(" من ", " of ") + todo.Count + ": " + s.Name;
				s.Status = T("جارٍ التثبيت…", "Installing…");
				s.StatusInk = Green;
				string path = s.Path;
				string args = s.Args;
				string error = null;
				int code = -1;
				try
				{
					code = await Task.Run(() => Installer.Run(path, args));
				}
				catch (Win32Exception ex)
				{
					error = ((ex.NativeErrorCode == 1223) ? T("رُفضت الصلاحية", "Permission declined") : ex.Message);
				}
				catch (Exception ex2)
				{
					error = ex2.Message;
				}
				bool ok = error == null && (code == 0 || code == 3010 || code == 1641);
				restart = restart || code == 3010 || code == 1641;
				if (ok)
				{
					good++;
					s.Selected = false;
				}
				s.Status = error ?? Installer.Explain(code).Get(ar);
				s.StatusInk = (ok ? Green : Red);
			}
			installing = false;
			SetupsChanged();
			say.Text = T("انتهى: نجح ", "Finished: ") + good + T(" من ", " of ") + todo.Count + T("", " installed") + (restart ? T(". أعد تشغيل الجهاز لإكمال التثبيت.", ". Restart the computer to finish.") : ".");
		}

		private async void ListApps()
		{
			if (listing)
			{
				return;
			}
			listing = true;
			List<AppWindow> list;
			try
			{
				list = await Task.Run(() => Hang.List());
			}
			finally
			{
				listing = false;
			}
			string sig = ar + string.Join("|", list.Select((AppWindow a) => a.Handle + a.Title + a.Hung));
			if (!(sig == appSignature))
			{
				appSignature = sig;
				F<System.Windows.Controls.ListBox>("Apps").ItemsSource = list.Select((AppWindow a) => new AppVm
				{
					Window = a,
					Name = a.Name,
					Title = a.Title,
					State = (a.Hung ? T("معلق", "Frozen") : T("يعمل", "Responding")),
					Ink = (a.Hung ? Red : Green),
					FixText = T("فك التعليق", "Unfreeze"),
					KillText = T("إغلاق إجباري", "Force close")
				}).ToList();
			}
		}

		private void HangSay(string text)
		{
			System.Windows.Controls.TextBox textBox = F<System.Windows.Controls.TextBox>("HangLog");
			if (!logUsed)
			{
				textBox.Clear();
				logUsed = true;
			}
			textBox.AppendText(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + "\r\n");
			textBox.ScrollToEnd();
		}

		private async void FixApp(AppVm vm)
		{
			if (fixing)
			{
				HangSay(T("انتظر حتى تنتهي المحاولة الحالية.", "Wait for the current attempt to finish."));
				return;
			}
			fixing = true;
			HangSay("— " + vm.Name + " —");
			try
			{
				await Task.Run(() => Hang.Unfreeze(vm.Window, delegate(Txt t)
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						HangSay(t.Get(ar));
					});
				}));
			}
			catch (Exception ex)
			{
				HangSay(ex.Message);
			}
			fixing = false;
			ListApps();
		}

		private void KillApp(AppVm vm)
		{
			if (!Ask(T("إغلاق ", "Force close ") + vm.Name + T(" إجبارياً؟ سيضيع أي عمل غير محفوظ فيه.", "? Any unsaved work in it will be lost.")))
			{
				return;
			}
			try
			{
				using (Process process = Process.GetProcessById(vm.Window.Pid))
				{
					if (process.ProcessName == vm.Window.Name)
					{
						process.Kill();
					}
				}
				HangSay(T("أُغلق: ", "Closed: ") + vm.Name);
			}
			catch (Exception ex)
			{
				HangSay(ex.Message);
			}
			ListApps();
		}

		private void ShowTools()
		{
			F<System.Windows.Controls.ListBox>("ToolList").ItemsSource = Toolbox.All.Select((Tool t) => new ToolVm
			{
				Tool = t,
				Title = t.Title.Get(ar),
				About = t.About.Get(ar),
				Ready = true,
				RunText = T("تشغيل", "Run"),
				AdminText = ((t.NeedsAdmin && !Admin.IsAdmin) ? T("يحتاج مسؤول", "Needs administrator") : "")
			}).ToList();
		}

		private async void RunTool(Tool t)
		{
			if (toolBusy)
			{
				return;
			}
			if (t.NeedsAdmin && !Admin.IsAdmin)
			{
				if (Ask(T("هذه الأداة تحتاج صلاحية مسؤول. إعادة فتح IT Core كمسؤول؟", "This tool needs administrator rights. Reopen IT Core as administrator?")))
				{
					RestartAsAdmin();
				}
				return;
			}
			string folder = null;
			if ((t.NeedsFolder && (folder = AskFolder(t.Title.Get(ar))) == null) || (t.Confirm != null && !Ask(t.Confirm.Get(ar) + "\n\n" + T("هل تريد المتابعة؟", "Continue?"))))
			{
				return;
			}
			toolBusy = true;
			SetToolButtons();
			System.Windows.Controls.TextBox box = F<System.Windows.Controls.TextBox>("ToolLog");
			TextBlock say = F<TextBlock>("ToolStatus");
			string name = t.Title.Get(ar);
			box.Clear();
			say.Foreground = Green;
			say.Text = T("يعمل الآن: ", "Running: ") + name;
			bool ok = false;
			bool arabic = ar;
			Action<string> log = delegate(string line)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					Match match = Regex.Match(line, "(\\d+([.,]\\d+)?)\\s*%");
					if (match.Success && (line.StartsWith("[") || t.Id == "sfc"))
					{
						say.Text = T("يعمل الآن: ", "Running: ") + name + " " + match.Groups[1].Value + "%";
					}
					else
					{
						box.AppendText(line + "\r\n");
						box.ScrollToEnd();
					}
				});
			};
			try
			{
				ok = await Task.Run(() => t.Run(log, folder, arabic));
			}
			catch (Exception ex)
			{
				log(ex.Message);
			}
			toolBusy = false;
			SetToolButtons();
			await win.Dispatcher.InvokeAsync(delegate
			{
			}, DispatcherPriority.Background);
			say.Foreground = (ok ? Green : Red);
			say.Text = (ok ? (T("تم: ", "Done: ") + name) : (T("لم يكتمل، راجع التفاصيل: ", "Did not finish, see details: ") + name));
		}

		private void SetToolButtons()
		{
			F<System.Windows.Controls.ListBox>("ToolList").IsEnabled = !toolBusy;
		}

		private async void RunNet(Action<Action<string>> work)
		{
			if (netBusy)
			{
				return;
			}
			netBusy = true;
			System.Windows.Controls.TextBox box = F<System.Windows.Controls.TextBox>("NetLog");
			TextBlock say = F<TextBlock>("NetStatus");
			string[] array = new string[5] { "NetDiag", "NetPing", "NetTrace", "NetDns", "NetPort" };
			foreach (string name in array)
			{
				F<System.Windows.Controls.Button>(name).IsEnabled = false;
			}
			box.Clear();
			say.Text = T("جارٍ الفحص…", "Testing…");
			Action<string> log = delegate(string l)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					box.AppendText(l + "\r\n");
					box.ScrollToEnd();
				});
			};
			try
			{
				await Task.Run(delegate
				{
					work(log);
				});
			}
			catch (Exception ex)
			{
				log(ex.GetBaseException().Message);
			}
			netBusy = false;
			string[] array2 = new string[5] { "NetDiag", "NetPing", "NetTrace", "NetDns", "NetPort" };
			foreach (string name2 in array2)
			{
				F<System.Windows.Controls.Button>(name2).IsEnabled = true;
			}
			say.Text = T("انتهى الفحص", "Test finished");
		}

		private string HostName()
		{
			string input = F<System.Windows.Controls.TextBox>("Host").Text.Trim();
			input = Regex.Replace(input, "^[a-z]+://|/.*$", "", RegexOptions.IgnoreCase);
			if (input != "" && !input.StartsWith("-") && Uri.CheckHostName(input) != UriHostNameType.Unknown)
			{
				return input;
			}
			F<TextBlock>("NetStatus").Text = T("اكتب عنواناً صحيحاً، مثل 192.168.1.1 أو google.com", "Enter a valid address, such as 192.168.1.1 or google.com");
			return null;
		}

		private void NetHost(Func<string, Action<Action<string>>> make)
		{
			string text = HostName();
			if (text != null)
			{
				RunNet(make(text));
			}
		}

		private static void Lookup(string host, Action<string> log)
		{
			IPAddress[] hostAddresses = Dns.GetHostAddresses(host);
			foreach (IPAddress iPAddress in hostAddresses)
			{
				log(host + "  →  " + iPAddress);
			}
		}

		private void TestPort()
		{
			string h = HostName();
			if (h == null)
			{
				return;
			}
			int port;
			if (!int.TryParse(F<System.Windows.Controls.TextBox>("PortNo").Text.Trim(), out port) || port < 1 || port > 65535)
			{
				F<TextBlock>("NetStatus").Text = T("رقم المنفذ من 1 إلى 65535", "Port must be 1 to 65535");
				return;
			}
			bool arabic = ar;
			RunNet(delegate(Action<string> log)
			{
				bool flag = NetTools.Port(h, port, 4000);
				log(h + ":" + port + "  " + ((!flag) ? (arabic ? "مغلق أو محجوب ✗" : "closed or blocked ✗") : (arabic ? "مفتوح ✓" : "open ✓")));
			});
		}

		private async void LoadKeys()
		{
			F<TextBlock>("KeyStatus").Text = T("جارٍ القراءة…", "Reading…");
			string error = "";
			try
			{
				keys = await Task.Run(() => Keys.Read());
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			F<TextBlock>("KeyStatus").Text = error;
			ShowKeyRows();
		}

		private void ShowKeyRows()
		{
			F<System.Windows.Controls.Button>("ShowKeys").Content = (keysShown ? T("إخفاء المفاتيح", "Hide keys") : T("إظهار المفاتيح", "Show keys"));
			if (keys != null)
			{
				F<System.Windows.Controls.ListBox>("KeyList").ItemsSource = keys.Select((KeyRow k) => new KeyVm
				{
					Key = k.Key,
					Label = k.Label.Get(ar),
					Note = k.Note.Get(ar),
					CopyText = T("نسخ", "Copy"),
					Shown = ((k.Key == null) ? "" : (keysShown ? k.Key : "•••••-•••••-•••••-•••••-•••••"))
				}).ToList();
			}
		}

		private void BuildCommands()
		{
			bool powerShell = wanted == "pscmds";
			StackPanel list = F<StackPanel>("CmdList");
			if (!object.Equals(list.Tag, wanted))
			{
				F<ScrollViewer>("CmdScroll").ScrollToTop();
			}
			list.Tag = wanted;
			list.IsEnabled = !cmdBusy;
			list.Children.Clear();
			if (!cmdBusy && F<System.Windows.Controls.TextBox>("CmdLog").Text == "")
			{
				F<TextBlock>("CmdStatus").Text = T("ستظهر نتيجة الأمر هنا", "The command's result appears here");
			}
			foreach (CommandGroup group in powerShell ? Commands.PowerShell : Commands.Cmd)
			{
				list.Children.Add(new TextBlock
				{
					Text = group.Title.Get(ar),
					FontWeight = FontWeights.SemiBold,
					Foreground = Theme.B("Accent"),
					Margin = new Thickness(0.0, 4.0, 0.0, 8.0)
				});
				WrapPanel wrap = new WrapPanel();
				foreach (Command item in group.Items)
				{
					Command command = item;
					StackPanel text = new StackPanel { Width = 214.0 };
					text.Children.Add(new TextBlock
					{
						Text = command.Title.Get(ar) + ((command.Admin && !Admin.IsAdmin) ? T(" (مسؤول)", " (administrator)") : ""),
						FontWeight = FontWeights.SemiBold,
						TextTrimming = TextTrimming.CharacterEllipsis
					});
					text.Children.Add(new TextBlock
					{
						Text = command.Text,
						FlowDirection = System.Windows.FlowDirection.LeftToRight,
						FontFamily = new FontFamily("Consolas, Courier New"),
						FontSize = 11.5,
						Foreground = Theme.B("Muted"),
						TextTrimming = TextTrimming.CharacterEllipsis,
						Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
					});
					System.Windows.Controls.Button button = new System.Windows.Controls.Button
					{
						Content = text,
						Width = 242.0,
						Height = 58.0,
						Padding = new Thickness(12.0, 6.0, 12.0, 6.0),
						Margin = new Thickness(0.0, 0.0, 10.0, 10.0),
						HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
						Style = (Style)win.Resources["Btn"],
						ToolTip = new TextBlock
						{
							Text = command.Text,
							MaxWidth = 520.0,
							TextWrapping = TextWrapping.Wrap,
							FlowDirection = System.Windows.FlowDirection.LeftToRight
						}
					};
					AutomationProperties.SetName(button, command.Title.Get(ar));
					button.Click += delegate
					{
						RunCommand(command, powerShell);
					};
					wrap.Children.Add(button);
				}
				list.Children.Add(wrap);
			}
		}

		private async void RunCommand(Command command, bool powerShell)
		{
			if (cmdBusy)
			{
				return;
			}
			if (command.Admin && !Admin.IsAdmin)
			{
				if (Ask(T("هذا الأمر يحتاج صلاحية مسؤول. إعادة فتح IT Core كمسؤول؟", "This command needs administrator rights. Reopen IT Core as administrator?")))
				{
					RestartAsAdmin();
				}
				return;
			}
			if (command.Confirm != null && !Ask(command.Confirm.Get(ar) + "\n\n" + T("هل تريد المتابعة؟", "Continue?")))
			{
				return;
			}
			cmdBusy = true;
			F<StackPanel>("CmdList").IsEnabled = false;
			F<System.Windows.Controls.Button>("CmdStop").Visibility = Visibility.Visible;
			System.Windows.Controls.TextBox box = F<System.Windows.Controls.TextBox>("CmdLog");
			TextBlock say = F<TextBlock>("CmdStatus");
			string name = command.Title.Get(ar);
			box.Text = (powerShell ? "PS> " : "> ") + command.Text + "\r\n\r\n";
			say.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
			say.Text = T("يعمل الآن: ", "Running: ") + name;
			// Lines are gathered and shown together, so long results do not freeze the window.
			StringBuilder waiting = new StringBuilder();
			bool any = false;
			Action show = delegate
			{
				string lines;
				lock (waiting)
				{
					lines = waiting.ToString();
					waiting.Clear();
				}
				if (lines != "")
				{
					box.AppendText(lines);
					box.ScrollToEnd();
				}
			};
			Action<string> log = delegate(string line)
			{
				bool first;
				lock (waiting)
				{
					first = waiting.Length == 0;
					any = any || line.Trim() != "";
					waiting.Append(line.TrimEnd()).Append("\r\n");
				}
				if (first)
				{
					win.Dispatcher.BeginInvoke(show, DispatcherPriority.Background);
				}
			};
			int code = -1;
			try
			{
				code = await Task.Run(() => Commands.Run(powerShell, command.Text, log, delegate(Process p)
				{
					cmdProcess = p;
				}));
			}
			catch (Exception ex)
			{
				log(ex.Message);
			}
			show();
			bool stopped = code != 0 && stopAsked;
			cmdProcess = null;
			stopAsked = false;
			cmdBusy = false;
			F<StackPanel>("CmdList").IsEnabled = true;
			F<System.Windows.Controls.Button>("CmdStop").Visibility = Visibility.Collapsed;
			if (!any)
			{
				box.AppendText(T("لا توجد نتائج لعرضها.", "There is nothing to show."));
			}
			box.ScrollToHome();
			say.SetResourceReference(TextBlock.ForegroundProperty, (code == 0) ? "Accent" : "Danger");
			say.Text = ((code == 0) ? T("تم: ", "Done: ") : (stopped ? T("أُوقف: ", "Stopped: ") : T("انتهى مع خطأ، راجع النتيجة: ", "Finished with an error, see the result: "))) + name;
		}

		private void StopCommand()
		{
			Process process = cmdProcess;
			if (process == null)
			{
				return;
			}
			stopAsked = true;
			try
			{
				// The command runs under cmd.exe, so its children are stopped too.
				Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/t /f /pid " + process.Id)
				{
					UseShellExecute = false,
					CreateNoWindow = true
				});
			}
			catch (Win32Exception ex)
			{
				Tell(ex.Message);
			}
			catch (InvalidOperationException)
			{
			}
		}

		private void BuildLinks()
		{
			WrapPanel wrapPanel = F<WrapPanel>("Links");
			wrapPanel.Children.Clear();
			string[] linkDefs = LinkDefs;
			foreach (string text in linkDefs)
			{
				string[] d = text.Split('|');
				if (d[2].EndsWith(".msc") && !File.Exists(Path.Combine(Environment.SystemDirectory, d[2])))
				{
					continue;
				}
				StackPanel stackPanel = new StackPanel();
				stackPanel.Orientation = System.Windows.Controls.Orientation.Horizontal;
				stackPanel.Width = 176.0;
				StackPanel stackPanel2 = stackPanel;
				stackPanel2.Children.Add(Look.Badge(d[2], 36.0));
				stackPanel2.Children.Add(new TextBlock
				{
					Text = T(d[0], d[1]),
					Width = 128.0,
					TextWrapping = TextWrapping.Wrap,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
				});
				System.Windows.Controls.Button button = new System.Windows.Controls.Button();
				button.Content = stackPanel2;
				button.Width = 202.0;
				button.Height = 62.0;
				button.Padding = new Thickness(12.0, 6.0, 12.0, 6.0);
				button.Margin = new Thickness(0.0, 0.0, 10.0, 10.0);
				button.Style = (Style)win.Resources["Btn"];
				System.Windows.Controls.Button button2 = button;
				button2.Click += delegate
				{
					try
					{
						Process.Start(new ProcessStartInfo(d[2])
						{
							UseShellExecute = true,
							WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
						});
					}
					catch (Win32Exception ex)
					{
						if (ex.NativeErrorCode != 1223)
						{
							Tell(ex.Message);
						}
					}
				};
				AutomationProperties.SetName(button2, T(d[0], d[1]));
				wrapPanel.Children.Add(button2);
			}
		}

		[DllImport("kernel32.dll")]
		private static extern bool GlobalMemoryStatusEx([In][Out] MemStatus m);

		[DllImport("kernel32.dll")]
		private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

		private void InitTheme()
		{
			Look.PaintTitle(win);
			F<System.Windows.Controls.RadioButton>("DarkBtn").Checked += delegate
			{
				if (Theme.Light)
				{
					SwitchTheme();
				}
			};
			F<System.Windows.Controls.RadioButton>("LightBtn").Checked += delegate
			{
				if (!Theme.Light)
				{
					SwitchTheme();
				}
			};
			UniformGrid uniformGrid = F<UniformGrid>("Gauges");
			List<Gauge> list = new List<Gauge>();
			list.Add(cpuGauge);
			list.Add(ramGauge);
			list.Add(diskGauge);
			List<Gauge> list2 = list;
			if ((SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0)
			{
				list2.Add(batteryGauge);
			}
			list2.Last().Margin = new Thickness(0.0);
			foreach (Gauge item in list2)
			{
				uniformGrid.Children.Add(item);
			}
			uniformGrid.Columns = list2.Count;
			gaugeTimer.Tick += delegate
			{
				if (win.WindowState != WindowState.Minimized)
				{
					UpdateGauges();
				}
			};
			UpdateGauges();
		}

		private void SwitchTheme()
		{
			Theme.Switch();
			Theme.Apply(win.Resources);
			Look.PaintTitle(win);
			foreach (SetupVm setup in setups)
			{
				setup.StatusInk = Theme.Now(setup.StatusInk);
			}
			foreach (ConvertVm convert in converts)
			{
				convert.StatusInk = Theme.Now(convert.StatusInk);
			}
			string[] array = new string[2] { "ToolStatus", "DiskStatus" };
			foreach (string name in array)
			{
				F<TextBlock>(name).Foreground = Theme.Now(F<TextBlock>(name).Foreground);
			}
			ApplyLanguage();
			UpdateGauges();
		}

		private void ShowHeader(string id)
		{
			F<TextBlock>("PageGlyph").Text = Look.Glyph(id);
			F<TextBlock>("PageGlyph").Foreground = Look.Ink(id);
			F<Border>("PageTile").Background = Look.Tile(id);
			if (page == "PHome")
			{
				UpdateGauges();
				gaugeTimer.Start();
			}
			else
			{
				gaugeTimer.Stop();
			}
		}

		private void UpdateGauges()
		{
			long idle;
			long kernel;
			long user;
			if (GetSystemTimes(out idle, out kernel, out user))
			{
				long num = kernel + user;
				if (num > lastBusy)
				{
					cpuLoad = 100.0 * (1.0 - (double)(idle - lastIdle) / (double)(num - lastBusy));
				}
				lastIdle = idle;
				lastBusy = num;
			}
			cpuGauge.Set(T("المعالج", "Processor"), cpuLoad, Environment.ProcessorCount + T(" مسار", " threads"), cpuLoad > 90.0);
			MemStatus memStatus = new MemStatus();
			if (GlobalMemoryStatusEx(memStatus))
			{
				ramGauge.Set(T("الذاكرة", "Memory"), memStatus.Load, T("متاح ", "Free ") + Gb(memStatus.Free), memStatus.Load > 90);
			}
			try
			{
				DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
				double num2 = 100.0 - (double)driveInfo.TotalFreeSpace * 100.0 / (double)driveInfo.TotalSize;
				diskGauge.Set(T("القرص ", "Disk ") + driveInfo.Name.TrimEnd('\\'), num2, T("متاح ", "Free ") + Gb((ulong)driveInfo.TotalFreeSpace), num2 > 90.0);
			}
			catch (IOException)
			{
			}
			PowerStatus powerStatus = SystemInformation.PowerStatus;
			double num3 = powerStatus.BatteryLifePercent * 100f;
			bool flag = powerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
			batteryGauge.Set(T("البطارية", "Battery"), num3, flag ? T("موصول بالكهرباء", "Plugged in") : T("يعمل على البطارية", "On battery"), num3 < 20.0 && !flag);
		}

		private string Gb(ulong bytes)
		{
			return ((double)bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + T(" جيجا", " GB");
		}

		private bool Dialog(string text, bool question)
		{
			return Dialog(text, question, null, null);
		}

		private bool Dialog(string text, bool question, UIElement form, Func<string> check)
		{
			Window box = new Window
			{
				Owner = win,
				Title = "IT Core",
				Icon = win.Icon,
				WindowStartupLocation = WindowStartupLocation.CenterOwner,
				SizeToContent = SizeToContent.WidthAndHeight,
				ResizeMode = ResizeMode.NoResize,
				ShowInTaskbar = false,
				FlowDirection = win.FlowDirection,
				FontFamily = win.FontFamily,
				FontSize = 14.0,
				Background = Theme.B("Panel"),
				Foreground = Dark,
				UseLayoutRounding = true,
				Resources = win.Resources
			};
			Look.PaintTitle(box);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button();
			button.Content = (question ? T("نعم، تابع", "Yes, continue") : T("حسناً", "OK"));
			button.Style = (Style)win.Resources["Primary"];
			button.MinWidth = 100.0;
			button.IsDefault = !question;
			System.Windows.Controls.Button button2 = button;
			TextBlock wrong = new TextBlock
			{
				Foreground = Red,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
				Visibility = Visibility.Collapsed
			};
			button2.Click += delegate
			{
				string text2 = ((check == null) ? null : check());
				if (text2 == null)
				{
					box.DialogResult = true;
				}
				else
				{
					wrong.Text = text2;
					wrong.Visibility = Visibility.Visible;
				}
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Orientation = System.Windows.Controls.Orientation.Horizontal;
			stackPanel.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
			stackPanel.Margin = new Thickness(0.0, 22.0, 0.0, 0.0);
			StackPanel stackPanel2 = stackPanel;
			if (question)
			{
				System.Windows.Controls.Button no = new System.Windows.Controls.Button
				{
					Content = T("إلغاء", "Cancel"),
					Style = (Style)win.Resources["Btn"],
					MinWidth = 100.0,
					IsCancel = true,
					IsDefault = true,
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
				};
				stackPanel2.Children.Add(no);
				box.Loaded += delegate
				{
					no.Focus();
				};
			}
			else
			{
				button2.IsCancel = true;
			}
			stackPanel2.Children.Add(button2);
			DockPanel dockPanel = new DockPanel();
			FrameworkElement frameworkElement = (FrameworkElement)Look.Badge(question ? "hang" : "msinfo32.exe", 42.0);
			frameworkElement.VerticalAlignment = VerticalAlignment.Top;
			dockPanel.Children.Add(frameworkElement);
			dockPanel.Children.Add(new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(16.0, 2.0, 0.0, 0.0),
				LineHeight = 23.0
			});
			StackPanel stackPanel3 = new StackPanel();
			stackPanel3.Margin = new Thickness(24.0, 22.0, 24.0, 20.0);
			stackPanel3.Width = 440.0;
			StackPanel stackPanel4 = stackPanel3;
			stackPanel4.Children.Add(dockPanel);
			if (form != null)
			{
				stackPanel4.Children.Add(form);
			}
			stackPanel4.Children.Add(wrong);
			stackPanel4.Children.Add(stackPanel2);
			box.Content = stackPanel4;
			return box.ShowDialog() == true;
		}

		private void InitDisks()
		{
			F<System.Windows.Controls.Button>("DiskRefresh").Click += delegate
			{
				LoadDisks(null);
			};
			bdeTimer.Tick += delegate
			{
				WatchBde();
			};
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if (diskBusy)
				{
					e.Cancel = true;
					Tell(T("هناك تعديل على القرص يعمل الآن. انتظر حتى ينتهي حفاظاً على بياناتك.", "A disk change is in progress. Wait for it to finish to keep your data safe."));
				}
			};
		}

		private static string Gig(long bytes)
		{
			if (!((double)bytes >= 1073741824000.0))
			{
				if (!((double)bytes >= 1073741824.0))
				{
					return (bytes / 1048576).ToString(CultureInfo.InvariantCulture) + " MB";
				}
				return ((double)bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
			}
			return ((double)bytes / 1073741824.0 / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " TB";
		}

		private static string Ltr(string s)
		{
			return "\u200e" + s + "\u200e";
		}

		private string KindName(Part p)
		{
			switch (p.Kind)
			{
			case PartKind.Free:
				return T("مساحة غير مستخدمة", "Unallocated");
			case PartKind.Windows:
				return T("قسم ويندوز", "Windows");
			case PartKind.Efi:
				return T("الإقلاع", "Boot (EFI)");
			case PartKind.Reserved:
				return T("محجوز", "Reserved");
			case PartKind.Recovery:
				return T("الاسترداد", "Recovery");
			case PartKind.Data:
				return T("قسم بيانات", "Data");
			default:
				return T("نوع آخر", "Other");
			}
		}

		private static Color KindColor(PartKind k)
		{
			switch (k)
			{
			case PartKind.Free:
				return Theme.Of("Grip");
			case PartKind.Windows:
				return Look.Hue("Windows");
			case PartKind.Data:
				return Look.Hue("Overview");
			case PartKind.Recovery:
				return Look.Hue("Storage");
			default:
				return Look.Hue("Processor");
			}
		}

		private async void LoadDisks(string message)
		{
			if (diskLoading)
			{
				return;
			}
			diskLoading = true;
			Part keep = picked;
			string error = null;
			try
			{
				disks = await Task.Run(() => Disks.List());
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			diskLoading = false;
			picked = null;
			if (disks != null)
			{
				List<Part> source = disks.SelectMany((DiskInfo d) => d.Parts).ToList();
				if (keep != null)
				{
					picked = source.FirstOrDefault((Part p) => p.Disk.UniqueId == keep.Disk.UniqueId && p.Offset == keep.Offset);
				}
				picked = picked ?? source.FirstOrDefault((Part p) => p.Kind == PartKind.Data) ?? source.FirstOrDefault((Part p) => p.Kind == PartKind.Windows);
			}
			if (error != null)
			{
				DiskSay(error, Red);
			}
			else if (message != null)
			{
				DiskSay(message, Green);
			}
			ShowBde();
			DrawDisks();
		}

		private void DiskSay(string text, Brush ink)
		{
			TextBlock textBlock = F<TextBlock>("DiskStatus");
			textBlock.Text = text;
			textBlock.Foreground = ink;
		}

		private void DrawDisks()
		{
			StackPanel stackPanel = F<StackPanel>("DiskList");
			stackPanel.Children.Clear();
			foreach (DiskInfo item in disks ?? new List<DiskInfo>())
			{
				DockPanel dockPanel = new DockPanel();
				dockPanel.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
				DockPanel dockPanel2 = dockPanel;
				FrameworkElement frameworkElement = (FrameworkElement)Look.Badge("disks", 36.0);
				frameworkElement.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
				dockPanel2.Children.Add(frameworkElement);
				if (item.Style == 0 || item.Offline)
				{
					DiskInfo disk = item;
					System.Windows.Controls.Button element = DiskButton(item.Offline ? T("تشغيل القرص", "Bring online") : T("تهيئة القرص الجديد", "Initialise new disk"), delegate
					{
						PrepareDisk(disk);
					}, false);
					DockPanel.SetDock(element, Dock.Right);
					dockPanel2.Children.Add(element);
				}
				StackPanel stackPanel2 = new StackPanel();
				stackPanel2.Children.Add(new TextBlock
				{
					Text = T("القرص ", "Disk ") + item.Number,
					FontWeight = FontWeights.SemiBold
				});
				stackPanel2.Children.Add(new TextBlock
				{
					Text = string.Join("  ·  ", new string[4]
					{
						item.Name,
						Gig(item.Size),
						item.Bus,
						(item.Style == 2) ? "GPT" : ((item.Style == 1) ? "MBR" : "")
					}.Where((string x) => x != "")),
					Foreground = (Brush)win.Resources["Muted"],
					FontSize = 12.5,
					FlowDirection = System.Windows.FlowDirection.LeftToRight,
					HorizontalAlignment = System.Windows.HorizontalAlignment.Left
				});
				dockPanel2.Children.Add(stackPanel2);
				Grid grid = new Grid();
				grid.Height = 74.0;
				Grid grid2 = grid;
				for (int num = 0; num < item.Parts.Count; num++)
				{
					Part part = item.Parts[num];
					grid2.ColumnDefinitions.Add(new ColumnDefinition
					{
						Width = new GridLength(Math.Max(1.0, (double)part.Size / (double)item.Size * 100.0), GridUnitType.Star),
						MinWidth = 86.0
					});
					System.Windows.Controls.Button element2 = Segment(part);
					Grid.SetColumn(element2, num);
					grid2.Children.Add(element2);
				}
				StackPanel stackPanel3 = new StackPanel();
				stackPanel3.Children.Add(dockPanel2);
				if (item.Parts.Count > 0)
				{
					stackPanel3.Children.Add(grid2);
				}
				stackPanel.Children.Add(new Border
				{
					Style = (Style)win.Resources["Card"],
					Padding = new Thickness(18.0, 14.0, 18.0, 16.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
					Child = stackPanel3
				});
			}
			DrawActions();
		}

		private System.Windows.Controls.Button Segment(Part p)
		{
			Color color = KindColor(p.Kind);
			bool flag = p == picked;
			string text = ((p.Letter != "") ? (p.Letter + ":" + ((p.Label != "") ? ("  " + p.Label) : "")) : KindName(p));
			StackPanel stackPanel = new StackPanel();
			stackPanel.VerticalAlignment = VerticalAlignment.Center;
			stackPanel.Margin = new Thickness(9.0, 0.0, 6.0, 0.0);
			StackPanel stackPanel2 = stackPanel;
			stackPanel2.Children.Add(new TextBlock
			{
				Text = text,
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			stackPanel2.Children.Add(new TextBlock
			{
				Text = Gig(p.Size),
				FontSize = 12.0,
				Foreground = (Brush)win.Resources["Muted"],
				FlowDirection = System.Windows.FlowDirection.LeftToRight,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Left
			});
			Grid grid = new Grid();
			if (p.Free >= 0 && p.Size > 0)
			{
				double num = Math.Max(0.0, Math.Min(1.0, 1.0 - (double)p.Free / (double)p.Size));
				Grid grid2 = new Grid();
				grid2.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(num, GridUnitType.Star)
				});
				grid2.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0 - num, GridUnitType.Star)
				});
				grid2.Children.Add(new Border
				{
					Background = new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B)),
					CornerRadius = new CornerRadius(5.0)
				});
				grid.Children.Add(grid2);
			}
			grid.Children.Add(stackPanel2);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button();
			button.Content = grid;
			button.Style = (Style)win.Resources["Segment"];
			button.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
			button.IsEnabled = !diskBusy;
			button.ToolTip = text + "  " + Gig(p.Size);
			button.Background = new SolidColorBrush(Color.FromArgb((byte)((p.Kind == PartKind.Free) ? 14 : 34), color.R, color.G, color.B));
			button.BorderBrush = new SolidColorBrush(flag ? color : Color.FromArgb(110, color.R, color.G, color.B));
			button.BorderThickness = new Thickness(flag ? 2.5 : 1.0);
			System.Windows.Controls.Button button2 = button;
			AutomationProperties.SetName(button2, text + " " + Gig(p.Size));
			button2.Click += delegate
			{
				picked = p;
				DrawDisks();
			};
			return button2;
		}

		private System.Windows.Controls.Button DiskButton(string text, Action run, bool danger)
		{
			System.Windows.Controls.Button button = new System.Windows.Controls.Button();
			button.Content = text;
			button.Style = (Style)win.Resources["Btn"];
			button.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
			button.IsEnabled = !diskBusy;
			System.Windows.Controls.Button button2 = button;
			if (danger)
			{
				button2.Foreground = Red;
			}
			button2.Click += delegate
			{
				run();
			};
			return button2;
		}

		private void DrawActions()
		{
			TextBlock textBlock = F<TextBlock>("PartInfo");
			WrapPanel wrapPanel = F<WrapPanel>("PartActions");
			wrapPanel.Children.Clear();
			Part p = picked;
			if (p == null)
			{
				textBlock.Text = T("اختر قسماً من الأعلى.", "Pick a partition above.");
				return;
			}
			textBlock.Text = KindName(p) + ((p.Letter != "") ? ("  " + Ltr(p.Letter + ":" + ((p.Label != "") ? (" " + p.Label) : ""))) : "") + T("، الحجم ", ", size ") + Ltr(Gig(p.Size)) + ((p.Free >= 0) ? (T("، الفارغ ", ", free ") + Ltr(Gig(p.Free))) : "") + ((p.FileSystem != "") ? (T("، ", ", ") + Ltr(p.FileSystem)) : "");
			F<TextBlock>("PartNote").Text = ((p.Kind == PartKind.Windows) ? T("قسم ويندوز محمي: يمكنك تقسيمه أو توسيعه، ولا يمكن حذفه أو مسحه.", "The Windows partition is protected: you can split or extend it, not delete or format it.") : (p.Protected ? T("هذا القسم يحتاجه ويندوز للإقلاع أو الاسترداد، لذلك لا يمكن تعديله من هنا.", "Windows needs this partition to start or recover, so it cannot be changed here.") : ((p.Disk.HasExtended && p.Kind == PartKind.Free) ? T("هذا القرص بنظام MBR موسّع. استخدم «إدارة الأقراص» من ويندوز لهذه المساحة.", "This MBR disk has an extended partition. Use Windows Disk Management for this space.") : "")));
			string bdeNote = BdeNote(p);
			if (bdeNote != "")
			{
				F<TextBlock>("PartNote").Text = (F<TextBlock>("PartNote").Text + "\n" + bdeNote).Trim();
			}
			if (p.Disk.Offline || p.Disk.ReadOnly)
			{
				return;
			}
			bool crypting = p.Crypt == Bde.Encrypting || p.Crypt == Bde.Decrypting;
			bool flag = (p.Kind == PartKind.Windows || p.Kind == PartKind.Data) && p.FileSystem == "NTFS";
			if (p.Kind == PartKind.Free)
			{
				if (!p.Disk.HasExtended)
				{
					wrapPanel.Children.Add(DiskButton(T("إنشاء قسم جديد", "Create partition"), delegate
					{
						CreatePart(p);
					}, false));
				}
				return;
			}
			if (flag && !crypting && !p.Disk.HasExtended)
			{
				wrapPanel.Children.Add(DiskButton(T("تقسيم إلى قسمين", "Split in two"), delegate
				{
					SplitPart(p);
				}, false));
			}
			if (flag && !crypting && Disks.GapAfter(p) != null)
			{
				wrapPanel.Children.Add(DiskButton(T("توسيع القسم", "Extend"), delegate
				{
					ExtendPart(p);
				}, false));
			}
			Part taker = Disks.Giver(p) != null ? p : Disks.Taker(p);
			AddMove(wrapPanel, p, Disks.Giver(p));
			AddMove(wrapPanel, Disks.Taker(p), p);
			if (taker == null && p.Kind == PartKind.Windows && p.Disk.Parts.Any((Part x) => x.Kind == PartKind.Data && x.Offset > p.Offset))
			{
				F<TextBlock>("PartNote").Text += "\n" + T("لا يمكن نقل مساحة إلى هذا القسم الآن: القسم الذي بعده مباشرة ليس قسم بيانات NTFS له حرف.", "Space cannot be moved here now: the partition right after it is not an NTFS data partition with a letter.");
			}
			if (p.Letter != "" && p.Crypt != Bde.Decrypting && (p.Kind == PartKind.Windows || p.Kind == PartKind.Data))
			{
				wrapPanel.Children.Add(DiskButton(T("إلغاء BitLocker", "Turn off BitLocker"), delegate
				{
					TurnOffBde(p);
				}, false));
			}
			if (p.FileSystem != "" && (p.Kind == PartKind.Windows || p.Kind == PartKind.Data))
			{
				wrapPanel.Children.Add(DiskButton(T("تغيير الاسم", "Rename"), delegate
				{
					RenamePart(p);
				}, false));
			}
			if (p.Protected)
			{
				return;
			}
			if (p.Kind == PartKind.Data)
			{
				wrapPanel.Children.Add(DiskButton(T("تغيير الحرف", "Change letter"), delegate
				{
					LetterPart(p);
				}, false));
				wrapPanel.Children.Add(DiskButton(T("فورمات", "Format"), delegate
				{
					FormatPart(p);
				}, true));
			}
			wrapPanel.Children.Add(DiskButton(T("حذف القسم", "Delete"), delegate
			{
				DeletePart(p);
			}, true));
		}

		private void AddMove(WrapPanel panel, Part first, Part second)
		{
			if (first == null || second == null || new Part[2] { first, second }.Any((Part x) => x.Crypt == Bde.Encrypting || x.Crypt == Bde.Decrypting))
			{
				return;
			}
			panel.Children.Add(DiskButton(T("نقل مساحة من ", "Move space from ") + Ltr(second.Letter + ":") + T(" إلى ", " to ") + Ltr(first.Letter + ":"), delegate
			{
				MoveSpace(first, second);
			}, true));
		}

		private void MoveSpace(Part first, Part second)
		{
			if (!DiskAdmin())
			{
				return;
			}
			string from = Ltr(second.Letter + ":");
			string to = Ltr(first.Letter + ":");
			long total = Mover.Total(first, second);
			long unused = total - second.Size;
			bool canKeep = first.Free >= Mover.RoomToCopy(second);
			string backup = first.Letter + ":\\ITCore_" + second.Letter + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
			string limit = Math.Round((double)total / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture);
			long start = ((unused >= 1073741824) ? unused : (total / 4));
			Form form = NewForm();
			System.Windows.Controls.TextBox sizeBox = form.Add(T("كم جيجابايت تنقل إلى ", "How many GB to move to ") + to + T("؟ (", "? (") + limit + T(" = دمج القسم كاملاً)", " = merge all of it)"), Field(Math.Round((double)start / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture), true));
			System.Windows.Controls.ComboBox files = form.Add(T("ملفات ", "Files on ") + from, Choice(canKeep ? new string[2]
			{
				T("الاحتفاظ بها (تُنسخ ثم تعود)", "Keep them (copied, then put back)"),
				T("مسحها نهائياً", "Erase them")
			} : new string[1] { T("مسحها نهائياً", "Erase them") }));
			files.FlowDirection = win.FlowDirection;
			System.Windows.Controls.TextBox box = form.Add(T("للتأكيد اكتب ", "To confirm, type ") + second.Letter, Field("", true));
			long take = 0L;
			bool keep = false;
			string text = T("سيُحذف القسم ", "This partition is deleted and made again, smaller: ") + Describe(second) + T("\nثم يُنشأ من جديد بالحجم المتبقي، وتُضاف المساحة إلى ", "\nIts space is added to ") + to + ".\n\n" + (canKeep ? (T("عند الاحتفاظ بالملفات تُنسخ أولاً إلى ", "When kept, files are first copied to ") + Ltr(backup) + T("، ولا يُحذف القسم إلا بعد نجاح النسخ.", ", and nothing is deleted unless that copy succeeds.")) : (T("لا توجد مساحة كافية في ", "There is not enough room on ") + to + T(" لحفظ الملفات مؤقتاً. انسخها إلى قرص خارجي قبل المتابعة.", " to hold the files. Copy them to an external drive before you continue."))) + " " + T("أغلق البرامج التي تستخدم ", "Close programs that use ") + from + T("، وأبقِ الجهاز موصولاً بالكهرباء.", " and keep the computer plugged in.") + ((second.Crypt == Bde.On) ? ("\n" + T("القسم الجديد لن يكون مشفراً بـ BitLocker.", "The new partition will not be encrypted by BitLocker.")) : "");
			if (!Dialog(text, true, form.Panel, delegate
			{
				long? got = ReadSize(sizeBox.Text, total);
				if (!got.HasValue)
				{
					return T("اكتب حجماً بين 0.1 و ", "Enter a size between 0.1 and ") + limit;
				}
				keep = canKeep && files.SelectedIndex == 0;
				take = ((total - got.Value < Mover.Smallest) ? total : got.Value);
				if (keep && take != total && total - take < Mover.RoomToReturn(second))
				{
					return T("المتبقي لا يكفي لملفات ", "What is left cannot hold the files on ") + from + T(". أقصى حجم مع الاحتفاظ بها: ", ". The most you can move and keep them: ") + Ltr(Gig(Math.Max(0L, total - Mover.RoomToReturn(second)))) + T("، أو اكتب الحجم الكامل للدمج.", ", or enter the full size to merge.");
				}
				return string.Equals(box.Text.Trim().TrimEnd(':'), second.Letter, StringComparison.OrdinalIgnoreCase) ? null : (T("اكتب ", "Type ") + second.Letter + T(" للمتابعة", " to continue"));
			}))
			{
				return;
			}
			string done = T("تم نقل المساحة إلى ", "Space moved to ") + to + "." + ((!keep) ? "" : (" " + ((take == total) ? T("ملفات القسم المدموج موجودة في ", "The merged partition's files are in ") : T("تأكد من ملفاتك ثم احذف النسخة الاحتياطية: ", "Check your files, then delete the backup: ")) + Ltr(backup)));
			Mover mover = new Mover(first, second, take, keep, backup);
			mover.Say = delegate(int step, int percent)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					if (diskBusy)
					{
						DiskSay(MoveStep(step) + ((percent < 0) ? "" : (" " + Ltr(percent + "%"))), Green);
					}
				});
			};
			RunDisk(T("جارٍ التجهيز…", "Getting ready…"), done, delegate(out string e)
			{
				bool ok = mover.Run(out e);
				if (!ok && !mover.Erased)
				{
					e = Friendly(e) + "\n" + T("لم يُحذف أي شيء من ", "Nothing was deleted from ") + from + ((keep) ? (T("، ويمكنك حذف النسخة الناقصة إن وُجدت: ", ". You can delete the partial copy if there is one: ") + Ltr(backup)) : "");
				}
				else if (!ok)
				{
					e = Friendly(e) + ((keep) ? ("\n" + T("ملفاتك محفوظة كاملة في ", "All your files are safe in ") + Ltr(backup)) : "");
				}
				return ok;
			});
		}

		private string MoveStep(int step)
		{
			switch (step)
			{
			case 1:
				return T("1/5 نسخ الملفات والتحقق منها…", "1/5 Copying and checking the files…");
			case 2:
				return T("2/5 حذف القسم القديم…", "2/5 Deleting the old partition…");
			case 3:
				return T("3/5 توسيع القسم…", "3/5 Extending the partition…");
			case 4:
				return T("4/5 إنشاء القسم من جديد…", "4/5 Making the partition again…");
			default:
				return T("5/5 إعادة الملفات والتحقق منها…", "5/5 Putting the files back and checking them…");
			}
		}

		private string BdeNote(Part p)
		{
			switch (p.Crypt)
			{
			case Bde.Locked:
				return T("مقفل بـ BitLocker. افتحه أولاً من «هذا الكمبيوتر» بكلمة المرور أو مفتاح الاسترداد.", "Locked by BitLocker. Unlock it first in This PC with its password or recovery key.");
			case Bde.On:
			case Bde.EncryptPaused:
				return T("مشفّر بـ BitLocker. إذا لم يقبل التقسيم فاضغط «إلغاء BitLocker» وانتظر حتى يكتمل.", "Encrypted by BitLocker. If it will not split, press Turn off BitLocker and wait for it to finish.");
			case Bde.Encrypting:
				return T("يجري تشفيره بـ BitLocker الآن.", "BitLocker is encrypting it now.");
			case Bde.Decrypting:
				return T("يجري فك تشفيره. يمكنك تقسيمه بعد أن يصل المتبقي إلى 0%.", "It is being decrypted. You can split it once the remaining part reaches 0%.");
			case Bde.DecryptPaused:
				return T("فك التشفير متوقف مؤقتاً. اضغط «إلغاء BitLocker» لإكماله.", "Decryption is paused. Press Turn off BitLocker to continue it.");
			default:
				return "";
			}
		}

		private void TurnOffBde(Part p)
		{
			if (!DiskAdmin())
			{
				return;
			}
			if (p.Crypt == Bde.Locked)
			{
				Tell(BdeNote(p));
				return;
			}
			if (p.Crypt == Bde.Off)
			{
				DiskSay(T("لا يوجد BitLocker على ", "BitLocker is already off on ") + Ltr(p.Letter + ":") + T("، وهو جاهز للتقسيم.", ". It is ready to split."), Green);
				return;
			}
			if (!Ask(T("سيتم إلغاء BitLocker وفك تشفير ", "BitLocker will be turned off and this drive decrypted: ") + Describe(p) + "\n\n" + T("ملفاتك لا تُحذف، لكنها لن تبقى محمية بالتشفير. قد يأخذ ذلك من دقائق إلى ساعات حسب حجم القرص. أبقِ الجهاز موصولاً بالكهرباء.", "Your files stay, but are no longer protected by encryption. It can take minutes to hours depending on the drive. Keep the computer plugged in.")))
			{
				return;
			}
			RunDisk(T("جارٍ إلغاء BitLocker…", "Turning off BitLocker…"), T("تم إرسال أمر إلغاء BitLocker.", "BitLocker is being turned off."), delegate(out string e)
			{
				return Bde.TurnOff(p, out e);
			});
		}

		private List<Part> Decrypting()
		{
			return (disks ?? new List<DiskInfo>()).SelectMany((DiskInfo d) => d.Parts).Where((Part p) => p.Crypt == Bde.Decrypting).ToList();
		}

		private void ShowBde()
		{
			List<Part> list = Decrypting();
			F<StackPanel>("BdePanel").Visibility = ((list.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
			if (list.Count == 0)
			{
				bdeTimer.Stop();
				return;
			}
			F<TextBlock>("BdeText").Text = T("جارٍ فك تشفير BitLocker، المتبقي: ", "Decrypting BitLocker, remaining: ") + string.Join("  ", list.Select((Part p) => Ltr(p.Letter + ": " + p.CryptLeft + "%"))) + "\n" + T("يمكنك إغلاق البرنامج، سيكمل ويندوز العمل في الخلفية.", "You can close IT Core; Windows carries on in the background.");
			F<System.Windows.Controls.ProgressBar>("BdeBar").Value = 100.0 - list.Average((Part p) => p.CryptLeft);
			bdeTimer.Start();
		}

		private async void WatchBde()
		{
			List<Part> list = Decrypting();
			if (bdeReading || diskBusy || diskLoading || list.Count == 0)
			{
				return;
			}
			bdeReading = true;
			List<Part> now = list.Select((Part p) => new Part { Letter = p.Letter }).ToList();
			try
			{
				await Task.Run(delegate
				{
					Bde.Fill(now);
				});
			}
			catch (Exception)
			{
			}
			bdeReading = false;
			if (diskBusy || diskLoading)
			{
				return;
			}
			string done = null;
			bool changed = false;
			for (int i = 0; i < list.Count; i++)
			{
				list[i].CryptLeft = now[i].CryptLeft;
				if (now[i].Crypt == Bde.Decrypting)
				{
					continue;
				}
				changed = true;
				if (now[i].Crypt == Bde.Off)
				{
					done = T("اكتمل إلغاء BitLocker. أصبح جاهزاً للتقسيم: ", "BitLocker is off. Ready to split: ") + Ltr(list[i].Letter + ":");
				}
			}
			if (changed)
			{
				LoadDisks(done);
			}
			else
			{
				ShowBde();
			}
		}

		private bool DiskAdmin()
		{
			if (Admin.IsAdmin)
			{
				return true;
			}
			if (Ask(T("تعديل الأقراص يحتاج صلاحية مسؤول. إعادة فتح IT Core كمسؤول؟", "Changing disks needs administrator rights. Reopen IT Core as administrator?")))
			{
				RestartAsAdmin();
			}
			return false;
		}

		private Form NewForm()
		{
			return new Form((Brush)win.Resources["Muted"]);
		}

		private System.Windows.Controls.TextBox Field(string text, bool ltr)
		{
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox();
			textBox.Text = text;
			textBox.Padding = new Thickness(8.0, 7.0, 8.0, 7.0);
			textBox.BorderBrush = Theme.B("Edge");
			textBox.BorderThickness = new Thickness(1.0);
			System.Windows.Controls.TextBox textBox2 = textBox;
			if (ltr)
			{
				textBox2.FlowDirection = System.Windows.FlowDirection.LeftToRight;
			}
			return textBox2;
		}

		private System.Windows.Controls.ComboBox Choice(IEnumerable<string> items)
		{
			System.Windows.Controls.ComboBox comboBox = new System.Windows.Controls.ComboBox();
			comboBox.FlowDirection = System.Windows.FlowDirection.LeftToRight;
			System.Windows.Controls.ComboBox comboBox2 = comboBox;
			foreach (string item in items)
			{
				comboBox2.Items.Add(item);
			}
			comboBox2.SelectedIndex = 0;
			return comboBox2;
		}

		private static long? ReadSize(string text, long max)
		{
			text = new string((from c in text.Trim()
				select (c < '٠' || c > '٩') ? ((c != ',' && c != '٫') ? c : '.') : ((char)(c - 1632 + 48))).ToArray());
			double result;
			if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result) || result < 0.1)
			{
				return null;
			}
			if (result * 1073741824.0 > (double)max)
			{
				if (!(result <= Math.Round((double)max / 1073741824.0, 1) + 0.001))
				{
					return null;
				}
				return max;
			}
			return (long)(result * 1073741824.0);
		}

		private string BadLabel(string label, string fs)
		{
			int num = ((fs == "NTFS") ? 32 : 11);
			if (label.Length <= num)
			{
				return null;
			}
			return T("الاسم طويل، الحد ", "Name too long, limit ") + num;
		}

		private bool AskNew(string intro, long max, long start, out long size, out string letter, out string label, out string fs)
		{
			Form form = NewForm();
			string limit = Math.Round((double)max / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture);
			System.Windows.Controls.TextBox sizeBox = form.Add(T("حجم القسم الجديد بالجيجابايت (الحد الأقصى ", "New partition size in GB (maximum ") + limit + ")", Field(Math.Round((double)start / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture), true));
			System.Windows.Controls.TextBox nameBox = form.Add(T("اسم القسم", "Name"), Field(T("بيانات", "Data"), false));
			List<string> list = Disks.FreeLetters();
			System.Windows.Controls.ComboBox comboBox = form.Add(T("الحرف", "Letter"), Choice((list.Count > 0) ? list : new List<string> { "-" }));
			System.Windows.Controls.ComboBox fsBox = form.Add(T("نظام الملفات (NTFS لويندوز، exFAT للفلاش)", "File system (NTFS for Windows, exFAT for USB sticks)"), Choice(new string[2] { "NTFS", "exFAT" }));
			long? got = null;
			bool result = Dialog(intro, true, form.Panel, delegate
			{
				got = ReadSize(sizeBox.Text, max);
				return got.HasValue ? BadLabel(nameBox.Text.Trim(), (string)fsBox.SelectedItem) : (T("اكتب حجماً بين 0.1 و ", "Enter a size between 0.1 and ") + limit);
			});
			size = got ?? 0;
			letter = ((string)comboBox.SelectedItem).Trim('-');
			label = nameBox.Text.Trim();
			fs = (string)fsBox.SelectedItem;
			return result;
		}

		private bool AskErase(string text, Part p, Form form)
		{
			string word = ((p.Letter != "") ? p.Letter : "DELETE");
			System.Windows.Controls.TextBox box = form.Add(T("للتأكيد اكتب ", "To confirm, type ") + word, Field("", true));
			return Dialog(text, true, form.Panel, () => (!string.Equals(box.Text.Trim().TrimEnd(':'), word, StringComparison.OrdinalIgnoreCase)) ? (T("اكتب ", "Type ") + word + T(" للمتابعة", " to continue")) : null);
		}

		private string Describe(Part p)
		{
			return Ltr(((p.Letter != "") ? (p.Letter + ": ") : "") + p.Label) + " " + Ltr("(" + Gig(p.Size) + ")") + T(" على القرص ", " on disk ") + Ltr(p.Disk.Number + " - " + p.Disk.Name) + ((p.Free >= 0) ? ("\n" + T("المساحة المستخدمة فيه: ", "Used space on it: ") + Ltr(Gig(p.Size - p.Free))) : "");
		}

		private async void RunDisk(string doing, string done, DiskWork work)
		{
			if (diskBusy)
			{
				return;
			}
			SetDiskBusy(true);
			DiskSay(doing, Green);
			string error = "";
			bool ok = false;
			try
			{
				ok = await Task.Run(delegate
				{
					string error2;
					bool result = work(out error2);
					error = error2;
					return result;
				});
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			SetDiskBusy(false);
			if (ok)
			{
				LoadDisks(done);
				return;
			}
			DiskSay(T("لم تكتمل العملية: ", "The operation did not finish: ") + Friendly(error), Red);
			LoadDisks(null);
		}

		private void SetDiskBusy(bool on)
		{
			diskBusy = on;
			F<System.Windows.Controls.Button>("DiskRefresh").IsEnabled = !on;
			F<StackPanel>("DiskList").IsEnabled = !on;
			F<WrapPanel>("PartActions").IsEnabled = !on;
		}

		private string Friendly(string e)
		{
			if (e.Contains("DISK_CHANGED"))
			{
				return T("تغيّر القرص منذ آخر قراءة، فلم أنفذ شيئاً. راجع الأقسام وحاول من جديد.", "The disk changed since it was read, so nothing was done. Check the layout and try again.");
			}
			if (e.StartsWith("MOVE_ROOM"))
			{
				return T("لا توجد مساحة كافية لحفظ الملفات مؤقتاً.", "There is not enough room to hold the files.");
			}
			if (e.StartsWith("MOVE_LINK "))
			{
				return T("يوجد في القسم رابط مجلد لا يمكن نقله بأمان: ", "The partition has a folder link that cannot be moved safely: ") + Ltr(e.Substring(10));
			}
			if (e.StartsWith("MOVE_COPY "))
			{
				return T("تعذر نسخ كل الملفات، قد يكون بعضها مستخدماً الآن. ", "Not every file could be copied; some may be in use. ") + e.Substring(10);
			}
			if (e.StartsWith("MOVE_GROW"))
			{
				return T("لم يسمح ويندوز بتوسيع القسم.", "Windows did not allow the partition to grow.");
			}
			if (e.Contains("BDE_LOCKED"))
			{
				return T("القرص مقفل بـ BitLocker. افتحه أولاً بكلمة المرور أو مفتاح الاسترداد.", "The drive is locked by BitLocker. Unlock it first with its password or recovery key.");
			}
			if (e.Contains("PROTECTED"))
			{
				return T("هذا القسم محمي لأنه خاص بويندوز.", "This partition is protected because Windows needs it.");
			}
			if (e.Contains("VOLUME_MISSING"))
			{
				return T("أُنشئ القسم لكن ويندوز لم يجهزه بعد. اضغط تحديث ثم فورمات.", "The partition was made but Windows has not readied it. Press Refresh, then Format.");
			}
			return e;
		}

		private async void WithLimits(Part p, Action<long, long> next)
		{
			if (diskBusy || !DiskAdmin())
			{
				return;
			}
			SetDiskBusy(true);
			DiskSay(T("جارٍ حساب المساحة المتاحة…", "Working out the available space…"), Green);
			long min = 0L;
			long max = 0L;
			string error = "";
			bool ok = false;
			try
			{
				ok = await Task.Run(() => Disks.Limits(p, out min, out max, out error));
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			SetDiskBusy(false);
			if (!ok)
			{
				DiskSay(Friendly(error), Red);
				return;
			}
			DiskSay("", Green);
			next(min, max);
		}

		private void SplitPart(Part p)
		{
			WithLimits(p, delegate(long min, long max)
			{
				long num = ((p.Kind == PartKind.Windows) ? Math.Max(10737418240L, p.Size / 10) : 0);
				long num2 = p.Size - Math.Max(min, p.Size - Math.Max(0L, p.Free) + num);
				long size;
				string letter;
				string label;
				string fs;
				if ((double)num2 < 107374182.4)
				{
					Tell(T("لا توجد مساحة كافية لتقسيم هذا القسم. احذف بعض الملفات أولاً.", "There is not enough free space to split this partition. Remove some files first."));
				}
				else if (AskNew(T("تقسيم ", "Split ") + Describe(p) + "\n\n" + T("ملفاتك الحالية تبقى كما هي، ويُنشأ قسم جديد من المساحة الفارغة. خذ نسخة احتياطية من الملفات المهمة، ووصّل اللابتوب بالكهرباء.", "Your files stay as they are and a new partition is made from the free space. Back up important files and plug the laptop in."), num2, num2 / 2, out size, out letter, out label, out fs))
				{
					RunDisk(T("جارٍ التقسيم… لا تطفئ الجهاز.", "Splitting… do not turn the computer off."), T("تم إنشاء القسم الجديد.", "The new partition is ready."), delegate(out string e)
					{
						return Disks.Split(p, size, letter, label, fs, out e);
					});
				}
			});
		}

		private void CreatePart(Part gap)
		{
			long size;
			string letter;
			string label;
			string fs;
			if (DiskAdmin() && AskNew(T("إنشاء قسم في المساحة غير المستخدمة على القرص ", "Create a partition in the unallocated space on disk ") + gap.Disk.Number, gap.Size, gap.Size, out size, out letter, out label, out fs))
			{
				RunDisk(T("جارٍ الإنشاء…", "Creating…"), T("تم إنشاء القسم.", "The partition is ready."), delegate(out string e)
				{
					return Disks.Create(gap, size, letter, label, fs, out e);
				});
			}
		}

		private void ExtendPart(Part p)
		{
			WithLimits(p, delegate(long min, long max)
			{
				long room = max - p.Size;
				if ((double)room < 107374182.4)
				{
					Tell(T("لا توجد مساحة ملاصقة يمكن إضافتها.", "There is no adjacent space to add."));
				}
				else
				{
					Form form = NewForm();
					string limit = Math.Round((double)room / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture);
					System.Windows.Controls.TextBox box = form.Add(T("المساحة المضافة بالجيجابايت (الحد الأقصى ", "Space to add in GB (maximum ") + limit + ")", Field(limit, true));
					long? add = null;
					if (Dialog(T("توسيع ", "Extend ") + Describe(p) + "\n\n" + T("ملفاتك تبقى كما هي.", "Your files stay as they are."), true, form.Panel, delegate
					{
						long? num = (add = ReadSize(box.Text, room));
						return num.HasValue ? null : (T("اكتب حجماً بين 0.1 و ", "Enter a size between 0.1 and ") + limit);
					}))
					{
						RunDisk(T("جارٍ التوسيع… لا تطفئ الجهاز.", "Extending… do not turn the computer off."), T("تم توسيع القسم.", "The partition was extended."), delegate(out string e)
						{
							return Disks.Resize(p, p.Size + add.Value, out e);
						});
					}
				}
			});
		}

		private void RenamePart(Part p)
		{
			if (!DiskAdmin())
			{
				return;
			}
			Form form = NewForm();
			System.Windows.Controls.TextBox box = form.Add(T("الاسم الجديد", "New name"), Field(p.Label, false));
			if (Dialog(T("تغيير اسم ", "Rename ") + Describe(p), true, form.Panel, () => BadLabel(box.Text.Trim(), p.FileSystem)))
			{
				string name = box.Text.Trim();
				RunDisk(T("جارٍ التغيير…", "Renaming…"), T("تم تغيير الاسم.", "Renamed."), delegate(out string e)
				{
					return Disks.Rename(p, name, out e);
				});
			}
		}

		private void LetterPart(Part p)
		{
			if (!DiskAdmin())
			{
				return;
			}
			List<string> list = Disks.FreeLetters();
			if (list.Count == 0)
			{
				return;
			}
			Form form = NewForm();
			System.Windows.Controls.ComboBox comboBox = form.Add(T("الحرف الجديد", "New letter"), Choice(list));
			if (Dialog(T("تغيير حرف ", "Change the letter of ") + Describe(p) + "\n\n" + T("البرامج المثبتة على هذا القسم والاختصارات التي تشير إليه قد تتوقف عن العمل.", "Programs installed on it and shortcuts pointing to it may stop working."), true, form.Panel, null))
			{
				string letter = (string)comboBox.SelectedItem;
				RunDisk(T("جارٍ التغيير…", "Changing…"), T("تم تغيير الحرف.", "Letter changed."), delegate(out string e)
				{
					return Disks.SetLetter(p, letter, out e);
				});
			}
		}

		private void FormatPart(Part p)
		{
			if (!DiskAdmin())
			{
				return;
			}
			Form form = NewForm();
			System.Windows.Controls.TextBox textBox = form.Add(T("اسم القسم", "Name"), Field(p.Label, false));
			System.Windows.Controls.ComboBox comboBox = form.Add(T("نظام الملفات", "File system"), Choice(new string[2] { "NTFS", "exFAT" }));
			if (!AskErase(T("سيتم مسح كل الملفات في ", "Every file will be erased from ") + Describe(p) + "\n\n" + T("لا يمكن التراجع عن ذلك.", "This cannot be undone."), p, form))
			{
				return;
			}
			string label = textBox.Text.Trim();
			string fs = (string)comboBox.SelectedItem;
			if (BadLabel(label, fs) != null)
			{
				Tell(BadLabel(label, fs));
				return;
			}
			RunDisk(T("جارٍ الفورمات…", "Formatting…"), T("تم الفورمات.", "Formatted."), delegate(out string e)
			{
				return Disks.Format(p, label, fs, out e);
			});
		}

		private void DeletePart(Part p)
		{
			if (DiskAdmin() && AskErase(T("سيتم حذف القسم وكل ملفاته: ", "The partition and all its files will be deleted: ") + Describe(p) + "\n\n" + T("لا يمكن التراجع عن ذلك.", "This cannot be undone."), p, NewForm()))
			{
				RunDisk(T("جارٍ الحذف…", "Deleting…"), T("تم حذف القسم. مساحته الآن غير مستخدمة.", "Deleted. Its space is now unallocated."), delegate(out string e)
				{
					return Disks.Delete(p, out e);
				});
			}
		}

		private void PrepareDisk(DiskInfo d)
		{
			if (!DiskAdmin())
			{
				return;
			}
			string text = T("القرص ", "Disk ") + Ltr(d.Number + " - " + d.Name + " (" + Gig(d.Size) + ")");
			if (d.Offline)
			{
				if (Ask(T("تشغيل ", "Bring online: ") + text + T("؟", "?")))
				{
					RunDisk(T("جارٍ التشغيل…", "Working…"), T("القرص يعمل الآن.", "The disk is online."), delegate(out string e)
					{
						return Disks.Online(d, out e);
					});
				}
			}
			else if (Ask(text + "\n\n" + T("ويندوز لا يجد جدول أقسام على هذا القرص. تابع فقط إذا كان جديداً أو فارغاً، فإن كانت عليه ملفات سابقة فستصعب استعادتها.", "Windows finds no partition table on this disk. Continue only if it is new or empty; older files on it would become hard to recover.")))
			{
				RunDisk(T("جارٍ التهيئة…", "Initialising…"), T("القرص جاهز. أنشئ قسماً عليه الآن.", "The disk is ready. Create a partition on it now."), delegate(out string e)
				{
					return Disks.Initialize(d, out e);
				});
			}
		}

		private void DrawHome()
		{
			DrawHealth();
			DrawTiles();
			DrawFacts();
		}

		private void Open(string id)
		{
			nav.SelectedItem = nav.Items.OfType<NavVm>().First((NavVm n) => n.Id == id);
		}

		private void OpenSection(string id)
		{
			wantedSection = id;
			search.Text = "";
			sections.SelectedItem = sections.Items.OfType<NavVm>().FirstOrDefault((NavVm n) => n.Id == id) ?? sections.SelectedItem;
			Open("info");
		}

		private string Alerts(int n)
		{
			if (!ar)
			{
				if (n != 1)
				{
					return n + " things need attention";
				}
				return "1 thing needs attention";
			}
			if (n != 1)
			{
				if (n != 2)
				{
					if (n > 10)
					{
						return n + " تنبيهاً يحتاج انتباهك";
					}
					return n + " تنبيهات تحتاج انتباهك";
				}
				return "تنبيهان يحتاجان انتباهك";
			}
			return "تنبيه واحد يحتاج انتباهك";
		}

		private void DrawHealth()
		{
			Section section = data.FirstOrDefault((Section x) => x.Title.En == "Health check");
			List<Item> list = ((section == null) ? null : section.Items.Where((Item i) => i.Warn).ToList());
			string text;
			string text2;
			string text3;
			Brush brush;
			if (loading)
			{
				text = T("جارٍ فحص الجهاز…", "Checking the computer…");
				text2 = "";
				text3 = "\ue895";
				brush = Green;
			}
			else if (list == null)
			{
				text = T("لم يكتمل فحص الجهاز", "The check did not finish");
				text2 = loadError ?? "";
				text3 = "\ue7ba";
				brush = Amber;
			}
			else if (list.Count == 0)
			{
				text = T("الجهاز سليم", "The computer is healthy");
				text2 = T("لا توجد تنبيهات", "No warnings");
				text3 = "\ue73e";
				brush = Look.Ink("Battery");
			}
			else
			{
				text = Alerts(list.Count);
				text2 = string.Join(T("، ", ", "), list.Select((Item i) => i.Label.Get(ar)));
				text3 = "\ue7ba";
				brush = Amber;
			}
			DockPanel dockPanel = new DockPanel();
			dockPanel.Margin = new Thickness(18.0, 13.0, 18.0, 13.0);
			DockPanel dockPanel2 = dockPanel;
			Color color = ((SolidColorBrush)brush).Color;
			dockPanel2.Children.Add(new Border
			{
				Width = 40.0,
				Height = 40.0,
				CornerRadius = new CornerRadius(10.0),
				Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
				Background = new SolidColorBrush(Color.FromArgb(46, color.R, color.G, color.B)),
				Child = new TextBlock
				{
					Text = text3,
					FontFamily = Look.Glyphs,
					FontSize = 20.0,
					Foreground = brush,
					HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			});
			if (list != null)
			{
				TextBlock textBlock = new TextBlock();
				textBlock.Text = T("عرض الفحص", "View check");
				textBlock.Foreground = Green;
				textBlock.FontWeight = FontWeights.SemiBold;
				textBlock.VerticalAlignment = VerticalAlignment.Center;
				textBlock.Margin = new Thickness(14.0, 0.0, 0.0, 0.0);
				TextBlock element = textBlock;
				DockPanel.SetDock(element, Dock.Right);
				dockPanel2.Children.Add(element);
			}
			StackPanel stackPanel = new StackPanel();
			stackPanel.VerticalAlignment = VerticalAlignment.Center;
			StackPanel stackPanel2 = stackPanel;
			stackPanel2.Children.Add(new TextBlock
			{
				Text = text,
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold
			});
			if (text2 != "")
			{
				stackPanel2.Children.Add(new TextBlock
				{
					Text = text2,
					FontSize = 12.5,
					Foreground = Theme.B("Muted"),
					TextTrimming = TextTrimming.CharacterEllipsis
				});
			}
			dockPanel2.Children.Add(stackPanel2);
			System.Windows.Controls.Button button = F<System.Windows.Controls.Button>("HealthBtn");
			button.Content = dockPanel2;
			bool isHitTestVisible = (button.Focusable = list != null);
			button.IsHitTestVisible = isHitTestVisible;
			AutomationProperties.SetName(button, text + ((text2 == "") ? "" : (": " + text2)));
		}

		private void DrawTiles()
		{
			UniformGrid uniformGrid = F<UniformGrid>("Tiles");
			uniformGrid.Children.Clear();
			AddTile(uniformGrid, "install", T("تثبيت البرامج", "Install"), delegate
			{
				Open("install");
			}, true);
			AddTile(uniformGrid, "hang", T("فك التعليق", "Unfreeze"), delegate
			{
				Open("hang");
			}, true);
			AddTile(uniformGrid, "tools", T("صيانة", "Repair"), delegate
			{
				Open("tools");
			}, true);
			AddTile(uniformGrid, "disks", T("الأقراص", "Disks"), delegate
			{
				Open("disks");
			}, true);
			AddTile(uniformGrid, "convert", T("تحويل الصيغ", "Convert"), delegate
			{
				Open("convert");
			}, true);
			AddTile(uniformGrid, "nettest", T("الشبكة", "Network"), delegate
			{
				Open("nettest");
			}, true);
			AddTile(uniformGrid, "keys", T("المفاتيح", "Keys"), delegate
			{
				Open("keys");
			}, true);
			AddTile(uniformGrid, "copy", T("نسخ الكل", "Copy all"), CopyAll, !loading);
			AddTile(uniformGrid, "save", T("حفظ كنص", "Save text"), Save, !loading);
		}

		private void AddTile(System.Windows.Controls.Panel panel, string id, string text, Action run, bool ready)
		{
			StackPanel stackPanel = new StackPanel();
			stackPanel.Margin = new Thickness(4.0, 15.0, 4.0, 13.0);
			StackPanel stackPanel2 = stackPanel;
			FrameworkElement frameworkElement = (FrameworkElement)Look.Badge(id, 46.0);
			frameworkElement.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
			stackPanel2.Children.Add(frameworkElement);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = text,
				Margin = new Thickness(0.0, 9.0, 0.0, 0.0),
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap
			});
			System.Windows.Controls.Button button = new System.Windows.Controls.Button();
			button.Content = stackPanel2;
			button.Style = (Style)win.Resources["Segment"];
			button.Background = Theme.B("Panel");
			button.BorderBrush = Theme.B("Line");
			button.BorderThickness = new Thickness(1.0);
			button.Margin = new Thickness((panel.Children.Count != 0) ? 5 : 0, 0.0, (panel.Children.Count != 8) ? 5 : 0, 0.0);
			button.IsEnabled = ready;
			System.Windows.Controls.Button button2 = button;
			AutomationProperties.SetName(button2, text);
			button2.Click += delegate
			{
				run();
			};
			panel.Children.Add(button2);
		}

		private void DrawFacts()
		{
			UniformGrid uniformGrid = F<UniformGrid>("Facts");
			uniformGrid.Children.Clear();
			Section section = data.FirstOrDefault((Section x) => x.Title.En == "Overview");
			F<FrameworkElement>("FactsCard").Visibility = ((section == null) ? Visibility.Collapsed : Visibility.Visible);
			if (section == null)
			{
				return;
			}
			foreach (Item item in section.Items.Where((Item x) => !x.IsGroup && !x.Private).Take(10))
			{
				DockPanel dockPanel = new DockPanel();
				dockPanel.Margin = new Thickness(0.0, 5.0, 24.0, 5.0);
				DockPanel dockPanel2 = dockPanel;
				dockPanel2.Children.Add(new TextBlock
				{
					Text = item.Label.Get(ar),
					Width = 118.0,
					Foreground = Theme.B("Muted"),
					TextTrimming = TextTrimming.CharacterEllipsis
				});
				string text = item.Value.Get(ar);
				dockPanel2.Children.Add(new TextBlock
				{
					Text = text,
					ToolTip = text,
					TextTrimming = TextTrimming.CharacterEllipsis,
					HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
					FlowDirection = new RowVm
					{
						Value = text
					}.Flow
				});
				uniformGrid.Children.Add(dockPanel2);
			}
		}

		private void InitConvert()
		{
			F<System.Windows.Controls.ListBox>("Converts").ItemsSource = converts;
			converts.CollectionChanged += delegate
			{
				ConvertsChanged();
			};
			F<System.Windows.Controls.Button>("ConvertAdd").Click += delegate
			{
				Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
				{
					Multiselect = true
				};
				if (openFileDialog.ShowDialog(win) == true)
				{
					AddConverts(openFileDialog.FileNames);
				}
			};
			F<System.Windows.Controls.Button>("ConvertTo").Click += delegate
			{
				if (convertFolder != null)
				{
					convertFolder = null;
				}
				else
				{
					convertFolder = AskFolder(T("اختر مجلد حفظ الملفات المحوّلة", "Choose where converted files are saved"));
				}
				ConvertsChanged();
			};
			F<System.Windows.Controls.Button>("ConvertClear").Click += delegate
			{
				converts.Clear();
				F<TextBlock>("ConvertStatus").Text = "";
			};
			F<System.Windows.Controls.Button>("ConvertBtn").Click += delegate
			{
				ConvertAll();
			};
			F<System.Windows.Controls.Button>("ConvertStop").Click += delegate
			{
				stopConvert = true;
				F<System.Windows.Controls.Button>("ConvertStop").IsEnabled = false;
			};
			F<System.Windows.Controls.Button>("ConvertShow").Click += delegate
			{
				if (lastMade != null)
				{
					Process.Start("explorer.exe", "/select,\"" + lastMade + "\"");
				}
			};
			F<System.Windows.Controls.ListBox>("Converts").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)delegate(object o, RoutedEventArgs e)
			{
				System.Windows.Controls.Button button = e.OriginalSource as System.Windows.Controls.Button;
				ConvertVm convertVm = ((button == null) ? null : (button.Tag as ConvertVm));
				if (convertVm != null && !converting)
				{
					converts.Remove(convertVm);
				}
			});
			FrameworkElement frameworkElement = F<FrameworkElement>("PConvert");
			frameworkElement.DragOver += delegate(object o, System.Windows.DragEventArgs e)
			{
				e.Effects = ((!converting && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None);
				e.Handled = true;
			};
			frameworkElement.Drop += delegate(object o, System.Windows.DragEventArgs e)
			{
				string[] array = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
				if (array != null && !converting)
				{
					AddConverts(array);
				}
			};
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if (converting)
				{
					e.Cancel = true;
					Tell(T("هناك ملف يُحوّل الآن. اضغط «إيقاف بعد الملف الحالي» ثم أغلق البرنامج.", "A file is being converted. Press Stop after this one, then close the program."));
				}
			};
		}

		private void AddConverts(IEnumerable<string> files)
		{
			foreach (string f in files.Where(File.Exists))
			{
				ObservableCollection<ConvertVm> source = converts;
				Func<ConvertVm, bool> predicate = (ConvertVm c) => string.Equals(c.Path, f, StringComparison.OrdinalIgnoreCase);
				if (source.Any(predicate))
				{
					continue;
				}
				ConvertVm vm = new ConvertVm
				{
					Path = f,
					Kind = Converter.Kind(f),
					Targets = Converter.Targets(f)
				};
				ConvertVm convertVm = converts.LastOrDefault((ConvertVm c) => c.Kind == vm.Kind && c.Target != null);
				vm.Target = ((convertVm != null && vm.Targets.Contains(convertVm.Target)) ? convertVm.Target : vm.Targets.FirstOrDefault());
				DescribeConvert(vm);
				vm.PropertyChanged += delegate(object o, PropertyChangedEventArgs e)
				{
					if (e.PropertyName == "Target")
					{
						MatchTargets(vm);
					}
				};
				converts.Add(vm);
			}
		}

		private void DescribeConvert(ConvertVm c)
		{
			c.RemoveTip = T("إزالة من القائمة", "Remove from list");
			if (c.Done)
			{
				c.Status = T("تم: ", "Done: ") + Ltr(c.Made);
			}
			else if (!converting)
			{
				c.Status = "";
			}
			if (c.Targets.Count == 0 && c.Kind != FileKind.Unknown)
			{
				c.KindText = T("يحتاج تثبيت مايكروسوفت أوفيس", "Needs Microsoft Office installed");
				return;
			}
			switch (c.Kind)
			{
			case FileKind.Image:
				c.KindText = T("صورة", "Picture");
				break;
			case FileKind.Word:
				c.KindText = T("مستند", "Document");
				break;
			case FileKind.Pdf:
				c.KindText = "PDF";
				break;
			case FileKind.Excel:
				c.KindText = T("جدول", "Spreadsheet");
				break;
			case FileKind.Slides:
				c.KindText = T("عرض تقديمي", "Presentation");
				break;
			case FileKind.Video:
				c.KindText = T("فيديو", "Video");
				break;
			case FileKind.Audio:
				c.KindText = T("صوت", "Audio");
				break;
			case FileKind.Archive:
				c.KindText = T("ملف مضغوط", "Archive");
				break;
			default:
				c.KindText = T("هذا النوع غير مدعوم", "This type is not supported");
				break;
			}
		}

		private void MatchTargets(ConvertVm from)
		{
			from.Status = "";
			if (matching || F<System.Windows.Controls.CheckBox>("ConvertSame").IsChecked != true)
			{
				return;
			}
			matching = true;
			foreach (ConvertVm item in converts.Where((ConvertVm x) => x != from && x.Kind == from.Kind && x.Targets.Contains(from.Target)))
			{
				item.Target = from.Target;
			}
			matching = false;
		}

		private void ConvertsChanged()
		{
			bool flag = converts.Count > 0;
			F<TextBlock>("ConvertEmpty").Visibility = (flag ? Visibility.Hidden : Visibility.Visible);
			System.Windows.Controls.Button button = F<System.Windows.Controls.Button>("ConvertAdd");
			System.Windows.Controls.Button button2 = F<System.Windows.Controls.Button>("ConvertTo");
			bool flag2 = (F<System.Windows.Controls.ListBox>("Converts").IsEnabled = !converting);
			bool isEnabled = (button2.IsEnabled = flag2);
			button.IsEnabled = isEnabled;
			F<System.Windows.Controls.Button>("ConvertClear").IsEnabled = flag && !converting;
			F<System.Windows.Controls.Button>("ConvertBtn").IsEnabled = !converting && converts.Any((ConvertVm c) => c.Targets.Count > 0);
			F<System.Windows.Controls.Button>("ConvertStop").Visibility = ((!converting) ? Visibility.Collapsed : Visibility.Visible);
			F<System.Windows.Controls.Button>("ConvertShow").Visibility = ((lastMade == null || converting) ? Visibility.Collapsed : Visibility.Visible);
			F<System.Windows.Controls.Button>("ConvertTo").Content = ((convertFolder == null) ? T("تغيير مكان الحفظ", "Change save location") : T("الحفظ بجانب الأصل", "Save beside originals"));
			F<TextBlock>("ConvertWhere").Text = T("الحفظ في: ", "Saving to: ") + ((convertFolder == null) ? T("نفس مجلد الملف الأصلي", "the original file's folder") : Ltr(convertFolder));
		}

		private async void ConvertAll()
		{
			List<ConvertVm> todo = converts.Where((ConvertVm convertVm) => convertVm.Target != null && !convertVm.Done).ToList();
			TextBlock say = F<TextBlock>("ConvertStatus");
			if (todo.Count == 0)
			{
				say.Text = T("كل الملفات محوّلة. غيّر الصيغة أو أضف ملفات.", "Everything is converted. Change a format or add files.");
				return;
			}
			converting = true;
			stopConvert = false;
			lastMade = null;
			F<System.Windows.Controls.Button>("ConvertStop").IsEnabled = true;
			ConvertsChanged();
			foreach (ConvertVm item in todo)
			{
				item.Status = T("في الانتظار", "Waiting");
				item.StatusInk = Dark;
			}
			int good = 0;
			int n = 0;
			foreach (ConvertVm c in todo)
			{
				if (stopConvert)
				{
					c.Status = T("لم يُحوّل", "Skipped");
					continue;
				}
				object[] array = new object[4]
				{
					T("جارٍ التحويل ", "Converting "),
					null,
					null,
					null
				};
				int num;
				n = (num = n + 1);
				array[1] = num;
				array[2] = T(" من ", " of ");
				array[3] = todo.Count;
				say.Text = string.Concat(array);
				c.Status = ((c.Kind == FileKind.Pdf && c.Target != "png" && c.Target != "jpg") ? T("ستظهر رسالة من وورد، اضغط «موافق»", "Word will show a message: press OK") : T("جارٍ التحويل…", "Converting…"));
				c.StatusInk = Green;
				string path = c.Path;
				string target = c.Target;
				string folder = convertFolder ?? Path.GetDirectoryName(path);
				ConvertVm row = c;
				bool active = true;
				Action<int> progress = delegate(int p)
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						if (active)
						{
							row.Status = p + "%";
						}
					});
				};
				try
				{
					lastMade = await Task.Run(() => Converter.Run(path, target, folder, progress));
					c.Made = Path.GetFileName(lastMade);
					c.Status = T("تم: ", "Done: ") + Ltr(c.Made);
					c.StatusInk = Green;
					c.Done = true;
					good++;
				}
				catch (ConvertException ex)
				{
					c.Status = ex.Text.Get(ar);
					c.StatusInk = Red;
				}
				catch (UnauthorizedAccessException)
				{
					c.Status = T("لا توجد صلاحية للحفظ في هذا المجلد", "No permission to save in this folder");
					c.StatusInk = Red;
				}
				catch (Exception ex3)
				{
					c.Status = ex3.GetBaseException().Message;
					c.StatusInk = Red;
				}
				active = false;
			}
			converting = false;
			ConvertsChanged();
			say.Text = T("انتهى: نجح ", "Finished: ") + good + T(" من ", " of ") + todo.Count + T("", " converted");
		}
	}
}
