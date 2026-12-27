using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DeviceInfo
{
	// Remote support: one copy of IT Core asks to enter, the other agrees.
	public partial class Ui
	{
		private RemoteHost remoteHost;

		private bool remoteChanging;

		private RemoteRequest visitor;

		private Window visitorBar;

		private RemoteHelper helper;

		private Window helperWindow;

		private bool picking;

		private void InitRemote()
		{
			On("RemoteAccept", ToggleHost);
			On("RemoteEnter", EnterRemote);
			On("RemoteCancel", delegate
			{
				if (helper != null)
				{
					helper.Stop();
				}
			});
			On("RemoteAdmin", RestartAsAdmin);
			On("RemoteEngineerAdmin", RestartAsAdmin);
			F<TextBox>("RemoteEngineer").TextChanged += delegate
			{
				if (remoteHost != null)
				{
					remoteHost.Engineer = F<TextBox>("RemoteEngineer").Text.Trim();
				}
			};
			F<TextBox>("RemoteIp").KeyDown += delegate(object o, KeyEventArgs e)
			{
				if (e.Key == Key.Return && helper == null)
				{
					EnterRemote();
				}
			};
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if (!e.Cancel && (visitor != null || helperWindow != null) && !Ask(T("هناك اتصال عن بُعد يعمل الآن، وإغلاق البرنامج ينهيه. هل تريد الإغلاق؟", "A remote visit is in progress, and closing the program ends it. Close anyway?")))
				{
					e.Cancel = true;
				}
			};
			// Only once the window is really gone: another question may still keep it open.
			win.Closed += delegate
			{
				if (helper != null)
				{
					helper.Stop();
				}
				if (remoteHost != null)
				{
					remoteHost.Stop();
					remoteHost = null;
					Remote.Firewall(false, false);
				}
			};
		}

		private void DrawRemote()
		{
			bool on = remoteHost != null;
			F<Button>("RemoteAccept").Content = on ? T("إيقاف استقبال الطلبات", "Stop accepting requests") : T("استقبال طلبات الدخول", "Accept requests");
			F<Button>("RemoteAccept").IsEnabled = !remoteChanging;
			List<string> own = Remote.Addresses();
			F<TextBlock>("RemoteMine").Text = (own.Count == 0) ? T("لا توجد شبكة", "No network") : string.Join("   ", own);
			F<FrameworkElement>("RemoteAdminBox").Visibility = (Admin.IsAdmin ? Visibility.Collapsed : Visibility.Visible);
			F<FrameworkElement>("RemoteEngineerBox").Visibility = (Admin.IsAdmin ? Visibility.Collapsed : Visibility.Visible);
			TextBlock state = F<TextBlock>("RemoteHostStatus");
			state.Text = (visitor != null) ? (T("متصل بجهازك الآن: ", "Connected to this computer: ") + visitor.Name) : (on ? T("جاهز. أعط المهندس رقم IP وانتظر طلبه، ثم وافق عليه.", "Ready. Give the engineer the IP address, wait for the request, then agree.") : T("لا أحد يستطيع طلب الدخول الآن.", "Nobody can ask to enter now."));
			state.Foreground = on ? Green : Theme.B("Muted");
			F<Button>("RemoteEnter").IsEnabled = helper == null;
			F<TextBox>("RemoteIp").IsEnabled = helper == null;
			F<Button>("RemoteCancel").Visibility = (helper != null && helperWindow == null) ? Visibility.Visible : Visibility.Collapsed;
		}

		// ---- The computer being helped ----

		private async void ToggleHost()
		{
			if (remoteChanging)
			{
				return;
			}
			remoteChanging = true;
			DrawRemote();
			string error = null;
			if (remoteHost != null)
			{
				RemoteHost old = remoteHost;
				remoteHost = null;
				await Task.Run(delegate
				{
					old.Stop();
					Remote.Firewall(false, false);
				});
			}
			else
			{
				RemoteHost host = new RemoteHost { Engineer = F<TextBox>("RemoteEngineer").Text.Trim() };
				host.PickFiles = delegate
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						SendFiles(host.Files);
					});
				};
				host.Asked = delegate(RemoteRequest r)
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						AskVisitor(r);
					});
				};
				host.Started = delegate(RemoteRequest r)
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						visitor = r;
						ShowVisitorBar(host);
						DrawRemote();
					});
				};
				host.Ended = delegate
				{
					win.Dispatcher.BeginInvoke((Action)delegate
					{
						visitor = null;
						if (visitorBar != null)
						{
							Window bar = visitorBar;
							visitorBar = null;
							bar.Close();
						}
						DrawRemote();
					});
				};
				host.ClipText = delegate(string text)
				{
					win.Dispatcher.BeginInvoke((Action)delegate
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
				try
				{
					await Task.Run(delegate
					{
						host.Start(IPAddress.Any, Remote.Port, Remote.CallPort, Admin.IsAdmin);
						Remote.Firewall(true, false);
					});
					remoteHost = host;
				}
				catch (Exception ex)
				{
					error = T("تعذر استقبال الطلبات. قد تكون نسخة أخرى من IT Core مفتوحة.", "Requests cannot be accepted. Another copy of IT Core may be open.") + "\n\n" + ex.Message;
				}
			}
			remoteChanging = false;
			DrawRemote();
			if (error != null)
			{
				Tell(error);
			}
		}

		private void AskVisitor(RemoteRequest request)
		{
			Window box = new Window
			{
				Title = "IT Core",
				Icon = win.Icon,
				WindowStartupLocation = WindowStartupLocation.CenterScreen,
				SizeToContent = SizeToContent.WidthAndHeight,
				ResizeMode = ResizeMode.NoResize,
				Topmost = true,
				FlowDirection = win.FlowDirection,
				FontFamily = win.FontFamily,
				FontSize = 14.0,
				Background = Theme.B("Panel"),
				Foreground = Theme.B("Ink"),
				UseLayoutRounding = true,
				Resources = win.Resources
			};
			Look.PaintTitle(box);
			StackPanel body = new StackPanel { Width = 460.0, Margin = new Thickness(24.0, 20.0, 24.0, 20.0) };
			Action<string, double, Brush, bool> add = delegate(string text, double size, Brush ink, bool bold)
			{
				body.Children.Add(new TextBlock { Text = text, FontSize = size, Foreground = ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0.0, 0.0, 0.0, 10.0) });
			};
			add(T("طلب دخول إلى جهازك", "A request to enter your computer"), 19.0, Theme.B("Ink"), true);
			add(T("الجهاز الطالب: ", "From: ") + Ltr(request.Name) + "\n" + T("العنوان: ", "Address: ") + Ltr(request.Address), 14.0, Theme.B("Ink"), false);
			add(T("إذا وافقت سيرى شاشتك ويتحكم بالماوس ولوحة المفاتيح بالكامل. تستطيع إنهاء الاتصال في أي وقت.", "If you agree, they see your screen and fully control the mouse and keyboard. You can end it at any time."), 14.0, Theme.B("Ink"), false);
			add(T("وافق فقط إذا كنت تعرف هذا المهندس وتنتظر دخوله الآن.", "Agree only if you know this engineer and expect them now."), 14.0, Theme.B("Warn"), true);
			TextBlock left = new TextBlock { Foreground = Theme.B("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0.0, 4.0, 0.0, 14.0) };
			body.Children.Add(left);
			StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
			Button no = new Button { Content = T("رفض", "Refuse"), Style = (Style)win.Resources["Btn"], MinWidth = 130.0, IsCancel = true, Margin = new Thickness(0.0, 0.0, 10.0, 0.0) };
			Button yes = new Button { Content = T("موافق على الدخول", "Agree"), Style = (Style)win.Resources["Primary"], MinWidth = 150.0, IsEnabled = false };
			buttons.Children.Add(no);
			buttons.Children.Add(yes);
			body.Children.Add(buttons);
			box.Content = body;
			int seconds = Remote.AnswerSeconds;
			DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
			Action show = delegate
			{
				left.Text = T("ينتهي الطلب بعد ", "The request ends in ") + seconds + T(" ثانية", " s");
			};
			show();
			timer.Tick += delegate
			{
				seconds--;
				show();
				// Off for a moment, so a click meant for something else is not taken as a yes.
				yes.IsEnabled = true;
			};
			timer.Start();
			no.Click += delegate
			{
				request.Answer = false;
				box.Close();
			};
			yes.Click += delegate
			{
				request.Answer = true;
				box.Close();
			};
			bool closed = false;
			box.Closed += delegate
			{
				closed = true;
				timer.Stop();
				if (!request.Answer.HasValue)
				{
					request.Answer = false;
				}
			};
			request.Over = delegate
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					if (!closed)
					{
						box.Close();
					}
				});
			};
			box.Show();
			box.Activate();
			no.Focus();
		}

		// Always in sight while somebody is in, with the way to end it.
		private void ShowVisitorBar(RemoteHost host)
		{
			StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
			StackPanel body = new StackPanel { Margin = new Thickness(16.0, 8.0, 10.0, 8.0) };
			body.Children.Add(row);
			FileLane files = host.Files;
			row.Children.Add(new TextBlock { Text = "● " + T("يتحكم بجهازك الآن: ", "Controlling this computer: ") + Ltr(visitor.Name), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0.0, 0.0, 16.0, 0.0) });
			Button end = new Button { Content = T("إنهاء الاتصال", "End now"), Style = (Style)win.Resources["Btn"], Padding = new Thickness(12.0, 5.0, 12.0, 5.0) };
			end.Click += delegate
			{
				host.Drop();
			};
			Button give = new Button { Content = T("إرسال ملفات للمهندس", "Send files to the engineer"), Style = (Style)win.Resources["Btn"], Padding = new Thickness(12.0, 5.0, 12.0, 5.0), Margin = new Thickness(0.0, 0.0, 8.0, 0.0) };
			give.Click += delegate
			{
				SendFiles(files);
			};
			row.Children.Add(give);
			row.Children.Add(end);
			body.Children.Add(FileLine(files, Brushes.White));
			Window bar = new Window
			{
				WindowStyle = WindowStyle.None,
				ResizeMode = ResizeMode.NoResize,
				SizeToContent = SizeToContent.WidthAndHeight,
				Topmost = true,
				ShowInTaskbar = false,
				ShowActivated = false,
				Title = "IT Core",
				FlowDirection = win.FlowDirection,
				FontFamily = win.FontFamily,
				FontSize = 14.0,
				Background = new SolidColorBrush(Color.FromRgb(179, 38, 30)),
				Resources = win.Resources,
				Content = body,
				Top = 0.0
			};
			bar.Loaded += delegate
			{
				bar.Left = (SystemParameters.PrimaryScreenWidth - bar.ActualWidth) / 2.0;
			};
			body.MouseLeftButtonDown += delegate
			{
				bar.DragMove();
			};
			bar.Closing += delegate(object o, CancelEventArgs e)
			{
				// Closing the bar must not leave a visit that nobody sees.
				if (visitorBar == bar)
				{
					host.Drop();
				}
			};
			visitorBar = bar;
			bar.Show();
		}

		// ---- Files, the same on both computers ----

		private void SendFiles(FileLane files)
		{
			if (picking || files == null)
			{
				return;
			}
			picking = true;
			// An owner of its own, so the bar that ends the visit stays usable.
			Window owner = new Window { Width = 1.0, Height = 1.0, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Opacity = 0.0, ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen, Title = "IT Core" };
			try
			{
				owner.Show();
				owner.Activate();
				Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = T("اختر الملفات التي تُرسل إلى الجهاز الآخر", "Choose the files to send to the other computer") };
				if (dialog.ShowDialog(owner) == true)
				{
					files.Send(dialog.FileNames);
				}
			}
			finally
			{
				owner.Close();
				picking = false;
			}
		}

		// Shows what is moving, with cancel, and the folder once something has arrived. Hidden until then.
		private FrameworkElement FileLine(FileLane files, Brush ink)
		{
			WrapPanel line = new WrapPanel { Visibility = Visibility.Collapsed, FlowDirection = win.FlowDirection, Margin = new Thickness(0.0, 6.0, 0.0, 2.0) };
			TextBlock text = new TextBlock { Foreground = ink, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 620.0, Margin = new Thickness(0.0, 0.0, 12.0, 0.0) };
			Func<string, string, Action, Button> button = delegate(string a, string e, Action work)
			{
				Button b = new Button { Content = T(a, e), Focusable = false, Style = (Style)win.Resources["Btn"], Padding = new Thickness(12.0, 4.0, 12.0, 4.0), Margin = new Thickness(0.0, 0.0, 8.0, 0.0), Visibility = Visibility.Collapsed };
				b.Click += delegate
				{
					work();
				};
				return b;
			};
			Button cancel = button("إلغاء النقل", "Cancel transfer", files.Cancel);
			string arrived = null;
			Button show = button("فتح مكان الملف", "Show in folder", delegate
			{
				try
				{
					System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + arrived + "\"");
				}
				catch (Exception ex)
				{
					Tell(ex.Message);
				}
			});
			line.Children.Add(text);
			line.Children.Add(cancel);
			line.Children.Add(show);
			System.Diagnostics.Stopwatch last = new System.Diagnostics.Stopwatch();
			files.Progress = delegate(string name, bool sending, long done, long all)
			{
				if (last.IsRunning && last.ElapsedMilliseconds < 200 && done > 0)
				{
					return;
				}
				last.Restart();
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					line.Visibility = Visibility.Visible;
					cancel.Visibility = Visibility.Visible;
					text.Text = (sending ? T("جارٍ إرسال: ", "Sending: ") : T("جارٍ استقبال: ", "Receiving: ")) + Ltr(name) + "  " + Ltr(((all == 0) ? 100 : (int)(done * 100.0 / all)) + "%");
				});
			};
			files.Finished = delegate(string name, bool sending, int reason, string path)
			{
				bool more = files.Busy;
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					line.Visibility = Visibility.Visible;
					cancel.Visibility = (sending && more) ? cancel.Visibility : Visibility.Collapsed;
					if (path != null)
					{
						arrived = path;
						show.Visibility = Visibility.Visible;
					}
					string what = Ltr(name);
					switch (reason)
					{
					case 0:
						text.Text = "✓ " + (sending ? T("وصل الملف إلى الجهاز الآخر: ", "Delivered: ") : T("وصل ملف إلى التنزيلات، مجلد IT Core: ", "Received in Downloads, IT Core folder: ")) + what;
						break;
					case FileLane.Cancelled:
						text.Text = T("أُلغي نقل: ", "Cancelled: ") + what;
						break;
					case FileLane.NoSpace:
						text.Text = T("لا توجد مساحة كافية في الجهاز المستقبِل: ", "Not enough space on the receiving computer: ") + what;
						break;
					default:
						text.Text = T("تعذر نقل: ", "Could not transfer: ") + what;
						break;
					}
				});
			};
			return line;
		}

		// ---- The computer giving help ----

		private string RemoteError(Exception ex)
		{
			SocketException socket = ex as SocketException;
			if (ex.Message == "REMOTE_NONE" || socket != null)
			{
				if (socket != null && socket.SocketErrorCode == SocketError.ConnectionRefused)
				{
					return T("الجهاز موجود لكنه لا يستقبل الطلبات. اطلب من العميل فتح صفحة «الدعم عن بُعد» والضغط على «استقبال طلبات الدخول».", "The computer is there but does not accept requests. Ask its user to open Remote support and press Accept requests.");
				}
				return T("لم يصل الاتصال إلى الجهاز. تأكد من رقم IP، وأن العميل ضغط «استقبال طلبات الدخول»، وأنك أنت تشغّل IT Core كمسؤول. إذا كنتما على شبكتين مختلفتين أو VPN، فاطلب من العميل كتابة رقم IP جهازك في خانة «رقم IP للمهندس» عنده.", "The computer could not be reached. Check the IP address, that its user pressed Accept requests, and that you run IT Core as administrator. On different networks or VPN, ask the user to type your IP address under Engineer's IP address.");
			}
			if (ex.Message == "REMOTE_BUSY")
			{
				return T("الجهاز مشغول بطلب آخر، أو رفض طلبك قبل قليل. حاول بعد 30 ثانية.", "The computer is busy with another request, or has just refused yours. Try again in 30 seconds.");
			}
			if (ex is IOException || ex is InvalidDataException || ex is ObjectDisposedException)
			{
				return T("انقطع الاتصال، أو أن نسخة IT Core مختلفة بين الجهازين.", "The connection broke, or the two copies of IT Core differ.");
			}
			return ex.Message;
		}

		private void SayRemote(string text, Brush ink)
		{
			F<TextBlock>("RemoteStatus").Text = text;
			F<TextBlock>("RemoteStatus").Foreground = ink;
		}

		private async void EnterRemote()
		{
			IPAddress address;
			string text = F<TextBox>("RemoteIp").Text.Trim();
			if (!Remote.TryAddress(text, out address))
			{
				Tell(T("اكتب رقم IP صحيحاً، مثل 192.168.1.20", "Type a valid IP address, such as 192.168.1.20"));
				return;
			}
			RemoteHelper mine = new RemoteHelper();
			helper = mine;
			SayRemote(T("جارٍ الاتصال…", "Connecting…"), Green);
			DrawRemote();
			string error = null;
			bool agreed = false;
			try
			{
				await Task.Run(delegate
				{
					mine.Connect(address, Remote.Port, Remote.CallPort);
				});
				SayRemote(T("وصل الطلب إلى: ", "The request reached: ") + Ltr(mine.Line.Peer) + "\n" + T("بانتظار موافقة العميل…", "Waiting for its user to agree…"), Green);
				agreed = await Task.Run(() => mine.Agreed());
				error = agreed ? null : T("لم تتم الموافقة على الدخول.", "The request was not agreed to.");
			}
			catch (Exception ex)
			{
				error = RemoteError(ex);
			}
			if (!agreed)
			{
				mine.Stop();
				helper = null;
				SayRemote(error, Red);
				DrawRemote();
				return;
			}
			SayRemote(T("متصل بالجهاز: ", "Connected to: ") + Ltr(mine.Line.Peer), Green);
			OpenHelperWindow(mine);
			DrawRemote();
			try
			{
				await Task.Run(delegate
				{
					mine.Run();
				});
			}
			catch (Exception)
			{
				// Either side may hang up at any moment; that is how a visit ends.
			}
			Window open = helperWindow;
			helperWindow = null;
			helper = null;
			if (open != null)
			{
				open.Close();
			}
			SayRemote(T("انتهى الاتصال.", "The visit has ended."), Theme.B("Muted"));
			DrawRemote();
		}

		private void OpenHelperWindow(RemoteHelper mine)
		{
			Window view = new Window
			{
				Title = "IT Core - " + mine.Line.Peer,
				Icon = win.Icon,
				Width = 1200.0,
				Height = 780.0,
				WindowStartupLocation = WindowStartupLocation.CenterScreen,
				WindowState = WindowState.Maximized,
				FontFamily = win.FontFamily,
				FontSize = 14.0,
				Background = Theme.B("Back"),
				Foreground = Theme.B("Ink"),
				Resources = win.Resources
			};
			Look.PaintTitle(view);
			WrapPanel bar = new WrapPanel { FlowDirection = win.FlowDirection, Margin = new Thickness(10.0, 8.0, 10.0, 2.0) };
			TextBlock note = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Theme.B("Warn"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
			Image image = new Image { Stretch = Stretch.Uniform, FlowDirection = FlowDirection.LeftToRight };
			RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
			WriteableBitmap picture = null;
			int shown = 0;
			int screens = 1;
			Func<string, string, bool, Action, Button> button = delegate(string a, string e, bool main, Action work)
			{
				// Not focusable: the keyboard always belongs to the other computer.
				Button b = new Button { Content = T(a, e), Focusable = false, Style = (Style)win.Resources[main ? "Primary" : "Btn"], Padding = new Thickness(12.0, 5.0, 12.0, 5.0), Margin = new Thickness(0.0, 0.0, 8.0, 6.0) };
				b.Click += delegate
				{
					work();
				};
				bar.Children.Add(b);
				return b;
			};
			Action<byte[]> press = delegate(byte[] keys)
			{
				foreach (byte k in keys)
				{
					mine.Post(Remote.Key, new byte[2] { k, 1 });
				}
				foreach (byte k in keys.Reverse())
				{
					mine.Post(Remote.Key, new byte[2] { k, 0 });
				}
			};
			button("خروج من الجهاز", "Leave", true, view.Close);
			Button next = button("الشاشة التالية", "Next screen", false, delegate
			{
				mine.Post(Remote.Screen, Remote.Numbers((shown + 1) % screens));
			});
			next.Visibility = Visibility.Collapsed;
			button("زر ويندوز", "Windows key", false, delegate
			{
				press(new byte[1] { 0x5B });
			});
			button("تبديل النوافذ", "Switch window", false, delegate
			{
				press(new byte[2] { 0x12, 0x09 });
			});
			button("تبديل اللغة", "Switch language", false, delegate
			{
				press(new byte[2] { 0x5B, 0x20 });
			});
			button("مدير المهام", "Task Manager", false, delegate
			{
				press(new byte[3] { 0x11, 0x10, 0x1B });
			});
			button("إرسال ملفات للعميل", "Send files", false, delegate
			{
				SendFiles(mine.Files);
			});
			button("جلب ملفات من العميل", "Fetch files", false, delegate
			{
				mine.Post(Remote.Pick, null);
				note.Text = T("اختر الملفات من النافذة التي تظهر على جهاز العميل.", "Choose the files in the window that opens on the other computer.");
			});
			button("إرسال النص المنسوخ", "Send copied text", false, delegate
			{
				string copied = "";
				try
				{
					copied = Clipboard.GetText();
				}
				catch (Exception)
				{
				}
				byte[] data = Encoding.UTF8.GetBytes(copied);
				if (data.Length == 0 || data.Length > 900000)
				{
					note.Text = T("انسخ نصاً أولاً.", "Copy some text first.");
					return;
				}
				mine.Post(Remote.Clip, data);
				note.Text = T("أُرسل النص. الصقه هناك بـ Ctrl+V", "Sent. Paste it there with Ctrl+V");
			});
			bar.Children.Add(note);
			FrameworkElement moving = FileLine(mine.Files, Theme.B("Ink"));
			moving.Margin = new Thickness(10.0, 0.0, 10.0, 4.0);
			Border stage = new Border { Background = Brushes.Black, Child = image, Margin = new Thickness(0.0, 4.0, 0.0, 0.0) };
			DockPanel body = new DockPanel();
			DockPanel.SetDock(bar, Dock.Top);
			body.Children.Add(bar);
			DockPanel.SetDock(moving, Dock.Top);
			body.Children.Add(moving);
			body.Children.Add(stage);
			view.Content = body;

			Action<int, int, Point> mouse = delegate(int action, int detail, Point p)
			{
				if (picture != null && image.ActualWidth > 0.0)
				{
					Func<double, double, int> part = (double v, double all) => (int)Math.Max(0.0, Math.Min(65535.0, v / all * 65535.0));
					mine.Post(Remote.Mouse, Remote.Numbers(action, detail, part(p.X, image.ActualWidth), part(p.Y, image.ActualHeight)));
				}
			};
			Func<MouseButton, int> which = (MouseButton b) => (b == MouseButton.Left) ? 0 : ((b == MouseButton.Right) ? 1 : ((b == MouseButton.Middle) ? 2 : -1));
			image.MouseMove += delegate(object o, MouseEventArgs e)
			{
				mouse(RemoteInput.Move, 0, e.GetPosition(image));
			};
			image.MouseDown += delegate(object o, MouseButtonEventArgs e)
			{
				if (which(e.ChangedButton) >= 0)
				{
					image.CaptureMouse();
					mouse(RemoteInput.Down, which(e.ChangedButton), e.GetPosition(image));
				}
				e.Handled = true;
			};
			image.MouseUp += delegate(object o, MouseButtonEventArgs e)
			{
				if (which(e.ChangedButton) >= 0)
				{
					mouse(RemoteInput.Up, which(e.ChangedButton), e.GetPosition(image));
				}
				if (e.LeftButton == MouseButtonState.Released && e.RightButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released)
				{
					image.ReleaseMouseCapture();
				}
				e.Handled = true;
			};
			image.MouseWheel += delegate(object o, MouseWheelEventArgs e)
			{
				mouse(RemoteInput.Wheel, e.Delta, e.GetPosition(image));
				e.Handled = true;
			};
			Action<KeyEventArgs, bool> key = delegate(KeyEventArgs e, bool down)
			{
				Key k = (e.Key == Key.System) ? e.SystemKey : ((e.Key == Key.ImeProcessed) ? e.ImeProcessedKey : ((e.Key == Key.DeadCharProcessed) ? e.DeadCharProcessedKey : e.Key));
				int code = KeyInterop.VirtualKeyFromKey(k);
				if (code > 0 && code < 255)
				{
					mine.Post(Remote.Key, new byte[2] { (byte)code, (byte)(down ? 1 : 0) });
				}
				e.Handled = true;
			};
			view.PreviewKeyDown += delegate(object o, KeyEventArgs e)
			{
				key(e, true);
			};
			view.PreviewKeyUp += delegate(object o, KeyEventArgs e)
			{
				key(e, false);
			};
			view.Deactivated += delegate
			{
				mine.Post(Remote.Release, null);
			};
			view.Closed += delegate
			{
				mine.Stop();
			};

			// Waiting for the window keeps pictures from piling up.
			mine.Layout = delegate(int count, int index, int w, int h)
			{
				view.Dispatcher.Invoke((Action)delegate
				{
					screens = count;
					shown = index;
					next.Visibility = (count > 1) ? Visibility.Visible : Visibility.Collapsed;
					picture = new WriteableBitmap(w, h, 96.0, 96.0, PixelFormats.Bgr32, null);
					image.Source = picture;
				});
			};
			mine.Picture = delegate(List<ScreenSource.Piece> pieces)
			{
				view.Dispatcher.Invoke((Action)delegate
				{
					foreach (ScreenSource.Piece p in pieces)
					{
						picture.WritePixels(new Int32Rect(p.Area.X, p.Area.Y, p.Area.Width, p.Area.Height), p.Pixels, p.Stride, 0);
					}
					if (note.Tag != null)
					{
						note.Tag = null;
						note.Text = "";
					}
				});
			};
			mine.Protected = delegate
			{
				view.Dispatcher.Invoke((Action)delegate
				{
					note.Tag = "shield";
					note.Text = T("ويندوز يعرض شاشة محمية (طلب صلاحية أو قفل). اطلب من العميل الموافقة عليها من جهازه.", "Windows shows a protected screen (permission request or lock). Ask the user to answer it there.");
				});
			};
			helperWindow = view;
			view.Show();
			view.Activate();
			view.Focus();
		}
	}
}
