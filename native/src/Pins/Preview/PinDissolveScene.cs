using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    // Geometry starts in physical pixels relative to the preview or pin.
    // The caller limits drift to the gallery work area or the virtual desktop.
    internal sealed class PinDissolveScene
    {
        internal const int PixelBudget = 1400000;
        internal readonly Native.RECT Bounds;
        internal readonly int Width, Height, Selected;
        internal readonly bool Pinning;
        internal readonly double DpiScale, PixelsPerDip;
        internal readonly PinPreviewTile[] Tiles;
        internal readonly Int32Rect Source;
        private DrawingGroup _drawing;
        private readonly Matrix _toBuffer;

        internal PinDissolveScene(DrawingGroup drawing, PinPreviewTile[] tiles, int selected, bool pinning,
            double dpi, Native.RECT strip, Native.RECT work, int distance)
        {
            _drawing = drawing;
            Tiles = tiles;
            Selected = selected;
            Pinning = pinning;
            DpiScale = dpi;
            var extent = drawing.Bounds;
            extent.Offset(strip.Left, strip.Top);
            int pad = (int)Math.Ceiling((distance * 1.25 + 8) * dpi);
            Bounds = new Native.RECT {
                Left = Math.Max(work.Left, (int)Math.Floor(extent.Left) - pad),
                Top = Math.Max(work.Top, (int)Math.Floor(extent.Top) - pad),
                Right = Math.Min(work.Right, (int)Math.Ceiling(extent.Right) + pad),
                Bottom = Math.Min(work.Bottom, (int)Math.Ceiling(extent.Bottom) + pad)
            };

            double resolution = Math.Min(1, Math.Sqrt(PixelBudget / ((double)Bounds.Width * Bounds.Height)));
            Width = Math.Max(1, (int)(Bounds.Width * resolution));
            Height = Math.Max(1, (int)(Bounds.Height * resolution));
            double sx = (double)Width / Bounds.Width, sy = (double)Height / Bounds.Height;
            PixelsPerDip = dpi * resolution;
            _toBuffer = new Matrix(sx, 0, 0, sy, (strip.Left - Bounds.Left) * sx, (strip.Top - Bounds.Top) * sy);
            for (int i = 0; i < tiles.Length; i++) tiles[i].Bounds.Transform(_toBuffer);
            var r = Rect.Transform(drawing.Bounds, _toBuffer);
            int x = Math.Max(0, (int)Math.Floor(r.Left)), y = Math.Max(0, (int)Math.Floor(r.Top));
            Source = new Int32Rect(x, y, Math.Min(Width, (int)Math.Ceiling(r.Right)) - x,
                Math.Min(Height, (int)Math.Ceiling(r.Bottom)) - y);
        }

        // Only rasterize the source once. The original, including alpha, stays
        // in the static part of the frame until the wave reaches each patch.
        internal int[] Rasterize()
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var transform = _toBuffer;
                transform.Translate(-Source.X, -Source.Y);
                dc.PushTransform(new MatrixTransform(transform));
                dc.DrawDrawing(_drawing);
            }
            var bitmap = new RenderTargetBitmap(Source.Width, Source.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            _drawing = null; // Detach any live pin visuals before the worker starts.
            var pixels = new int[Width * Height];
            bitmap.CopyPixels(pixels, Width * 4, Source.Y * Width + Source.X);
            return pixels;
        }
    }
}
