using System;
using System.IO;
using System.Threading;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace DeviceInfo
{
	internal static class WinRt
	{
		private static void Finish(IAsyncInfo job)
		{
			while (job.Status == AsyncStatus.Started)
			{
				Thread.Sleep(15);
			}
			if (job.Status == AsyncStatus.Error)
			{
				throw new InvalidOperationException(job.ErrorCode.Message, job.ErrorCode);
			}
		}

		private static T Get<T>(IAsyncOperation<T> job)
		{
			Finish((IAsyncInfo)job);
			return job.GetResults();
		}

		public static void PdfPages(string source, string target, string output, Action<int> progress)
		{
			PdfDocument val;
			try
			{
				val = Get<PdfDocument>(PdfDocument.LoadFromFileAsync((IStorageFile)Get<StorageFile>(StorageFile.GetFileFromPathAsync(source))));
			}
			catch (InvalidOperationException)
			{
				throw new ConvertException("تعذر فتح ملف PDF. قد يكون تالفاً أو محمياً بكلمة مرور.", "The PDF could not be opened. It may be damaged or password protected.");
			}
			for (uint num = 0u; num < val.PageCount; num++)
			{
				PdfPage page = val.GetPage(num);
				try
				{
					InMemoryRandomAccessStream val2 = new InMemoryRandomAccessStream();
					try
					{
						PdfPageRenderOptions val3 = new PdfPageRenderOptions();
						val3.DestinationWidth = (uint)(page.Size.Width * 200.0 / 96.0);
						PdfPageRenderOptions val4 = val3;
						if (target == "jpg")
						{
							val4.BitmapEncoderId = BitmapEncoder.JpegEncoderId;
						}
						Finish((IAsyncInfo)page.RenderToStreamAsync((IRandomAccessStream)val2, val4));
						string path = ((val.PageCount == 1) ? output : Converter.Numbered(output, (int)(num + 1), (int)val.PageCount));
						byte[] array = new byte[val2.Size];
						DataReader val5 = new DataReader(val2.GetInputStreamAt(0uL));
						try
						{
							Finish((IAsyncInfo)val5.LoadAsync((uint)val2.Size));
							val5.ReadBytes(array);
						}
						finally
						{
							if (val5 != null)
							{
								((IDisposable)val5).Dispose();
							}
						}
						File.WriteAllBytes(path, array);
					}
					finally
					{
						if (val2 != null)
						{
							((IDisposable)val2).Dispose();
						}
					}
				}
				finally
				{
					if (page != null)
					{
						((IDisposable)page).Dispose();
					}
				}
				progress((int)((num + 1) * 100 / val.PageCount));
			}
		}

		public static void Media(string source, string target, string output, Action<int> progress)
		{
			MediaEncodingProfile obj;
			switch (target)
			{
			default:
				obj = MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High);
				break;
			case "wma":
				obj = MediaEncodingProfile.CreateWma(AudioEncodingQuality.High);
				break;
			case "wav":
				obj = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
				break;
			case "m4a":
				obj = MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High);
				break;
			case "mp3":
				obj = MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High);
				break;
			case "wmv":
				obj = MediaEncodingProfile.CreateWmv(VideoEncodingQuality.Auto);
				break;
			case "mp4":
				obj = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Auto);
				break;
			}
			MediaEncodingProfile val = obj;
			try
			{
				StorageFile val2 = Get<StorageFile>(StorageFile.GetFileFromPathAsync(source));
				StorageFolder val3 = Get<StorageFolder>(StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(output)));
				StorageFile val4 = Get<StorageFile>(val3.CreateFileAsync(Path.GetFileName(output)));
				MediaTranscoder val5 = new MediaTranscoder();
				val5.HardwareAccelerationEnabled = false;
				PrepareTranscodeResult val6 = Get<PrepareTranscodeResult>(val5.PrepareFileTranscodeAsync((IStorageFile)val2, (IStorageFile)val4, val));
				if (!val6.CanTranscode)
				{
					throw (val6.FailureReason == TranscodeFailureReason.CodecNotFound) ? new ConvertException("ويندوز لا يملك برنامج الترميز لهذا الملف", "Windows has no codec for this file") : new ConvertException("لا يمكن تحويل هذا الملف إلى الصيغة المختارة", "This file cannot become the chosen format");
				}
				IAsyncActionWithProgress<double> val7 = val6.TranscodeAsync();
				val7.Progress = ((AsyncActionProgressHandler<double>)delegate(IAsyncActionWithProgress<double> o, double p)
				{
					progress((int)p);
				});
				Finish((IAsyncInfo)val7);
			}
			catch (InvalidOperationException ex)
			{
				throw new ConvertException("تعذر تحويل الملف. قد يكون تالفاً أو لا يحتوي على صوت أو صورة. " + ex.GetBaseException().Message.Trim(), "The file could not be converted. It may be damaged or lack sound or picture. " + ex.GetBaseException().Message.Trim());
			}
		}
	}
}
