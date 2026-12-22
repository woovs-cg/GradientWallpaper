using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GradientWallpaper
{
    internal static class Desktop
    {
        private const string SettingsKey = @"Software\GradientWallpaper";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "GradientWallpaper";
        private static readonly string Cache = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        private const string UserSettings = @"HKEY_CURRENT_USER\" + SettingsKey;

        public static string LanguageCode
        {
            get { return Registry.GetValue(UserSettings, "Language", null) as string; }
            set { Registry.SetValue(UserSettings, "Language", value, RegistryValueKind.String); }
        }

        public static bool Enabled
        {
            get
            {
                return GetNumber("Enabled", 0) == 1;
            }
            set { SetNumber("Enabled", value ? 1 : 0); }
        }

        public static bool Animated
        {
            get { return GetNumber("Animated", 0) == 1; }
            set { SetNumber("Animated", value ? 1 : 0); }
        }

        public static int MotionSpeed
        {
            get { return SpeedScale.Snap(GetNumber("MotionSpeed", 100)); }
            set { SetNumber("MotionSpeed", SpeedScale.Snap(value)); }
        }

        private static int GetNumber(string name, int fallback)
        {
            object value = Registry.GetValue(UserSettings, name, fallback);
            return value is int ? (int)value : fallback;
        }

        private static void SetNumber(string name, int value)
        {
            Registry.SetValue(UserSettings, name, value, RegistryValueKind.DWord);
        }

        public static bool StartWithWindows
        {
            get
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && String.Equals(key.GetValue(AppName) as string, StartupCommand,
                        StringComparison.OrdinalIgnoreCase);
            }
            set
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(AppName, StartupCommand);
                    else key.DeleteValue(AppName, false);
                }
            }
        }

        private static string StartupCommand
        {
            get { return "\"" + Application.ExecutablePath + "\" --tray"; }
        }

        public static string NextPath()
        {
            string first = Path.Combine(Cache, "sky-a.png");
            string current = WithDesktop(shell => shell.GetWallpaper(null));
            return String.Equals(current, first, StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(Cache, "sky-b.png") : first;
        }

        public static void Render(string path, int minute, Size display)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            double scale = Math.Min(1, 2560.0 / Math.Max(display.Width, display.Height));
            int width = Math.Max(1, (int)Math.Round(display.Width * scale));
            int height = Math.Max(1, (int)Math.Round(display.Height * scale));
            using (Bitmap bitmap = Sky.Render(width, height, minute))
                bitmap.Save(path, ImageFormat.Png);
        }

        public static void Apply(string path)
        {
            WithDesktop(shell =>
            {
                shell.SetWallpaper(null, path);
                if (shell.GetPosition() != WallpaperPosition.Fill)
                    shell.SetPosition(WallpaperPosition.Fill);
                return true;
            });
        }

        private static T WithDesktop<T>(Func<IDesktopWallpaper, T> action)
        {
            var type = Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), true);
            var shell = (IDesktopWallpaper)Activator.CreateInstance(type);
            try { return action(shell); }
            finally { Marshal.ReleaseComObject(shell); }
        }

        private enum WallpaperPosition { Fill = 4 }

        [ComImport]
        [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor,
                [MarshalAs(UnmanagedType.LPWStr)] string path);
            [return: MarshalAs(UnmanagedType.LPWStr)]
            string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
            [return: MarshalAs(UnmanagedType.LPWStr)]
            string GetMonitorDevicePathAt(uint index);
            uint GetMonitorDevicePathCount();
            Rectangle GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
            void SetBackgroundColor(uint color);
            uint GetBackgroundColor();
            void SetPosition(WallpaperPosition position);
            WallpaperPosition GetPosition();
        }
    }
}
