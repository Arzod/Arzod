using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using Microsoft.Win32;

namespace DeviceInfo
{
	public static class Keys
	{
		private const string Cv = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";

		private static readonly string[] Generic = new string[6] { "8HVX7", "3V66T", "T83GX", "WXCHW", "2YV77", "H8Q99" };

		public static List<KeyRow> Read()
		{
			List<KeyRow> list = new List<KeyRow>();
			string text = "";
			foreach (ManagementBaseObject item in Query("SELECT OA3xOriginalProductKey FROM SoftwareLicensingService"))
			{
				text = Str(item, "OA3xOriginalProductKey");
			}
			list.Add((text != "") ? new KeyRow
			{
				Label = new Txt("مفتاح ويندوز الأصلي (من البايوس)", "Original Windows key (from BIOS)"),
				Key = text,
				Note = new Txt("المفتاح الذي جاء مع الجهاز من المصنع. احتفظ به لإعادة التثبيت.", "The key the computer shipped with. Keep it for reinstalling.")
			} : new KeyRow
			{
				Label = new Txt("مفتاح ويندوز الأصلي (من البايوس)", "Original Windows key (from BIOS)"),
				Note = new Txt("لا يوجد مفتاح محفوظ في بايوس هذا الجهاز.", "No key is stored in this computer's BIOS.")
			});
			string installed = "";
			using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
				{
					if (registryKey2 != null)
					{
						installed = Decode(registryKey2.GetValue("DigitalProductId") as byte[]);
					}
				}
			}
			KeyRow keyRow = new KeyRow();
			keyRow.Label = new Txt("مفتاح ويندوز المثبت حالياً", "Windows key installed now");
			KeyRow keyRow2 = keyRow;
			if (installed == "")
			{
				keyRow2.Note = new Txt("المفتاح غير محفوظ على الجهاز (ترخيص شركات أو رقمي).", "The key is not kept on this computer (volume or digital licence).");
			}
			else
			{
				keyRow2.Key = installed;
				keyRow2.Note = (Generic.Any((string g) => installed.EndsWith(g)) ? new Txt("مفتاح عام: ترخيص هذا الجهاز رقمي ومرتبط به، وهذا المفتاح لا يفعّل جهازاً آخر.", "Generic key: this computer's licence is digital and tied to it. This key will not activate another computer.") : new Txt("المفتاح المستخدم في النسخة الحالية.", "The key used by the current installation."));
			}
			list.Add(keyRow2);
			ReadOffice(list);
			return list;
		}

