using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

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
			return (int)t.TotalMinutes + (ar ? " دقيقة و " : " min ") + seconds % 60 + (ar ? " ثانية" : " s");
		}

		public string Csv(string target)
		{
			StringBuilder text = new StringBuilder("Target,From,To,Seconds,Cause\r\n");
			foreach (Cut cut in Cuts)
			{
				DateTime to = cut.To ?? DateTime.Now;
				text.Append(target).Append(',').Append(cut.From.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',').Append(to.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',').Append(((int)Math.Round((to - cut.From).TotalSeconds)).ToString(CultureInfo.InvariantCulture)).Append(',').Append(cut.Router ? "Router or cable" : "Internet provider or target").Append("\r\n");
			}
			return text.ToString();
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
