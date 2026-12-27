using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeviceInfo
{
	// Lays a report out on A4 pages and turns each page into a picture for the PDF.
	public class ReportPages
	{
		private const double PageWidth = 794.0;

		private const double PageHeight = 1123.0;

		private const double Edge = 48.0;

		private const double Dpi = 200.0;

		private readonly bool ar;

		private readonly List<UIElement> rows = new List<UIElement>();

		// Rows that must not be the last on a page.
		private readonly HashSet<UIElement> heads = new HashSet<UIElement>();

		public ReportPages(bool ar)
		{
			this.ar = ar;
		}

		private static Brush Ink(string colour)
		{
			return (Brush)new BrushConverter().ConvertFromString(colour);
		}

		private static string Colour(Mark mark)
		{
			return (mark == Mark.Bad) ? "#B3261E" : ((mark == Mark.Warn) ? "#8A5200" : ((mark == Mark.Good) ? "#1B7A3D" : "#15202E"));
		}

		private TextBlock Text(string text, double size, string colour, bool bold)
		{
			TextBlock block = new TextBlock { Text = text ?? "", FontSize = size, Foreground = Ink(colour), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
			if (ar && !block.Text.Any((char c) => c >= '\u0600' && c <= '\u06ff'))
			{
				block.FlowDirection = FlowDirection.LeftToRight;
				block.HorizontalAlignment = HorizontalAlignment.Left;
			}
			return block;
		}

		public void Title(string title, string about)
		{
			rows.Add(Text(title, 24.0, "#15202E", true));
			TextBlock small = Text(about, 12.0, "#50627A", false);
			small.Margin = new Thickness(0.0, 4.0, 0.0, 12.0);
			rows.Add(small);
		}

		public void Banner(string text, Mark mark)
		{
			rows.Add(new Border { BorderBrush = Ink(Colour(mark)), BorderThickness = new Thickness(1.0), CornerRadius = new CornerRadius(7.0), Padding = new Thickness(14.0, 10.0, 14.0, 10.0), Child = Text(text, 16.0, Colour(mark), true) });
		}

		public void Head(string text)
		{
			Border head = new Border { BorderBrush = Ink("#0A6C8C"), BorderThickness = new Thickness(0.0, 0.0, 0.0, 2.0), Padding = new Thickness(0.0, 0.0, 0.0, 4.0), Margin = new Thickness(0.0, 20.0, 0.0, 2.0), Child = Text(text, 16.0, "#15202E", true) };
			rows.Add(head);
			heads.Add(head);
		}

		public void Row(string label, string value, Mark mark, string fix)
		{
			StackPanel right = new StackPanel();
			right.Children.Add(Text(value, 13.0, Colour(mark), mark != Mark.None));
			if (fix != null)
			{
				StackPanel lines = new StackPanel();
				foreach (string line in fix.Split('\n'))
				{
					lines.Children.Add(Text(line, 12.5, "#15202E", false));
				}
				right.Children.Add(new Border { Background = Ink("#F2F5FA"), CornerRadius = new CornerRadius(5.0), Padding = new Thickness(8.0, 5.0, 8.0, 5.0), Margin = new Thickness(0.0, 4.0, 0.0, 0.0), Child = lines });
			}
			Columns(false, new double[2] { 1.0, 2.0 }, Text(label, 13.0, "#50627A", false), right);
		}

		public void Cells(bool head, params string[] cells)
		{
			Columns(head, cells.Select((string c) => 1.0).ToArray(), cells.Select((string c) => (UIElement)Text(c, 12.5, head ? "#50627A" : "#15202E", head)).ToArray());
		}

		private void Columns(bool head, double[] widths, params UIElement[] cells)
		{
			Grid grid = new Grid();
			for (int i = 0; i < cells.Length; i++)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i], GridUnitType.Star) });
				Border cell = new Border { Padding = new Thickness(4.0, 0.0, 10.0, 0.0), Child = cells[i] };
				Grid.SetColumn(cell, i);
				grid.Children.Add(cell);
			}
			Border row = new Border { BorderBrush = Ink("#D3DCE7"), BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0), Padding = new Thickness(0.0, 6.0, 0.0, 6.0), Child = grid };
			rows.Add(row);
			if (head)
			{
				heads.Add(row);
			}
		}

		// Which rows go on which page. Public so it can be checked without drawing.
		public static List<List<int>> Split(double[] heights, bool[] isHead, double room)
		{
			List<List<int>> pages = new List<List<int>>();
			List<int> page = new List<int>();
			double used = 0.0;
			for (int i = 0; i < heights.Length; i++)
			{
				if (page.Count > 0 && used + heights[i] > room)
				{
					List<int> moved = new List<int>();
					while (page.Count > 1 && isHead[page[page.Count - 1]])
					{
						moved.Insert(0, page[page.Count - 1]);
						page.RemoveAt(page.Count - 1);
					}
					pages.Add(page);
					page = moved;
					used = moved.Sum((int m) => heights[m]);
				}
				page.Add(i);
				used += heights[i];
			}
			if (page.Count > 0)
			{
				pages.Add(page);
			}
			return pages;
		}

		public void Save(string path, string title)
		{
			double width = PageWidth - 2.0 * Edge;
			double room = PageHeight - 2.0 * Edge - 24.0;
			FontFamily font = new FontFamily("Segoe UI, Tahoma, Arial");
			foreach (FrameworkElement row in rows)
			{
				row.SetValue(TextBlock.FontFamilyProperty, font);
				// Set before the first measure: text keeps the direction it was measured with.
				TextBlock text = row as TextBlock;
				if (text == null || text.HorizontalAlignment != HorizontalAlignment.Left)
				{
					row.FlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
				}
				row.Measure(new Size(width, double.PositiveInfinity));
				if (row.DesiredSize.Height > room)
				{
					row.LayoutTransform = new ScaleTransform(room / row.DesiredSize.Height, room / row.DesiredSize.Height);
					row.Measure(new Size(width, double.PositiveInfinity));
				}
			}
			List<List<int>> pages = Split(rows.Select((UIElement r) => r.DesiredSize.Height).ToArray(), rows.Select((UIElement r) => heads.Contains(r)).ToArray(), room);
			Pdf.Save(path, title, pages.Select((List<int> page, int i) => Draw(page, i + 1, pages.Count, font)));
		}

		private Pdf.Page Draw(List<int> page, int number, int count, FontFamily font)
		{
			StackPanel stack = new StackPanel();
			foreach (int i in page)
			{
				stack.Children.Add(rows[i]);
			}
			TextBlock foot = Text("IT Core  ·  " + number.ToString(CultureInfo.InvariantCulture) + " / " + count.ToString(CultureInfo.InvariantCulture), 11.0, "#50627A", false);
			DockPanel body = new DockPanel { Margin = new Thickness(Edge), FlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
			DockPanel.SetDock(foot, Dock.Bottom);
			body.Children.Add(foot);
			body.Children.Add(stack);
			// The sheet itself stays left to right, or the whole picture would come out mirrored.
			Border sheet = new Border { Width = PageWidth, Height = PageHeight, Background = Brushes.White, Child = body, FlowDirection = FlowDirection.LeftToRight };
			sheet.SetValue(TextBlock.FontFamilyProperty, font);
			sheet.Measure(new Size(PageWidth, PageHeight));
			sheet.Arrange(new Rect(0.0, 0.0, PageWidth, PageHeight));
			sheet.UpdateLayout();
			int wide = (int)Math.Round(PageWidth * Dpi / 96.0);
			int high = (int)Math.Round(PageHeight * Dpi / 96.0);
			RenderTargetBitmap picture = new RenderTargetBitmap(wide, high, Dpi, Dpi, PixelFormats.Pbgra32);
			picture.Render(sheet);
			stack.Children.Clear();
			byte[] four = new byte[wide * high * 4];
			picture.CopyPixels(four, wide * 4, 0);
			byte[] three = new byte[wide * high * 3];
			for (int from = 0, to = 0; from < four.Length; from += 4, to += 3)
			{
				three[to] = four[from + 2];
				three[to + 1] = four[from + 1];
				three[to + 2] = four[from];
			}
			return new Pdf.Page { Width = wide, Height = high, Pixels = three };
		}
	}
}
