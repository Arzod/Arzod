using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeviceInfo
{
	// The pages for checking the hardware, backing up a user, watching the connection and setting up a computer.
	public partial class Ui
	{
		private Check[] checks = new Check[0];

		private Check bigCheck;

		private Check ramCheck;

		private bool diagBusy;

		private bool diagStarted;

		private MemoryTest memoryTest;

		private BigFiles bigFiles;

		private bool backupBusy;

		private Backup backup;

		private bool backupLoaded;

		private List<Profile> profiles = new List<Profile>();

		private List<BackupItem> backupItems = new List<BackupItem>();

		private bool watching;

		private bool renamed;

		private bool setupBusy;

		private Watch watch = new Watch();

		private string watchTarget = "";

		private DateTime watchBegan;

		private long? watchNow;

		private void On(string name, Action work)
		{
			F<Button>(name).Click += delegate
			{
				work();
			};
		}

		private static string SystemDrive
		{
			get
			{
				return Path.GetPathRoot(Environment.SystemDirectory);
			}
		}

		private void InitExtra()
		{
			On("DiagRun", RunDiag);
			On("DiagReport", SaveHealthReport);
			On("DiagBig", FindBig);
			On("DiagRam", TestMemory);
			On("DiagRamFull", delegate
			{
				Act("mdsched.exe");
			});
			On("DiagStop", delegate
			{
				StopDiag();
			});
			On("DiagAdmin", RestartAsAdmin);
			On("BackupAdd", AddBackupFolder);
			On("BackupStart", StartBackup);
			On("BackupRestore", RestoreBackup);
			On("BackupStop", delegate
			{
				if (backup != null)
				{
					backup.Stop();
				}
			});
			F<ComboBox>("BackupUser").SelectionChanged += delegate
			{
				ListBackupItems();
			};
			On("WatchStart", ToggleWatch);
			On("WatchSave", SaveWatch);
			On("SetupTime", SetTime);
			On("SetupRename", RenameComputer);
			On("SetupJoin", JoinDomain);
			On("SetupInstall", delegate
			{
				Open("install");
			});
			On("SetupUpdate", delegate
			{
				Act("ms-settings:windowsupdate");
			});
			On("SetupRestart", delegate
			{
				if (Ask(T("سيُعاد تشغيل الجهاز الآن. احفظ ملفاتك المفتوحة أولاً.", "The computer will restart now. Save your open files first.")))
				{
					Act("shutdown.exe /r /t 5");
				}
			});
			InitRemote();
			win.Closing += delegate(object o, CancelEventArgs e)
			{
				if (backupBusy || setupBusy)
				{
					e.Cancel = true;
					Tell(T("هناك عملية تعمل الآن. انتظر حتى تنتهي أو أوقفها أولاً.", "Something is still running. Wait for it, or stop it first."));
				}
				else if (watching && !Ask(T("مراقبة الاتصال تعمل، وسيُفقد سجلها إن لم تحفظه. هل تريد الإغلاق؟", "The connection is being watched, and its log is lost unless you save it. Close anyway?")))
				{
					e.Cancel = true;
				}
				else
				{
					watching = false;
					StopDiag();
				}
			};
		}

		private void ExtraLanguage()
		{
			F<Button>("DiagAdmin").Visibility = (Admin.IsAdmin ? Visibility.Collapsed : Visibility.Visible);
			DrawDiag();
			DrawBackupItems();
			DrawWatch();
			DrawRemote();
			FillZones();
		}

		private void ShowExtra()
		{
			if (page == "PDiag" && !diagStarted)
			{
				RunDiag();
			}
			if (page == "PBackup" && !backupLoaded)
			{
				LoadProfiles();
			}
			if (page == "PRemote")
			{
				DrawRemote();
			}
			if (page == "PSetup" && F<TextBox>("SetupName").Text == "")
			{
				F<TextBox>("SetupName").Text = Environment.MachineName;
			}
		}

		// ---- What a result's button does ----

		private void Act(string action)
		{
			if (action.StartsWith("page:"))
			{
				Open(action.Substring(5));
				return;
			}
			if (action.StartsWith("tool:"))
			{
				Tool tool = Toolbox.All.First((Tool t) => t.Id == action.Substring(5));
				if (toolBusy)
				{
					Tell(T("انتظر حتى تنتهي العملية الحالية.", "Wait for the current operation to finish."));
					return;
				}
				if (Ask(T("تشغيل أداة: ", "Run the tool: ") + tool.Title.Get(ar) + "\n\n" + tool.About.Get(ar)))
				{
					Open("tools");
					RunTool(tool);
				}
				return;
			}
			try
			{
				string[] part = action.Split(new char[1] { ' ' }, 2);
				string full = Path.Combine(Environment.SystemDirectory, part[0]);
				Process.Start(new ProcessStartInfo(File.Exists(full) ? full : part[0], (part.Length > 1) ? part[1] : "") { UseShellExecute = true });
			}
			catch (Win32Exception ex)
			{
				// 1223: the user said no to the administrator prompt.
				if (ex.NativeErrorCode != 1223)
				{
					Tell(ex.Message);
				}
			}
		}

		private string ActText(string action)
		{
			if (action.StartsWith("tool:"))
			{
				return Toolbox.All.First((Tool t) => t.Id == action.Substring(5)).Title.Get(ar);
			}
			switch (action)
			{
			case "page:backup":
				return T("نسخ الملفات", "Back up files");
			case "page:setup":
				return T("ضم إلى الدومين", "Join domain");
			case "page:nettest":
				return T("فحص الشبكة", "Test network");
			case "devmgmt.msc":
				return T("إدارة الأجهزة", "Device Manager");
			case "services.msc":
				return T("الخدمات", "Services");
			case "eventvwr.msc":
				return T("عارض الأحداث", "Event Viewer");
			case "mdsched.exe":
				return T("اختبار الرام", "Memory test");
			case "taskmgr.exe":
				return T("مدير المهام", "Task Manager");
			case "appwiz.cpl":
				return T("البرامج المثبتة", "Programs");
			case "ms-settings:windowsupdate":
				return T("تحديثات ويندوز", "Windows Update");
			case "powercfg.cpl":
				return T("خيارات الطاقة", "Power options");
			}
			return T("فتح", "Open");
		}

		// ---- Hardware check ----

		private static Brush MarkBrush(Mark mark)
		{
			return Theme.B((mark == Mark.Bad) ? "Danger" : ((mark == Mark.Warn) ? "Warn" : ((mark == Mark.Good) ? "Accent" : "Muted")));
		}

		private List<Check> AllChecks()
		{
			List<Check> all = checks.Where((Check c) => c != null).ToList();
			if (ramCheck != null)
			{
				all.Insert(0, ramCheck);
			}
			if (bigCheck != null)
			{
				all.Insert(0, bigCheck);
			}
			return all;
		}

		private void SetDiagButtons()
		{
			bool idle = !diagBusy && memoryTest == null && bigFiles == null;
			F<Button>("DiagRun").IsEnabled = idle;
			F<Button>("DiagReport").IsEnabled = idle && checks.Length > 0;
			F<Button>("DiagBig").IsEnabled = idle;
			F<Button>("DiagRam").IsEnabled = idle;
			F<Button>("DiagStop").Visibility = ((memoryTest == null && bigFiles == null) ? Visibility.Collapsed : Visibility.Visible);
		}

		private void SayDiag(string text, Brush brush)
		{
			F<TextBlock>("DiagStatus").Text = text;
			F<TextBlock>("DiagStatus").Foreground = brush;
		}

		private void DrawVerdict()
		{
			List<Check> all = AllChecks();
			SetDiagButtons();
			if (all.Count > 0 && !diagBusy)
			{
				SayDiag(HealthReport.Verdict(all).Get(ar), MarkBrush(all.Max((Check c) => c.Worst)));
			}
		}

		private async void RunDiag()
		{
			if (diagBusy)
			{
				return;
			}
			diagBusy = true;
			diagStarted = true;
			List<Func<Check>> work = Diag.All();
			checks = new Check[work.Count];
			DrawDiag();
			int done = 0;
			SayDiag(T("جارٍ فحص الجهاز…", "Checking the computer…"), Green);
			await Task.WhenAll(work.Select(async delegate(Func<Check> one, int i)
			{
				Check result = await Task.Run(() => Diag.Safe(one));
				checks[i] = result;
				done++;
				SayDiag(T("جارٍ فحص الجهاز… ", "Checking the computer… ") + done + "/" + work.Count, Green);
				DrawDiag();
			}));
			diagBusy = false;
			DrawVerdict();
		}

		private void DrawDiag()
		{
			StackPanel list = F<StackPanel>("DiagList");
			WrapPanel jump = F<WrapPanel>("DiagJump");
			list.Children.Clear();
			jump.Children.Clear();
			foreach (Check check in AllChecks())
			{
				Border card = Card(check);
				list.Children.Add(card);
				StackPanel text = new StackPanel { Orientation = Orientation.Horizontal };
				text.Children.Add(Dot(check.Worst));
				text.Children.Add(new TextBlock { Text = check.Title.Get(ar), FontSize = 12.0 });
				Button button = new Button { Content = text, Style = (Style)win.Resources["Btn"], Padding = new Thickness(9.0, 4.0, 9.0, 4.0), Margin = new Thickness(0.0, 0.0, 6.0, 6.0) };
				AutomationProperties.SetName(button, check.Title.Get(ar));
				button.Click += delegate
				{
					ScrollViewer scroll = F<ScrollViewer>("DiagScroll");
					scroll.ScrollToVerticalOffset(card.TranslatePoint(new Point(0.0, 0.0), list).Y);
				};
				jump.Children.Add(button);
			}
			DrawVerdict();
		}

		private static UIElement Dot(Mark mark)
		{
			// A sign as well as a colour, so the state is clear without telling colours apart.
			return new TextBlock
			{
				Text = (mark == Mark.Bad) ? "✕" : ((mark == Mark.Warn) ? "!" : ((mark == Mark.Good) ? "✓" : "•")),
				Foreground = MarkBrush(mark),
				FontWeight = FontWeights.Bold,
				Width = 16.0,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0)
			};
		}

		private Border Card(Check check)
		{
			StackPanel body = new StackPanel();
			StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0.0, 0.0, 0.0, 6.0) };
			head.Children.Add(Dot(check.Worst));
			head.Children.Add(new TextBlock { Text = check.Title.Get(ar), FontWeight = FontWeights.SemiBold, FontSize = 15.0 });
			body.Children.Add(head);
			foreach (Finding finding in check.Items)
			{
				body.Children.Add(Line(finding));
			}
			return new Border { Style = (Style)win.Resources["Card"], Padding = new Thickness(18.0, 13.0, 18.0, 8.0), Margin = new Thickness(0.0, 0.0, 0.0, 12.0), Child = body };
		}

		// English text on the Arabic page reads left to right but starts at the right side.
		private void PointText(TextBlock block)
		{
			if (!block.Text.Any((char c) => c >= '\u0600' && c <= '\u06ff'))
			{
				block.FlowDirection = FlowDirection.LeftToRight;
				block.HorizontalAlignment = HorizontalAlignment.Left;
			}
		}

		private UIElement Line(Finding finding)
		{
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(23.0) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.0, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4.0, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			UIElement dot = Dot(finding.Mark);
			TextBlock label = new TextBlock { Text = finding.Label.Get(ar), Foreground = Theme.B("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0.0, 0.0, 14.0, 0.0) };
			StackPanel value = new StackPanel();
			string text = (Hiding && finding.Private) ? Report.Hidden(ar) : finding.Value.Get(ar);
			TextBlock main = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = (finding.Mark >= Mark.Warn) ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (finding.Mark >= Mark.Warn) ? MarkBrush(finding.Mark) : Theme.B("Ink") };
			PointText(main);
			value.Children.Add(main);
			if (finding.Fix != null)
			{
				foreach (string line in finding.Fix.Get(ar).Split('\n'))
				{
					TextBlock fix = new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0.0, 3.0, 0.0, 0.0) };
					PointText(fix);
					value.Children.Add(fix);
				}
			}
			Grid.SetColumn(label, 1);
			Grid.SetColumn(value, 2);
			grid.Children.Add(dot);
			grid.Children.Add(label);
			grid.Children.Add(value);
			if (finding.Action != null)
			{
				string action = finding.Action;
				string name = action.StartsWith("explorer.exe") ? T("فتح المكان", "Open location") : ActText(action);
				Button button = new Button { Content = name, Style = (Style)win.Resources["Btn"], Padding = new Thickness(11.0, 4.0, 11.0, 4.0), Margin = new Thickness(12.0, 0.0, 0.0, 0.0), VerticalAlignment = VerticalAlignment.Top };
				AutomationProperties.SetName(button, name + ": " + finding.Label.Get(ar));
				button.Click += delegate
				{
					Act(action);
				};
				Grid.SetColumn(button, 3);
				grid.Children.Add(button);
			}
			return new Border { BorderBrush = Theme.B("Row"), BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0), Padding = new Thickness(0.0, 7.0, 0.0, 7.0), Child = grid };
		}

		private void StopDiag()
		{
			if (memoryTest != null)
			{
				memoryTest.Stop = true;
			}
			if (bigFiles != null)
			{
				bigFiles.Stop = true;
			}
		}

		private async void TestMemory()
		{
			MemStatus status = new MemStatus();
			long size = GlobalMemoryStatusEx(status) ? (long)Math.Min(status.Free * 0.6, 8589934592.0) : 536870912L;
			MemoryTest test = new MemoryTest();
			memoryTest = test;
			SetDiagButtons();
			test.Progress = delegate(int percent)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					if (memoryTest == test)
					{
						SayDiag(T("جارٍ اختبار الرام… ", "Testing the memory… ") + percent + "%", Green);
					}
				});
			};
			string error = null;
			try
			{
				await Task.Run(delegate
				{
					test.Run(size);
				});
			}
			catch (Exception ex)
			{
				error = (ex.Message == "MEM_ROOM") ? T("لا توجد ذاكرة فارغة كافية. أغلق بعض البرامج.", "Not enough free memory. Close some programs.") : ex.Message;
			}
			memoryTest = null;
			GC.Collect();
			if (error != null)
			{
				SetDiagButtons();
				Tell(error);
				return;
			}
			if (test.Stop && test.Errors == 0)
			{
				DrawVerdict();
				return;
			}
			ramCheck = new Check("ram", "Memory (RAM)", "نتيجة اختبار الرام السريع", "Quick memory test result");
			string tested = Collector.Size(test.Tested);
			Finding finding = ramCheck.Add(new Txt("النتيجة", "Result"), (test.Errors == 0) ? new Txt("بدون أخطاء في \u200e" + tested + "\u200e من الذاكرة الفارغة", "No errors in " + tested + " of free memory") : new Txt("وُجدت أخطاء: " + test.Errors, "Errors found: " + test.Errors), (test.Errors == 0) ? Mark.Good : Mark.Bad);
			finding.Fix = (test.Errors == 0) ? new Txt("الاختبار السريع يفحص الجزء الفارغ فقط. إن استمرت الأعطال شغّل الاختبار الكامل من ويندوز.", "The quick test covers only free memory. If faults go on, run the full Windows test.") : new Txt("جرّب كل قطعة رام وحدها وبدّل التالفة.", "Try each stick alone and replace the faulty one.");
			finding.Action = "mdsched.exe";
			DrawDiag();
			F<ScrollViewer>("DiagScroll").ScrollToTop();
		}

		private async void FindBig()
		{
			List<string> drives = DriveInfo.GetDrives().Where((DriveInfo d) => d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable).Where((DriveInfo d) => d.IsReady).Select((DriveInfo d) => d.Name).ToList();
			Form form = NewForm();
			ComboBox pick = form.Add(T("القرص", "Drive"), Choice(drives));
			if (drives.Count == 0 || !Dialog(T("البحث عن أكبر الملفات والمجلدات. لن يُحذف شيء.", "Look for the largest files and folders. Nothing is deleted."), true, form.Panel, null))
			{
				return;
			}
			string drive = (string)pick.SelectedItem;
			BigFiles scan = new BigFiles(104857600L, 536870912L);
			bigFiles = scan;
			SetDiagButtons();
			SayDiag(T("جارٍ البحث…", "Searching…"), Green);
			scan.Progress = delegate(long count, string folder)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					if (bigFiles == scan)
					{
						SayDiag(T("جارٍ البحث… عدد الملفات: ", "Searching… files: ") + count.ToString("N0", CultureInfo.InvariantCulture), Green);
					}
				});
			};
			string error = null;
			try
			{
				await Task.Run(delegate
				{
					scan.Run(drive);
				});
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			bigFiles = null;
			if (error != null)
			{
				SetDiagButtons();
				Tell(error);
				return;
			}
			string shown = "\u200e" + drive.TrimEnd('\\') + "\u200e";
			bigCheck = new Check("big", "disks", "الأكبر حجماً في " + shown + (scan.Stop ? " (نتيجة جزئية)" : ""), "Largest on " + shown + (scan.Stop ? " (partial)" : ""));
			AddBig(T("مجلد", "Folder"), scan.Folders.Take(12));
			AddBig(T("ملف", "File"), scan.Files.Take(25));
			if (scan.Folders.Count + scan.Files.Count == 0)
			{
				bigCheck.Add(new Txt("النتيجة", "Result"), new Txt("لا توجد ملفات أكبر من 100 ميجا", "No files over 100 MB"), Mark.None);
			}
			if (scan.Closed > 0)
			{
				bigCheck.Add(new Txt("مجلدات لم تُفتح", "Folders not opened"), new Txt(scan.Closed + " (تحتاج صلاحية أعلى)", scan.Closed + " (need more rights)"), Mark.None);
			}
			DrawDiag();
			F<ScrollViewer>("DiagScroll").ScrollToTop();
		}

		private void AddBig(string kind, IEnumerable<KeyValuePair<string, long>> items)
		{
			foreach (KeyValuePair<string, long> item in items)
			{
				string size = kind + "  \u200e" + Collector.Size(item.Value) + "\u200e";
				Finding finding = bigCheck.Add(size, size, item.Key, Mark.None);
				Txt note = BigFiles.Note(item.Key);
				finding.Fix = (note.En == "") ? null : note;
				finding.Action = "explorer.exe /select,\"" + item.Key + "\"";
				finding.Private = true;
			}
		}

		private void SaveHealthReport()
		{
			SavePdf((Hiding ? "Health" : ("Health_" + Environment.MachineName)) + "_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture), delegate(string path)
			{
				HealthReport.Save(path, AllChecks(), data.FirstOrDefault(), ar, Hiding);
			});
		}

		private async void SavePdf(string name, Action<string> save)
		{
			Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
			dialog.FileName = name + ".pdf";
			dialog.DefaultExt = ".pdf";
			dialog.Filter = "PDF (*.pdf)|*.pdf";
			dialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			if (dialog.ShowDialog(win) != true)
			{
				return;
			}
			string path = dialog.FileName;
			try
			{
				System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
				save(path);
			}
			catch (Exception ex)
			{
				System.Windows.Input.Mouse.OverrideCursor = null;
				Tell(T("لم يتم حفظ الملف. جرّب مكاناً آخر، وأغلق الملف إن كان مفتوحاً.", "The file was not saved. Try another location, and close the file if it is open.") + "\n\n" + ex.Message);
				return;
			}
			System.Windows.Input.Mouse.OverrideCursor = null;
			// Protection software may take a new file away a moment after it is written.
			await Task.Delay(1200);
			if (!File.Exists(path))
			{
				Tell(T("حُفظ الملف ثم اختفى من مكانه. غالباً حذفه أو نقله برنامج الحماية في الجهاز. راجع سجل الحماية أو جرّب مكاناً آخر.", "The file was saved and then disappeared. Protection software on this computer probably removed or moved it. Check its history, or try another location."));
				return;
			}
			try
			{
				Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
			}
			catch (Exception)
			{
				// No program opens PDF files here; show where the file is instead.
				Act("explorer.exe /select,\"" + path + "\"");
			}
		}

		// ---- User backup ----

		private void LoadProfiles()
		{
			backupLoaded = true;
			try
			{
				profiles = Backup.Profiles();
			}
			catch (Exception ex)
			{
				Tell(ex.Message);
				return;
			}
			// IT Core may run as an administrator who is not the person signed in.
			string sid = "";
			string user = Collector.Wmi("Win32_ComputerSystem").Select((Collector.Row r) => r.S("UserName")).FirstOrDefault() ?? "";
			try
			{
				sid = (user == "") ? WindowsIdentity.GetCurrent().User.Value : new NTAccount(user).Translate(typeof(SecurityIdentifier)).Value;
			}
			catch (Exception)
			{
			}
			ComboBox pick = F<ComboBox>("BackupUser");
			pick.ItemsSource = profiles.Select((Profile p) => p.Name).ToList();
			pick.SelectedIndex = Math.Max(0, profiles.FindIndex((Profile p) => p.Sid == sid));
		}

		private Profile Chosen()
		{
			int i = F<ComboBox>("BackupUser").SelectedIndex;
			return (i >= 0 && i < profiles.Count) ? profiles[i] : null;
		}

		private async void ListBackupItems()
		{
			Profile profile = Chosen();
			if (profile == null || backupBusy)
			{
				return;
			}
			backupItems = new List<BackupItem>();
			SayBackup(T("جارٍ حساب الأحجام…", "Working out sizes…"), Green);
			F<Button>("BackupStart").IsEnabled = false;
			List<BackupItem> items = null;
			string error = null;
			try
			{
				items = await Task.Run(delegate
				{
					List<BackupItem> found = Backup.Items(profile);
					found.ForEach(Backup.Measure);
					return found;
				});
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			if (Chosen() != profile)
			{
				return;
			}
			if (items == null)
			{
				SayBackup(error + (Admin.IsAdmin ? "" : ("  " + T("شغّل IT Core كمسؤول لفتح ملفات مستخدم آخر.", "Run IT Core as administrator to open another user's files."))), Red);
				return;
			}
			backupItems = items;
			F<Button>("BackupStart").IsEnabled = true;
			DrawBackupItems();
		}

		private void SayBackup(string text, Brush brush)
		{
			F<TextBlock>("BackupStatus").Text = text;
			F<TextBlock>("BackupStatus").Foreground = brush;
		}

		private static string SizeText(long bytes)
		{
			return (bytes == 0) ? "0 MB" : Collector.Size(bytes);
		}

		private void SayBackupTotal()
		{
			SayBackup(T("المحدد: ", "Selected: ") + "\u200e" + SizeText(backupItems.Where((BackupItem x) => x.Picked).Sum((BackupItem x) => x.Size)) + "\u200e", Green);
		}

		private void DrawBackupItems()
		{
			StackPanel list = F<StackPanel>("BackupList");
			list.Children.Clear();
			foreach (BackupItem item in backupItems)
			{
				BackupItem one = item;
				StackPanel text = new StackPanel { Margin = new Thickness(8.0, 0.0, 0.0, 0.0) };
				text.Children.Add(new TextBlock { Text = one.Title.Get(ar) + "  ·  \u200e" + SizeText(one.Size) + "\u200e  ·  " + one.Files.ToString("N0", CultureInfo.InvariantCulture) + T(" ملف", " files"), FontWeight = FontWeights.SemiBold });
				text.Children.Add(new TextBlock { Text = "\u200e" + one.Source + "\u200e", Foreground = Theme.B("Muted"), FontSize = 12.0, TextWrapping = TextWrapping.Wrap });
				CheckBox box = new CheckBox { Content = text, IsChecked = one.Picked, IsEnabled = !backupBusy, Foreground = Theme.B("Ink"), Margin = new Thickness(0.0, 5.0, 0.0, 5.0) };
				AutomationProperties.SetName(box, one.Title.Get(ar));
				box.Click += delegate
				{
					one.Picked = box.IsChecked == true;
					SayBackupTotal();
				};
				list.Children.Add(box);
			}
			if (backupItems.Count > 0 && !backupBusy)
			{
				SayBackupTotal();
			}
		}

		private async void AddBackupFolder()
		{
			string folder = AskFolder(T("اختر مجلداً لإضافته إلى النسخة", "Choose a folder to add to the backup"));
			if (folder == null || backupBusy)
			{
				return;
			}
			if (Path.GetPathRoot(folder) == folder)
			{
				Tell(T("اختر مجلداً وليس القرص كاملاً.", "Choose a folder, not a whole drive."));
				return;
			}
			if (backupItems.Any((BackupItem x) => !x.IsFile && (folder + "\\").StartsWith(x.Source + "\\", StringComparison.OrdinalIgnoreCase)))
			{
				Tell(T("هذا المجلد موجود ضمن القائمة.", "This folder is already covered by the list."));
				return;
			}
			int n = 1;
			string name = Path.GetFileName(folder);
			while (backupItems.Any((BackupItem x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
			{
				name = Path.GetFileName(folder) + " (" + ++n + ")";
			}
			BackupItem item = new BackupItem { Kind = "Extra", Source = folder, Name = name, Title = new Txt(name, name) };
			await Task.Run(delegate
			{
				Backup.Measure(item);
			});
			backupItems.Add(item);
			DrawBackupItems();
		}

		private void SetBackup(bool busy)
		{
			backupBusy = busy;
			Backup.KeepAwake(busy);
			foreach (string name in new string[4] { "BackupStart", "BackupRestore", "BackupAdd", "BackupUser" })
			{
				F<Control>(name).IsEnabled = !busy;
			}
			F<Button>("BackupStop").Visibility = (busy ? Visibility.Visible : Visibility.Collapsed);
			F<ProgressBar>("BackupBar").Visibility = (busy ? Visibility.Visible : Visibility.Collapsed);
			DrawBackupItems();
		}

		private async Task<bool> RunBackup(Func<Backup, bool> work)
		{
			TextBox log = F<TextBox>("BackupLog");
			ProgressBar bar = F<ProgressBar>("BackupBar");
			log.Clear();
			backup = new Backup();
			backup.Log = delegate(string line)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					log.AppendText(line + "\r\n");
					log.ScrollToEnd();
				});
			};
			backup.Say = delegate(string title, int percent)
			{
				win.Dispatcher.BeginInvoke((Action)delegate
				{
					if (backupBusy)
					{
						bar.IsIndeterminate = percent < 0;
						bar.Value = Math.Max(0, percent);
						SayBackup(T("يعمل الآن: ", "Working on: ") + title + ((percent >= 0) ? ("  " + percent + "%") : ""), Green);
					}
				});
			};
			SetBackup(true);
			bool ok = false;
			string error = null;
			try
			{
				ok = await Task.Run(() => work(backup));
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			bar.IsIndeterminate = false;
			SetBackup(false);
			if (error != null)
			{
				log.AppendText("✗ " + error + "\r\n");
			}
			return ok;
		}

		private async void StartBackup()
		{
			Profile profile = Chosen();
			List<BackupItem> picked = backupItems.Where((BackupItem x) => x.Picked).ToList();
			if (profile == null || picked.Count == 0)
			{
				Tell(T("اختر مجلداً واحداً على الأقل.", "Choose at least one folder."));
				return;
			}
			string place = AskFolder(T("اختر مكان حفظ النسخة على قرص خارجي", "Choose where to keep the backup, on an external disk"));
			if (place == null)
			{
				return;
			}
			long free = -1L;
			string format = null;
			try
			{
				DriveInfo drive = new DriveInfo(Path.GetPathRoot(place));
				free = drive.AvailableFreeSpace;
				format = drive.DriveFormat;
			}
			catch (Exception)
			{
				// A network folder has no drive letter to ask.
			}
			Txt bad = Backup.BadPlace(place, SystemDrive, picked, free, format);
			if (bad != null)
			{
				Tell(bad.Get(ar));
				return;
			}
			F<Button>("BackupStart").IsEnabled = false;
			List<string> left = null;
			bool same = false;
			await Task.Run(delegate
			{
				left = Backup.LeftOut(profile, backupItems, SystemDrive);
				same = Backup.SameDisk(place, SystemDrive);
			});
			F<Button>("BackupStart").IsEnabled = true;
			string folder = Path.Combine(place, "ITCore_Backup_" + Environment.MachineName + "_" + profile.Name + "_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture));
			string text = T("سيُنسخ إلى:\n", "The backup goes to:\n") + "\u200e" + folder + "\u200e";
			if (same)
			{
				text += "\n\n" + T("⚠ هذا القسم على نفس قرص ويندوز. إن حذفت كل الأقسام عند الفورمات ستضيع النسخة.", "⚠ This is on the same disk as Windows. If you delete every partition when reinstalling, the backup is lost.");
			}
			if (left.Count > 0)
			{
				text += "\n\n" + T("مجلدات أخرى لن تُنسخ. أضفها إن كانت مهمة:\n", "Other folders that are not copied. Add them if they matter:\n") + string.Join("\n", left.Take(10).Select((string x) => "\u200e" + x + "\u200e")) + ((left.Count > 10) ? "\n…" : "");
			}
			if (!Ask(text + "\n\n" + T("أغلق برامج المستخدم قبل البدء. هل تريد المتابعة؟", "Close the user's programs first. Continue?")))
			{
				return;
			}
			bool arabic = ar;
			bool ok = await RunBackup((Backup b) => b.Save(picked, folder, arabic));
			if (ok)
			{
				SayBackup(T("اكتملت النسخة وتم التحقق منها. افتح بعض الملفات منها قبل الفورمات.", "The backup is complete and checked. Open a few files from it before you reinstall."), Green);
			}
			else
			{
				SayBackup(T("النسخة غير مكتملة. لا تفرمت الجهاز، وراجع السجل.", "The backup is not complete. Do not erase the computer; see the log."), Red);
			}
		}

		private async void RestoreBackup()
		{
			Profile profile = Chosen();
			if (profile == null)
			{
				return;
			}
			string folder = AskFolder(T("اختر مجلد النسخة (يبدأ بـ ITCore_Backup)", "Choose the backup folder (starts with ITCore_Backup)"));
			if (folder == null)
			{
				return;
			}
			bool complete = false;
			List<BackupItem> items = null;
			try
			{
				items = Backup.Open(folder, out complete);
			}
			catch (Exception ex)
			{
				Tell(ex.Message);
				return;
			}
			if (items == null || items.Count == 0)
			{
				Tell(T("لا توجد نسخة من IT Core في هذا المجلد.", "There is no IT Core backup in this folder."));
				return;
			}
			string text = T("ستُرجع هذه الملفات إلى المستخدم ", "These go back to the user ") + "«" + profile.Name + "»:\n" + string.Join("\n", items.Select((BackupItem x) => "• " + x.Name + ((x.Kind == "Extra") ? ("  \u200e← " + x.Source + "\u200e") : ""))) + "\n\n" + T("إذا وُجد ملف بنفس الاسم وكان أحدث فلن يُستبدل، والأقدم يُستبدل. النسخة نفسها لا تُحذف.", "A newer file with the same name is kept; an older one is replaced. The backup itself is not deleted.");
			if (!complete)
			{
				text = T("⚠ هذه النسخة لم تكتمل عند إنشائها.", "⚠ This backup was not finished when it was made.") + "\n\n" + text;
			}
			if (!Ask(text))
			{
				return;
			}
			bool arabic = ar;
			bool ok = await RunBackup((Backup b) => b.Restore(items, folder, profile, arabic));
			SayBackup(ok ? T("تم إرجاع الملفات والتحقق منها.", "The files are back and checked.") : T("لم يكتمل الإرجاع. راجع السجل، والنسخة ما زالت موجودة.", "Not everything was restored. See the log; the backup is still there."), ok ? Green : Red);
		}

		// ---- Watching the connection ----

		private async void ToggleWatch()
		{
			if (watching)
			{
				watching = false;
				DrawWatch();
				return;
			}
			string host = F<TextBox>("WatchHost").Text.Trim();
			if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
			{
				Tell(T("اكتب عنواناً صحيحاً، مثل 8.8.8.8", "Type a valid address, such as 8.8.8.8"));
				return;
			}
			if (watch.Cuts.Count > 0 && !Ask(T("بدء مراقبة جديدة يمسح السجل السابق. هل تريد المتابعة؟", "Starting again clears the last log. Continue?")))
			{
				return;
			}
			Watch mine = new Watch();
			watch = mine;
			watchTarget = host;
			watchBegan = DateTime.Now;
			watchNow = null;
			watching = true;
			DrawWatch();
			while (watching && watch == mine)
			{
				Stopwatch clock = Stopwatch.StartNew();
				DateTime now = DateTime.Now;
				// Looked up each time, because the computer may move to another network.
				string router = await Task.Run(() => Watch.Router());
				Task<long?> first = Task.Run(() => (router == null) ? null : Watch.Ping(router));
				Task<long?> second = Task.Run(() => Watch.Ping(host));
				await Task.WhenAll(first, second);
				if (!watching || watch != mine)
				{
					break;
				}
				watchNow = second.Result;
				mine.Add(now, first.Result, second.Result);
				DrawWatch();
				await Task.Delay((int)Math.Max(50L, 1000L - clock.ElapsedMilliseconds));
			}
		}

		private void DrawWatch()
		{
			F<Button>("WatchStart").Content = (watching ? T("إيقاف المراقبة", "Stop watching") : T("بدء المراقبة", "Start watching"));
			F<TextBox>("WatchHost").IsEnabled = !watching;
			F<Button>("WatchSave").IsEnabled = watch.Sent > 0;
			TextBlock state = F<TextBlock>("WatchState");
			Watch.Cut open = watch.Open;
			if (!watching)
			{
				state.Text = (watch.Sent == 0) ? T("المراقبة متوقفة", "Not watching") : T("توقفت المراقبة", "Watching stopped");
				state.Foreground = Theme.B("Muted");
			}
			else if (open != null)
			{
				state.Text = (open.Router ? T("مقطوع: الراوتر أو الكيبل لا يستجيب", "Cut: the router or cable does not answer") : T("مقطوع: المشكلة بعد الراوتر أو من العنوان نفسه", "Cut: the fault is past the router, or at the address")) + "  (" + Watch.Span(DateTime.Now - open.From, ar) + ")";
				state.Foreground = Red;
			}
			else
			{
				state.Text = watchNow.HasValue ? (T("متصل", "Connected") + "  \u200e" + watchNow + " ms\u200e") : ((watch.Sent == 0) ? T("جارٍ البدء…", "Starting…") : T("لا يوجد رد…", "No answer…"));
				state.Foreground = watchNow.HasValue ? Green : Theme.B("Warn");
			}
			F<TextBlock>("WatchNumbers").Text = (watch.Sent == 0) ? "" : string.Join("   ·   ", new string[5]
			{
				T("بدأت: ", "Began: ") + "\u200e" + watchBegan.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "\u200e",
				T("الفقد: ", "Loss: ") + "\u200e" + (100.0 * watch.Lost / watch.Sent).ToString("0.0", CultureInfo.InvariantCulture) + "%\u200e",
				T("متوسط الاستجابة: ", "Average: ") + "\u200e" + watch.Average + " ms\u200e",
				T("الأبطأ: ", "Slowest: ") + "\u200e" + watch.Slowest + " ms\u200e",
				T("عدد الانقطاعات: ", "Cuts: ") + watch.Cuts.Count
			});
			StringBuilder text = new StringBuilder();
			foreach (Watch.Cut cut in Enumerable.Reverse(watch.Cuts).Take(500))
			{
				text.Append("\u200e").Append(cut.From.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\u200e   ").Append(cut.To.HasValue ? (T("المدة ", "for ") + Watch.Span(cut.To.Value - cut.From, ar)) : T("مستمر", "still cut")).Append("   ").Append(cut.Router ? T("الراوتر أو الكيبل", "router or cable") : T("الإنترنت أو العنوان", "internet or address")).Append("\r\n");
			}
			string log = (text.Length > 0) ? text.ToString() : ((watch.Sent > 0) ? T("لم يحدث أي انقطاع", "No cuts so far") : "");
			TextBox box = F<TextBox>("WatchLog");
			if (box.Text != log)
			{
				box.Text = log;
			}
		}

		private void SaveWatch()
		{
			SavePdf("Connection_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture), delegate(string path)
			{
				watch.Save(path, watchTarget, ar);
			});
		}

		// ---- Setting up a computer ----

		private void FillZones()
		{
			ComboBox zones = F<ComboBox>("SetupZone");
			if (zones.Items.Count > 0)
			{
				return;
			}
			zones.DisplayMemberPath = "DisplayName";
			foreach (TimeZoneInfo zone in TimeZoneInfo.GetSystemTimeZones())
			{
				zones.Items.Add(zone);
				if (zone.Id == TimeZoneInfo.Local.Id)
				{
					zones.SelectedItem = zone;
				}
			}
		}

		// Returns true when the work finished without an error.
		private async Task<bool> SetupWork(string doing, string done, Func<string> work)
		{
			TextBlock say = F<TextBlock>("SetupStatus");
			if (setupBusy)
			{
				return false;
			}
			if (!Admin.IsAdmin)
			{
				if (Ask(T("هذه الخطوة تحتاج صلاحية مسؤول. إعادة فتح IT Core كمسؤول؟", "This step needs administrator rights. Reopen IT Core as administrator?")))
				{
					RestartAsAdmin();
				}
				return false;
			}
			setupBusy = true;
			F<StackPanel>("SetupSteps").IsEnabled = false;
			say.Foreground = Green;
			say.Text = doing;
			string error;
			try
			{
				error = await Task.Run(work);
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			setupBusy = false;
			F<StackPanel>("SetupSteps").IsEnabled = true;
			say.Foreground = (error == null) ? Green : Red;
			say.Text = (error == null) ? done : (T("لم تتم الخطوة: ", "The step failed: ") + error);
			return error == null;
		}

		private async void SetTime()
		{
			TimeZoneInfo zone = F<ComboBox>("SetupZone").SelectedItem as TimeZoneInfo;
			if (zone == null)
			{
				return;
			}
			string late = T("ضُبطت المنطقة، لكن تعذرت مزامنة الوقت. تأكد من الإنترنت.", "The zone is set, but the clock could not sync. Check the internet connection.");
			await SetupWork(T("جارٍ ضبط الوقت…", "Setting the time…"), T("ضُبطت المنطقة الزمنية وزُومن الوقت.", "The time zone is set and the clock is synced."), delegate
			{
				List<string> lines = new List<string>();
				Action<string> log = delegate(string line)
				{
					lock (lines)
					{
						lines.Add(line);
					}
				};
				if (Toolbox.Exec("tzutil.exe", "/s \"" + zone.Id + "\"", log) != 0)
				{
					return string.Join(" ", lines);
				}
				// Fails when the service already runs, which is fine.
				Toolbox.Exec("net.exe", "start w32time", log);
				return (Toolbox.Exec("w32tm.exe", "/resync /force", log) == 0) ? null : late;
			});
		}

		private async void RenameComputer()
		{
			string name = F<TextBox>("SetupName").Text.Trim();
			Txt bad = Setup.BadName(name);
			if (bad != null)
			{
				Tell(bad.Get(ar));
				return;
			}
			if (name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) && !renamed)
			{
				Tell(T("هذا هو اسم الجهاز الحالي.", "This is already the computer's name."));
				return;
			}
			if (Admin.IsAdmin && !Ask(T("تغيير اسم الجهاز إلى: ", "Rename the computer to: ") + name + T("\n\nإذا كان الجهاز في دومين فغيّر الاسم قبل الضم.", "\n\nIf it will join a domain, rename it before joining.")))
			{
				return;
			}
			if (await SetupWork(T("جارٍ تغيير الاسم…", "Renaming…"), T("تم. يظهر الاسم الجديد بعد إعادة التشغيل.", "Done. The new name shows after a restart."), delegate
			{
				Setup.Rename(name);
				return null;
			}))
			{
				renamed = true;
			}
		}

		private async void JoinDomain()
		{
			string domain = F<TextBox>("SetupDomain").Text.Trim();
			string user = F<TextBox>("SetupUser").Text.Trim();
			PasswordBox box = F<PasswordBox>("SetupPass");
			string password = box.Password;
			if (Uri.CheckHostName(domain) != UriHostNameType.Dns || user == "" || password == "")
			{
				Tell(T("اكتب الدومين والحساب وكلمة المرور.", "Type the domain, account and password."));
				return;
			}
			if (Admin.IsAdmin && !Ask(T("ضم هذا الجهاز إلى الدومين: ", "Join this computer to the domain: ") + domain))
			{
				return;
			}
			bool useNew = renamed;
			if (await SetupWork(T("جارٍ الضم إلى الدومين…", "Joining the domain…"), T("تم الضم. أعد التشغيل ليكتمل.", "Joined. Restart to finish."), delegate
			{
				Setup.Join(domain, user, password, useNew);
				return null;
			}))
			{
				box.Clear();
			}
		}
	}
}
