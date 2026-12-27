using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DeviceInfo
{
	// Writes patterns to free memory and reads them back. Windows and open programs keep their part, so a clean
	// result is a good sign and not a proof; the Windows test before start-up covers all of it.
	public class MemoryTest
	{
		private const int Words = 8 * 1024 * 1024;

		public volatile bool Stop;

		public long Tested;

		public long Errors;

		public Action<int> Progress = delegate
		{
		};

		public void Run(long bytes)
		{
			List<ulong[]> blocks = new List<ulong[]>();
			try
			{
				for (long i = 0; i < Math.Max(1L, bytes / (Words * 8L)) && !Stop; i++)
				{
					blocks.Add(new ulong[Words]);
				}
			}
			catch (OutOfMemoryException)
			{
				// What was given is what gets tested.
			}
			if (blocks.Count == 0)
			{
				throw new InvalidOperationException("MEM_ROOM");
			}
			ulong[] patterns = new ulong[4] { 0x5555555555555555uL, 0xAAAAAAAAAAAAAAAAuL, 0uL, 0uL };
			int done = 0;
			ParallelOptions options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
			for (int pass = 0; pass < patterns.Length && !Stop; pass++)
			{
				int p = pass;
				Action<int, bool> step = delegate(int b, bool check)
				{
					if (!Stop)
					{
						if (check)
						{
							Interlocked.Add(ref Errors, Compare(blocks[b], p, patterns[p], b));
						}
						else
						{
							Fill(blocks[b], p, patterns[p], b);
						}
						Progress(Interlocked.Increment(ref done) * 100 / (blocks.Count * patterns.Length * 2));
					}
				};
				// All blocks are written before any is read, so the values really come back from memory.
				Parallel.For(0, blocks.Count, options, (int b) => step(b, false));
				Parallel.For(0, blocks.Count, options, (int b) => step(b, true));
			}
			Tested = blocks.Count * Words * 8L;
		}

		// The last two passes write each word's own place, and its opposite, to find crossed address lines.
		private static ulong Value(int pass, ulong pattern, int block, int i)
		{
			ulong place = ((ulong)(uint)block << 32) | (uint)i;
			return (pass < 2) ? pattern : ((pass == 2) ? place : ~place);
		}

		public static void Fill(ulong[] block, int pass, ulong pattern, int number)
		{
			for (int i = 0; i < block.Length; i++)
			{
				block[i] = Value(pass, pattern, number, i);
			}
		}

		public static long Compare(ulong[] block, int pass, ulong pattern, int number)
		{
			long wrong = 0L;
			for (int i = 0; i < block.Length; i++)
			{
				if (block[i] != Value(pass, pattern, number, i))
				{
					wrong++;
				}
			}
			return wrong;
		}
	}
}
