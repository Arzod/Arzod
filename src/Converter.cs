using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;

namespace DeviceInfo
{
	public static class Converter
	{
		private static readonly Dictionary<FileKind, string[]> Inputs = new Dictionary<FileKind, string[]>
		{
			{
				FileKind.Image,
				"png jpg jpeg jfif bmp gif tif tiff ico webp heic heif avif".Split(' ')
			},
			{
				FileKind.Word,
				"docx doc docm rtf odt txt log htm html".Split(' ')
			},
			{
				FileKind.Pdf,
				new string[1] { "pdf" }
			},
			{
				FileKind.Excel,
				"xlsx xls xlsm xlsb ods csv".Split(' ')
			},
			{
				FileKind.Slides,
				"pptx ppt pptm ppsx pps odp".Split(' ')
			},
			{
				FileKind.Video,
				"mp4 m4v mov avi wmv mkv webm mpg mpeg 3gp ts mts".Split(' ')
			},
			{
				FileKind.Audio,
				"mp3 m4a wav wma flac aac ogg opus amr".Split(' ')
			},
			{
				FileKind.Archive,
				"zip rar 7z tar tgz gz bz2 xz".Split(' ')
			}
		};

		private static readonly Dictionary<FileKind, string[]> Outputs = new Dictionary<FileKind, string[]>
		{
			{
				FileKind.Image,
				"png jpg pdf bmp gif tiff ico".Split(' ')
			},
			{
				FileKind.Word,
				"pdf docx doc rtf odt txt html".Split(' ')
			},
			{
				FileKind.Pdf,
				"docx png jpg txt rtf".Split(' ')
			},
			{
				FileKind.Excel,
				"xlsx pdf csv xls ods html".Split(' ')
			},
			{
				FileKind.Slides,
				"pdf pptx ppt odp".Split(' ')
			},
			{
				FileKind.Video,
				"mp4 wmv mp3 m4a wav".Split(' ')
			},
			{
				FileKind.Audio,
				"mp3 m4a wav wma flac".Split(' ')
			},
			{
				FileKind.Archive,
				"zip 7z tar tgz".Split(' ')
			}
		};

		private static readonly bool HasWord = Has("Word.Application");

		private static readonly bool HasExcel = Has("Excel.Application");

		private static readonly bool HasSlides = Has("PowerPoint.Application");

		private static bool Has(string id)
		{
			return Type.GetTypeFromProgID(id) != null;
		}

		private static string Ext(string path)
		{
			return Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
		}

		public static FileKind Kind(string path)
		{
			string e = Ext(path);
			return (from p in Inputs
				where p.Value.Contains(e)
				select p.Key).FirstOrDefault();
		}

		public static List<string> Targets(string path)
		{
			FileKind fileKind = Kind(path);
			if (fileKind == FileKind.Unknown)
			{
				return new List<string>();
			}
			string own = Ext(path);
			own = ((own == "jpeg" || own == "jfif") ? "jpg" : ((own == "tif") ? "tiff" : ((own == "htm") ? "html" : own)));
			IEnumerable<string> source = Outputs[fileKind].Where((string x) => x != own);
			if ((fileKind == FileKind.Word && !HasWord) || (fileKind == FileKind.Excel && !HasExcel) || (fileKind == FileKind.Slides && !HasSlides))
			{
				return new List<string>();
			}
			if (fileKind == FileKind.Pdf && !HasWord)
			{
				source = source.Where((string x) => x == "png" || x == "jpg");
			}
			return source.ToList();
		}

