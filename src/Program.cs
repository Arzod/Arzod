using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DeviceInfo
{
	public static class Program
	{
		[STAThread]
		public static int Main(string[] args)
		{
			if (args.Length >= 2 && args[0] == "--export")
			{
				File.WriteAllText(args[1], Report.Build(Collector.CollectAll(), !args.Contains("--en"), args.Contains("--hide")), new UTF8Encoding(true));
				return 0;
			}
			if (args.Length == 2 && args[0] == Scheduler.Argument)
			{
				return Scheduler.Send(args[1], Remote.CallPort);
			}
			SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
			Ui ui = new Ui();
			ui.Restore(args);
			Application application = new Application();
			application.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e)
			{
				e.Handled = true;
				ui.Problem(e.Exception.GetBaseException().Message);
			};
			return application.Run(ui.Window);
		}
	}
}
