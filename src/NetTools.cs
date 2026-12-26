using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace DeviceInfo
{
	public static class NetTools
	{
		private static bool PingOk(IPAddress a, out long ms)
		{
			ms = 0L;
			try
			{
				using (Ping ping = new Ping())
				{
					for (int i = 0; i < 2; i++)
					{
						PingReply pingReply = ping.Send(a, 1500);
						if (pingReply != null && pingReply.Status == IPStatus.Success)
						{
							ms = pingReply.RoundtripTime;
							return true;
						}
					}
				}
			}
			catch (PingException)
			{
			}
			return false;
		}

		public static bool Port(string host, int port, int timeout)
		{
			try
			{
				using (TcpClient tcpClient = new TcpClient(AddressFamily.InterNetwork))
				{
					Task task = tcpClient.ConnectAsync(host, port);
					if (task.Wait(timeout))
					{
						return tcpClient.Connected;
					}
					task.ContinueWith((Task x) => x.Exception);
					return false;
				}
			}
			catch (Exception)
			{
				return false;
			}
		}

		public static void Diagnose(Action<string> log, bool ar)
		{
			Func<string, string, string> func = (string a, string e) => (!ar) ? e : a;
			NetworkInterface networkInterface = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
				orderby n.GetIPProperties().GatewayAddresses.Count descending
				select n).FirstOrDefault();
			if (networkInterface == null)
			{
				log(func("✗ لا يوجد اتصال: تأكد من الكيبل أو الواي فاي.", "✗ Not connected: check the cable or Wi-Fi."));
				return;
			}
			log(func("✓ المحوّل متصل: ", "✓ Adapter connected: ") + networkInterface.Description);
			IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
			IPAddress iPAddress = iPProperties.UnicastAddresses.Select((UnicastIPAddressInformation u) => u.Address).FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork);
			if (iPAddress != null && iPAddress.ToString().StartsWith("169.254."))
			{
				log(func("✗ الجهاز لم يحصل على عنوان IP من الراوتر. جرّب «تجديد عنوان IP».", "✗ No IP address from the router. Try \"Renew IP address\"."));
				return;
			}
			if (iPAddress != null)
			{
				log(func("✓ عنوان الجهاز: ", "✓ Address: ") + iPAddress);
			}
			IPAddress iPAddress2 = iPProperties.GatewayAddresses.Select((GatewayIPAddressInformation g) => g.Address).FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork);
			long ms;
			if (iPAddress2 == null)
			{
				log(func("! لا توجد بوابة (راوتر) محددة.", "! No gateway (router) is set."));
			}
			else if (PingOk(iPAddress2, out ms))
			{
				log(func("✓ الراوتر يرد خلال ", "✓ Router answers in ") + ms + func(" ملي ثانية", " ms"));
			}
			else
			{
				log(func("! الراوتر لا يرد على Ping (بعض الراوترات تمنعه).", "! Router does not answer ping (some block it)."));
			}
			bool flag = false;
			try
			{
				flag = Dns.GetHostAddresses("www.msftconnecttest.com").Length > 0;
			}
			catch (SocketException)
			{
			}
			if (!flag)
			{
				log(PingOk(IPAddress.Parse("1.1.1.1"), out ms) ? func("✗ الإنترنت يعمل لكن DNS لا يعمل. جرّب «مسح ذاكرة DNS» أو غيّر خادم DNS.", "✗ Internet works but DNS does not. Try \"Flush DNS\" or change the DNS server.") : func("✗ لا يوجد إنترنت بعد الراوتر. المشكلة من الراوتر أو مزود الخدمة.", "✗ No internet beyond the router. The problem is the router or the provider."));
				return;
			}
			log(func("✓ DNS يعمل", "✓ DNS works"));
			log(Port("www.msftconnecttest.com", 80, 4000) ? func("✓ الإنترنت يعمل. لا توجد مشكلة في الشبكة.", "✓ Internet works. No network problem found.") : func("✗ الموقع معروف لكن الاتصال ممنوع: افحص الجدار الناري أو البروكسي.", "✗ Name resolves but the connection is blocked: check the firewall or proxy."));
		}
	}
}
