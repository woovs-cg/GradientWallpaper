using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GradientWallpaper
{
    internal sealed class DesktopComposition : IDisposable
    {
        private const int Bgra8 = 87;
        private const int Premultiplied = 1;
        private static readonly Guid DxgiDeviceId = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
        private static readonly Guid CompositionDeviceId = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
        private static readonly Guid Direct2DContextId = new Guid("E8F7FE7A-191C-466D-AD95-975678BDA998");

        private readonly Size size;
        private IntPtr device, target, visual, surface, texture;
        private readonly SimpleCall commit;
        private readonly BeginSurfaceDraw beginDraw;
        private readonly SimpleCall endDraw;

        public DesktopComposition(IntPtr window, Size size)
        {
            this.size = size;
            try
            {
                device = CreateCompositionDevice();
                // Method indices include the three IUnknown methods at the start of each interface.
                commit = Method<SimpleCall>(device, 3);
                Check(Method<CreateTarget>(device, 6)(device, window, 1, out target));
                Check(Method<CreateObject>(device, 7)(device, out visual));
                Check(Method<CreateSurface>(device, 8)(device, size.Width, size.Height, Bgra8, Premultiplied, out surface));
                Check(Method<BindObject>(visual, 15)(visual, surface)); // IDCompositionVisual::SetContent
                Check(Method<BindObject>(target, 3)(target, visual)); // IDCompositionTarget::SetRoot
                beginDraw = Method<BeginSurfaceDraw>(surface, 3);
                endDraw = Method<SimpleCall>(surface, 4);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static IntPtr CreateCompositionDevice()
        {
            IntPtr d3d;
            const int BgraSupport = 0x20;
            const int D3d11SdkVersion = 7;
            int result = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, BgraSupport,
                IntPtr.Zero, 0, D3d11SdkVersion, out d3d, IntPtr.Zero, IntPtr.Zero);
            if (result < 0)
                Check(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, BgraSupport,
                    IntPtr.Zero, 0, D3d11SdkVersion, out d3d, IntPtr.Zero, IntPtr.Zero));

            IntPtr dxgi = IntPtr.Zero, d2d = IntPtr.Zero;
            try
            {
                Guid iid = DxgiDeviceId;
                Check(Marshal.QueryInterface(d3d, ref iid, out dxgi));
                Check(D2D1CreateDevice(dxgi, IntPtr.Zero, out d2d));
                iid = CompositionDeviceId;
                IntPtr composition;
                Check(DCompositionCreateDevice2(d2d, ref iid, out composition));
                return composition;
            }
            finally
            {
                Release(ref d2d);
                Release(ref dxgi);
                Release(ref d3d);
            }
        }

        public void Present(Bitmap frame)
        {
            Guid iid = Direct2DContextId;
            Point offset;
            IntPtr context;
            Check(beginDraw(surface, IntPtr.Zero, ref iid, out context, out offset));
            try
            {
                Method<SetDpi>(context, 51)(context, 96, 96); // ID2D1RenderTarget::SetDpi
                Upload(context, frame);
                var destination = new FloatRectangle
                {
                    Left = offset.X, Top = offset.Y, Right = offset.X + size.Width, Bottom = offset.Y + size.Height
                };
                Method<DrawBitmap>(context, 26)(context, texture, ref destination, 1, 1, IntPtr.Zero);
            }
            finally
            {
                Release(ref context);
                Check(endDraw(surface));
            }
            Check(commit(device));
        }

        private void Upload(IntPtr context, Bitmap frame)
        {
            var pixels = frame.LockBits(new Rectangle(Point.Empty, frame.Size), ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                if (texture == IntPtr.Zero)
                {
                    var properties = new BitmapProperties { Format = Bgra8, Alpha = Premultiplied, DpiX = 96, DpiY = 96 };
                    Check(Method<CreateBitmap>(context, 4)(context, frame.Size, pixels.Scan0, pixels.Stride,
                        ref properties, out texture));
                }
                else
                    Check(Method<CopyPixels>(texture, 10)(texture, IntPtr.Zero, pixels.Scan0, pixels.Stride));
            }
            finally { frame.UnlockBits(pixels); }
        }

        public void Dispose()
        {
            Release(ref texture);
            Release(ref surface);
            Release(ref visual);
            Release(ref target);
            Release(ref device);
        }

        private static void Release(ref IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return;
            Marshal.Release(pointer);
            pointer = IntPtr.Zero;
        }

        private static void Check(int result)
        {
            Marshal.ThrowExceptionForHR(result);
        }

        private static T Method<T>(IntPtr instance, int index) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), index * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapProperties
        {
            public int Format, Alpha;
            public float DpiX, DpiY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FloatRectangle
        {
            public float Left, Top, Right, Bottom;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SimpleCall(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateTarget(IntPtr self, IntPtr window, int topmost, out IntPtr target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateObject(IntPtr self, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateSurface(IntPtr self, int width, int height, int format, int alpha, out IntPtr surface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BindObject(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BeginSurfaceDraw(IntPtr self, IntPtr update, ref Guid iid, out IntPtr context, out Point offset);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void SetDpi(IntPtr self, float x, float y);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateBitmap(IntPtr self, Size size, IntPtr data, int pitch,
            ref BitmapProperties properties, out IntPtr bitmap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CopyPixels(IntPtr self, IntPtr rect, IntPtr data, int pitch);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DrawBitmap(IntPtr self, IntPtr bitmap, ref FloatRectangle destination, float opacity,
            int interpolation, IntPtr source);

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, int flags,
            IntPtr featureLevels, int levelCount, int sdkVersion, out IntPtr device, IntPtr featureLevel, IntPtr context);
        [DllImport("d2d1.dll")]
        private static extern int D2D1CreateDevice(IntPtr dxgiDevice, IntPtr properties, out IntPtr device);
        [DllImport("dcomp.dll")]
        private static extern int DCompositionCreateDevice2(IntPtr renderingDevice, ref Guid iid, out IntPtr device);
    }
}
