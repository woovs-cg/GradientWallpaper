using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GradientWallpaper
{
    internal sealed class LiveWallpaper : NativeWindow, IDisposable
    {
        private const int ChildWindow = 0x40000000;
        private const int Layered = 0x00080000;
        private const int NoRedirectionBitmap = 0x00200000;
        private const int Transparent = 0x20;
        private const int NoActivate = 0x08000000;
        private const uint ShowWithoutActivation = 0x0050;
        private const uint NextWindow = 2;

        private readonly IntPtr parent;
        private readonly IntPtr icons;
        private readonly Rectangle screen;
        private readonly Bitmap frame;
        private readonly DesktopComposition composition;

        private LiveWallpaper(IntPtr parent, IntPtr icons, Rectangle screen, double minute, double motion)
        {
            this.parent = parent;
            this.icons = icons;
            this.screen = screen;
            double scale = 640.0 / Math.Max(screen.Width, screen.Height);
            frame = new Bitmap(Math.Max(1, (int)(screen.Width * scale)),
                Math.Max(1, (int)(screen.Height * scale)), PixelFormat.Format32bppArgb);
            try
            {
                Sky.Paint(frame, minute, motion);
                CreateHandle(new CreateParams
                {
                    Parent = parent,
                    Style = ChildWindow,
                    ExStyle = NoActivate | Transparent | (icons == IntPtr.Zero ? 0 : Layered)
                });
                if (GetParent(Handle) != parent) throw new InvalidOperationException("Unexpected wallpaper window parent.");
                if (icons != IntPtr.Zero && !SetLayeredWindowAttributes(Handle, 0, 255, 2))
                    throw new Win32Exception();
                Place();
                composition = new DesktopComposition(Handle, screen.Size);
                composition.Present(frame);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public static LiveWallpaper Attach(double minute, double motion)
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) throw new InvalidOperationException("Explorer desktop is unavailable.");

            // Explorer uses an extra wallpaper window when the desktop is raised.
            IntPtr unused;
            SendMessageTimeout(progman, 0x052C, (IntPtr)0xD, (IntPtr)1, 2, 400, out unused);
            Rectangle bounds = SystemInformation.VirtualScreen;
            if ((GetWindowLong(progman, -20) & NoRedirectionBitmap) != 0)
            {
                IntPtr icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (icons == IntPtr.Zero) throw new InvalidOperationException("Explorer icon layer is unavailable.");
                return new LiveWallpaper(progman, icons, bounds, minute, motion);
            }

            IntPtr worker = FindClassicWorker();
            if (worker == IntPtr.Zero)
            {
                SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 2, 400, out unused);
                worker = FindClassicWorker();
            }
            if (worker == IntPtr.Zero) throw new InvalidOperationException("Explorer wallpaper layer is unavailable.");
            return new LiveWallpaper(worker, IntPtr.Zero, bounds, minute, motion);
        }

        private static IntPtr FindClassicWorker()
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows((window, data) =>
            {
                if (FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
                IntPtr worker = FindWindowEx(IntPtr.Zero, window, "WorkerW", null);
                if (worker != IntPtr.Zero && FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
                    result = worker;
                return false;
            }, IntPtr.Zero);
            return result;
        }

        private void Place()
        {
            Point origin = screen.Location;
            if (!ScreenToClient(parent, ref origin) ||
                !SetWindowPos(Handle, icons, origin.X, origin.Y, screen.Width, screen.Height, ShowWithoutActivation))
                throw new Win32Exception();
        }

        public bool RefreshPlacement()
        {
            if (Handle == IntPtr.Zero || !IsWindow(Handle) || GetParent(Handle) != parent ||
                SystemInformation.VirtualScreen != screen) return false;
            if (icons != IntPtr.Zero)
            {
                if (GetParent(icons) != parent) return false;
                if (GetWindow(icons, NextWindow) != Handle) Place();
            }
            return true;
        }

        public void DrawFrame(double minute, double motion)
        {
            if (Handle == IntPtr.Zero) return;
            Sky.Paint(frame, minute, motion);
            composition.Present(frame);
        }

        protected override void WndProc(ref Message message)
        {
            const int EraseBackground = 0x0014;
            const int HitTest = 0x0084;
            switch (message.Msg)
            {
                case EraseBackground:
                    message.Result = (IntPtr)1;
                    break;
                case HitTest:
                    message.Result = (IntPtr)(-1); // HTTRANSPARENT: leave interaction to Explorer.
                    break;
                default:
                    base.WndProc(ref message);
                    break;
            }
        }

        public void Dispose()
        {
            if (composition != null) composition.Dispose();
            DestroyHandle();
            frame.Dispose();
        }

        private delegate bool EnumWindowCallback(IntPtr window, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint flags);
    }
}
