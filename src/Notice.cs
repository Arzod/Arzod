using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	// Sends one message to every computer that is heard within a short time, or to a single one.
	public class Notice
	{
		// Name, address, and whether it was shown there or turned away.
		public Action<string, string, bool> Answered;

		// Its own name in the firewall, so that two senders do not close each other's door.
		public string Door = "message";

		private readonly HashSet<string> done = new HashSet<string>();

		private int busy;

		private volatile bool stopped;

		public void Stop()
		{
			stopped = true;
		}

		public void Run(Guid id, string text, DateTime? when, IPAddress only, int port, int milliseconds)
		{
			byte[] body = id.ToByteArray().Concat(Encoding.UTF8.GetBytes(Alert.Pack(text, when))).ToArray();
			Remote.Firewall(true, Door);
			try
			{
				Call.Gather(port, milliseconds, () => stopped, delegate(IPAddress a)
				{
					lock (done)
					{
						return (only == null || a.Equals(only)) && !done.Contains(a.ToString());
					}
				}, delegate(TcpClient client)
				{
					string address = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
					lock (done)
					{
						done.Add(address);
					}
					Interlocked.Increment(ref busy);
					new Thread((ThreadStart)delegate
					{
						Give(client, address, body, only != null);
					})
					{
						IsBackground = true
					}.Start();
				});
			}
			finally
			{
				// Closing the door now would cut those that are still being told.
				for (int i = 0; i < 50 && Volatile.Read(ref busy) > 0; i++)
				{
					Thread.Sleep(100);
				}
				Remote.Firewall(false, Door);
			}
		}

		private void Give(TcpClient client, string address, byte[] body, bool last)
		{
			try
			{
				using (Link link = Link.Ask(client, Remote.Me))
				{
					link.Send(Remote.Message, body);
					bool shown = link.Receive(1024).Type == Remote.Shown;
					Answered(link.Peer, address, shown);
					stopped |= last;
				}
			}
			catch (Exception)
			{
				// It will be heard again shortly, and gets another try.
				lock (done)
				{
					done.Remove(address);
				}
			}
			finally
			{
				client.Close();
				Interlocked.Decrement(ref busy);
			}
		}
	}
}
