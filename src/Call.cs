using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	// Windows lets nobody in without an administrator, but lets every program out. So the computer that wants
	// help also says "I am here" on its network, the engineer's computer answers, and the first one calls it.
	public static class Call
	{
		private const int IdLength = 16;

		private static readonly byte[] Here = Encoding.ASCII.GetBytes("ITCORE-HERE-2");

		private static readonly byte[] Come = Encoding.ASCII.GetBytes("ITCORE-COME-2");

		// The computer being helped. Runs until told to stop.
		public static void Offer(int port, Func<bool> stopped, Func<bool> busy, Func<string> engineer, Action<IPAddress> answered)
		{
			byte[] id = new byte[IdLength];
			using (RandomNumberGenerator random = RandomNumberGenerator.Create())
			{
				random.GetBytes(id);
			}
			byte[] hello = Here.Concat(id).ToArray();
			using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
			{
				socket.EnableBroadcast = true;
				while (!stopped())
				{
					bool sent = false;
					if (!busy())
					{
						foreach (IPAddress target in Targets(engineer()))
						{
							try
							{
								socket.SendTo(hello, new IPEndPoint(target, port));
								sent = true;
							}
							catch (SocketException)
							{
								// This network is not there now; the others may be.
							}
						}
					}
					DateTime next = DateTime.UtcNow.AddMilliseconds(1500.0);
					while (!stopped() && DateTime.UtcNow < next)
					{
						IPEndPoint from = null;
						if (sent)
						{
							from = Read(socket, Come, id);
						}
						else
						{
							Thread.Sleep(100);
						}
						if (from != null && !busy())
						{
							answered(from.Address);
						}
					}
				}
			}
		}

		// The engineer's computer. Waits for the wanted computer to call, and for no other.
		public static TcpClient Wait(IPAddress wanted, int port, int milliseconds, Func<bool> stopped)
		{
			TcpListener listener = new TcpListener(IPAddress.Any, port);
			listener.Server.ExclusiveAddressUse = true;
			listener.Start(5);
			try
			{
				using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
				{
					socket.Bind(new IPEndPoint(IPAddress.Any, port));
					DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds);
					while (!stopped() && DateTime.UtcNow < end)
					{
						if (listener.Pending())
						{
							TcpClient client = listener.AcceptTcpClient();
							if (((IPEndPoint)client.Client.RemoteEndPoint).Address.Equals(wanted))
							{
								return client;
							}
							client.Close();
						}
						EndPoint from = new IPEndPoint(IPAddress.Any, 0);
						byte[] data = new byte[512];
						try
						{
							if (!socket.Poll(100000, SelectMode.SelectRead))
							{
								continue;
							}
							int length = socket.ReceiveFrom(data, ref from);
							if (length == Here.Length + IdLength && Starts(data, Here) && ((IPEndPoint)from).Address.Equals(wanted))
							{
								socket.SendTo(Come.Concat(data.Skip(Here.Length).Take(IdLength)).ToArray(), from);
							}
						}
						catch (SocketException)
						{
							// Windows reports an earlier answer that did not arrive. Keep waiting.
						}
					}
				}
			}
			finally
			{
				listener.Stop();
			}
			return null;
		}

		private static IPEndPoint Read(Socket socket, byte[] start, byte[] id)
		{
			try
			{
				if (!socket.Poll(100000, SelectMode.SelectRead))
				{
					return null;
				}
				EndPoint from = new IPEndPoint(IPAddress.Any, 0);
				byte[] data = new byte[512];
				int length = socket.ReceiveFrom(data, ref from);
				// Only somebody who heard this very offer knows its number.
				bool right = length == start.Length + IdLength && Starts(data, start) && data.Skip(start.Length).Take(IdLength).SequenceEqual(id);
				return right ? (IPEndPoint)from : null;
			}
			catch (SocketException)
			{
				return null;
			}
		}

		private static bool Starts(byte[] data, byte[] start)
		{
			return data.Take(start.Length).SequenceEqual(start);
		}

		private static List<IPAddress> Targets(string engineer)
		{
			List<IPAddress> targets = new List<IPAddress>();
			IPAddress named;
			if (Remote.TryAddress(engineer, out named))
			{
				targets.Add(named);
			}
			try
			{
				foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
				{
					try
					{
						if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
						{
							targets.AddRange(n.GetIPProperties().UnicastAddresses.Where((UnicastIPAddressInformation a) => a.Address.AddressFamily == AddressFamily.InterNetwork && a.IPv4Mask != null).Select((UnicastIPAddressInformation a) => Everyone(a.Address, a.IPv4Mask)));
						}
					}
					catch (Exception)
					{
						// This adapter tells nothing; the others still may.
					}
				}
			}
			catch (NetworkInformationException)
			{
			}
			targets.Add(IPAddress.Broadcast);
			return targets.Distinct().ToList();
		}

		// The address that reaches every computer of a network.
		public static IPAddress Everyone(IPAddress own, IPAddress mask)
		{
			byte[] a = own.GetAddressBytes();
			byte[] m = mask.GetAddressBytes();
			return new IPAddress(a.Select((byte b, int i) => (byte)(b | (byte)~m[i])).ToArray());
		}
	}
}
