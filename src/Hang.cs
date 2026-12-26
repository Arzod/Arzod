using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DeviceInfo
{
	public static class Hang
	{
		private delegate bool EnumProc(IntPtr h, IntPtr l);

		[StructLayout(LayoutKind.Explicit, Size = 280)]
		private struct WaitNode
		{
			[FieldOffset(0)]
			public int Type;

			[FieldOffset(4)]
			public int Status;

			[FieldOffset(8)]
			public int Pid;

			[FieldOffset(12)]
			public int Tid;
		}

		private static readonly object chainLock = new object();

		private static IntPtr chainSession;

		[DllImport("user32.dll")]
		private static extern bool EnumWindows(EnumProc e, IntPtr l);

		[DllImport("user32.dll")]
		private static extern bool IsWindowVisible(IntPtr h);

		[DllImport("user32.dll")]
		private static extern bool IsWindow(IntPtr h);

		[DllImport("user32.dll")]
		private static extern bool IsWindowEnabled(IntPtr h);

		[DllImport("user32.dll")]
		private static extern bool IsHungAppWindow(IntPtr h);

		[DllImport("user32.dll")]
		private static extern bool IsIconic(IntPtr h);

		[DllImport("user32.dll")]
		private static extern IntPtr GetWindow(IntPtr h, uint cmd);

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);

		[DllImport("user32.dll")]
		private static extern bool ShowWindowAsync(IntPtr h, int cmd);

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(IntPtr h);

		[DllImport("user32.dll")]
		private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);

		[DllImport("dwmapi.dll")]
		private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

		[DllImport("ntdll.dll")]
		private static extern int NtResumeProcess(IntPtr h);

		[DllImport("advapi32.dll", SetLastError = true)]
		private static extern IntPtr OpenThreadWaitChainSession(uint flags, IntPtr cb);

		[DllImport("advapi32.dll", SetLastError = true)]
		private static extern bool GetThreadWaitChain(IntPtr h, IntPtr ctx, uint flags, uint tid, ref int count, IntPtr nodes, out int cycle);

		[DllImport("user32.dll", SetLastError = true)]
		private static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);

		private static bool Frozen(IntPtr h)
		{
			if (!IsHungAppWindow(h))
			{
				IntPtr result;
				if (SendMessageTimeout(h, 0u, IntPtr.Zero, IntPtr.Zero, 2u, 1500u, out result) == IntPtr.Zero)
				{
					return IsWindow(h);
				}
				return false;
			}
			return true;
		}

		public static List<AppWindow> List()
		{
			List<AppWindow> list = new List<AppWindow>();
			int me = Process.GetCurrentProcess().Id;
			EnumWindows(delegate(IntPtr h, IntPtr l)
			{
				if (!IsWindowVisible(h) || GetWindow(h, 4u) != IntPtr.Zero)
				{
					return true;
				}
				int v;
				if (DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0)
				{
					return true;
				}
				StringBuilder stringBuilder = new StringBuilder(300);
				InternalGetWindowText(h, stringBuilder, 300);
				int pid;
				uint windowThreadProcessId = GetWindowThreadProcessId(h, out pid);
				if (stringBuilder.Length == 0 || pid == me)
				{
					return true;
				}
				string text = ProcName(pid);
				if (text == "dwm" || stringBuilder.ToString() == "Program Manager")
				{
					return true;
				}
				list.Add(new AppWindow
				{
					Handle = h,
					Pid = pid,
					Tid = windowThreadProcessId,
					Name = text,
					Title = stringBuilder.ToString(),
					File = ProcFile(pid)
				});
				return true;
			}, IntPtr.Zero);
			Parallel.ForEach(list, delegate(AppWindow a)
			{
				a.Hung = Frozen(a.Handle);
			});
			return list.OrderBy((AppWindow a) => (!a.Hung) ? 1 : 0).ThenBy((AppWindow a) => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}

		[DllImport("kernel32.dll")]
		private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

		[DllImport("kernel32.dll")]
		private static extern bool CloseHandle(IntPtr h);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
		private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int n);

		private static string ProcFile(int pid)
		{
			IntPtr intPtr = OpenProcess(4096u, false, pid);
			if (intPtr == IntPtr.Zero)
			{
				return null;
			}
			int n = 1000;
			StringBuilder stringBuilder = new StringBuilder(n);
			bool flag = QueryFullProcessImageName(intPtr, 0, stringBuilder, ref n);
			CloseHandle(intPtr);
			if (!flag)
			{
				return null;
			}
			return stringBuilder.ToString();
		}

		private static string ProcName(int pid)
		{
			try
			{
				using (Process process = Process.GetProcessById(pid))
				{
					return process.ProcessName;
				}
			}
			catch
			{
				return "?";
			}
		}

		public static bool Unfreeze(AppWindow a, Action<Txt> log)
		{
			if (!IsWindow(a.Handle))
			{
				log(new Txt("البرنامج لم يعد مفتوحاً.", "The program is no longer open."));
				return false;
			}
			IntPtr dialog = IntPtr.Zero;
			if (!IsWindowEnabled(a.Handle))
			{
				EnumWindows(delegate(IntPtr h, IntPtr l)
				{
					int pid;
					GetWindowThreadProcessId(h, out pid);
					if (pid == a.Pid && h != a.Handle && IsWindowVisible(h) && IsWindowEnabled(h) && GetWindow(h, 4u) != IntPtr.Zero)
					{
						dialog = h;
						return false;
					}
					return true;
				}, IntPtr.Zero);
			}
			if (dialog != IntPtr.Zero)
			{
				Raise(dialog);
				log(new Txt("البرنامج ينتظر ردك على نافذة كانت مخفية. أظهرتها لك في المقدمة.", "The program is waiting for your answer in a hidden window. It is now in front."));
				if (!Frozen(a.Handle))
				{
					return true;
				}
			}
			else if (!Frozen(a.Handle))
			{
				Raise(a.Handle);
				log(new Txt("البرنامج يستجيب، وأظهرت نافذته في المقدمة.", "The program is responding. Its window is now in front."));
				return true;
			}
			Process processById;
			try
			{
				processById = Process.GetProcessById(a.Pid);
			}
			catch (ArgumentException)
			{
				log(new Txt("البرنامج أُغلق.", "The program has closed."));
				return false;
			}
			using (processById)
			{
				bool flag = false;
				try
				{
					if (processById.Threads.Count > 0 && processById.Threads.Cast<ProcessThread>().All((ProcessThread t) => t.ThreadState == System.Diagnostics.ThreadState.Wait && t.WaitReason == ThreadWaitReason.Suspended))
					{
						log(new Txt("البرنامج موقوف مؤقتاً، جارٍ استئنافه…", "The program is paused. Resuming it…"));
						flag = NtResumeProcess(processById.Handle) >= 0;
					}
				}
				catch (Win32Exception)
				{
					log(NoAccess());
				}
				catch (InvalidOperationException)
				{
				}
				if (!flag)
				{
					Diagnose(a, log);
				}
				bool flag2 = false;
				ProcessPriorityClass processPriorityClass = ProcessPriorityClass.Normal;
				try
				{
					processPriorityClass = processById.PriorityClass;
					if (processPriorityClass == ProcessPriorityClass.Normal || processPriorityClass == ProcessPriorityClass.BelowNormal || processPriorityClass == ProcessPriorityClass.Idle)
					{
						processById.PriorityClass = ProcessPriorityClass.AboveNormal;
						flag2 = true;
					}
				}
				catch (Win32Exception)
				{
					log(NoAccess());
				}
				catch (InvalidOperationException)
				{
				}
				log(new Txt("أعطيته أولوية أعلى وأنتظر استجابته حتى 30 ثانية…", "Raised its priority. Waiting up to 30 seconds for it to answer…"));
				bool flag3 = false;
				Stopwatch stopwatch = Stopwatch.StartNew();
				while (!flag3 && stopwatch.Elapsed.TotalSeconds < 30.0)
				{
					Thread.Sleep(500);
					if (!IsWindow(a.Handle))
					{
						break;
					}
					flag3 = !Frozen(a.Handle);
				}
				if (flag2)
				{
					try
					{
						processById.PriorityClass = processPriorityClass;
					}
					catch (Exception)
					{
					}
				}
				if (flag3)
				{
					Raise(a.Handle);
					log(new Txt("تم: البرنامج عاد يستجيب بدون إغلاقه.", "Done: the program is responding again and was not closed."));
				}
				else if (!IsWindow(a.Handle))
				{
					log(new Txt("البرنامج أُغلق من نفسه.", "The program closed by itself."));
				}
				else
				{
					log(new Txt("ما زال معلقاً. يمكنك المحاولة مرة ثانية، أو إغلاقه إجبارياً كحل أخير (يضيع العمل غير المحفوظ).", "Still frozen. Try again, or force close it as a last resort (unsaved work is lost)."));
				}
				return flag3;
			}
		}

		private static Txt NoAccess()
		{
			return new Txt("هذا البرنامج يعمل بصلاحية أعلى. شغّل IT Core كمسؤول لنتيجة أفضل.", "This program runs with higher rights. Run IT Core as administrator for a better result.");
		}

		private static void Raise(IntPtr h)
		{
			if (IsIconic(h))
			{
				ShowWindowAsync(h, 9);
			}
			SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 16451u);
			SetForegroundWindow(h);
		}

		private static void Diagnose(AppWindow a, Action<Txt> log)
		{
			WaitNode[] array = new WaitNode[16];
			int count = 16;
			IntPtr intPtr = Marshal.AllocHGlobal(4480);
			try
			{
				int cycle;
				lock (chainLock)
				{
					if (chainSession == IntPtr.Zero)
					{
						chainSession = OpenThreadWaitChainSession(0u, IntPtr.Zero);
					}
					if (chainSession == IntPtr.Zero || !GetThreadWaitChain(chainSession, IntPtr.Zero, 7u, a.Tid, ref count, intPtr, out cycle))
					{
						return;
					}
				}
				count = Math.Min(count, 16);
				for (int i = 0; i < count; i++)
				{
					array[i] = (WaitNode)Marshal.PtrToStructure(intPtr + i * 280, typeof(WaitNode));
				}
				if (cycle != 0)
				{
					log(new Txt("السبب: أجزاء البرنامج تنتظر بعضها (Deadlock). غالباً لا يُحل إلا بإغلاقه.", "Cause: parts of the program are waiting for each other (deadlock). Usually only closing it helps."));
					return;
				}
				List<WaitNode> list = (from x in array.Take(Math.Min(count, 16))
					where x.Type == 8 && x.Pid != 0 && x.Pid != a.Pid
					select x).ToList();
				if (list.Count > 0)
				{
					string text = ProcName(list.Last().Pid) + " (" + list.Last().Pid + ")";
					log(new Txt("السبب: ينتظر برنامجاً آخر: " + text + ". عالج ذلك البرنامج أولاً.", "Cause: it is waiting for another program: " + text + ". Deal with that one first."));
				}
				else if (array[0].Status == 3)
				{
					log(new Txt("السبب: ينتظر عملية لم تنتهِ (ملف أو شبكة أو قرص).", "Cause: it is waiting for an unfinished operation (file, network or disk)."));
				}
				else
				{
					log(new Txt("السبب: البرنامج مشغول بمعالجة عمل ثقيل.", "Cause: the program is busy with heavy work."));
				}
			}
			finally
			{
				Marshal.FreeHGlobal(intPtr);
			}
		}
	}
}
