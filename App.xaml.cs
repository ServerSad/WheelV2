using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Application = System.Windows.Application;

namespace WheelExec
{
    public partial class App : Application
    {
        private static readonly string LogFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "WheelExec_crash.txt");

        protected override void OnStartup(StartupEventArgs e)
        {
            // Catch all unhandled exceptions and write to desktop log
            AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
                Log("UnhandledException", ex.ExceptionObject as Exception);

            DispatcherUnhandledException += (s, ex) =>
            {
                Log("DispatcherUnhandledException", ex.Exception);
                ex.Handled = true; // keep app alive so we can read the log
                MessageBox.Show(ex.Exception.ToString(), "WheelExec Crash",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Current.Shutdown();
            };

            TaskScheduler.UnobservedTaskException += (s, ex) =>
                Log("UnobservedTaskException", ex.Exception);

            base.OnStartup(e);
            new SplashWindow().Show();
        }

        private static void Log(string kind, Exception ex)
        {
            try
            {
                var msg = $"[{DateTime.Now:HH:mm:ss}] {kind}\n{ex}\n\n";
                File.AppendAllText(LogFile, msg);
            }
            catch { }
        }
    }
}