		public static string Run(string source, string target, string folder, Action<int> progress)
		{
			if (!File.Exists(source))
			{
				throw new ConvertException("الملف غير موجود", "File not found");
			}
			string work = Path.Combine(Path.GetTempPath(), "itcore_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(work);
			try
			{
				string text = Path.GetFileNameWithoutExtension(source);
				if (text.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
				{
					text = text.Substring(0, text.Length - 4);
				}
				string output = Path.Combine(work, text + "." + target);
				switch (Kind(source))
				{
				case FileKind.Image:
					Picture(source, target, output);
					break;
				case FileKind.Word:
					Office("WINWORD.EXE", delegate
					{
						WordFile(source, target, output);
					});
					break;
				case FileKind.Excel:
					Office("EXCEL.EXE", delegate
					{
						ExcelFile(source, target, output, work);
					});
					break;
				case FileKind.Slides:
					Office("POWERPNT.EXE", delegate
					{
						SlidesFile(source, target, output);
					});
					break;
				case FileKind.Pdf:
					if (target == "png" || target == "jpg")
					{
						WinRt.PdfPages(source, target, output, progress);
						break;
					}
					Office("WINWORD.EXE", delegate
					{
						WordFile(source, target, output);
					});
					break;
				case FileKind.Video:
				case FileKind.Audio:
					WinRt.Media(source, target, output, progress);
					break;
				case FileKind.Archive:
					Archive(source, target, output, work);
					break;
				default:
					throw new ConvertException("نوع غير مدعوم", "Unsupported type");
				}
				return Deliver(work, text, target, folder);
			}
			finally
			{
				try
				{
					Directory.Delete(work, true);
				}
				catch (Exception)
				{
				}
			}
		}

		private static string Deliver(string work, string name, string target, string folder)
		{
			List<string> list = (from f in Directory.GetFileSystemEntries(work)
				where !Path.GetFileName(f).StartsWith("~")
				orderby f
				select f).ToList();
			if (list.Count == 0 || list.Any((string f) => File.Exists(f) && new FileInfo(f).Length == 0))
			{
				throw new ConvertException("لم ينتج أي ملف", "Nothing was produced");
			}
			if (list.Count == 1)
			{
				string text = Free(folder, name, "." + target);
				File.Move(list[0], text);
				return text;
			}
			string text2 = Free(folder, name + " (" + target + ")", "");
			Directory.CreateDirectory(text2);
			foreach (string item in list)
			{
				CopyInto(item, text2);
			}
			return text2;
		}

		private static void CopyInto(string from, string dir)
		{
			string text = Path.Combine(dir, Path.GetFileName(from));
			if (File.Exists(from))
			{
				File.Copy(from, text);
				return;
			}
			Directory.CreateDirectory(text);
			string[] fileSystemEntries = Directory.GetFileSystemEntries(from);
			foreach (string text2 in fileSystemEntries)
			{
				CopyInto(text2, text);
			}
		}

		private static string Free(string folder, string name, string ext)
		{
			string text = Path.Combine(folder, name + ext);
			int num = 2;
			while (File.Exists(text) || Directory.Exists(text))
			{
				text = Path.Combine(folder, name + " (" + num + ")" + ext);
				num++;
			}
			return text;
		}

		private static void Picture(string source, string target, string output)
		{
			List<BitmapSource> list4;
			try
			{
				using (FileStream bitmapStream = File.OpenRead(source))
				{
					BitmapDecoder bitmapDecoder = BitmapDecoder.Create(bitmapStream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
					List<BitmapSource> list2;
					if (!(Ext(source) == "ico"))
					{
						if (!Ext(source).StartsWith("tif"))
						{
							List<BitmapSource> list = new List<BitmapSource>();
							list.Add(Upright(bitmapDecoder.Frames[0]));
							list2 = list;
						}
						else
						{
							list2 = bitmapDecoder.Frames.Select(Upright).ToList();
						}
					}
					else
					{
						List<BitmapSource> list3 = new List<BitmapSource>();
						list3.Add(bitmapDecoder.Frames.OrderBy((BitmapFrame f) => f.PixelWidth).Last());
						list2 = list3;
					}
					list4 = list2;
				}
			}
			catch (NotSupportedException)
			{
				throw new ConvertException("ويندوز لا يستطيع قراءة هذه الصورة. صيغ HEIC وWebP وAVIF تحتاج إضافتها من متجر مايكروسوفت.", "Windows cannot read this picture. HEIC, WebP and AVIF need their extension from the Microsoft Store.");
			}
			catch (FileFormatException)
			{
				throw new ConvertException("ملف الصورة تالف", "The picture is damaged");
			}
			if (target == "pdf")
			{
				WritePdf(list4, output);
				return;
			}
			if (target == "tiff")
			{
				SavePicture(new TiffBitmapEncoder(), list4, output);
				return;
			}
			for (int num = 0; num < list4.Count; num++)
			{
				string path = ((list4.Count == 1) ? output : Numbered(output, num + 1, list4.Count));
				object e;
				switch (target)
				{
				case "ico":
					WriteIcon(list4[num], path);
					continue;
				default:
				{
					JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder();
					jpegBitmapEncoder.QualityLevel = 93;
					e = jpegBitmapEncoder;
					break;
				}
				case "gif":
					e = new GifBitmapEncoder();
					break;
				case "bmp":
					e = new BmpBitmapEncoder();
					break;
				case "png":
					e = new PngBitmapEncoder();
					break;
				}
				SavePicture((BitmapEncoder)e, new BitmapSource[1] { (target == "jpg" || target == "bmp") ? OnWhite(list4[num]) : list4[num] }, path);
			}
		}

		public static string Numbered(string path, int n, int of)
		{
			return Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "-" + n.ToString(new string('0', of.ToString().Length)) + Path.GetExtension(path));
		}

		private static void SavePicture(BitmapEncoder e, IEnumerable<BitmapSource> frames, string path)
		{
			foreach (BitmapSource frame in frames)
			{
				e.Frames.Add(BitmapFrame.Create(frame));
			}
			using (FileStream stream = File.Create(path))
			{
				e.Save(stream);
			}
		}

		private static BitmapSource Upright(BitmapFrame f)
		{
			int num = 0;
			try
			{
				BitmapMetadata bitmapMetadata = f.Metadata as BitmapMetadata;
				object obj = ((bitmapMetadata == null) ? null : bitmapMetadata.GetQuery((bitmapMetadata.Format == "tiff") ? "/ifd/{ushort=274}" : "/app1/ifd/{ushort=274}"));
				if (obj != null)
				{
					num = Convert.ToInt32(obj);
				}
			}
			catch (Exception)
			{
			}
			object obj2;
			switch (num)
			{
			default:
				obj2 = null;
				break;
			case 4:
				obj2 = new ScaleTransform(1.0, -1.0);
				break;
			case 2:
				obj2 = new ScaleTransform(-1.0, 1.0);
				break;
			case 8:
				obj2 = new RotateTransform(270.0);
				break;
			case 6:
				obj2 = new RotateTransform(90.0);
				break;
			case 3:
				obj2 = new RotateTransform(180.0);
				break;
			}
			Transform transform = (Transform)obj2;
			if (transform != null)
			{
				return new TransformedBitmap(f, transform);
			}
			return f;
		}

		private static BitmapSource OnWhite(BitmapSource f)
		{
			FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0.0);
			int pixelWidth = formatConvertedBitmap.PixelWidth;
			int pixelHeight = formatConvertedBitmap.PixelHeight;
			byte[] array = new byte[pixelWidth * 4];
			WriteableBitmap writeableBitmap = new WriteableBitmap(pixelWidth, pixelHeight, f.DpiX, f.DpiY, PixelFormats.Bgr24, null);
			byte[] array2 = new byte[pixelWidth * 3];
			for (int i = 0; i < pixelHeight; i++)
			{
				formatConvertedBitmap.CopyPixels(new Int32Rect(0, i, pixelWidth, 1), array, pixelWidth * 4, 0);
				for (int j = 0; j < pixelWidth; j++)
				{
					int num = array[j * 4 + 3];
					for (int k = 0; k < 3; k++)
					{
						array2[j * 3 + k] = (byte)((array[j * 4 + k] * num + 255 * (255 - num)) / 255);
					}
				}
				writeableBitmap.WritePixels(new Int32Rect(0, i, pixelWidth, 1), array2, pixelWidth * 3, 0);
			}
			return writeableBitmap;
		}

		private static void WriteIcon(BitmapSource f, string path)
		{
			List<byte[]> list = new List<byte[]>();
			int[] array = new int[4] { 16, 32, 48, 256 };
			int[] array2 = array;
			foreach (int num in array2)
			{
				double num2 = Math.Min((double)num / (double)f.PixelWidth, (double)num / (double)f.PixelHeight);
				double num3 = (double)f.PixelWidth * num2;
				double num4 = (double)f.PixelHeight * num2;
				DrawingVisual drawingVisual = new DrawingVisual();
				RenderOptions.SetBitmapScalingMode(drawingVisual, BitmapScalingMode.HighQuality);
				using (DrawingContext drawingContext = drawingVisual.RenderOpen())
				{
					drawingContext.DrawImage(f, new Rect(((double)num - num3) / 2.0, ((double)num - num4) / 2.0, num3, num4));
				}
				RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num, 96.0, 96.0, PixelFormats.Pbgra32);
				renderTargetBitmap.Render(drawingVisual);
				PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
				pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
				using (MemoryStream memoryStream = new MemoryStream())
				{
					pngBitmapEncoder.Save(memoryStream);
					list.Add(memoryStream.ToArray());
				}
			}
			using (BinaryWriter binaryWriter = new BinaryWriter(File.Create(path)))
			{
				binaryWriter.Write((ushort)0);
				binaryWriter.Write((ushort)1);
				binaryWriter.Write((ushort)array.Length);
				int num5 = 6 + 16 * array.Length;
				for (int j = 0; j < array.Length; j++)
				{
					binaryWriter.Write((byte)array[j]);
					binaryWriter.Write((byte)array[j]);
					binaryWriter.Write((ushort)0);
					binaryWriter.Write((ushort)1);
					binaryWriter.Write((ushort)32);
					binaryWriter.Write(list[j].Length);
					binaryWriter.Write(num5);
					num5 += list[j].Length;
				}
				foreach (byte[] item in list)
				{
					binaryWriter.Write(item);
				}
			}
		}

