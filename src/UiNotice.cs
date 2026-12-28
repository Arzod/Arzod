using System;
using System.Collections.Generic;
using System.IO;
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
			win.Closed += delegate
			{
				planTimer.Stop();
			};
			planTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
			planTimer.Tick += delegate
			{
				noticeWhen.Fill(ar);
				noticeDue.Fill(ar);
				ReadPlans();
			};
			ReadPlans();
			planTimer.Start();
			TakeOldPlans();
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
			if (later && !Admin.IsAdmin)
			{
				Tell(T("الجدولة تحتاج تشغيل IT Core كمسؤول. افتحه كمسؤول ثم أعد المحاولة.", "Scheduling needs IT Core to run as administrator. Reopen it as administrator and try again."));
				return;
			}
			if (!later && PlanSending)
			{
				Tell(T("هناك تنبيه مجدول يُرسل الآن. انتظر دقيقة ثم أعد المحاولة.", "A scheduled notice is being sent now. Wait a minute and try again."));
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
			if (await AddPlan(plan))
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

		private async Task Deliver(Guid id, string text, DateTime? when, IPAddress only)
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
		}

		// ---- Scheduled ones ----

		private bool PlanSending
		{
			get
			{
				return plans.Any((Plan p) => p.State == PlanState.Sending);
			}
		}

		// The task writes how it went into the file.
		private void ReadPlans()
		{
			try
			{
				List<Plan> now = Plans.Load(Plans.Path);
				Func<List<Plan>, string> sum = (List<Plan> all) => string.Join("|", all.Select((Plan p) => p.Id + " " + p.State + " " + p.Reached));
				bool same = sum(now) == sum(plans);
				plans = now;
				if (!same)
				{
					DrawPlans();
				}
			}
			catch (Exception)
			{
				// The task is writing. The next tick reads it.
			}
		}

		private async Task<bool> AddPlan(Plan plan)
		{
			string error = null;
			try
			{
				await Task.Run(delegate
				{
					Plans.Change(delegate(List<Plan> all)
					{
						all.Add(plan);
					});
					try
					{
						Scheduler.Add(plan);
					}
					catch (Exception)
					{
						Drop(plan.Id);
						throw;
					}
				});
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			ReadPlans();
			if (error != null)
			{
				Tell(T("تعذرت جدولة التنبيه في ويندوز: ", "Windows could not schedule the notice: ") + error);
			}
			return error == null;
		}

		private static void Drop(Guid id)
		{
			Plans.Change(delegate(List<Plan> all)
			{
				all.RemoveAll((Plan p) => p.Id == id);
			});
		}

		private async void RemovePlan(Plan plan)
		{
			string error = null;
			try
			{
				await Task.Run(delegate
				{
					Drop(plan.Id);
					Scheduler.Remove(plan.Id);
				});
			}
			catch (UnauthorizedAccessException)
			{
				error = T("شغّل IT Core كمسؤول لإلغاء تنبيه مجدول.", "Run IT Core as administrator to cancel a scheduled notice.");
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			ReadPlans();
			if (error != null)
			{
				Tell(error);
			}
		}

		// The version before sent them only while its window was open.
		private async void TakeOldPlans()
		{
			if (!Admin.IsAdmin || !File.Exists(Plans.Before))
			{
				return;
			}
			try
			{
				List<Plan> old = Plans.Load(Plans.Before);
				File.Delete(Plans.Before);
				foreach (Plan plan in old.Where((Plan p) => p.State == PlanState.Waiting))
				{
					await AddPlan(plan);
				}
			}
			catch (IOException)
			{
				// Another copy is taking them.
			}
		}

		private void DrawPlans()
		{
			StackPanel list = F<StackPanel>("NoticePlans");
			F<FrameworkElement>("NoticePlansBox").Visibility = (plans.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
			list.Children.Clear();
			foreach (Plan p in plans.OrderBy((Plan x) => x.State != PlanState.Waiting).ThenBy((Plan x) => x.Due))
			{
				Plan plan = p;
				bool sending = plan.State == PlanState.Sending;
				string state = sending ? T("يُرسل الآن", "Being sent") : ((plan.State == PlanState.Waiting) ? T("بانتظار وقته", "Waiting") : ((plan.State == PlanState.Missed) ? T("لم يُرسل في وقته", "Not sent on time") : (T("أُرسل، ووصل إلى ", "Sent, received by ") + Ltr(plan.Reached.ToString()) + T(" جهاز", " computers"))));
				Brush ink = (sending || (plan.State == PlanState.Sent && plan.Reached > 0)) ? Green : ((plan.State == PlanState.Waiting) ? Theme.B("Accent") : Red);
				DockPanel row = new DockPanel();
				Button remove = new Button { Content = (plan.State == PlanState.Waiting) ? T("إلغاء", "Cancel") : T("حذف", "Remove"), Style = (Style)win.Resources["Btn"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10.0, 0.0, 0.0, 0.0), IsEnabled = !sending };
				remove.Click += delegate
				{
					RemovePlan(plan);
				};
				DockPanel.SetDock(remove, Dock.Right);
				row.Children.Add(remove);
				StackPanel words = new StackPanel();
				words.Children.Add(new TextBlock { Text = Alert.When(plan.Due, ar) + "   " + ((plan.Address.Length == 0) ? T("إلى الجميع", "To everybody") : Ltr(plan.Address)), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
				words.Children.Add(new TextBlock { Text = plan.Text.Replace('\n', ' '), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Theme.B("Muted"), Margin = new Thickness(0.0, 2.0, 0.0, 2.0) });
				words.Children.Add(new TextBlock { Text = state, Foreground = ink, FontWeight = FontWeights.SemiBold });
				if (plan.Names.Length > 0)
				{
					words.Children.Add(new TextBlock { Text = plan.Names, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left, Foreground = Theme.B("Muted"), TextWrapping = TextWrapping.Wrap });
				}
				row.Children.Add(words);
				list.Children.Add(new Border { BorderBrush = Theme.B("Edge"), BorderThickness = new Thickness(1.0), CornerRadius = new CornerRadius(8.0), Padding = new Thickness(12.0, 8.0, 12.0, 8.0), Margin = new Thickness(0.0, 0.0, 0.0, 8.0), Child = row });
			}
		}
	}
}
