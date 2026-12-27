using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DeviceInfo
{
	// The health report: one page that opens in any browser and prints to PDF.
	public static class HealthReport
	{
		private static string E(string text)
		{
			return (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("\u202a", "<bdi dir=\"ltr\">").Replace("\u202c", "</bdi>");
		}

		public static Txt Verdict(IEnumerable<Check> checks)
		{
			int bad = checks.Sum((Check c) => c.Items.Count((Finding f) => f.Mark == Mark.Bad));
			int warn = checks.Sum((Check c) => c.Items.Count((Finding f) => f.Mark == Mark.Warn));
			int failed = checks.Count((Check c) => c.Failed);
			if (bad == 0 && warn == 0 && failed > 0)
			{
				return new Txt("لم تظهر مشاكل، لكن " + failed + " من الفحوص لم تكتمل", "No problems found, but " + failed + " checks did not finish");
			}
			if (bad == 0 && warn == 0)
			{
				return new Txt("الجهاز سليم", "The computer is healthy");
			}
			return (bad == 0) ? new Txt("يحتاج انتباهاً: " + warn + " ملاحظة", "Needs attention: " + warn + " notes") : new Txt("توجد مشاكل: " + bad + " مهمة، و " + warn + " ملاحظة", "Problems found: " + bad + " important, " + warn + " notes");
		}

		public static string Build(List<Check> checks, Section overview, bool ar, bool hide)
		{
			Func<string, string, string> t = (string a, string e) => ar ? a : e;
			Mark worst = checks.Select((Check c) => c.Worst).DefaultIfEmpty(Mark.None).Max();
			StringBuilder html = new StringBuilder();
			html.Append("<!DOCTYPE html><html lang=\"").Append(ar ? "ar" : "en").Append("\" dir=\"").Append(ar ? "rtl" : "ltr").Append("\"><head><meta charset=\"utf-8\"><title>IT Core - ").Append(t("تقرير حالة الجهاز", "Health report")).Append("</title><style>");
			html.Append("body{font:14px/1.6 'Segoe UI',Tahoma,sans-serif;color:#15202e;background:#fff;max-width:900px;margin:24px auto;padding:0 20px}h1{font-size:24px;margin:0}h2{font-size:17px;margin:26px 0 6px;border-bottom:2px solid #0a6c8c;padding-bottom:4px;break-after:avoid}");
			html.Append("table{width:100%;border-collapse:collapse}td{padding:6px 8px;border-bottom:1px solid #d3dce7;vertical-align:top;overflow-wrap:anywhere}td:first-child{width:34%;color:#50627a}tr{break-inside:avoid}.g{color:#1b7a3d}.w{color:#8a5200}.b{color:#b3261e}.w,.b,.g{font-weight:600}.fix{font-weight:400;color:#15202e;background:#f2f5fa;border-radius:6px;padding:5px 9px;margin-top:4px}");
			html.Append(".sum{border-radius:8px;padding:12px 16px;margin:16px 0;font-size:17px;border:1px solid}.muted{color:#50627a}@media print{body{margin:0;max-width:none}}</style></head><body>");
			html.Append("<h1>").Append(t("تقرير حالة الجهاز", "Computer health report")).Append("</h1><div class=\"muted\">IT Core · <bdi>").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append("</bdi></div>");
			html.Append("<div class=\"sum ").Append(Css(worst)).Append("\">").Append(E(Verdict(checks).Get(ar))).Append("</div>");
			List<Finding> problems = checks.SelectMany((Check c) => c.Items).Where((Finding f) => f.Mark >= Mark.Warn).OrderByDescending((Finding f) => f.Mark).ToList();
			if (problems.Count > 0)
			{
				html.Append("<h2>").Append(t("المشاكل وحلولها", "Problems and fixes")).Append("</h2><table>");
				foreach (Finding f in problems)
				{
					Line(html, f, ar, hide, true);
				}
				html.Append("</table>");
			}
			if (overview != null)
			{
				html.Append("<h2>").Append(E(overview.Title.Get(ar))).Append("</h2><table>");
				foreach (Item i in overview.Items.Where((Item x) => !x.IsGroup))
				{
					html.Append("<tr><td>").Append(E(i.Label.Get(ar))).Append("</td><td><bdi>").Append(E(Report.Value(i, ar, hide))).Append("</bdi></td></tr>");
				}
				html.Append("</table>");
			}
			foreach (Check c in checks)
			{
				html.Append("<h2>").Append(E(c.Title.Get(ar))).Append("</h2><table>");
				foreach (Finding f in c.Items)
				{
					Line(html, f, ar, hide, false);
				}
				html.Append("</table>");
			}
			return html.Append("</body></html>").ToString();
		}

		private static string Css(Mark mark)
		{
			return (mark == Mark.Bad) ? "b" : ((mark == Mark.Warn) ? "w" : ((mark == Mark.Good) ? "g" : "muted"));
		}

		private static void Line(StringBuilder html, Finding f, bool ar, bool hide, bool withFix)
		{
			html.Append("<tr><td><bdi>").Append(E(f.Label.Get(ar))).Append("</bdi></td><td><bdi class=\"").Append((f.Mark == Mark.None) ? "" : Css(f.Mark)).Append("\">").Append(E((hide && f.Private) ? Report.Hidden(ar) : f.Value.Get(ar))).Append("</bdi>");
			if (withFix && f.Fix != null)
			{
				html.Append("<div class=\"fix\">");
				foreach (string line in f.Fix.Get(ar).Split('\n'))
				{
					html.Append("<div dir=\"auto\">").Append(E(line)).Append("</div>");
				}
				html.Append("</div>");
			}
			html.Append("</td></tr>");
		}
	}
}