		private static void WritePdf(List<BitmapSource> frames, string path)
		{
			FileStream o = File.Create(path);
			try
			{
				List<long> at = new List<long>();
				Action<string> put = delegate(string s)
				{
					byte[] bytes = Encoding.ASCII.GetBytes(s);
					o.Write(bytes, 0, bytes.Length);
				};
				Action<string> action = delegate(string s)
				{
					at.Add(o.Position);
					put(at.Count + " 0 obj\n" + s);
				};
				put("%PDF-1.4\n");
				action("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
				action("<< /Type /Pages /Count " + frames.Count + " /Kids [" + string.Join(" ", frames.Select((BitmapSource f, int i) => 3 + i * 3 + " 0 R")) + "] >>\nendobj\n");
				foreach (BitmapSource frame in frames)
				{
					JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder();
					jpegBitmapEncoder.QualityLevel = 93;
					JpegBitmapEncoder jpegBitmapEncoder2 = jpegBitmapEncoder;
					jpegBitmapEncoder2.Frames.Add(BitmapFrame.Create(OnWhite(frame)));
					byte[] array;
					using (MemoryStream memoryStream = new MemoryStream())
					{
						jpegBitmapEncoder2.Save(memoryStream);
						array = memoryStream.ToArray();
					}
					bool flag = frame.PixelWidth > frame.PixelHeight;
					double num = (flag ? 842 : 595);
					double num2 = (flag ? 595 : 842);
					double num3 = Math.Min(0.75, Math.Min((num - 40.0) / (double)frame.PixelWidth, (num2 - 40.0) / (double)frame.PixelHeight));
					double num4 = (double)frame.PixelWidth * num3;
					double num5 = (double)frame.PixelHeight * num3;
					string text = string.Format(CultureInfo.InvariantCulture, "q {0:0.##} 0 0 {1:0.##} {2:0.##} {3:0.##} cm /I Do Q", num4, num5, (num - num4) / 2.0, (num2 - num5) / 2.0);
					int num6 = at.Count + 1;
					action("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + num + " " + num2 + "] /Contents " + (num6 + 1) + " 0 R /Resources << /XObject << /I " + (num6 + 2) + " 0 R >> >> >>\nendobj\n");
					action("<< /Length " + text.Length + " >>\nstream\n" + text + "\nendstream\nendobj\n");
					action("<< /Type /XObject /Subtype /Image /Width " + frame.PixelWidth + " /Height " + frame.PixelHeight + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + array.Length + " >>\nstream\n");
					o.Write(array, 0, array.Length);
					put("\nendstream\nendobj\n");
				}
				long position = o.Position;
				put(string.Concat("xref\n0 ", at.Count + 1, "\n0000000000 65535 f \n", string.Concat(at.Select((long p) => p.ToString("0000000000") + " 00000 n \n"))));
				put("trailer\n<< /Size " + (at.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + position + "\n%%EOF\n");
			}
			finally
			{
				if (o != null)
				{
					((IDisposable)o).Dispose();
				}
			}
		}

		private static void Office(string exe, Action job)
		{
			Exception error = null;
			DateTime since = DateTime.Now.AddSeconds(-2.0);
			Thread thread = new Thread((ThreadStart)delegate
			{
				Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
				try
				{
					job();
				}
				catch (Exception ex2)
				{
					error = ex2;
				}
			});
			thread.IsBackground = true;
			Thread thread2 = thread;
			thread2.SetApartmentState(ApartmentState.STA);
			thread2.Start();
			DateTime dateTime = DateTime.Now.AddMinutes(5.0);
			bool flag = false;
			while (!thread2.Join(500) && DateTime.Now < dateTime)
			{
				if (!flag && exe == "WINWORD.EXE")
				{
					flag = RaisePdfNotice(since);
				}
			}
			if (thread2.IsAlive)
			{
				StopHidden(exe, since);
				if (exe == "WINWORD.EXE")
				{
					StopHidden("PDFREFLOW.EXE", since);
				}
				thread2.Join(5000);
				throw new ConvertException("أوفيس لم يستجب خلال 5 دقائق. قد يكون الملف محمياً بكلمة مرور.", "Office did not answer within 5 minutes. The file may be password protected.");
			}
			if (error == null)
			{
				return;
			}
			if (error is ConvertException)
			{
				throw error;
			}
			COMException ex = error as COMException;
			throw new ConvertException("تعذر على أوفيس تحويل الملف. قد يكون تالفاً أو محمياً بكلمة مرور. " + ((ex == null) ? "" : ex.Message), "Office could not convert the file. It may be damaged or password protected. " + error.Message);
		}

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(IntPtr h);

		private static bool RaisePdfNotice(DateTime since)
		{
			Process[] processesByName = Process.GetProcessesByName("PDFREFLOW");
			foreach (Process process in processesByName)
			{
				using (process)
				{
					try
					{
						if (process.StartTime >= since && process.MainWindowHandle != IntPtr.Zero)
						{
							SetForegroundWindow(process.MainWindowHandle);
							return true;
						}
					}
					catch (InvalidOperationException)
					{
					}
				}
			}
			return false;
		}

		private static void StopHidden(string exe, DateTime since)
		{
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT ProcessId, CommandLine, CreationDate FROM Win32_Process WHERE Name='" + exe + "'"))
			{
				foreach (ManagementObject item in managementObjectSearcher.Get().Cast<ManagementObject>())
				{
					string text = Convert.ToString(item["CommandLine"]);
					if (text.IndexOf("Embedding", StringComparison.OrdinalIgnoreCase) >= 0 && !(ManagementDateTimeConverter.ToDateTime((string)item["CreationDate"]) < since))
					{
						try
						{
							Process.GetProcessById(Convert.ToInt32(item["ProcessId"])).Kill();
						}
						catch (Exception)
						{
						}
					}
				}
			}
		}

		private static void Leave(Action quit)
		{
			try
			{
				quit();
			}
			catch (COMException)
			{
			}
		}

		private static dynamic Start(string id)
		{
			return Activator.CreateInstance(Type.GetTypeFromProgID(id));
		}

		private static bool IsUtf8(string path)
		{
			try
			{
				new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path));
				return true;
			}
			catch (DecoderFallbackException)
			{
				return false;
			}
		}

