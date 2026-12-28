using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("IT Core Agent")]
[assembly: AssemblyProduct("IT Core")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace DeviceInfo
{
	// The small program for users' computers. It sits among the hidden icons, shows the IP address, takes
	// requests to enter and shows messages from IT Core. It has none of IT Core's tools.
	public static class Agent
	{
		[DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();

		[STAThread]
		public static void Main(string[] args)
		{
			// Without this Windows would report a smaller screen than the real one, and the picture would be cut.
			SetProcessDPIAware();
			bool first;
			using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\ITCoreAgentShow", out first))
			{
				if (!first)
				{
					// Already running: let that one show itself.
					show.Set();
					return;
				}
				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(false);
				Application.Run(new Tray(show, args.Contains(Tray.Quiet)));
			}
		}
	}

	public class Tray : ApplicationContext
	{
		// Given when Windows itself starts the program, so it says nothing every morning.
		public const string Quiet = "--quiet";

		private const string Settings = "Software\\IT Core Agent";

		private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

		private const string RunName = "IT Core Agent";

		private static readonly Color Back = Color.FromArgb(21, 32, 56);

		private static readonly Color Muted = Color.FromArgb(160, 174, 200);

		private static readonly Color Bright = Color.FromArgb(56, 217, 245);

		private readonly Control ui = new Control();

		private readonly NotifyIcon icon = new NotifyIcon();

		private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

		private readonly List<string> engineers = new List<string>();

		private RemoteHost host;

		private bool arabic = true;

		private string lastText;

		private string lastFrom;

		private DateTime lastTime;

		private Form panel;

		private Form bar;

		private RemoteRequest visitor;

		private bool leaving;

		public Tray(EventWaitHandle show, bool quiet)
		{
			ui.CreateControl();
			IntPtr made = ui.Handle;
			ReadSettings();
			using (Stream picture = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
			{
				icon.Icon = new Icon(picture, SystemInformation.SmallIconSize);
			}
			icon.MouseClick += delegate(object o, MouseEventArgs e)
			{
				if (e.Button == MouseButtons.Left)
				{
					ShowPanel();
				}
			};
			BuildMenu();
			DrawTip();
			icon.Visible = true;
			timer.Interval = 10000;
			timer.Tick += delegate
			{
				KeepIcon();
				DrawTip();
			};
			timer.Start();
			StartHost();
			if (!quiet)
			{
				Post(SayRunning);
			}
			new Thread((ThreadStart)delegate
			{
				while (show.WaitOne() && !leaving)
				{
					Post(SayRunning);
				}
			})
			{
				IsBackground = true
			}.Start();
		}

		private string T(string ar, string en)
		{
			return arabic ? ar : en;
		}

		// Everything from the network arrives on other threads.
		private void Post(Action work)
		{
			try
			{
				ui.BeginInvoke(work);
			}
			catch (InvalidOperationException)
			{
				// The program is closing.
			}
		}

		// ---- Settings ----

		private void ReadSettings()
		{
			try
			{
				string file = Path.ChangeExtension(Application.ExecutablePath, ".txt");
				if (File.Exists(file))
				{
					foreach (string line in File.ReadAllLines(file))
					{
						string[] pair = line.Split(new char[1] { '=' }, 2);
						if (pair.Length != 2 || line.TrimStart().StartsWith("#"))
						{
							continue;
						}
						string name = pair[0].Trim().ToLowerInvariant();
						if (name == "engineer")
						{
							engineers.AddRange(Call.Split(pair[1]).Select((IPAddress a) => a.ToString()));
						}
						else if (name == "language")
						{
							arabic = pair[1].Trim().ToLowerInvariant() != "en";
						}
					}
				}
			}
			catch (Exception)
			{
				// Works without the file too.
			}
			try
			{
				using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Settings))
				{
					string language = key.GetValue("Language") as string;
					if (language != null)
					{
						arabic = language != "en";
					}
					// Starts with Windows from the first time on, until the user turns it off.
					if (key.GetValue("Ready") == null)
					{
						key.SetValue("Ready", 1);
						Autostart = true;
					}
					else if (Autostart)
					{
						// The file may have been moved.
						Autostart = true;
					}
				}
			}
			catch (Exception)
			{
			}
		}

		private bool Autostart
		{
			get
			{
				using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
				{
					return key != null && key.GetValue(RunName) != null;
				}
			}
			set
			{
				using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
				{
					if (value)
					{
						key.SetValue(RunName, "\"" + Application.ExecutablePath + "\" " + Quiet);
					}
					else
					{
						key.DeleteValue(RunName, false);
					}
				}
			}
		}

		// ---- Icon ----

		private string Address
		{
			get
			{
				List<string> own = Remote.Addresses();
				return (own.Count == 0) ? T("لا توجد شبكة", "No network") : string.Join("  ", own);
			}
		}

		private void DrawTip()
		{
			string tip = "IT Core - " + Address;
			icon.Text = (tip.Length > 63) ? tip.Substring(0, 63) : tip;
		}

		private void SayRunning()
		{
			Alert.Say(T("برنامج IT Core Agent يعمل الآن", "IT Core Agent is running"), T("أيقونته بجانب الساعة، داخل السهم ^ (الأيقونات المخفية).", "Its icon is next to the clock, behind the ^ arrow (hidden icons).") + "\n" + T("رقم IP لهذا الجهاز: ", "This computer's IP address: ") + Address, arabic);
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct IconId
		{
			public int Size;

			public IntPtr Window;

			public int Id;

			public Guid Guid;
		}

		[DllImport("shell32.dll")]
		private static extern int Shell_NotifyIconGetRect(ref IconId id, out Rectangle place);

		private int tries;

		// Windows may be too busy to take the icon, just after it starts above all, and then nobody tries again.
		private void KeepIcon()
		{
			if (tries >= 6)
			{
				return;
			}
			try
			{
				BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
				NativeWindow window = (NativeWindow)typeof(NotifyIcon).GetField("window", hidden).GetValue(icon);
				IconId id = new IconId { Size = Marshal.SizeOf(typeof(IconId)), Window = window.Handle, Id = (int)typeof(NotifyIcon).GetField("id", hidden).GetValue(icon) };
				Rectangle place;
				if (Shell_NotifyIconGetRect(ref id, out place) >= 0)
				{
					return;
				}
			}
			catch (Exception)
			{
				// Cannot tell, so try once more all the same.
			}
			tries++;
			icon.Visible = false;
			icon.Visible = true;
		}

		private void BuildMenu()
		{
			ContextMenuStrip menu = new ContextMenuStrip { RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No, Font = new Font("Segoe UI", 10f) };
			menu.Items.Add(T("عرض رقم IP", "Show the IP address"), null, delegate
			{
				ShowPanel();
			});
			ToolStripItem last = menu.Items.Add(T("آخر تنبيه", "Last notice"), null, delegate
			{
				Alert.Show(lastText, lastFrom, lastTime, arabic);
			});
			menu.Items.Add(new ToolStripSeparator());
			ToolStripMenuItem start = new ToolStripMenuItem(T("التشغيل مع ويندوز", "Start with Windows"));
			start.Click += delegate
			{
				try
				{
					Autostart = !Autostart;
				}
				catch (Exception ex)
				{
					MessageBox.Show(ex.Message, "IT Core");
				}
			};
			menu.Items.Add(start);
			menu.Items.Add(T("English", "العربية"), null, delegate
			{
				arabic = !arabic;
				try
				{
					using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Settings))
					{
						key.SetValue("Language", arabic ? "ar" : "en");
					}
				}
				catch (Exception)
				{
				}
				// Not while the old menu is still closing.
				Post(BuildMenu);
				DrawTip();
			});
			menu.Items.Add(new ToolStripSeparator());
			menu.Items.Add(T("خروج", "Exit"), null, delegate
			{
				Leave();
			});
			menu.Opening += delegate
			{
				last.Enabled = lastText != null;
				start.Checked = Autostart;
			};
			ContextMenuStrip old = icon.ContextMenuStrip;
			icon.ContextMenuStrip = menu;
			if (old != null)
			{
				old.Dispose();
			}
		}

		private void Leave()
		{
			leaving = true;
			timer.Stop();
			icon.Visible = false;
			if (host != null)
			{
				host.Stop();
			}
			Remote.Firewall(false, "");
			ExitThread();
		}

		// A plain window in the same colours, with its parts one under another.
		private Form NewForm(out TableLayoutPanel body, out float scale)
		{
			Form form = new Form { Text = "IT Core", Icon = icon.Icon, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Back, TopMost = true, RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = arabic };
			scale = Alert.Scale(form);
			body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill, Padding = new Padding((int)(20f * scale)) };
			form.Controls.Add(body);
			// Windows centres it before it has grown to fit its words.
			form.Shown += delegate
			{
				Rectangle area = Screen.PrimaryScreen.WorkingArea;
				form.Location = new Point(area.X + (area.Width - form.Width) / 2, area.Y + (area.Height - form.Height) / 2);
			};
			return form;
		}

		private void ShowPanel()
		{
			if (panel != null)
			{
				panel.Close();
			}
			TableLayoutPanel body;
			float scale;
			Form form = NewForm(out body, out scale);
			panel = form;
			int width = (int)(340f * scale);
			string address = Address;
			body.Controls.Add(Alert.Line(T("رقم IP لهذا الجهاز، أعطه للمهندس", "This computer's IP address, for the engineer"), 10.5f, false, Muted, width, scale));
			Label number = Alert.Line(address, 22f, true, Bright, width, scale);
			number.RightToLeft = Alert.Arabic(address) ? RightToLeft.Yes : RightToLeft.No;
			body.Controls.Add(number);
			body.Controls.Add(Alert.Line(T("اسم الجهاز: ", "Computer name: ") + Environment.MachineName, 10.5f, false, Color.White, width, scale));
			body.Controls.Add(Alert.Line((visitor != null) ? (T("متصل بجهازك الآن: ", "Connected to this computer: ") + visitor.Name) : T("جاهز لاستقبال طلب الدخول والتنبيهات.", "Ready for requests to enter and notices."), 10.5f, false, Color.White, width, scale));
			FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
			Button copy = Alert.Push(T("نسخ الرقم", "Copy"), true, scale);
			copy.Click += delegate
			{
				try
				{
					Clipboard.SetText(address);
					copy.Text = T("تم النسخ ✓", "Copied ✓");
				}
				catch (ExternalException)
				{
					// Another program holds the clipboard; press again.
				}
			};
			Button close = Alert.Push(T("إغلاق", "Close"), false, scale);
			close.Click += delegate
			{
				form.Close();
			};
			row.Controls.Add(copy);
			row.Controls.Add(close);
			body.Controls.Add(row);
			form.CancelButton = close;
			form.FormClosed += delegate
			{
				if (panel == form)
				{
					panel = null;
				}
				form.Dispose();
			};
			form.Show();
			form.Activate();
		}

		// ---- Requests and notices ----

		private RemoteHost NewHost()
		{
			RemoteHost h = new RemoteHost { Engineer = string.Join(",", engineers) };
			h.Asked = delegate(RemoteRequest r)
			{
				Post(delegate
				{
					AskVisitor(r);
				});
			};
			h.Started = delegate(RemoteRequest r)
			{
				Post(delegate
				{
					visitor = r;
					ShowBar();
				});
			};
			h.Ended = delegate
			{
				Post(delegate
				{
					visitor = null;
					if (bar != null)
					{
						Form old = bar;
						bar = null;
						old.Close();
					}
				});
			};
			h.ClipText = delegate(string text)
			{
				Post(delegate
				{
					try
					{
						Clipboard.SetText(text);
					}
					catch (Exception)
					{
						// Another program holds the clipboard; the helper can send again.
					}
				});
			};
			h.Allowed = (string address) => engineers.Count == 0 || engineers.Contains(address);
			h.Noticed = delegate(string name, string address, string text)
			{
				Post(delegate
				{
					lastText = text;
					lastFrom = name + " (" + address + ")";
					lastTime = DateTime.Now;
					Alert.Show(lastText, lastFrom, lastTime, arabic);
				});
			};
			return h;
		}

		private void StartHost()
		{
			host = NewHost();
			bool listen = Admin.IsAdmin;
			try
			{
				host.Start(IPAddress.Any, Remote.Port, Remote.CallPort, listen);
			}
			catch (SocketException)
			{
				// IT Core itself listens on this computer. Calling out needs no listening.
				listen = false;
				host = NewHost();
				host.Start(IPAddress.Any, Remote.Port, Remote.CallPort, false);
			}
			if (listen)
			{
				ThreadPool.QueueUserWorkItem(delegate
				{
					Remote.Firewall(true, "");
				});
			}
		}

		private void AskVisitor(RemoteRequest request)
		{
			TableLayoutPanel body;
			float scale;
			Form form = NewForm(out body, out scale);
			int width = (int)(420f * scale);
			body.Controls.Add(Alert.Line(T("طلب دخول إلى جهازك", "A request to enter your computer"), 14f, true, Color.White, width, scale));
			body.Controls.Add(Alert.Line(T("الجهاز الطالب: ", "From: ") + request.Name + "\n" + T("العنوان: ", "Address: ") + request.Address, 10.5f, false, Color.White, width, scale));
			body.Controls.Add(Alert.Line(T("إذا وافقت سيرى شاشتك ويتحكم بالماوس ولوحة المفاتيح بالكامل. تستطيع إنهاء الاتصال في أي وقت.", "If you agree, they see your screen and fully control the mouse and keyboard. You can end it at any time."), 10.5f, false, Color.White, width, scale));
			body.Controls.Add(Alert.Line(T("وافق فقط إذا كنت تعرف هذا المهندس وتنتظر دخوله الآن.", "Agree only if you know this engineer and expect them now."), 10.5f, true, Color.FromArgb(247, 185, 85), width, scale));
			Label left = Alert.Line("", 10f, false, Muted, width, scale);
			body.Controls.Add(left);
			FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
			Button no = Alert.Push(T("رفض", "Refuse"), false, scale);
			Button yes = Alert.Push(T("موافق على الدخول", "Agree"), true, scale);
			yes.Enabled = false;
			row.Controls.Add(no);
			row.Controls.Add(yes);
			body.Controls.Add(row);
			int seconds = Remote.AnswerSeconds;
			Action show = delegate
			{
				left.Text = T("ينتهي الطلب بعد ", "The request ends in ") + seconds + T(" ثانية", " s");
			};
			show();
			System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
			clock.Tick += delegate
			{
				seconds--;
				show();
				// Off for a moment, so a click meant for something else is not taken as a yes.
				yes.Enabled = true;
			};
			clock.Start();
			no.Click += delegate
			{
				form.Close();
			};
			yes.Click += delegate
			{
				request.Answer = true;
				form.Close();
			};
			form.CancelButton = no;
			form.FormClosed += delegate
			{
				clock.Dispose();
				if (!request.Answer.HasValue)
				{
					request.Answer = false;
				}
				form.Dispose();
			};
			request.Over = delegate
			{
				Post(delegate
				{
					if (!form.IsDisposed)
					{
						form.Close();
					}
				});
			};
			form.Show();
			form.Activate();
			no.Select();
		}

		// Always in sight while somebody is in, with the way to end it.
		private void ShowBar()
		{
			Form form = new BarForm { RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = arabic };
			float scale = Alert.Scale(form);
			FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Fill, Padding = new Padding((int)(12f * scale), (int)(6f * scale), (int)(12f * scale), (int)(6f * scale)) };
			row.Controls.Add(new Label { Text = "● " + T("يتحكم بجهازك الآن: ", "Controlling this computer: ") + visitor.Name, UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.White, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) });
			Button end = Alert.Push(T("إنهاء الاتصال", "End now"), false, scale);
			end.Click += delegate
			{
				host.Drop();
			};
			row.Controls.Add(end);
			form.Controls.Add(row);
			form.Shown += delegate
			{
				Rectangle area = Screen.PrimaryScreen.Bounds;
				form.Location = new Point(area.X + (area.Width - form.Width) / 2, area.Y);
			};
			form.FormClosing += delegate
			{
				// Closing the bar must not leave a visit that nobody sees.
				if (bar == form)
				{
					host.Drop();
				}
			};
			form.FormClosed += delegate
			{
				form.Dispose();
			};
			bar = form;
			form.Show();
		}
	}

	public class BarForm : Form
	{
		protected override bool ShowWithoutActivation
		{
			get
			{
				return true;
			}
		}

		protected override CreateParams CreateParams
		{
			get
			{
				CreateParams p = base.CreateParams;
				p.ExStyle |= 0x8 | 0x80;
				return p;
			}
		}

		public BarForm()
		{
			Text = "IT Core";
			FormBorderStyle = FormBorderStyle.None;
			StartPosition = FormStartPosition.Manual;
			ShowInTaskbar = false;
			AutoSize = true;
			AutoSizeMode = AutoSizeMode.GrowAndShrink;
			BackColor = Color.FromArgb(179, 38, 30);
		}
	}
}
