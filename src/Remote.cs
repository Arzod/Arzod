using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	public static class Remote
	{
		public const int Port = 47800;

		// Where the engineer waits for a computer that cannot be entered directly.
		public const int CallPort = 47801;

		public const byte Accepted = 1;

		public const byte Refused = 2;

		public const byte Bye = 3;

		public const byte Ping = 4;

		// Host to helper: number of screens, which one, width, height.
		public const byte Layout = 5;

		public const byte Picture = 6;

		public const byte Protected = 7;

		// Helper to host.
		public const byte Seen = 20;

		public const byte Mouse = 21;

		public const byte Key = 22;

		public const byte Clip = 23;

		public const byte Screen = 24;

		public const byte Release = 25;

		// The first words after the greeting say what the engineer wants.
		public const byte Request = 40;

		public const byte Message = 41;

		public const byte Shown = 42;

		public const byte Busy = 43;

		public const int AnswerSeconds = 60;

		public const int BiggestPicture = 64 * 1024 * 1024;

		private const string Rule = "IT Core Remote Support";

		public static string Me
		{
			get
			{
				return Environment.MachineName + " - " + Environment.UserName;
			}
		}

		public static List<string> Addresses()
		{
			List<string> main = new List<string>();
			List<string> rest = new List<string>();
			try
			{
				foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
				{
					try
					{
						if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback)
						{
							continue;
						}
						IPInterfaceProperties about = n.GetIPProperties();
						bool routed = about.GatewayAddresses.Any((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
						(routed ? main : rest).AddRange(about.UnicastAddresses.Where((UnicastIPAddressInformation a) => a.Address.AddressFamily == AddressFamily.InterNetwork).Select((UnicastIPAddressInformation a) => a.Address.ToString()));
					}
					catch (NetworkInformationException)
					{
						// This adapter tells nothing; the others still may.
					}
				}
				if (main.Count + rest.Count == 0)
				{
					rest.AddRange(Dns.GetHostAddresses("").Where((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)).Select((IPAddress a) => a.ToString()));
				}
			}
			catch (Exception)
			{
			}
			// A virtual adapter has no router, and its address would only mislead.
			return (main.Count > 0) ? main : rest;
		}

		public static bool TryAddress(string text, out IPAddress address)
		{
			address = null;
			return text != null && text.Split('.').Length == 4 && IPAddress.TryParse(text, out address) && address.AddressFamily == AddressFamily.InterNetwork;
		}

		// Opens the Windows firewall for this program, only while it is needed. The door has no name for the
		// computer being helped. Each of the engineer's has its own, so closing one leaves the others open.
		public static void Firewall(bool open, string door)
		{
			if (!Admin.IsAdmin)
			{
				return;
			}
			string rule = Rule + ((door == "") ? "" : (" (" + door + ")"));
			Netsh("delete rule name=\"" + rule + "\"");
			if (open)
			{
				foreach (string kind in (door == "") ? new string[1] { "TCP" } : new string[2] { "TCP", "UDP" })
				{
					Netsh("add rule name=\"" + rule + "\" dir=in action=allow protocol=" + kind + " localport=" + ((door == "") ? Port : CallPort) + " program=\"" + Assembly.GetExecutingAssembly().Location + "\"");
				}
			}
		}

		private static void Netsh(string words)
		{
			try
			{
				using (Process process = Process.Start(new ProcessStartInfo("netsh.exe", "advfirewall firewall " + words) { UseShellExecute = false, CreateNoWindow = true }))
				{
					process.WaitForExit(10000);
				}
			}
			catch (Win32Exception)
			{
				// Then the other way of connecting is left.
			}
		}

		public static byte[] Numbers(params int[] numbers)
		{
			byte[] data = new byte[numbers.Length * 4];
			Buffer.BlockCopy(numbers, 0, data, 0, data.Length);
			return data;
		}

		public static int[] Numbers(byte[] data, int count)
		{
			if (data.Length != count * 4)
			{
				throw new InvalidDataException("REMOTE_SIZE");
			}
			int[] numbers = new int[count];
			Buffer.BlockCopy(data, 0, numbers, 0, data.Length);
			return numbers;
		}
	}

	public class RemoteRequest
	{
		public string Name;

		public string Address;

		// Null until the person at this computer answers.
		public bool? Answer;

		// Raised when the question no longer matters.
		public Action Over = delegate
		{
		};
	}

	// The computer being helped. Nothing is shown or controlled until its user agrees, each time.
	public class RemoteHost
	{
		public Action<RemoteRequest> Asked;

		public Action<RemoteRequest> Started;

		public Action Ended;

		public Action<string> ClipText;

		// Name, address and words of a message.
		public Action<string, string, string, DateTime?> Noticed;

		// Whether this address may send messages.
		public Func<string, bool> Allowed = (string address) => true;

		// The engineer's address, or several, only needed on another network, where an offer to everyone does not arrive.
		public volatile string Engineer;

		private readonly object gate = new object();

		private readonly Dictionary<string, DateTime> refused = new Dictionary<string, DateTime>();

		private TcpListener listener;

		private RSACryptoServiceProvider key;

		private Link current;

		private readonly List<Guid> told = new List<Guid>();

		private bool asking;

		private volatile bool calling;

		private int greeting;

		private volatile bool stopped;

		// Without an administrator nobody can come in, and trying to listen only makes Windows ask for one.
		public void Start(IPAddress address, int port, int callPort, bool listen)
		{
			key = Link.NewKey();
			if (listen)
			{
				listener = new TcpListener(address, port);
				listener.Server.ExclusiveAddressUse = true;
				listener.Start(5);
				new Thread(Listen) { IsBackground = true }.Start();
			}
			new Thread((ThreadStart)delegate
			{
				while (!stopped)
				{
					try
					{
						Call.Offer(callPort, () => stopped, () => calling, () => Engineer, delegate(IPAddress engineer)
						{
							CallBack(engineer, callPort);
						});
					}
					catch (Exception)
					{
						// The network may be changing. Offer again.
						Thread.Sleep(2000);
					}
				}
			})
			{
				IsBackground = true
			}.Start();
		}

		private void CallBack(IPAddress engineer, int port)
		{
			calling = true;
			TcpClient client = new TcpClient(AddressFamily.InterNetwork);
			try
			{
				IAsyncResult going = client.BeginConnect(engineer, port, null, null);
				if (going.AsyncWaitHandle.WaitOne(4000))
				{
					client.EndConnect(going);
					Welcome(client);
					return;
				}
			}
			catch (Exception)
			{
				// The engineer has just stopped asking.
			}
			calling = false;
			client.Close();
		}

		public void Stop()
		{
			stopped = true;
			if (listener != null)
			{
				listener.Stop();
			}
			Drop();
		}

		// Ends the visit and goes on accepting requests.
		public void Drop()
		{
			Link link = current;
			if (link != null)
			{
				link.Dispose();
			}
		}

		private void Listen()
		{
			while (!stopped)
			{
				TcpClient client;
				try
				{
					client = listener.AcceptTcpClient();
				}
				catch (Exception)
				{
					if (stopped)
					{
						return;
					}
					Thread.Sleep(200);
					continue;
				}
				Welcome(client);
			}
		}

		private void Welcome(TcpClient client)
		{
			if (Interlocked.Increment(ref greeting) > 8)
			{
				Interlocked.Decrement(ref greeting);
				calling = false;
				client.Close();
				return;
			}
			new Thread((ThreadStart)delegate
			{
				try
				{
					Greet(client);
				}
				catch (Exception)
				{
					// A failed or broken visit must not stop the next one.
				}
				finally
				{
					client.Close();
					calling = false;
					Interlocked.Decrement(ref greeting);
				}
			})
			{
				IsBackground = true
			}.Start();
		}

		private void Greet(TcpClient client)
		{
			string address = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
			using (Link link = Link.Answer(client, key, Remote.Me))
			{
				Packet first = link.Receive(8192);
				calling = false;
				if (first.Type == Remote.Message)
				{
					Hear(link, address, first.Body);
				}
				else if (first.Type == Remote.Request)
				{
					Admit(link, address);
				}
			}
		}

		private void Hear(Link link, string address, byte[] body)
		{
			DateTime? when = null;
			string text = (body.Length > 16) ? Alert.Unpack(Encoding.UTF8.GetString(body, 16, body.Length - 16), out when) : "";
			if (text.Length == 0 || Noticed == null || !Allowed(address))
			{
				link.Send(Remote.Refused, null);
				return;
			}
			bool first;
			Guid id = new Guid(body.Take(16).ToArray());
			lock (told)
			{
				// A computer with two network adapters is told twice, and shows it once.
				first = !told.Contains(id);
				if (first)
				{
					told.Add(id);
					if (told.Count > 50)
					{
						told.RemoveAt(0);
					}
				}
			}
			if (first)
			{
				Noticed(link.Peer, address, text, when);
			}
			link.Send(Remote.Shown, null);
		}

		private void Admit(Link link, string address)
		{
			bool mine = false;
			lock (gate)
			{
				DateTime until;
				bool wait = refused.TryGetValue(address, out until) && until > DateTime.UtcNow;
				if (!asking && !wait)
				{
					asking = true;
					mine = true;
				}
			}
			if (!mine)
			{
				link.Send(Remote.Busy, null);
				return;
			}
			try
			{
				RemoteRequest request = new RemoteRequest { Name = link.Peer, Address = address };
				if (!Wait(link, request))
				{
					return;
				}
				current = link;
				try
				{
					if (!stopped)
					{
						Visit(link, request);
					}
				}
				finally
				{
					current = null;
					Ended();
				}
			}
			finally
			{
				lock (gate)
				{
					asking = false;
				}
			}
		}

		private bool Wait(Link link, RemoteRequest request)
		{
			Stopwatch clock = Stopwatch.StartNew();
			Asked(request);
			try
			{
				while (!request.Answer.HasValue && clock.Elapsed.TotalSeconds < Remote.AnswerSeconds && !link.Gone && !stopped)
				{
					Thread.Sleep(100);
				}
			}
			finally
			{
				request.Over();
			}
			if (request.Answer == true && !link.Gone && !stopped)
			{
				return true;
			}
			if (request.Answer == false)
			{
				lock (gate)
				{
					// No asking again and again until the user gives in.
					refused[request.Address] = DateTime.UtcNow.AddSeconds(30.0);
				}
			}
			if (!link.Gone)
			{
				link.Send(Remote.Refused, null);
			}
			return false;
		}

		private void Visit(Link link, RemoteRequest request)
		{
			RemoteInput input = new RemoteInput();
			int wanted = 0;
			int unseen = 0;
			Rectangle area = Rectangle.Empty;
			bool over = false;
			link.ReadLimit = 20000;
			link.Send(Remote.Accepted, null);
			Started(request);
			Thread pictures = new Thread((ThreadStart)delegate
			{
				Stopwatch quiet = Stopwatch.StartNew();
				bool shielded = false;
				try
				{
					using (ScreenSource source = new ScreenSource())
					{
						while (!Volatile.Read(ref over))
						{
							// Wait for the helper to catch up, or a slow network would show the past.
							if (Volatile.Read(ref unseen) < 2)
							{
								byte[] picture = null;
								int index = Volatile.Read(ref wanted);
								try
								{
									if (source.Aim(index))
									{
										area = source.Area;
										link.Send(Remote.Layout, Remote.Numbers(ScreenSource.Count, index, source.Area.Width, source.Area.Height));
									}
									picture = source.Next();
									shielded = false;
								}
								catch (Win32Exception)
								{
									// The lock screen and administrator prompts are shown by Windows alone.
									if (!shielded)
									{
										shielded = true;
										link.Send(Remote.Protected, null);
									}
									Thread.Sleep(300);
								}
								if (picture != null)
								{
									Interlocked.Increment(ref unseen);
									link.Send(Remote.Picture, picture);
									quiet.Restart();
								}
							}
							if (quiet.ElapsedMilliseconds > 3000)
							{
								link.Send(Remote.Ping, null);
								quiet.Restart();
							}
							Thread.Sleep(30);
						}
					}
				}
				catch (Exception)
				{
					link.Dispose();
				}
			})
			{
				IsBackground = true
			};
			pictures.Start();
			try
			{
				while (true)
				{
					Packet packet = link.Receive(1024 * 1024);
					switch (packet.Type)
					{
					case Remote.Bye:
						return;
					case Remote.Seen:
						Interlocked.Decrement(ref unseen);
						break;
					case Remote.Mouse:
					{
						int[] n = Remote.Numbers(packet.Body, 4);
						input.Mouse(n[0], n[1], Math.Max(0, Math.Min(65535, n[2])), Math.Max(0, Math.Min(65535, n[3])), area);
						break;
					}
					case Remote.Key:
						if (packet.Body.Length == 2 && packet.Body[0] != 0)
						{
							input.Key(packet.Body[0], packet.Body[1] == 1);
						}
						break;
					case Remote.Clip:
						ClipText(Encoding.UTF8.GetString(packet.Body));
						break;
					case Remote.Screen:
						Volatile.Write(ref wanted, Remote.Numbers(packet.Body, 1)[0]);
						break;
					case Remote.Release:
						input.ReleaseAll();
						break;
					}
				}
			}
			finally
			{
				Volatile.Write(ref over, true);
				input.ReleaseAll();
				link.Dispose();
			}
		}
	}

	// The computer giving help.
	public class RemoteHelper
	{
		public Action<int, int, int, int> Layout;

		public Action<List<ScreenSource.Piece>> Picture;

		public Action Protected;

		private readonly Queue<Packet> waiting = new Queue<Packet>();

		private Link link;

		private TcpClient client;

		private volatile bool stopped;

		private volatile bool running;

		private volatile bool opened;

		public Link Line
		{
			get
			{
				return link;
			}
		}

		public void Connect(IPAddress host, int port, int callPort)
		{
			client = new TcpClient(AddressFamily.InterNetwork);
			Exception direct = null;
			try
			{
				IAsyncResult going = client.BeginConnect(host, port, null, null);
				if (!going.AsyncWaitHandle.WaitOne(2500))
				{
					throw new TimeoutException("REMOTE_NONE");
				}
				client.EndConnect(going);
			}
			catch (Exception ex)
			{
				client.Close();
				direct = ex;
			}
			if (direct != null && !stopped)
			{
				// It cannot be entered from here, so let it call.
				opened = true;
				Remote.Firewall(true, "engineer");
				client = Call.Wait(host, callPort, 12000, () => stopped);
				if (client == null)
				{
					throw direct;
				}
			}
			if (stopped)
			{
				client.Close();
				Shut();
				throw new ObjectDisposedException("client");
			}
			link = Link.Ask(client, Remote.Me);
			link.Send(Remote.Request, null);
		}

		private void Shut()
		{
			if (opened)
			{
				Remote.Firewall(false, "engineer");
			}
		}

		// True when the user of the other computer agreed.
		public bool Agreed()
		{
			link.ReadLimit = (Remote.AnswerSeconds + 15) * 1000;
			byte answer = link.Receive(1024).Type;
			if (answer == Remote.Busy)
			{
				throw new InvalidDataException("REMOTE_BUSY");
			}
			return answer == Remote.Accepted;
		}

		public void Stop()
		{
			if (stopped)
			{
				return;
			}
			stopped = true;
			lock (waiting)
			{
				Monitor.Pulse(waiting);
			}
			TcpClient old = client;
			Link line = link;
			// Says goodbye, so the other computer frees its keys and takes its bar down at once.
			// On its own thread, because a dead network would hold the window up.
			new Thread((ThreadStart)delegate
			{
				if (running && line != null)
				{
					using (new Timer(delegate
					{
						old.Close();
					}, null, 1500, Timeout.Infinite))
					{
						try
						{
							line.Send(Remote.Bye, null);
							old.Client.Shutdown(SocketShutdown.Both);
						}
						catch (Exception)
						{
						}
					}
				}
				if (old != null)
				{
					old.Close();
				}
				Shut();
			}).Start();
		}

		public void Post(byte type, byte[] body)
		{
			lock (waiting)
			{
				// Only the newest place of the mouse matters when the network is behind.
				if (type == Remote.Mouse && body[0] == RemoteInput.Move && waiting.Count > 0)
				{
					Packet last = waiting.Last();
					if (last.Type == Remote.Mouse && last.Body[0] == RemoteInput.Move)
					{
						last.Body = body;
						return;
					}
				}
				waiting.Enqueue(new Packet { Type = type, Body = body });
				Monitor.Pulse(waiting);
			}
		}

		// Runs until the visit ends.
		public void Run()
		{
			running = true;
			link.ReadLimit = 20000;
			Thread sender = new Thread((ThreadStart)delegate
			{
				try
				{
					while (!stopped)
					{
						Packet packet = null;
						lock (waiting)
						{
							if (waiting.Count == 0)
							{
								Monitor.Wait(waiting, 3000);
							}
							if (waiting.Count > 0)
							{
								packet = waiting.Dequeue();
							}
						}
						if (!stopped)
						{
							link.Send((packet == null) ? Remote.Ping : packet.Type, (packet == null) ? null : packet.Body);
						}
					}
				}
				catch (Exception)
				{
					client.Close();
				}
			})
			{
				IsBackground = true
			};
			sender.Start();
			int width = 0;
			int height = 0;
			try
			{
				while (!stopped)
				{
					Packet packet = link.Receive(Remote.BiggestPicture);
					switch (packet.Type)
					{
					case Remote.Layout:
					{
						int[] n = Remote.Numbers(packet.Body, 4);
						if (n[2] < 1 || n[3] < 1 || n[2] > 16384 || n[3] > 16384 || n[0] < 1 || n[0] > 32)
						{
							throw new InvalidDataException("REMOTE_SIZE");
						}
						width = n[2];
						height = n[3];
						Layout(n[0], n[1], width, height);
						break;
					}
					case Remote.Picture:
						Picture(ScreenSource.Unpack(packet.Body, width, height));
						Post(Remote.Seen, null);
						break;
					case Remote.Protected:
						Protected();
						break;
					}
				}
			}
			finally
			{
				Stop();
			}
		}
	}
}