		private static bool HasMark(string path)
		{
			using (FileStream fileStream = File.OpenRead(path))
			{
				int num = fileStream.ReadByte();
				int num2 = fileStream.ReadByte();
				return (num == 255 && num2 == 254) || (num == 254 && num2 == 255);
			}
		}

		private static void WordFile(string source, string target, string output)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			dictionary.Add("pdf", 17);
			dictionary.Add("docx", 16);
			dictionary.Add("doc", 0);
			dictionary.Add("rtf", 6);
			dictionary.Add("odt", 23);
			dictionary.Add("txt", 7);
			dictionary.Add("html", 10);
			Dictionary<string, int> dictionary2 = dictionary;
			dynamic app = Start("Word.Application");
			try
			{
				app.Visible = false;
				app.DisplayAlerts = 0;
				app.AutomationSecurity = 3;
				dynamic val = (((!(Ext(source) == "txt") && !(Ext(source) == "log")) || HasMark(source)) ? app.Documents.Open(FileName: source, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, PasswordDocument: "?", Visible: false) : app.Documents.Open(FileName: source, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Format: 5, Encoding: IsUtf8(source) ? 65001 : Encoding.Default.CodePage, Visible: false));
				if (!(target == "txt") && !(target == "html"))
				{
					val.SaveAs2(FileName: output, FileFormat: dictionary2[target], AddToRecentFiles: false);
				}
				else
				{
					val.WebOptions.Encoding = 65001;
					val.SaveAs2(FileName: output, FileFormat: dictionary2[target], AddToRecentFiles: false, Encoding: 65001);
				}
				val.Close(0);
			}
			finally
			{
				Leave(delegate
				{
					app.Quit(0);
				});
				Marshal.FinalReleaseComObject((object)app);
			}
		}

