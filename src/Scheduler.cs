using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	// Scheduled notices, through the Windows Task Scheduler: one task for each, which starts a copy of
	// IT Core without a window. It needs neither an open IT Core nor a user who is signed in.
	public static class Scheduler
	{
		public const string Argument = "--send-notice";

		private const string Folder = "IT Core\\Notice ";

		private const int Rounds = 3;

		// The task runs with full rights, so its program lies where only administrators can replace it,
		// and not in a download folder that is moved or emptied.
		public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "IT Core");

		public static readonly string Exe = Path.Combine(Home, "ITCore.exe");

		public static void Add(Plan plan)
		{
			CopyProgram();
			string file = Path.Combine(Home, "task-" + plan.Id.ToString("N") + ".xml");
			try
			{
				File.WriteAllText(file, Xml(plan.Id, plan.Due, Exe), Encoding.Unicode);
				Run("/create /f /tn \"" + Folder + plan.Id.ToString("N") + "\" /xml \"" + file + "\"");
			}
			finally
			{
				File.Delete(file);
			}
		}

		public static void Remove(Guid id)
		{
			try
			{
				Run("/delete /f /tn \"" + Folder + id.ToString("N") + "\"");
			}
			catch (Exception)
			{
				// Windows deletes it by itself once its time is over. Without its notice it sends nothing.
			}
		}

		private static void CopyProgram()
		{
			string mine = Assembly.GetExecutingAssembly().Location;
			if (string.Equals(mine, Exe, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			Directory.CreateDirectory(Home);
			try
			{
				File.Copy(mine, Exe, true);
			}
			catch (IOException)
			{
				// It is sending just now. The copy that is there will do.
				if (!File.Exists(Exe))
				{
					throw;
				}
			}
		}

		public static string Xml(Guid id, DateTime due, string exe)
		{
			Func<DateTime, string> time = (DateTime t) => t.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
			return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
				"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
				"  <RegistrationInfo><Author>IT Core</Author><Description>Sends a scheduled IT Core notice.</Description></RegistrationInfo>\r\n" +
				"  <Triggers><TimeTrigger><Enabled>true</Enabled><StartBoundary>" + time(due) + "</StartBoundary><EndBoundary>" + time(due + Plans.Late) + "</EndBoundary></TimeTrigger></Triggers>\r\n" +
				// The system itself: nobody has to be signed in, and no password is kept.
				"  <Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
				"  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><Enabled>true</Enabled><WakeToRun>true</WakeToRun><ExecutionTimeLimit>PT30M</ExecutionTimeLimit><DeleteExpiredTaskAfter>PT1H</DeleteExpiredTaskAfter></Settings>\r\n" +
				"  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>" + Argument + " " + id.ToString("N") + "</Arguments></Exec></Actions>\r\n" +
				"</Task>\r\n";
		}

		private static void Run(string words)
		{
			using (Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), words) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
			{
				string error = process.StandardError.ReadToEnd().Trim();
				process.WaitForExit();
				if (process.ExitCode != 0)
				{
					throw new InvalidOperationException((error.Length > 0) ? error : ("schtasks: " + process.ExitCode));
				}
			}
		}

		// What the task does. Nobody sees it, so the outcome goes into the file.
		public static int Send(string number, int port)
		{
			Guid id;
			Plan plan;
			if (!Guid.TryParseExact(number, "N", out id) || (plan = Plans.Claim(id)) == null)
			{
				return 1;
			}
			IPAddress only = null;
			SortedDictionary<string, string> names = new SortedDictionary<string, string>();
			bool sent = false;
			if (plan.Address.Length == 0 || Remote.TryAddress(plan.Address, out only))
			{
				// More than one round only while nobody answers: a computer just woken has no network yet.
				for (int round = 0; round < Rounds && names.Count == 0;)
				{
					Notice notice = new Notice { Door = "scheduled" };
					notice.Answered = delegate(string name, string address, bool shown)
					{
						lock (names)
						{
							// A computer with two network adapters answers twice.
							if (shown && !names.ContainsKey(name))
							{
								names.Add(name, address);
							}
						}
					};
					try
					{
						notice.Run(plan.Id, plan.Text, plan.When, only, port, 30000);
						sent = true;
						round++;
					}
					catch (SocketException)
					{
						// An open IT Core is using the port. It is free again shortly.
						if (DateTime.Now > plan.Due + Plans.Late)
						{
							break;
						}
						Thread.Sleep(5000);
					}
				}
			}
			Plans.Change(delegate(List<Plan> all)
			{
				Plan done = all.FirstOrDefault((Plan p) => p.Id == id);
				if (done != null)
				{
					lock (names)
					{
						done.State = sent ? PlanState.Sent : PlanState.Missed;
						done.Reached = names.Count;
						done.Names = string.Join("\n", names.Select((KeyValuePair<string, string> n) => n.Key + "  " + n.Value));
					}
				}
			});
			return 0;
		}
	}
}
