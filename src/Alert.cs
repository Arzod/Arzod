using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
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
				return p;
			}
		}

		private Alert(string title, string text, string foot, bool arabic)
		{
			float scale = Scale(this);
			Text = "IT Core";
			FormBorderStyle = FormBorderStyle.None;
			StartPosition = FormStartPosition.Manual;
			ShowInTaskbar = false;
			AutoSize = true;
			AutoSizeMode = AutoSizeMode.GrowAndShrink;
			BackColor = Color.FromArgb(247, 185, 85);
			Padding = new Padding(0, (int)(5f * scale), 0, 0);
			RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No;
			int width = (int)(380f * scale);
			TableLayoutPanel body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill, BackColor = Color.FromArgb(21, 32, 56), Padding = new Padding((int)(16f * scale)) };
			body.Controls.Add(Line(title, 12f, true, Color.FromArgb(247, 185, 85), width, scale));
			Label words = Line(text, 12f, false, Color.White, width, scale);
			words.RightToLeft = Arabic(text) ? RightToLeft.Yes : RightToLeft.No;
			body.Controls.Add(words);
			if (foot != null)
			{
				body.Controls.Add(Line(foot, 9f, false, Color.FromArgb(160, 174, 200), width, scale));
			}
			Button close = Push(arabic ? "حسناً" : "OK", true, scale);
			close.Click += delegate
			{
				Close();
			};
			body.Controls.Add(close);
			Controls.Add(body);
		}

		public static void Show(string text, string from, DateTime time, bool arabic)
		{
			Open(new Alert(arabic ? "تنبيه من قسم تقنية المعلومات" : "Notice from the IT department", text, (arabic ? "المرسل: " : "From: ") + from + "   " + time.ToString("HH:mm"), arabic));
			SystemSounds.Exclamation.Play();
		}

		// Something the program itself says. Goes away without being closed.
		public static void Say(string title, string text, bool arabic)
		{
			Alert alert = new Alert(title, text, null, arabic);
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
