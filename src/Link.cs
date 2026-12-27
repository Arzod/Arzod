using System;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DeviceInfo
{
	public class Packet
	{
		public byte Type;

		public byte[] Body;
	}

	// An encrypted line between two copies of IT Core. Both sides show the same six digits. If somebody
	// sits between them the digits differ, so the two people must compare them before one agrees.
	public sealed class Link : IDisposable
	{
		private const string Magic = "ITCORE-REMOTE-1";

		private const int KeyBits = 2048;

		private readonly TcpClient client;

		private readonly NetworkStream stream;

		private readonly object sending = new object();

		private byte[] sendKey;

		private byte[] sendMac;

		private byte[] readKey;

		private byte[] readMac;

		private long sent;

		private long received;

		public string Peer { get; private set; }

		public string Code { get; private set; }

		private Link(TcpClient client)
		{
			this.client = client;
			client.NoDelay = true;
			stream = client.GetStream();
			stream.ReadTimeout = 10000;
			stream.WriteTimeout = 15000;
		}

		public static RSACryptoServiceProvider NewKey()
		{
			return new RSACryptoServiceProvider(KeyBits) { PersistKeyInCsp = false };
		}

		// The side that asks. It first sends only a hash of its secret, so neither side can pick
		// its numbers after seeing the other's to make the six digits come out equal.
		public static Link Ask(TcpClient client, string name)
		{
			Link link = new Link(client);
			using (link.Deadline())
			{
				byte[] nonce = Random(32);
				byte[] secret = Random(32);
				byte[] first = Join(Text(Magic), Hash(nonce, secret), Text(name));
				link.WriteRaw(first);
				byte[] second = link.ReadRaw();
				using (BinaryReader reader = new BinaryReader(new MemoryStream(second)))
				{
					if (ReadText(reader) != Magic)
					{
						throw new InvalidDataException("REMOTE_BUSY");
					}
					ReadPart(reader, 32);
					RSAParameters key = new RSAParameters { Modulus = ReadPart(reader, KeyBits / 8), Exponent = ReadPart(reader, 0) };
					link.Peer = Clean(ReadText(reader));
					using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider { PersistKeyInCsp = false })
					{
						rsa.ImportParameters(key);
						byte[] third = Join(nonce, rsa.Encrypt(secret, true));
						link.WriteRaw(third);
						link.Finish(first, second, third, nonce, secret, true);
					}
				}
			}
			return link;
		}

		// The side that is asked.
		public static Link Answer(TcpClient client, RSACryptoServiceProvider key, string name)
		{
			Link link = new Link(client);
			using (link.Deadline())
			{
				byte[] first = link.ReadRaw();
				byte[] promise;
				using (BinaryReader reader = new BinaryReader(new MemoryStream(first)))
				{
					if (ReadText(reader) != Magic)
					{
						throw new InvalidDataException("REMOTE_VERSION");
					}
					promise = ReadPart(reader, 32);
					link.Peer = Clean(ReadText(reader));
				}
				RSAParameters open = key.ExportParameters(false);
				byte[] second = Join(Text(Magic), Random(32), open.Modulus, open.Exponent, Text(name));
				link.WriteRaw(second);
				byte[] third = link.ReadRaw();
				using (BinaryReader reader = new BinaryReader(new MemoryStream(third)))
				{
					byte[] nonce = ReadPart(reader, 32);
					byte[] secret = key.Decrypt(ReadPart(reader, KeyBits / 8), true);
					if (!Same(promise, Hash(nonce, secret)))
					{
						throw new CryptographicException("REMOTE_PROMISE");
					}
					link.Finish(first, second, third, nonce, secret, false);
				}
			}
			return link;
		}

		public static void Refuse(TcpClient client)
		{
			using (Link link = new Link(client))
			{
				link.WriteRaw(Join(Text("BUSY")));
			}
		}

		private void Finish(byte[] first, byte[] second, byte[] third, byte[] nonce, byte[] secret, bool asked)
		{
			byte[] digits = Hash(Text("code"), first, second, nonce);
			uint number = (uint)((digits[0] << 24) | (digits[1] << 16) | (digits[2] << 8) | digits[3]) % 1000000u;
			Code = number.ToString("000 000", System.Globalization.CultureInfo.InvariantCulture);
			byte[] all = Hash(first, second, third);
			Func<string, byte[]> make = delegate(string use)
			{
				using (HMACSHA256 mac = new HMACSHA256(secret))
				{
					return mac.ComputeHash(Join(Text(use), all));
				}
			};
			string mine = asked ? "asker" : "host";
			string theirs = asked ? "host" : "asker";
			sendKey = make(mine + " key");
			sendMac = make(mine + " mac");
			readKey = make(theirs + " key");
			readMac = make(theirs + " mac");
		}

		// Reads have their own limit, but somebody sending a byte at a time could stretch them for ever.
		private Timer Deadline()
		{
			return new Timer(delegate
			{
				client.Close();
			}, null, 15000, Timeout.Infinite);
		}

		public int ReadLimit
		{
			set
			{
				stream.ReadTimeout = value;
			}
		}

		// True when the other side has hung up.
		public bool Gone
		{
			get
			{
				try
				{
					return client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0;
				}
				catch (Exception)
				{
					return true;
				}
			}
		}

		public void Send(byte type, byte[] body)
		{
			body = body ?? new byte[0];
			lock (sending)
			{
				using (Aes aes = Aes.Create())
				{
					aes.Key = sendKey;
					aes.GenerateIV();
					byte[] plain = new byte[body.Length + 1];
					plain[0] = type;
					Buffer.BlockCopy(body, 0, plain, 1, body.Length);
					byte[] hidden;
					using (ICryptoTransform work = aes.CreateEncryptor())
					{
						hidden = work.TransformFinalBlock(plain, 0, plain.Length);
					}
					byte[] packet = new byte[4 + 16 + hidden.Length + 32];
					Buffer.BlockCopy(BitConverter.GetBytes(packet.Length - 4), 0, packet, 0, 4);
					Buffer.BlockCopy(aes.IV, 0, packet, 4, 16);
					Buffer.BlockCopy(hidden, 0, packet, 20, hidden.Length);
					Buffer.BlockCopy(Seal(sendMac, sent++, packet, 20 + hidden.Length), 0, packet, 20 + hidden.Length, 32);
					stream.Write(packet, 0, packet.Length);
				}
			}
		}

		public Packet Receive(int most)
		{
			byte[] size = ReadExactly(4);
			int length = BitConverter.ToInt32(size, 0);
			if (length < 64 || length > most + 128)
			{
				throw new InvalidDataException("REMOTE_SIZE");
			}
			byte[] rest = ReadExactly(length);
			byte[] packet = new byte[length + 4];
			Buffer.BlockCopy(size, 0, packet, 0, 4);
			Buffer.BlockCopy(rest, 0, packet, 4, length);
			byte[] seal = new byte[32];
			Buffer.BlockCopy(packet, packet.Length - 32, seal, 0, 32);
			// The count is in the seal, so a packet cannot be repeated, dropped or moved.
			if (!Same(seal, Seal(readMac, received++, packet, packet.Length - 32)))
			{
				throw new CryptographicException("REMOTE_SEAL");
			}
			using (Aes aes = Aes.Create())
			{
				aes.Key = readKey;
				byte[] iv = new byte[16];
				Buffer.BlockCopy(packet, 4, iv, 0, 16);
				aes.IV = iv;
				using (ICryptoTransform work = aes.CreateDecryptor())
				{
					byte[] plain = work.TransformFinalBlock(packet, 20, packet.Length - 52);
					byte[] body = new byte[plain.Length - 1];
					Buffer.BlockCopy(plain, 1, body, 0, body.Length);
					return new Packet { Type = plain[0], Body = body };
				}
			}
		}

		public void Dispose()
		{
			client.Close();
		}

		private static byte[] Seal(byte[] key, long count, byte[] packet, int length)
		{
			using (HMACSHA256 mac = new HMACSHA256(key))
			{
				mac.TransformBlock(BitConverter.GetBytes(count), 0, 8, null, 0);
				mac.TransformFinalBlock(packet, 0, length);
				return mac.Hash;
			}
		}

		private byte[] ReadExactly(int count)
		{
			byte[] data = new byte[count];
			int at = 0;
			while (at < count)
			{
				int got = stream.Read(data, at, count - at);
				if (got == 0)
				{
					throw new EndOfStreamException();
				}
				at += got;
			}
			return data;
		}

		private void WriteRaw(byte[] data)
		{
			byte[] packet = new byte[data.Length + 4];
			Buffer.BlockCopy(BitConverter.GetBytes(data.Length), 0, packet, 0, 4);
			Buffer.BlockCopy(data, 0, packet, 4, data.Length);
			stream.Write(packet, 0, packet.Length);
		}

		private byte[] ReadRaw()
		{
			int length = BitConverter.ToInt32(ReadExactly(4), 0);
			if (length < 1 || length > 4096)
			{
				throw new InvalidDataException("REMOTE_VERSION");
			}
			return ReadExactly(length);
		}

		private static byte[] Random(int count)
		{
			byte[] data = new byte[count];
			using (RandomNumberGenerator random = RandomNumberGenerator.Create())
			{
				random.GetBytes(data);
			}
			return data;
		}

		private static byte[] Text(string text)
		{
			return Encoding.UTF8.GetBytes(text);
		}

		// Each part goes in with its length, so two different lists never give the same bytes.
		private static byte[] Join(params byte[][] parts)
		{
			using (MemoryStream all = new MemoryStream())
			{
				foreach (byte[] part in parts)
				{
					all.Write(BitConverter.GetBytes(part.Length), 0, 4);
					all.Write(part, 0, part.Length);
				}
				return all.ToArray();
			}
		}

		private static byte[] Hash(params byte[][] parts)
		{
			using (SHA256 hash = SHA256.Create())
			{
				return hash.ComputeHash(Join(parts));
			}
		}

		private static byte[] ReadPart(BinaryReader reader, int expected)
		{
			int length = reader.ReadInt32();
			if (length < 0 || length > 4096 || (expected > 0 && length != expected))
			{
				throw new InvalidDataException("REMOTE_VERSION");
			}
			byte[] data = reader.ReadBytes(length);
			if (data.Length != length)
			{
				throw new InvalidDataException("REMOTE_VERSION");
			}
			return data;
		}

		private static string ReadText(BinaryReader reader)
		{
			return Encoding.UTF8.GetString(ReadPart(reader, 0));
		}

		private static bool Same(byte[] a, byte[] b)
		{
			int wrong = a.Length ^ b.Length;
			for (int i = 0; i < a.Length && i < b.Length; i++)
			{
				wrong |= a[i] ^ b[i];
			}
			return wrong == 0;
		}

		// The name comes from the other computer: letters that could rearrange the question are dropped.
		private static string Clean(string name)
		{
			StringBuilder text = new StringBuilder();
			foreach (char c in name)
			{
				if (text.Length < 60 && (char.IsLetterOrDigit(c) || " -_.\\@".IndexOf(c) >= 0))
				{
					text.Append(c);
				}
			}
			return (text.Length == 0) ? "?" : text.ToString();
		}
	}
}