		private static void ExcelFile(string source, string target, string output, string work)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			dictionary.Add("xlsx", 51);
			dictionary.Add("xls", 56);
			dictionary.Add("ods", 60);
			dictionary.Add("html", 44);
			dictionary.Add("csv", 62);
			Dictionary<string, int> dictionary2 = dictionary;
			dynamic app = Start("Excel.Application");
			try
			{
				app.Visible = false;
				app.DisplayAlerts = false;
				app.AutomationSecurity = 3;
				dynamic val = ((Ext(source) == "csv") ? Converter.OpenCsv(app, source, work) : app.Workbooks.Open(Filename: source, UpdateLinks: 0, ReadOnly: true, Password: "?", AddToMru: false));
				switch (target)
				{
				case "pdf":
					val.ExportAsFixedFormat(0, output);
					break;
				case "csv":
				{
					List<object> list = new List<object>();
					foreach (dynamic item in val.Worksheets)
					{
						if ((int)item.Visible == -1)
						{
							list.Add(item);
						}
					}
					for (int i = 0; i < list.Count; i++)
					{
						((dynamic)list[i]).Copy();
						dynamic val3 = app.ActiveWorkbook;
						val3.SaveAs(Filename: (list.Count == 1) ? output : Numbered(output, i + 1, list.Count), FileFormat: 62);
						val3.Close(false);
					}
					break;
				}
				case "xls":
					foreach (dynamic item2 in val.Worksheets)
					{
						dynamic val2 = item2.UsedRange;
						if ((long)val2.Row + (long)val2.Rows.Count - 1 > 65536 || (long)val2.Column + (long)val2.Columns.Count - 1 > 256)
						{
							throw new ConvertException("الجدول أكبر من حد صيغة xls (65536 صفاً) وسيضيع جزء منه. اختر xlsx.", "The table is larger than xls allows (65,536 rows) and part of it would be lost. Choose xlsx.");
						}
					}
					goto default;
				default:
					val.SaveAs(Filename: output, FileFormat: dictionary2[target]);
					break;
				}
				val.Close(false);
			}
			finally
			{
				Leave(delegate
				{
					app.Quit();
				});
				Marshal.FinalReleaseComObject((object)app);
			}
		}

		private static dynamic OpenCsv(dynamic app, string source, string work)
		{
			bool flag = IsUtf8(source);
			Encoding encoding = (HasMark(source) ? Encoding.Unicode : (flag ? Encoding.UTF8 : Encoding.Default));
			string first;
			using (StreamReader streamReader = new StreamReader(source, encoding))
			{
				first = streamReader.ReadLine() ?? "";
			}
			char c = new char[3] { ',', ';', '\t' }.OrderByDescending((char c2) => first.Count((char x) => x == c2)).First();
			HashSet<int> asText = new HashSet<int>();
			int num = 1;
			TextFieldParser textFieldParser = new TextFieldParser(source, encoding);
			textFieldParser.HasFieldsEnclosedInQuotes = true;
			textFieldParser.TrimWhiteSpace = false;
			using (TextFieldParser textFieldParser2 = textFieldParser)
			{
				textFieldParser2.SetDelimiters(c.ToString());
				while (!textFieldParser2.EndOfData)
				{
					string[] array;
					try
					{
						array = textFieldParser2.ReadFields();
					}
					catch (MalformedLineException)
					{
						continue;
					}
					num = Math.Max(num, array.Length);
					for (int num2 = 0; num2 < array.Length; num2++)
					{
						if (array[num2].Length > 1 && array[num2].All(char.IsDigit) && (array[num2][0] == '0' || array[num2].Length > 15))
						{
							asText.Add(num2);
						}
					}
				}
			}
			string text = Path.Combine(work, "~" + Path.GetFileNameWithoutExtension(source) + ".txt");
			File.WriteAllText(text, File.ReadAllText(source, encoding), Encoding.UTF8);
			object[] array2 = Enumerable.Range(1, num).Select((Func<int, object>)((int i) => new object[2]
			{
				i,
				(!asText.Contains(i - 1)) ? 1 : 2
			})).ToArray();
			app.Workbooks.OpenText(Filename: text, Origin: 65001, StartRow: 1, DataType: 1, TextQualifier: 1, ConsecutiveDelimiter: false, Tab: c == '\t', Semicolon: c == ';', Comma: c == ',', Space: false, Other: false, FieldInfo: array2);
			return app.ActiveWorkbook;
		}

		private static void SlidesFile(string source, string target, string output)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			dictionary.Add("pdf", 32);
			dictionary.Add("pptx", 24);
			dictionary.Add("ppt", 1);
			dictionary.Add("odp", 35);
			Dictionary<string, int> dictionary2 = dictionary;
			dynamic app = Start("PowerPoint.Application");
			try
			{
				app.DisplayAlerts = 1;
				app.AutomationSecurity = 3;
				dynamic val = app.Presentations.Open(source, -1, 0, 0);
				val.SaveAs(output, dictionary2[target], 0);
				val.Close();
			}
			finally
			{
				Leave(delegate
				{
					if ((int)app.Presentations.Count == 0 && (int)app.Windows.Count == 0)
					{
						app.Quit();
					}
				});
				Marshal.FinalReleaseComObject((object)app);
			}
		}

		private static void Archive(string source, string target, string output, string work)
		{
			if (target != "zip")
			{
				Tar("-a -c -f \"" + output + "\" \"@" + source + "\"");
				return;
			}
			string text = Path.Combine(work, "~files");
			Directory.CreateDirectory(text);
			Tar("-x -f \"" + source + "\" -C \"" + text + "\"");
			using (ZipArchive zipArchive = ZipFile.Open(output, ZipArchiveMode.Create))
			{
				string[] fileSystemEntries = Directory.GetFileSystemEntries(text, "*", System.IO.SearchOption.AllDirectories);
				foreach (string text2 in fileSystemEntries)
				{
					string text3 = text2.Substring(text.Length + 1).Replace('\\', '/');
					if (File.Exists(text2))
					{
						zipArchive.CreateEntryFromFile(text2, text3);
					}
					else if (!Directory.EnumerateFileSystemEntries(text2).Any())
					{
						zipArchive.CreateEntry(text3 + "/");
					}
				}
			}
		}

		private static void Tar(string args)
		{
			string text = Path.Combine(Environment.SystemDirectory, "tar.exe");
			if (!File.Exists(text))
			{
				throw new ConvertException("يحتاج ويندوز 10 أو أحدث", "Needs Windows 10 or later");
			}
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text, args);
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.RedirectStandardError = true;
			processStartInfo.RedirectStandardInput = true;
			ProcessStartInfo startInfo = processStartInfo;
			using (Process process = Process.Start(startInfo))
			{
				process.StandardInput.Close();
				string text2 = process.StandardError.ReadToEnd();
				process.WaitForExit();
				if (process.ExitCode != 0)
				{
					throw new ConvertException("تعذر تحويل الملف المضغوط. قد يكون تالفاً أو محمياً بكلمة مرور.", "The archive could not be converted. It may be damaged or password protected. " + text2.Trim());
				}
			}
		}
	}
}
