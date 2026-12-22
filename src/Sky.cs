using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GradientWallpaper
{
    internal static class Sky
    {
        private static readonly int[] Times = { 0, 255, 360, 450, 600, 810, 1020, 1140, 1245, 1440 };
        private static readonly int[,] Palettes =
        {
            // Upper sky, horizon, glow, and foreground.
            { 0x0C122C, 0x342957, 0x533E79, 0x151A3D },
            { 0x181D43, 0x574674, 0x8E597C, 0x262A54 },
            { 0x3F4B85, 0xC17298, 0xFFBB87, 0x584780 },
            { 0x436EA3, 0xB29BC7, 0xFFC8A3, 0x546B9C },
            { 0x225C9A, 0x78BCD0, 0xD0EBD3, 0x2D788E },
            { 0x22569A, 0x75B4D1, 0xC8DEE6, 0x395D9F },
            { 0x474C90, 0xB472A0, 0xFFD09D, 0x5B467E },
            { 0x322653, 0xAA527C, 0xFFA377, 0x4C2E66 },
            { 0x192043, 0x594175, 0x935778, 0x2E2759 },
            { 0x0C122C, 0x342957, 0x533E79, 0x151A3D }
        };

        private static readonly int[,] Dither =
        {
            { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 }
        };

        public static int Minute(DateTime time)
        {
            return time.Hour * 60 + time.Minute;
        }

        public static string Clock(int minute)
        {
            return String.Format("{0:00}:{1:00}", minute / 60, minute % 60);
        }

        public static TextKey Phase(int minute)
        {
            if (minute < 300 || minute >= 1260) return TextKey.Night;
            if (minute < 450) return TextKey.Dawn;
            if (minute < 600) return TextKey.Morning;
            if (minute < 1020) return TextKey.Day;
            if (minute < 1110) return TextKey.Evening;
            return TextKey.Sunset;
        }

        private static double Smooth(double value)
        {
            value = Math.Max(0, Math.Min(1, value));
            return value * value * (3 - 2 * value);
        }

        private static double[,] Palette(double minute)
        {
            minute = (minute % 1440 + 1440) % 1440;
            int start = 0;
            while (minute >= Times[start + 1]) start++;
            double t = Smooth((minute - Times[start]) / (Times[start + 1] - Times[start]));
            var result = new double[4, 3];
            for (int tone = 0; tone < 4; tone++)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    int shift = 8 * channel;
                    int from = (Palettes[start, tone] >> shift) & 255;
                    int to = (Palettes[start + 1, tone] >> shift) & 255;
                    result[tone, channel] = from + (to - from) * t;
                }
            }
            return result;
        }

        public static Color TimelineColor(int minute)
        {
            double[,] palette = Palette(minute);
            return Color.FromArgb((int)palette[1, 2], (int)palette[1, 1], (int)palette[1, 0]);
        }

        public static Bitmap Render(int width, int height, double minute)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            try
            {
                Paint(bitmap, minute, 0);
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        public static void Paint(Bitmap bitmap, double minute, double motion)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            var pixels = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            try { PaintPixels(pixels, width, height, minute, motion, bitmap.PixelFormat == PixelFormat.Format32bppArgb); }
            finally { bitmap.UnlockBits(pixels); }
        }

        private static unsafe void PaintPixels(BitmapData pixels, int width, int height, double minute, double motion,
            bool opaqueAlpha)
        {
            double[,] palette = Palette(minute);
            double drift = Math.Sin(motion);
            double secondWave = Math.Sin(2 * motion);
            double turn = 1 - Math.Cos(motion);
            double position = 0.62 + 0.24 * Math.Sin((minute - 600) * 2 * Math.PI / 1440)
                + 0.16 * drift - 0.04 * turn;
            double spread = 1 + 0.34 * secondWave + 0.12 * drift;
            double depth = 1 + 0.29 * drift - 0.13 * secondWave;
            var horizon = new double[width];
            var light = new double[width];
            var glowOffset = new double[width];
            var glowDepth = new double[width];
            for (int x = 0; x < width; x++)
            {
                double u = x / (double)Math.Max(1, width - 1);
                horizon[x] = 0.65 - 0.17 * Math.Sin(u * Math.PI * 1.55 - 0.35 - drift * 0.65) - 0.10 * u;
                double offset = u - position;
                double widthScale = spread * (1 + 0.30 * secondWave * offset);
                light[x] = offset * offset * 2.65 / (widthScale * widthScale);
                glowOffset[x] = -0.05 * secondWave +
                    0.16 * drift * offset + 0.07 * turn * Math.Sin(offset * Math.PI * 2);
                double thickness = depth * (1 + 0.26 * secondWave * Math.Cos(offset * Math.PI * 2));
                glowDepth[x] = 9 / (thickness * thickness);
            }

            for (int y = 0; y < height; y++)
            {
                byte* row = (byte*)pixels.Scan0 + y * pixels.Stride;
                double v = y / (double)Math.Max(1, height - 1);
                for (int x = 0; x < width; x++)
                {
                    double distance = v - horizon[x];
                    double glowDistance = distance + 0.04 - glowOffset[x];
                    double skyMix = Smooth((distance + 0.51) / 0.61);
                    double glowMix = 0.83 * Smooth(1 - light[x] - glowDistance * glowDistance * glowDepth[x]);
                    double foreground = Smooth((distance - 0.06) / 0.48);
                    double b = (1 - foreground) * (1 - glowMix);
                    double top = b * (1 - skyMix);
                    double middle = b * skyMix;
                    double glow = (1 - foreground) * glowMix;
                    double noise = (Dither[y & 3, x & 3] + 0.5) / 16.0;
                    for (int c = 0; c < 3; c++)
                        *row++ = (byte)(top * palette[0, c] + middle * palette[1, c] +
                            glow * palette[2, c] + foreground * palette[3, c] + noise);
                    if (opaqueAlpha) *row++ = 255;
                }
            }
        }
    }
}
