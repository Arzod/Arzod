using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DeviceInfo
{
	// Day, hour, minute and half of the day, as lists. The day is always Gregorian.
	public class WhenPick
	{
		private const int Days = 366;

		private readonly ComboBox day = new ComboBox { Width = 250.0, Margin = new Thickness(0.0, 0.0, 8.0, 8.0), MaxDropDownHeight = 320.0 };

		private readonly ComboBox hour = new ComboBox { Width = 72.0, MaxDropDownHeight = 320.0 };

		private readonly ComboBox minute = new ComboBox { Width = 72.0, MaxDropDownHeight = 320.0 };

		private readonly ComboBox half = new ComboBox { Width = 84.0, Margin = new Thickness(0.0, 0.0, 8.0, 8.0) };

		private DateTime first;

		private bool? shown;

		public WhenPick(Panel host)
		{
			StackPanel clock = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0.0, 0.0, 8.0, 8.0) };
			clock.Children.Add(hour);
			clock.Children.Add(new TextBlock { Text = ":", FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6.0, 0.0, 6.0, 0.0) });
			clock.Children.Add(minute);
			host.Children.Add(day);
			host.Children.Add(clock);
			host.Children.Add(half);
			hour.ItemsSource = Enumerable.Range(1, 12).Select((int i) => i.ToString()).ToList();
			minute.ItemsSource = Enumerable.Range(0, 60).Select((int i) => i.ToString("00")).ToList();
		}

		public DateTime Value
		{
			get
			{
				return first.AddDays(day.SelectedIndex).AddHours((hour.SelectedIndex + 1) % 12 + 12 * half.SelectedIndex).AddMinutes(minute.SelectedIndex);
			}
			set
			{
				day.SelectedIndex = Math.Max(0, Math.Min(Days - 1, (value.Date - first).Days));
				hour.SelectedIndex = (value.Hour + 11) % 12;
				minute.SelectedIndex = value.Minute;
				half.SelectedIndex = value.Hour / 12;
			}
		}

		// Also when midnight has passed: the list starts today.
		public void Fill(bool arabic)
		{
			if (shown == arabic && first == DateTime.Today)
			{
				return;
			}
			DateTime keep = (shown == null) ? DateTime.Now : Value;
			first = DateTime.Today;
			shown = arabic;
			day.ItemsSource = Enumerable.Range(0, Days).Select((int i) => ((i == 0) ? (arabic ? "اليوم " : "Today ") : "") + Alert.Day(first.AddDays(i), arabic)).ToList();
			half.ItemsSource = arabic ? new string[2] { "صباحاً", "مساءً" } : new string[2] { "AM", "PM" };
			AutomationProperties.SetName(day, arabic ? "اليوم" : "Day");
			AutomationProperties.SetName(hour, arabic ? "الساعة" : "Hour");
			AutomationProperties.SetName(minute, arabic ? "الدقيقة" : "Minute");
			AutomationProperties.SetName(half, arabic ? "صباحاً أو مساءً" : "AM or PM");
			Value = keep;
		}
	}
}
