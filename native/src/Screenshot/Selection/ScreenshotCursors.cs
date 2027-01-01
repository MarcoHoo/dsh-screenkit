using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32.SafeHandles;

namespace DshScreenKit
{
    // Windows composites a monochrome cursor against the actual pixels under
    // each part of it, including ink, the selection mask and the text editor.
    // No screen readback or WPF layout is needed on mouse move.
    internal sealed class ScreenshotCursors : IDisposable
    {
        private readonly Cursor[] _brushes = new Cursor[SettingDefaults.MaxScreenshotStrokeWidth + 1];
        private Cursor _cross, _text;
        public Cursor Cross { get { return _cross ?? (_cross = Create(0, false)); } }
        public Cursor Text { get { return _text ?? (_text = Create(0, true)); } }

        public Cursor Brush(int diameter)
        {
            return _brushes[diameter] ?? (_brushes[diameter] = Create(diameter, false));
        }

        public bool IsBrush(Cursor cursor)
        {
            return cursor != null && Array.IndexOf(_brushes, cursor) > 0;
        }

        private sealed class CursorHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public CursorHandle() : base(true) { }
            protected override bool ReleaseHandle() { return DestroyCursor(handle); }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern CursorHandle CreateCursor(IntPtr instance, int hotX, int hotY,
            int width, int height, byte[] andMask, byte[] xorMask);
        [DllImport("user32.dll")]
        private static extern bool DestroyCursor(IntPtr cursor);

        internal static int MaskSize(int systemSize, int diameter)
        {
            // Leave a transparent pixel around a large brush. Each mask row
            // occupies whole 16-bit words, independent of the display DPI.
            int brushSize = ((diameter + 2 + 15) / 16) * 16;
            return Math.Max(brushSize, Math.Max(32, systemSize));
        }

        private static Cursor Create(int diameter, bool text)
        {
            const int SM_CXCURSOR = 13;
            int size = MaskSize(Native.GetSystemMetrics(SM_CXCURSOR), diameter);
            byte[] andMask, xorMask;
            BuildMasks(size, diameter, text, out andMask, out xorMask);
            CursorHandle handle = CreateCursor(IntPtr.Zero, size / 2, size / 2, size, size, andMask, xorMask);
            if (!handle.IsInvalid) return CursorInteropHelper.Create(handle);
            Log.Warn("screenshot: cursor unavailable, error=" + Marshal.GetLastWin32Error());
            handle.Dispose();
            return text ? Cursors.IBeam : Cursors.Cross;
        }

        internal static void BuildMasks(int size, int diameter, bool text, out byte[] andMask, out byte[] xorMask)
        {
            int center = size / 2;
            int stride = ((size + 15) / 16) * 2; // WORD-aligned, high bit first
            andMask = new byte[stride * size];
            xorMask = new byte[stride * size];
            int arm = (int)Math.Round(size * 0.31);
            int cap = text ? arm / 2 : arm, bar = text ? arm : 0;
            // Center a 3 px crosshair or 1 px I-beam on the same hotspot.
            int halfWidth = text ? 0 : 1;
            double offset = diameter % 2 == 0 ? 0.5 : 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Math.Abs(x - center), dy = Math.Abs(y - center);
                bool invert, outline;
                if (diameter > 0)
                {
                    // Align even diameters to a pixel boundary, odd ones to a
                    // pixel center. The outside of the ring is the stroke edge.
                    double u = x - center + offset, v = y - center + offset;
                    double depth = diameter * 0.5 - Math.Sqrt(u * u + v * v);
                    invert = depth >= 0 && depth < 1;
                    outline = depth >= 1 && depth < 2 && diameter >= 5;
                    // Keep very fine tips locatable without enlarging the dab.
                    if (diameter <= 4 && Math.Max(dx, dy) >= 5 && Math.Max(dx, dy) <= 8)
                    {
                        invert = Math.Min(dx, dy) == 0;
                        outline = Math.Min(dx, dy) == 1;
                    }
                }
                else
                {
                    int distanceToBar = Math.Abs(dy - bar);
                    invert = (dx <= halfWidth && dy <= arm) || (distanceToBar <= halfWidth && dx <= cap);
                    outline = (dx <= halfWidth + 1 && dy <= arm + 1) ||
                        (distanceToBar <= halfWidth + 1 && dx <= cap + 1);
                }
                // AND/XOR = 11 inverts, 10 passes through, 00 stays black
                // so that even mid-gray (its own near-inverse) has an edge.
                int index = y * stride + x / 8;
                byte bit = (byte)(0x80 >> (x % 8));
                if (invert || !outline) andMask[index] |= bit;
                if (invert) xorMask[index] |= bit;
            }
        }

        public void Dispose()
        {
            if (_cross != null && _cross != Cursors.Cross) _cross.Dispose();
            if (_text != null && _text != Cursors.IBeam) _text.Dispose();
            foreach (Cursor cursor in _brushes)
                if (cursor != null && cursor != Cursors.Cross) cursor.Dispose();
        }
    }
}
