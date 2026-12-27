using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace DeviceInfo
{
	// Follows a connection second by second and keeps the time of each cut.
	public class Watch
	{
		public class Cut
		{
			public DateTime From;

			public DateTime? To;

			public bool Router;
		}

		public readonly List<Cut> Cuts = new List<Cut>();

		public DateTime Began;

		public int Sent;

		public int Lost;

		public long Slowest;

		private long sum;

		private DateTime? firstMiss;

		private int misses;

		private bool routerMissed;

		private bool routerAnswers;

		private DateTime? last;

		public Cut Open
		{
			get
			{
				return Cuts.LastOrDefault((Cut c) => !c.To.HasValue);
			}
		}

		public long Average
		{
			get
			{
				return (Sent > Lost) ? (sum / (Sent - Lost)) : 0L;
			}
		}

		// One reading. Null means no answer. Returns the cut that has just begun or ended.
		public Cut Add(DateTime now, long? router, long? target)
		{
			// The computer slept in between: that time is not a cut.
			if (last.HasValue && (now - last.Value).TotalSeconds > 20.0)
			{
				if (Open != null)
				{
					Open.To = last;
				}
				misses = 0;
				firstMiss = null;
				routerMissed = false;
			}
			if (Sent == 0)
			{
				Began = now;
			}
			last = now;
			Sent++;
			routerAnswers = routerAnswers || router.HasValue;
			if (target.HasValue)
			{
				sum += target.Value;
				Slowest = Math.Max(Slowest, target.Value);
				Cut ended = Open;
				misses = 0;
				firstMiss = null;
				routerMissed = false;
				if (ended != null)
				{
					ended.To = now;
				}
				return ended;
			}
			Lost++;
			misses++;
			firstMiss = firstMiss ?? now;
			// Some routers never answer ping, so only one that has answered before can be blamed.
			routerMissed = routerMissed || (routerAnswers && !router.HasValue);
			// A single lost packet is normal; two in a row are a cut.
			if (misses == 2)
			{
				Cut cut = new Cut { From = firstMiss.Value, Router = routerMissed };
				Cuts.Add(cut);
				return cut;
			}
			return null;
		}

		public static string Span(TimeSpan t, bool ar)
		{
			int seconds = (int)Math.Round(t.TotalSeconds);
			if (seconds < 60)
			{
				return seconds + (ar ? " ثانية" : " s");
			}
			// Worked out from the rounded seconds: 59.6 s is one minute, not "0 min 0 s".
			string text = seconds / 60 % 60 + (ar ? " دقيقة و " : " min ") + seconds % 60 + (ar ? " ثانية" : " s");
			return (seconds < 3600) ? text : (seconds / 3600 + (ar ? " ساعة و " : " h ") + text);
		}

		// The time of the last reading, which is when the watch ended.
		public DateTime? Last
		{
			get
			{
				return last;
			}
		}

		public void Save(string path, string target, bool ar)
		{
			Func<DateTime, string> time = (DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
			DateTime end = last ?? DateTime.Now;
			string title = ar ? "تقرير مراقبة الاتصال" : "Connection report";
			ReportPages report = new ReportPages(ar);
			report.Title(title, "IT Core  ·  " + time(DateTime.Now));
			TimeSpan down = TimeSpan.FromSeconds(Cuts.Sum((Cut c) => Math.Round(((c.To ?? end) - c.From).TotalSeconds)));
			report.Banner((Cuts.Count == 0) ? (ar ? "لم يحدث أي انقطاع" : "No cuts") : (ar ? ("عدد الانقطاعات: " + Cuts.Count + "، ومجموع مدتها " + Span(down, ar)) : ("Cuts: " + Cuts.Count + ", " + Span(down, ar) + " in total")), (Cuts.Count == 0) ? Mark.Good : Mark.Bad);
			report.Head(ar ? "الملخص" : "Summary");
			report.Row(ar ? "العنوان المراقب" : "Address", target, Mark.None, null);
			report.Row(ar ? "اسم الجهاز" : "Computer", Environment.MachineName, Mark.None, null);
			report.Row(ar ? "البداية" : "Began", time(Began), Mark.None, null);
			report.Row(ar ? "النهاية" : "Ended", time(end), Mark.None, null);
			report.Row(ar ? "الفقد" : "Loss", ((Sent == 0) ? 0.0 : (100.0 * Lost / Sent)).ToString("0.0", CultureInfo.InvariantCulture) + "%  (" + Lost + " / " + Sent + ")", Mark.None, null);
			report.Row(ar ? "متوسط الاستجابة" : "Average reply", Average + " ms", Mark.None, null);
			report.Row(ar ? "الأبطأ" : "Slowest", Slowest + " ms", Mark.None, null);
			if (Cuts.Count > 0)
			{
				report.Head(ar ? "الانقطاعات" : "Cuts");
				report.Cells(true, ar ? "من" : "From", ar ? "إلى" : "To", ar ? "المدة" : "Length", ar ? "السبب" : "Cause");
				foreach (Cut cut in Cuts)
				{
					report.Cells(false, time(cut.From), cut.To.HasValue ? time(cut.To.Value) : (ar ? "لم يعد حتى النهاية" : "Not back by the end"), Span((cut.To ?? end) - cut.From, ar), cut.Router ? (ar ? "الراوتر أو الكيبل" : "Router or cable") : (ar ? "الإنترنت أو العنوان" : "Internet or address"));
				}
			}
			report.Save(path, title);
		}

		public static long? Ping(string host)
		{
			try
			{
				using (Ping ping = new Ping())
				{
					PingReply reply = ping.Send(host, 1000);
					return (reply.Status == IPStatus.Success) ? reply.RoundtripTime : (long?)null;
				}
			}
			catch (Exception)
			{
				// Whatever went wrong, there was no answer; the watch must not stop because of it.
				return null;
			}
		}

		public static string Router()
		{
			try
			{
				IPAddress address = (from n in NetworkInterface.GetAllNetworkInterfaces()
					where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
					from g in n.GetIPProperties().GatewayAddresses
					where g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)
					select g.Address).FirstOrDefault();
				return (address == null) ? null : address.ToString();
			}
			catch (NetworkInformationException)
			{
				return null;
			}
		}
	}
}
