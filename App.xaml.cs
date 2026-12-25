using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace AuthWin
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private const string InstanceName = @"Local\AuthWin-95B47C35-E24E-4562-9A1D-F6089A8C208F";
        private const int AnyProcess = -1;

        // Held until the process exits. Two running copies would overwrite each other's accounts.
        private static Mutex instanceMutex;
        private static EventWaitHandle showSignal;

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        protected override void OnStartup(StartupEventArgs e)
        {
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + "-Show");
            bool isFirst;
            instanceMutex = new Mutex(false, InstanceName, out isFirst);
            if (!isFirst)
            {
                AllowSetForegroundWindow(AnyProcess);
                showSignal.Set();
                // Shutdown() would still open the window named by StartupUri.
                Environment.Exit(0);
            }

            ThreadPool.RegisterWaitForSingleObject(showSignal,
                (state, timedOut) => Dispatcher.BeginInvoke(new Action(ShowExistingWindow)), null, Timeout.Infinite, false);
            base.OnStartup(e);
        }

        private void ShowExistingWindow()
        {
            // The newest visible window is the password prompt when one is open.
            Window window = Windows.Cast<Window>().LastOrDefault(w => w.IsVisible);
            if (window == null) return;
            if (window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(window);
            window.Activate();
        }
    }
}
