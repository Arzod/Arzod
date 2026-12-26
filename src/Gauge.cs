using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DeviceInfo
{
	public class Gauge : Border
	{
		private const double Ring = 96.0;

		private const double Thick = 8.0;

		private readonly Ellipse arc;

		private readonly TextBlock pct;

		private readonly TextBlock name;

		private readonly TextBlock detail;

		private readonly string id;

		public Gauge(string id)
		{
			this.id = id;
			SetResourceReference(Border.BackgroundProperty, "Panel");
			SetResourceReference(Border.BorderBrushProperty, "Line");
			base.BorderThickness = new Thickness(1.0);
			base.CornerRadius = new CornerRadius(10.0);
			base.Padding = new Thickness(10.0, 16.0, 10.0, 13.0);
			base.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
			arc = new Ellipse
			{
				Width = 96.0,
				Height = 96.0,
				StrokeThickness = 8.0,
				StrokeDashArray = new DoubleCollection { 0.0, 1000.0 },
				RenderTransformOrigin = new Point(0.5, 0.5),
				RenderTransform = new RotateTransform(-90.0)
			};
			pct = new TextBlock
			{
				FontSize = 21.0,
				FontWeight = FontWeights.SemiBold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid grid = new Grid
			{
				Width = 96.0,
				Height = 96.0,
				FlowDirection = FlowDirection.LeftToRight
			};
			Ellipse ellipse = new Ellipse
			{
				StrokeThickness = 8.0
			};
			ellipse.SetResourceReference(Shape.StrokeProperty, "Line");
			grid.Children.Add(ellipse);
			grid.Children.Add(arc);
			grid.Children.Add(pct);
			name = new TextBlock
			{
				FontWeight = FontWeights.SemiBold,
				TextAlignment = TextAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			};
			detail = new TextBlock
			{
				FontSize = 12.5,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
			Child = new StackPanel
			{
				Children = 
				{
					(UIElement)grid,
					(UIElement)name,
					(UIElement)detail
				}
			};
		}

		public void Set(string label, double percent, string info, bool warn)
		{
			percent = Math.Max(0.0, Math.Min(100.0, percent));
			double num = Math.PI * 11.0;
			arc.StrokeDashArray = new DoubleCollection
			{
				num * percent / 100.0,
				1000.0
			};
			arc.Stroke = (warn ? Ui.Red : Look.Ink(id));
			pct.Text = percent.ToString("0") + "%";
			name.Text = label;
			detail.Text = info;
		}
	}
}
