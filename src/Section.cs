using System.Collections.Generic;

namespace DeviceInfo
{
	public class Section
	{
		public Txt Title;

		public string Icon;

		public List<Item> Items = new List<Item>();

		public Section(string icon, string ar, string en)
		{
			Icon = icon;
			Title = new Txt(ar, en);
		}

		public void Group(string ar, string en)
		{
			Items.Add(new Item
			{
				Label = new Txt(ar, en)
			});
		}

		public void Add(string ar, string en, string value)
		{
			Add(ar, en, value, false);
		}

		public void Add(string ar, string en, string value, bool isPrivate)
		{
			if (!string.IsNullOrWhiteSpace(value))
			{
				value = value.Trim();
				Add(ar, en, new Txt(value, value), isPrivate);
			}
		}

		public void Add(string ar, string en, Txt value)
		{
			Add(ar, en, value, false);
		}

		public void Add(string ar, string en, Txt value, bool isPrivate)
		{
			if (value != null)
			{
				Items.Add(new Item
				{
					Label = new Txt(ar, en),
					Value = value,
					Private = isPrivate
				});
			}
		}
	}
}
