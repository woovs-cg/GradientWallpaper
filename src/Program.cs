using System;
using System.Threading;
using System.Windows.Forms;

namespace GradientWallpaper
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool inTray = Array.Exists(args, value => value == "--tray");
            using (var mutex = new Mutex(false, @"Local\GradientWallpaper.Instance"))
            {
                bool ownsMutex;
                try { ownsMutex = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { ownsMutex = true; }
                if (!ownsMutex)
                {
                    if (!inTray) SignalExistingInstance();
                    return;
                }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset,
                        @"Local\GradientWallpaper.Show"))
                    using (var window = new MainWindow())
                    {
                        var handle = window.Handle;
                        RegisteredWaitHandle listener = ThreadPool.RegisterWaitForSingleObject(wake,
                            (state, timeout) =>
                            {
                                try { window.BeginInvoke(new Action(window.Open)); }
                                catch (InvalidOperationException) { }
                            }, null, Timeout.Infinite, false);
                        try
                        {
                            window.FormClosed += (sender, eventArgs) => Application.ExitThread();
                            if (!inTray) window.Open();
                            Application.Run();
                        }
                        finally { listener.Unregister(null); }
                    }
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static void SignalExistingInstance()
        {
            EventWaitHandle wake;
            if (EventWaitHandle.TryOpenExisting(@"Local\GradientWallpaper.Show", out wake))
                using (wake) wake.Set();
        }
    }
}
