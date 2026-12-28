using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeviceInfo
{
	// Notices to the computers that run ITCoreAgent, at once or at a set time.
	public partial class Ui
	{
		private Notice notice;

		private Func<string> noticeSaid;

		private readonly List<string> noticeNames = new List<string>();

		private WhenPick noticeWhen;

		private WhenPick noticeDue;

		private List<Plan> plans = new List<Plan>();

		private Guid sendingPlan;

		private bool reopening;

		private DispatcherTimer planTimer;

		private void InitNotice()
		{
			noticeWhen = new WhenPick(F<Panel>("NoticeWhen"));
			noticeDue = new WhenPick(F<Panel>("NoticeDue"));
			noticeWhen.Fill(ar);
			noticeDue.Fill(ar);
			On("NoticeSend", SendNotice);
			On("NoticeStop", delegate
			{
				if (notice != null)
				{
					notice.Stop();
				}
			});
			CheckBox dated = F<CheckBox>("NoticeDated");
			dated.Click += delegate
			{
				noticeWhen.Value = DateTime.Now;
				DrawNotice();
			};
			CheckBox later = F<CheckBox>("NoticeLater");
			later.Click += delegate
			{
				noticeDue.Value = DateTime.Now.AddMinutes(10.0);
				DrawNotice();
			};
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if (!e.Cancel && !reopening && plans.Any((Plan p) => p.State == PlanState.Waiting) && !Ask(T("هناك تنبيهات مجدولة لم تُرسل بعد، ولن تُرسل والبرنامج مغلق. يمكنك تصغير النافذة بدل إغلاقها. هل تريد الإغلاق؟", "There are scheduled notices still to be sent, and they are not sent while the program is closed. You can minimize the window instead. Close anyway?")))
				{
					e.Cancel = true;
				}
			};
			win.Closed += delegate
			{
				planTimer.Stop();
			};
			planTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
			planTimer.Tick += delegate
			{
				noticeWhen.Fill(ar);
				noticeDue.Fill(ar);
				CheckPlans();
			};
			ChangePlans(null);
			planTimer.Start();
		}

		private void DrawNotice()
		{
			bool later = F<CheckBox>("NoticeLater").IsChecked == true;
			noticeWhen.Fill(ar);
			noticeDue.Fill(ar);
			F<Panel>("NoticeWhen").Visibility = (F<CheckBox>("NoticeDated").IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
			F<Panel>("NoticeDue").Visibility = later ? Visibility.Visible : Visibility.Collapsed;
			F<Button>("NoticeSend").Content = later ? T("جدولة التنبيه", "Schedule notice") : T("إرسال التنبيه", "Send notice");
			F<Button>("NoticeSend").IsEnabled = later || notice == null;
			F<Button>("NoticeStop").Visibility = (notice != null) ? Visibility.Visible : Visibility.Collapsed;
			if (noticeSaid != null)
			{
				F<TextBlock>("NoticeStatus").Text = noticeSaid();
			}
			DrawPlans();
		}

		private void SayNotice(Func<string> said, Brush ink)
		{
			noticeSaid = said;
			F<TextBlock>("NoticeStatus").Foreground = ink;
			DrawNotice();
		}

		private async void SendNotice()
		{
			string text = Alert.CleanText(F<TextBox>("NoticeText").Text);
			string where = F<TextBox>("NoticeIp").Text.Trim();
			DateTime? when = (F<CheckBox>("NoticeDated").IsChecked == true) ? (DateTime?)noticeWhen.Value : null;
			bool later = F<CheckBox>("NoticeLater").IsChecked == true;
			DateTime due = noticeDue.Value;
			IPAddress only = null;
			if (text.Length == 0)
			{
				Tell(T("اكتب نص التنبيه أولاً.", "Type the notice first."));
				return;
			}
			if (where.Length > 0 && !Remote.TryAddress(where, out only))
			{
				Tell(T("اكتب رقم IP صحيحاً، أو اترك الخانة فارغة للإرسال إلى الجميع.", "Type a valid IP address, or leave it empty to send to everybody."));
				return;
			}
			if (later && due <= DateTime.Now)
			{
				Tell(T("وقت الإرسال مضى. اختر وقتاً قادماً.", "That time has passed. Choose a later one."));
				return;
			}
			if (!later && NoticeBlocked)
			{
				Tell(T("انتظر حتى ينتهي طلب الدخول، أو ألغه أولاً.", "Wait for the request to enter to finish, or cancel it first."));
				return;
			}
			string card = text + (when.HasValue ? ("\n" + Alert.When(when.Value, ar)) : "");
			string time = later ? (T("وقت الإرسال: ", "To be sent: ") + Alert.When(due, ar) + "\n\n") : "";
			if (only == null && !Ask(time + T("سيظهر هذا التنبيه على كل جهاز يعمل فيه ITCoreAgent:", "This notice will appear on every computer that runs ITCoreAgent:") + "\n\n" + card))
			{
				return;
			}
			if (!later)
			{
				await Deliver(Guid.NewGuid(), text, when, only);
				return;
			}
			Plan plan = new Plan { Id = Guid.NewGuid(), Due = due, When = when, Address = (only == null) ? "" : only.ToString(), Text = text };
			if (ChangePlans(delegate(List<Plan> all)
			{
				all.Add(plan);
			}))
			{
				F<CheckBox>("NoticeLater").IsChecked = false;
				SayNotice(() => T("تمت الجدولة: ", "Scheduled: ") + Alert.When(due, ar), Green);
			}
		}

		// Both wait on the same port for the other computers to call.
		private bool NoticeBlocked
		{
			get
			{
				return notice != null || (helper != null && helperWindow == null);
			}
		}

		// How many computers showed it, or -1 when it could not be sent at all.
		private async Task<int> Deliver(Guid id, string text, DateTime? when, IPAddress only)
		{
			Notice mine = new Notice();
			notice = mine;
			noticeNames.Clear();
			F<TextBlock>("NoticeNames").Text = "";
			int refused = 0;
			mine.Answered = delegate(string name, string address, bool shown)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					string line = Ltr(name) + "  " + Ltr(address);
					if (!shown)
					{
						refused++;
					}
					// A computer with two network adapters answers twice.
					else if (!noticeNames.Any((string n) => n.StartsWith(Ltr(name) + "  ")))
					{
						noticeNames.Add(line);
						F<TextBlock>("NoticeNames").Text = string.Join("\n", noticeNames);
					}
					DrawNotice();
				});
			};
			SayNotice(() => T("جارٍ الإرسال… وصل إلى ", "Sending… received by ") + Ltr(noticeNames.Count.ToString()) + T(" جهاز", " computers"), Green);
			string error = null;
			try
			{
				await Task.Run(delegate
				{
					mine.Run(id, text, when, only, Remote.CallPort, 30000);
				});
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			// Answers that are already on their way to this window come first.
			await win.Dispatcher.BeginInvoke((Action)delegate
			{
			}, DispatcherPriority.Background);
			notice = null;
			int reached = noticeNames.Count;
			SayNotice(delegate
			{
				if (error != null)
				{
					return T("تعذر الإرسال: ", "Could not send: ") + error;
				}
				string rest = (refused == 0) ? "" : ("\n" + T("أجهزة لا تقبل التنبيهات من هذا الجهاز: ", "Computers that take no notices from this one: ") + Ltr(refused.ToString()));
				if (reached == 0)
				{
					return T("لم يصل التنبيه إلى أي جهاز. تأكد أن ITCoreAgent يعمل عندهم، وأنك تشغّل IT Core كمسؤول. للأجهزة على شبكة أخرى اكتب رقم IP جهازك في ملف ITCoreAgent.txt عندهم.", "No computer received the notice. Check that ITCoreAgent runs there and that you run IT Core as administrator. For computers on another network, put your IP address in their ITCoreAgent.txt.") + rest;
				}
				return T("انتهى الإرسال. وصل إلى ", "Finished. Received by ") + Ltr(reached.ToString()) + T(" جهاز", " computers") + rest;
			}, (error != null || reached == 0) ? Red : Green);
			return (error != null) ? -1 : reached;
		}

		// ---- Scheduled ones ----

		private bool ChangePlans(Action<List<Plan>> work)
		{
			try
			{
				plans = Plans.Change(work);
				DrawPlans();
				return true;
			}
			catch (Exception ex)
			{
				if (work != null)
				{
					Tell(T("تعذر حفظ التنبيهات المجدولة: ", "The scheduled notices could not be saved: ") + ex.Message);
				}
				return false;
			}
		}

		private async void CheckPlans()
		{
			Plan plan = plans.FirstOrDefault((Plan p) => p.State == PlanState.Waiting && p.Due <= DateTime.Now);
			if (plan == null)
			{
				return;
			}
			bool late = DateTime.Now - plan.Due > Plans.Late;
			if (!late && NoticeBlocked)
			{
				return;
			}
			bool mine;
			try
			{
				mine = Plans.Claim(plan.Id);
			}
			catch (Exception)
			{
				// The file is held by something else; the next tick tries again.
				return;
			}
			if (late || !mine)
			{
				// Too late to be true, or the other open copy has it.
				ChangePlans(null);
				return;
			}
			sendingPlan = plan.Id;
			ChangePlans(null);
			IPAddress only = null;
			if (plan.Address.Length > 0)
			{
				Remote.TryAddress(plan.Address, out only);
			}
			int reached = await Deliver(plan.Id, plan.Text, plan.When, only);
			sendingPlan = Guid.Empty;
			ChangePlans(delegate(List<Plan> all)
			{
				Plan done = all.FirstOrDefault((Plan p) => p.Id == plan.Id);
				if (done != null && reached >= 0)
				{
					done.State = PlanState.Sent;
					done.Reached = reached;
				}
			});
		}

		private void DrawPlans()
		{
			StackPanel list = F<StackPanel>("NoticePlans");
			F<FrameworkElement>("NoticePlansBox").Visibility = (plans.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
			list.Children.Clear();
			foreach (Plan p in plans.OrderBy((Plan x) => x.State != PlanState.Waiting).ThenBy((Plan x) => x.Due))
			{
				Plan plan = p;
				bool sending = plan.Id == sendingPlan;
				string state = sending ? T("يُرسل الآن", "Being sent") : ((plan.State == PlanState.Waiting) ? T("بانتظار وقته", "Waiting") : ((plan.State == PlanState.Missed) ? T("لم يُرسل في وقته", "Not sent on time") : (T("أُرسل، ووصل إلى ", "Sent, received by ") + Ltr(plan.Reached.ToString()) + T(" جهاز", " computers"))));
				Brush ink = (sending || (plan.State == PlanState.Sent && plan.Reached > 0)) ? Green : ((plan.State == PlanState.Waiting) ? Theme.B("Accent") : Red);
				DockPanel row = new DockPanel();
				Button remove = new Button { Content = (plan.State == PlanState.Waiting) ? T("إلغاء", "Cancel") : T("حذف", "Remove"), Style = (Style)win.Resources["Btn"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10.0, 0.0, 0.0, 0.0), IsEnabled = !sending };
				remove.Click += delegate
				{
					ChangePlans(delegate(List<Plan> all)
					{
						all.RemoveAll((Plan x) => x.Id == plan.Id);
					});
				};
				DockPanel.SetDock(remove, Dock.Right);
				row.Children.Add(remove);
				StackPanel words = new StackPanel();
				words.Children.Add(new TextBlock { Text = Alert.When(plan.Due, ar) + "   " + ((plan.Address.Length == 0) ? T("إلى الجميع", "To everybody") : Ltr(plan.Address)), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
				words.Children.Add(new TextBlock { Text = plan.Text.Replace('\n', ' '), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Theme.B("Muted"), Margin = new Thickness(0.0, 2.0, 0.0, 2.0) });
				words.Children.Add(new TextBlock { Text = state, Foreground = ink, FontWeight = FontWeights.SemiBold });
				row.Children.Add(words);
				list.Children.Add(new Border { BorderBrush = Theme.B("Edge"), BorderThickness = new Thickness(1.0), CornerRadius = new CornerRadius(8.0), Padding = new Thickness(12.0, 8.0, 12.0, 8.0), Margin = new Thickness(0.0, 0.0, 0.0, 8.0), Child = row });
			}
		}
	}
}