		private static void ReadOffice(List<KeyRow> rows)
		{
			int count = rows.Count;
			RegistryView[] array = new RegistryView[2]
			{
				RegistryView.Registry64,
				RegistryView.Registry32
			};
			foreach (RegistryView view in array)
			{
				string[] array2 = new string[3] { "11.0", "12.0", "14.0" };
				foreach (string text in array2)
				{
					try
					{
						using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
						{
							using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office\\" + text + "\\Registration"))
							{
								if (registryKey2 == null)
								{
									continue;
								}
								string[] subKeyNames = registryKey2.GetSubKeyNames();
								foreach (string name in subKeyNames)
								{
									using (RegistryKey registryKey3 = registryKey2.OpenSubKey(name))
									{
										string key = Decode(registryKey3.GetValue("DigitalProductID") as byte[], (text == "14.0") ? 808 : 52);
										string text2 = Convert.ToString(registryKey3.GetValue("ProductName"), CultureInfo.InvariantCulture);
										if (key != "" && text2 != "" && !rows.Any((KeyRow r) => r.Key == key))
										{
											rows.Add(new KeyRow
											{
												Label = new Txt(text2, text2),
												Key = key,
												Note = new Txt("مفتاح Microsoft Office كامل.", "Full Microsoft Office key.")
											});
										}
									}
								}
							}
						}
					}
					catch (Exception)
					{
					}
				}
			}
			string[] array3 = new string[2] { "SoftwareLicensingProduct", "OfficeSoftwareProtectionProduct" };
			foreach (string text3 in array3)
			{
				foreach (ManagementBaseObject item in Query("SELECT Name, Description, PartialProductKey, LicenseStatus FROM " + text3 + " WHERE PartialProductKey IS NOT NULL"))
				{
					string text4 = Str(item, "Name");
					if (text4.IndexOf("Office", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						bool flag = Str(item, "LicenseStatus") == "1";
						if (text4.Contains("O365") || text4.Contains("Subscription"))
						{
							rows.Add(new KeyRow
							{
								Label = new Txt(text4, text4),
								Key = "XXXXX-XXXXX-XXXXX-XXXXX-" + Str(item, "PartialProductKey"),
								Note = new Txt("اشتراك Microsoft 365: يُفعّل بتسجيل الدخول بحساب مايكروسوفت، وليس بهذا المفتاح.", "Microsoft 365 subscription: activated by signing in to the Microsoft account, not by this key.")
							});
						}
						else
						{
							rows.Add(new KeyRow
							{
								Label = new Txt(text4, text4),
								Key = "XXXXX-XXXXX-XXXXX-XXXXX-" + Str(item, "PartialProductKey"),
								Note = new Txt((flag ? "مفعّل. " : "غير مفعّل. ") + "أوفيس الحديث يحفظ آخر 5 خانات فقط، والمفتاح الكامل في حساب مايكروسوفت.", (flag ? "Activated. " : "Not activated. ") + "Modern Office keeps only the last 5 characters; the full key is in the Microsoft account.")
							});
						}
					}
				}
			}
			if (rows.Count > count)
			{
				return;
			}
			string text5 = "";
			using (RegistryKey registryKey4 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using (RegistryKey registryKey5 = registryKey4.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration"))
				{
					if (registryKey5 != null)
					{
						text5 = Convert.ToString(registryKey5.GetValue("ProductReleaseIds"), CultureInfo.InvariantCulture);
					}
				}
			}
			rows.Add(new KeyRow
			{
				Label = new Txt("Microsoft Office", "Microsoft Office"),
				Note = ((text5 != "") ? new Txt("مثبت (" + text5 + ") بدون مفتاح على الجهاز: الترخيص مرتبط بحساب مايكروسوفت.", "Installed (" + text5 + ") with no key on this computer: the licence belongs to a Microsoft account.") : new Txt("لم يتم العثور على أوفيس مرخّص بمفتاح.", "No Office licensed with a key was found."))
			});
		}

		private static string Decode(byte[] raw)
		{
			return Decode(raw, 52);
		}

		private static string Decode(byte[] raw, int at)
		{
			if (raw == null || raw.Length < at + 15)
			{
				return "";
			}
			byte[] array = new byte[15];
			Array.Copy(raw, at, array, 0, 15);
			if (array.All((byte b) => b == 0))
			{
				return "";
			}
			bool flag = ((array[14] / 6) & 1) == 1;
			array[14] = (byte)(array[14] & 0xF7);
			string key = "";
			int num = 0;
			for (int num2 = 24; num2 >= 0; num2--)
			{
				int num3 = 0;
				for (int num4 = 14; num4 >= 0; num4--)
				{
					num3 = num3 * 256 + array[num4];
					array[num4] = (byte)(num3 / 24);
					num3 %= 24;
				}
				key = "BCDFGHJKMPQRTVWXY2346789"[num3] + key;
				num = num3;
			}
			if (flag)
			{
				key = key.Substring(1, num) + "N" + key.Substring(num + 1);
			}
			if (key.Replace("N", "").Trim('B') == "")
			{
				return "";
			}
			return string.Join("-", from i in Enumerable.Range(0, 5)
				select key.Substring(i * 5, 5));
		}

		private static List<ManagementBaseObject> Query(string q)
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(q))
				{
					using (ManagementObjectCollection source = managementObjectSearcher.Get())
					{
						return source.Cast<ManagementBaseObject>().ToList();
					}
				}
			}
			catch (Exception)
			{
				return new List<ManagementBaseObject>();
			}
		}

		private static string Str(ManagementBaseObject o, string p)
		{
			try
			{
				return Convert.ToString(o[p], CultureInfo.InvariantCulture).Trim();
			}
			catch
			{
				return "";
			}
		}
	}
}
