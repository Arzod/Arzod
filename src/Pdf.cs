using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace DeviceInfo
{
	// Writes a PDF of A4 pages, each one a picture. The page looks the same on every computer,
	// Arabic included, because it needs no font there.
	public static class Pdf
	{
		public class Page
		{
			public int Width;

			public int Height;

			// Three bytes a pixel, red first.
			public byte[] Pixels;
		}

		public static void Save(string path, string title, IEnumerable<Page> pages)
		{
			using (MemoryStream file = new MemoryStream())
			{
				List<int> pageIds = new List<int>();
				Write(file, "%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");
				// 1 catalogue, 2 page list and 3 title are written last, when the pages are known.
				int next = 4;
				Dictionary<int, long> at = new Dictionary<int, long>();
				foreach (Page page in pages)
				{
					byte[] packed = Pack(page);
					int id = next;
					next += 3;
					pageIds.Add(id);
					at[id] = file.Position;
					Write(file, id + " 0 obj\n<</Type/Page/Parent 2 0 R/MediaBox[0 0 595.28 841.89]/Resources<</XObject<</P " + (id + 1) + " 0 R>>>>/Contents " + (id + 2) + " 0 R>>\nendobj\n");
					at[id + 1] = file.Position;
					Write(file, id + 1 + " 0 obj\n<</Type/XObject/Subtype/Image/Width " + page.Width + "/Height " + page.Height + "/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/FlateDecode/DecodeParms<</Predictor 15/Colors 3/Columns " + page.Width + ">>/Length " + packed.Length + ">>\nstream\n");
					file.Write(packed, 0, packed.Length);
					Write(file, "\nendstream\nendobj\n");
					string draw = "q 595.28 0 0 841.89 0 0 cm /P Do Q";
					at[id + 2] = file.Position;
					Write(file, id + 2 + " 0 obj\n<</Length " + draw.Length + ">>\nstream\n" + draw + "\nendstream\nendobj\n");
				}
				at[1] = file.Position;
				Write(file, "1 0 obj\n<</Type/Catalog/Pages 2 0 R/ViewerPreferences<</DisplayDocTitle true>>>>\nendobj\n");
				at[2] = file.Position;
				Write(file, "2 0 obj\n<</Type/Pages/Count " + pageIds.Count + "/Kids[" + string.Join(" ", pageIds.ConvertAll((int x) => x + " 0 R")) + "]>>\nendobj\n");
				at[3] = file.Position;
				Write(file, "3 0 obj\n<</Title<FEFF" + BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(title)).Replace("-", "") + ">/Producer(IT Core)>>\nendobj\n");
				long table = file.Position;
				Write(file, "xref\n0 " + next + "\n0000000000 65535 f \n");
				for (int i = 1; i < next; i++)
				{
					Write(file, at[i].ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
				}
				Write(file, "trailer\n<</Size " + next + "/Root 1 0 R/Info 3 0 R>>\nstartxref\n" + table + "\n%%EOF\n");
				File.WriteAllBytes(path, file.ToArray());
			}
		}

		private static void Write(Stream file, string text)
		{
			byte[] bytes = Encoding.GetEncoding(28591).GetBytes(text);
			file.Write(bytes, 0, bytes.Length);
		}

		// The zlib form that PDF asks for: two bytes, the packed data, and a checksum.
		private static byte[] Pack(Page page)
		{
			int row = page.Width * 3;
			byte[] lines = new byte[(row + 1) * page.Height];
			for (int y = 0; y < page.Height; y++)
			{
				int to = y * (row + 1);
				// Each line is kept as its difference from the one above, which packs plain areas to almost nothing.
				lines[to] = 2;
				for (int x = 0; x < row; x++)
				{
					int from = y * row + x;
					lines[to + 1 + x] = (byte)(page.Pixels[from] - ((y == 0) ? 0 : page.Pixels[from - row]));
				}
			}
			uint a = 1u;
			uint b = 0u;
			foreach (byte value in lines)
			{
				a = (a + value) % 65521u;
				b = (b + a) % 65521u;
			}
			using (MemoryStream packed = new MemoryStream())
			{
				packed.WriteByte(0x78);
				packed.WriteByte(0x9C);
				using (DeflateStream deflate = new DeflateStream(packed, CompressionMode.Compress, true))
				{
					deflate.Write(lines, 0, lines.Length);
				}
				packed.Write(new byte[4] { (byte)(b >> 8), (byte)b, (byte)(a >> 8), (byte)a }, 0, 4);
				return packed.ToArray();
			}
		}
	}
}
