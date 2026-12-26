using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeviceInfo
{
	public static class Report
	{
		public static string Hidden(bool ar)
		{
			if (!ar)
			{
				return "(hidden)";
			}
			return "(مخفي)";
		}

		public static string Value(Item i, bool ar, bool hide)
		{
			if (!hide || !i.Private)
			{
				return i.Value.Get(ar);
			}
			return Hidden(ar);
		}

		public static string Build(IEnumerable<Section> sections, bool ar, bool hide)
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine(ar ? "IT Core - معلومات الجهاز" : "IT Core - Device information");
			stringBuilder.AppendLine((ar ? "التاريخ: " : "Date: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
			foreach (Section section in sections)
			{
				stringBuilder.AppendLine();
				Append(stringBuilder, section, ar, hide);
			}
			return stringBuilder.ToString();
		}

		public static string Build(Section s, bool ar, bool hide)
		{
			StringBuilder stringBuilder = new StringBuilder();
			Append(stringBuilder, s, ar, hide);
			return stringBuilder.ToString();
		}

		private static void Append(StringBuilder b, Section s, bool ar, bool hide)
		{
			b.AppendLine("===== " + s.Title.Get(ar) + " =====");
			foreach (Item item in s.Items)
			{
				if (item.IsGroup)
				{
					b.AppendLine();
					b.AppendLine("[" + item.Label.Get(ar) + "]");
				}
				else
				{
					b.AppendLine(item.Label.Get(ar) + ": " + Value(item, ar, hide));
				}
			}
		}
	}
}
