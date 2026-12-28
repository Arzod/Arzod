using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	// A notice that IT Core sends by itself at a set time.
	public class Plan
	{
		public Guid Id;

		public DateTime Due;

		public DateTime? When;

		public string Address = "";

		public string Text = "";

		public PlanState State;

		public int Reached;
	}

	public enum PlanState
	{
		Waiting,
		Sent,
		Missed
	}

	// The planned notices, in a file so that they outlive the program. Two open copies share it.
	public static class Plans
	{
		// Later than this the words may no longer be true, so it is not sent.
		public static readonly TimeSpan Late = TimeSpan.FromMinutes(10.0);

		private const string Form = "yyyy-MM-dd HH:mm:ss";

		private const int MostDone = 15;

		public static string Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IT Core", "notices.txt");

		public static List<Plan> Change(Action<List<Plan>> work)
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
			using (FileStream file = Open())
			{
				string old = new StreamReader(file, Encoding.UTF8).ReadToEnd();
				List<Plan> plans = old.Split('\n').Select(Read).Where((Plan p) => p != null).ToList();
				if (work != null)
				{
					work(plans);
				}
				plans = plans.OrderBy((Plan p) => p.Due).ToList();
				foreach (Plan p in plans.Where((Plan x) => x.State != PlanState.Waiting).Reverse().Skip(MostDone).ToList())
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

		// Only one copy gets it. Counted as missed until it has really been sent.
		public static bool Claim(Guid id)
		{
			bool mine = false;
			Change(delegate(List<Plan> plans)
			{
				Plan plan = plans.FirstOrDefault((Plan p) => p.Id == id && p.State == PlanState.Waiting);
				if (plan != null)
				{
					plan.State = PlanState.Missed;
					mine = true;
				}
			});
			return mine;
		}

		private static FileStream Open()
		{
			for (int i = 0; ; i++)
			{
				try
				{
					return new FileStream(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
				}
				catch (IOException)
				{
					// The other copy is at it, for a moment.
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
			return string.Join("|", p.Id.ToString("N"), p.Due.ToString(Form, CultureInfo.InvariantCulture), p.When.HasValue ? p.When.Value.ToString(Form, CultureInfo.InvariantCulture) : "", p.Address, p.State.ToString(), p.Reached.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Text)));
		}

		private static Plan Read(string line)
		{
			try
			{
				string[] a = line.Trim().Split('|');
				if (a.Length != 7)
				{
					return null;
				}
				Plan p = new Plan { Id = Guid.ParseExact(a[0], "N"), Due = Time(a[1]), Address = a[3], State = (PlanState)Enum.Parse(typeof(PlanState), a[4]), Reached = int.Parse(a[5], CultureInfo.InvariantCulture), Text = Encoding.UTF8.GetString(Convert.FromBase64String(a[6])) };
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
