using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace WinToTV
{
    /// <summary>Copies one monitor into a top-down 32-bit bitmap, letterboxed to the output size.</summary>
    sealed class ScreenCapture : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size, Width, Height; public short Planes, BitCount;
            public int Compression, SizeImage, XPpm, YPpm, ClrUsed, ClrImportant, Color;
        }
        [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int IsIcon, HotX, HotY; public IntPtr Mask, Color; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo i);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out IconInfo i);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo i, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int rop);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr d, IntPtr s, IntPtr n);

        const int SrcCopy = 0x00CC0020;
        readonly Rectangle source, target;
        readonly IntPtr screen, memory, bitmap, previous, bits;
        public readonly int ByteCount;

        public ScreenCapture(Rectangle monitor, int width, int height)
        {
            source = monitor;
            double k = Math.Min((double)width / monitor.Width, (double)height / monitor.Height);
            int w = (int)Math.Round(monitor.Width * k), h = (int)Math.Round(monitor.Height * k);
            target = new Rectangle((width - w) / 2, (height - h) / 2, w, h);
            ByteCount = width * height * 4;
            BitmapInfo info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            screen = GetDC(IntPtr.Zero);
            memory = CreateCompatibleDC(screen);
            bitmap = CreateDIBSection(screen, ref info, 0, out bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) throw new InvalidOperationException("Windows could not create the capture buffer.");
            previous = SelectObject(memory, bitmap);
            SetStretchBltMode(memory, 3);
        }

        /// <summary>Keeps the last picture when Windows blocks capture, for example on the lock screen.</summary>
        public void Grab(IntPtr destination)
        {
            bool ok = target.Size == source.Size
                ? BitBlt(memory, target.X, target.Y, source.Width, source.Height, screen, source.X, source.Y, SrcCopy)
                : StretchBlt(memory, target.X, target.Y, target.Width, target.Height, screen, source.X, source.Y, source.Width, source.Height, SrcCopy);
            if (ok) DrawCursor();
            GdiFlush();
            Copy(destination, bits, (IntPtr)ByteCount);
        }

        void DrawCursor()
        {
            CursorInfo c = new CursorInfo();
            c.Size = Marshal.SizeOf(typeof(CursorInfo));
            if (!GetCursorInfo(ref c) || c.Flags != 1 || !source.Contains(c.X, c.Y)) return;
            IconInfo i;
            if (!GetIconInfo(c.Cursor, out i)) return;
            if (i.Mask != IntPtr.Zero) DeleteObject(i.Mask);
            if (i.Color != IntPtr.Zero) DeleteObject(i.Color);
            double k = (double)target.Width / source.Width;
            DrawIconEx(memory, target.X + (int)((c.X - source.X) * k) - i.HotX, target.Y + (int)((c.Y - source.Y) * k) - i.HotY,
                c.Cursor, 0, 0, 0, IntPtr.Zero, 3);
        }

        public void Dispose()
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
