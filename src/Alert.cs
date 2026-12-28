using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeviceInfo
{
	// A message from the engineer, in the corner of the screen. It takes no keys away from the user's work
	// and stays until it is closed, unlike a Windows balloon, which goes by itself or is never shown.
	public class Alert : Form
	{
		public const int Longest = 600;

		private const int Most = 4;

		// Between the words and the date. An older ITCoreAgent drops it and shows the date as a last line.
		private const char Mark = '\u001f';

		private const string DateForm = "yyyy-MM-dd HH:mm";

		private static readonly Color Red = Color.FromArgb(225, 45, 57);

		private static readonly Color Back = Color.FromArgb(21, 27, 46);

		private static readonly List<Alert> open = new List<Alert>();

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
				// Above other windows, not in the taskbar or Alt+Tab.
				p.ExStyle |= 0x8 | 0x80;
				// A shadow around it.
				p.ClassStyle |= 0x20000;
				return p;
			}
		}

		private Alert(string title, string text, DateTime? when, bool urgent, bool arabic)
		{
			float scale = Scale(this);
			Color edge = urgent ? Red : Color.FromArgb(56, 217, 245);
			Text = "IT Core";
			FormBorderStyle = FormBorderStyle.None;
			StartPosition = FormStartPosition.Manual;
			ShowInTaskbar = false;
			AutoSize = true;
			AutoSizeMode = AutoSizeMode.GrowAndShrink;
			BackColor = edge;
			Padding = new Padding((int)Math.Ceiling((urgent ? 3f : 1f) * scale));
			RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No;
			int side = (int)(18f * scale);
			int width = (int)(390f * scale);
			TableLayoutPanel all = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill, BackColor = Back };
			all.Controls.Add(Head(title, urgent, width, side, scale));
			TableLayoutPanel body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty, Padding = new Padding(side, (int)(14f * scale), side, (int)(14f * scale)) };
			Label words = Line(text, urgent ? 13f : 11f, false, Color.White, width, scale);
			words.RightToLeft = Arabic(text) ? RightToLeft.Yes : RightToLeft.No;
			body.Controls.Add(words);
			if (when.HasValue)
			{
				Label time = Line(When(when.Value, arabic), 11.5f, true, Color.FromArgb(255, 196, 196), width, scale);
				time.BackColor = Color.FromArgb(66, 26, 42);
				time.Padding = new Padding((int)(10f * scale), (int)(7f * scale), (int)(10f * scale), (int)(7f * scale));
				time.Margin = new Padding(0, (int)(2f * scale), 0, (int)(14f * scale));
				body.Controls.Add(time);
			}
			Button close = Push(arabic ? "حسناً" : "OK", true, scale);
			if (urgent)
			{
				close.BackColor = Red;
				close.ForeColor = Color.White;
				close.FlatAppearance.BorderColor = Red;
				close.FlatAppearance.MouseOverBackColor = Color.FromArgb(240, 80, 88);
			}
			close.Click += delegate
			{
				Close();
			};
			body.Controls.Add(close);
			all.Controls.Add(body);
			Controls.Add(all);
		}

		// The coloured band on top, with its sign.
		private static Control Head(string title, bool urgent, int width, int side, float scale)
		{
			int sign = (int)(34f * scale);
			Color from = urgent ? Red : Color.FromArgb(28, 52, 88);
			Color to = urgent ? Color.FromArgb(150, 20, 40) : Color.FromArgb(21, 32, 56);
			TableLayoutPanel head = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(side, (int)(10f * scale), side, (int)(10f * scale)) };
			head.Paint += delegate(object o, PaintEventArgs e)
			{
				Rectangle area = head.ClientRectangle;
				if (area.Width > 0 && area.Height > 0)
				{
					using (LinearGradientBrush brush = new LinearGradientBrush(area, from, to, 0f))
					{
						e.Graphics.FillRectangle(brush, area);
					}
				}
			};
			Panel mark = new Panel { Size = new Size(sign, sign), BackColor = Color.Transparent, Margin = Padding.Empty, Anchor = AnchorStyles.None };
			mark.Paint += delegate(object o, PaintEventArgs e)
			{
				Graphics g = e.Graphics;
				g.SmoothingMode = SmoothingMode.AntiAlias;
				float s = sign;
				using (SolidBrush disc = new SolidBrush(Color.White))
				using (SolidBrush ink = new SolidBrush(urgent ? Red : Color.FromArgb(28, 52, 88)))
				{
					g.FillEllipse(disc, 0f, 0f, s - 1f, s - 1f);
					// "!" for a notice, "i" for the program's own words.
					float x = s * 0.5f - 0.5f;
					float bar = s * 0.12f;
					float dot = s * 0.15f;
					if (urgent)
					{
						g.FillRectangle(ink, x - bar / 2f, s * 0.22f, bar, s * 0.33f);
						g.FillEllipse(ink, x - dot / 2f, s * 0.63f, dot, dot);
					}
					else
					{
						g.FillEllipse(ink, x - dot / 2f, s * 0.2f, dot, dot);
						g.FillRectangle(ink, x - bar / 2f, s * 0.42f, bar, s * 0.35f);
					}
				}
			};
			head.Controls.Add(mark, 0, 0);
			int gap = (int)(12f * scale);
			Label words = Line(title, 13f, true, Color.White, width - sign - gap, scale);
			words.BackColor = Color.Transparent;
			words.Anchor = AnchorStyles.None;
			words.Margin = new Padding(gap / 2, 0, gap / 2, 0);
			head.Controls.Add(words, 1, 0);
			return head;
		}

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			try
			{
				// Round corners, on Windows 11. Earlier ones refuse and keep them square.
				int round = 2;
				DwmSetWindowAttribute(Handle, 33, ref round, 4);
			}
			catch (Exception)
			{
				// Only looks.
			}
		}

		public static void Show(string text, DateTime? when, bool arabic)
		{
			Open(new Alert(arabic ? "تنبيه من قسم تقنية المعلومات" : "Notice from the IT department", text, when, true, arabic));
			SystemSounds.Exclamation.Play();
		}

		// Something the program itself says. Goes away without being closed.
		public static void Say(string title, string text, bool arabic)
		{
			Alert alert = new Alert(title, text, null, false, arabic);
			Timer timer = new Timer { Interval = 12000 };
			timer.Tick += delegate
			{
				alert.Close();
			};
			alert.FormClosed += delegate
			{
				timer.Dispose();
			};
			Open(alert);
			timer.Start();
		}

		private static void Open(Alert alert)
		{
			while (open.Count >= Most)
			{
				open[0].Close();
			}
			open.Add(alert);
			alert.FormClosed += delegate
			{
				open.Remove(alert);
				Arrange();
				alert.Dispose();
			};
			alert.Shown += delegate
			{
				Arrange();
			};
			Arrange();
			alert.Show();
		}

		// The newest at the bottom, the others above it.
		private static void Arrange()
		{
			Rectangle area = Screen.PrimaryScreen.WorkingArea;
			int bottom = area.Bottom - 12;
			foreach (Alert alert in open.AsEnumerable().Reverse())
			{
				Size size = alert.IsHandleCreated ? alert.Size : alert.PreferredSize;
				alert.Location = new Point(area.Right - size.Width - 12, Math.Max(area.Top, bottom - size.Height));
				bottom -= size.Height + 10;
			}
		}

		public static float Scale(Control control)
		{
			using (Graphics g = control.CreateGraphics())
			{
				return g.DpiX / 96f;
			}
		}

		public static Label Line(string text, float size, bool bold, Color ink, int width, float scale)
		{
			return new Label { Text = text, UseMnemonic = false, AutoSize = true, MaximumSize = new Size(width, 0), MinimumSize = new Size(width, 0), ForeColor = ink, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 0, 0, (int)(10f * scale)) };
		}

		public static Button Push(string text, bool main, float scale)
		{
			Button button = new Button { Text = text, UseMnemonic = false, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Cursor = Cursors.Hand, MinimumSize = new Size((int)(110f * scale), (int)(34f * scale)), Margin = new Padding(0, 0, (int)(8f * scale), 0) };
			button.BackColor = main ? Color.FromArgb(56, 217, 245) : Color.FromArgb(21, 32, 56);
			button.ForeColor = main ? Color.FromArgb(6, 24, 38) : Color.White;
			button.FlatAppearance.BorderColor = main ? button.BackColor : Color.FromArgb(90, 110, 150);
			return button;
		}

		public static bool Arabic(string text)
		{
			return text.Any((char c) => c >= '\u0600' && c <= '\u06ff');
		}

		// Always the Gregorian date, whatever calendar Windows is set to.
		public static string Day(DateTime day, bool arabic)
		{
			string[] names = arabic ? new string[7] { "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" } : new string[7] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
			return names[(int)day.DayOfWeek] + " " + day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
		}

		public static string When(DateTime time, bool arabic)
		{
			string half = arabic ? ((time.Hour < 12) ? "ص" : "م") : ((time.Hour < 12) ? "AM" : "PM");
			return Day(time, arabic) + (arabic ? "  الساعة " : "  at ") + time.ToString("h:mm", CultureInfo.InvariantCulture) + " " + half;
		}

		public static string Pack(string text, DateTime? when)
		{
			return CleanText(text) + (when.HasValue ? ("\n" + Mark + when.Value.ToString(DateForm, CultureInfo.InvariantCulture)) : "");
		}

		public static string Unpack(string packed, out DateTime? when)
		{
			when = null;
			int at = packed.LastIndexOf(Mark);
			DateTime time;
			if (at >= 0 && DateTime.TryParseExact(packed.Substring(at + 1), DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
			{
				when = time;
				packed = packed.Substring(0, at);
			}
			return CleanText(packed);
		}

		// The words come over the network: plain text of a sensible length only.
		public static string CleanText(string text)
		{
			StringBuilder clean = new StringBuilder();
			foreach (char c in text.Replace("\r\n", "\n").Replace('\r', '\n'))
			{
				if (clean.Length < Longest && (c == '\n' || !char.IsControl(c)))
				{
					clean.Append(c);
				}
			}
			return clean.ToString().Trim();
		}
	}
}
