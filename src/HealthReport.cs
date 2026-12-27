using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeviceInfo
{
	// The health report: one page that is saved as a PDF.
	public static class HealthReport
	{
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

		public static void Save(string path, List<Check> checks, Section overview, bool ar, bool hide)
		{
			string title = ar ? "تقرير حالة الجهاز" : "Computer health report";
			ReportPages report = new ReportPages(ar);
			report.Title(title, "IT Core  ·  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
			report.Banner(Verdict(checks).Get(ar), checks.Select((Check c) => c.Worst).DefaultIfEmpty(Mark.None).Max());
			List<Finding> problems = checks.SelectMany((Check c) => c.Items).Where((Finding f) => f.Mark >= Mark.Warn).OrderByDescending((Finding f) => f.Mark).ToList();
			if (problems.Count > 0)
			{
				report.Head(ar ? "المشاكل وحلولها" : "Problems and fixes");
				foreach (Finding f in problems)
				{
					report.Row(f.Label.Get(ar), Shown(f, ar, hide), f.Mark, (f.Fix == null) ? null : f.Fix.Get(ar));
				}
			}
			if (overview != null)
			{
				report.Head(overview.Title.Get(ar));
				foreach (Item item in overview.Items.Where((Item x) => !x.IsGroup))
				{
					report.Row(item.Label.Get(ar), Report.Value(item, ar, hide), Mark.None, null);
				}
			}
			foreach (Check c in checks)
			{
				report.Head(c.Title.Get(ar));
				foreach (Finding f in c.Items)
				{
					report.Row(f.Label.Get(ar), Shown(f, ar, hide), f.Mark, null);
				}
			}
			report.Save(path, title);
		}

		private static string Shown(Finding f, bool ar, bool hide)
		{
			return (hide && f.Private) ? Report.Hidden(ar) : f.Value.Get(ar);
		}
	}
}
