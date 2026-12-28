using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	// A notice that Windows has IT Core send at a set time.
	public class Plan
	{
		public Guid Id;

		public DateTime Due;

		public DateTime? When;

		public string Address = "";

		public string Text = "";

		public PlanState State;

		public int Reached;

		// The computers that showed it.
		public string Names = "";
	}

	public enum PlanState
	{
		Waiting,
		Sending,
		Sent,
		Missed
	}

	// The planned notices, in a file so that they outlive the program. The window and the scheduled task share it.
	// For the whole computer: the task does not run as the user. Only administrators can change it.
	public static class Plans
	{
		// Later than this the words may no longer be true, so it is not sent.
		public static readonly TimeSpan Late = TimeSpan.FromMinutes(10.0);

		private const string Form = "yyyy-MM-dd HH:mm:ss";

		private const int MostDone = 15;

		public static string Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "IT Core", "notices.txt");

		// Where the version before kept them, one file for each user.
		public static readonly string Before = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IT Core", "notices.txt");

		public static List<Plan> Load(string path)
		{
			if (!File.Exists(path))
			{
				return new List<Plan>();
			}
			using (FileStream file = Open(path, false))
			{
				return Parse(new StreamReader(file, Encoding.UTF8).ReadToEnd());
			}
		}

		private static List<Plan> Parse(string text)
		{
			return text.Split('\n').Select(Read).Where((Plan p) => p != null).ToList();
		}

		public static List<Plan> Change(Action<List<Plan>> work)
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
			using (FileStream file = Open(Path, true))
			{
				string old = new StreamReader(file, Encoding.UTF8).ReadToEnd();
				List<Plan> plans = Parse(old);
				if (work != null)
				{
					work(plans);
				}
				plans = plans.OrderBy((Plan p) => p.Due).ToList();
				foreach (Plan p in plans.Where((Plan x) => x.State == PlanState.Sent || x.State == PlanState.Missed).Reverse().Skip(MostDone).ToList())
				{
					plans.Remove(p);
				}
				string now = string.Concat(plans.Select((Plan p) => Write(p) + "\n"));
				if (now != old)
				{
					byte[] bytes = Encoding.UTF8.GetBytes(now);
					file.Position = 0L;
					file.Write(bytes, 0, bytes.Length);
					file.SetLength(bytes.Length);
				}
				return plans;
			}
		}

		// Only one gets it, and only when its time has come. Nobody: null.
		public static Plan Claim(Guid id)
		{
			Plan mine = null;
			Change(delegate(List<Plan> plans)
			{
				Plan plan = plans.FirstOrDefault((Plan p) => p.Id == id && p.State == PlanState.Waiting && p.Due < DateTime.Now.AddMinutes(1.0));
				if (plan != null)
				{
					plan.State = PlanState.Sending;
					mine = plan;
				}
			});
			return mine;
		}

		private static FileStream Open(string path, bool write)
		{
			for (int i = 0; ; i++)
			{
				try
				{
					return write ? new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None) : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
				}
				catch (IOException)
				{
					// The other one is at it, for a moment.
					if (i >= 40)
					{
						throw;
					}
					Thread.Sleep(25);
				}
			}
		}

		private static string Write(Plan p)
		{
			return string.Join("|", p.Id.ToString("N"), p.Due.ToString(Form, CultureInfo.InvariantCulture), p.When.HasValue ? p.When.Value.ToString(Form, CultureInfo.InvariantCulture) : "", p.Address, p.State.ToString(), p.Reached.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Text)), Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Names)));
		}

		private static Plan Read(string line)
		{
			try
			{
				string[] a = line.Trim().Split('|');
				if (a.Length < 7)
				{
					return null;
				}
				Plan p = new Plan { Id = Guid.ParseExact(a[0], "N"), Due = Time(a[1]), Address = a[3], State = (PlanState)Enum.Parse(typeof(PlanState), a[4]), Reached = int.Parse(a[5], CultureInfo.InvariantCulture), Text = Encoding.UTF8.GetString(Convert.FromBase64String(a[6])) };
				if (a.Length > 7)
				{
					p.Names = Encoding.UTF8.GetString(Convert.FromBase64String(a[7]));
				}
				// The computer was off at the time, or went off while sending.
				if ((p.State == PlanState.Waiting && DateTime.Now > p.Due + Late) || (p.State == PlanState.Sending && DateTime.Now > p.Due + Late + Late))
				{
					p.State = PlanState.Missed;
				}
				if (a[2].Length > 0)
				{
					p.When = Time(a[2]);
				}
				return p;
			}
			catch (Exception)
			{
				return null;
			}
		}

		private static DateTime Time(string text)
		{
			return DateTime.ParseExact(text, Form, CultureInfo.InvariantCulture);
		}
	}
}
