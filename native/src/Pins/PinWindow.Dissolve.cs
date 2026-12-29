using System;
using System.Windows;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace DshScreenKit
{
    internal sealed partial class PinWindow
    {
        // Capture the current pin before WPF detaches its visual tree. The HWND
        // also has spare room for zoom, which must not affect the release wave.
        internal PinDissolveScene CaptureDissolve(int distance)
        {
            if (_hwnd == IntPtr.Zero || !IsVisible || Opacity <= 0) return null;
            UpdateLayout();
            var window = Native.GetWindowRectSafe(_hwnd);
            if (window.Width <= 0 || window.Height <= 0) return null;
            double x = _edgeOffset.X * _dpiScale, y = _edgeOffset.Y * _dpiScale;
            var image = new Rect(x + ShadowPadPx, y + ShadowPadPx,
                _layoutWidth * _imageScale.ScaleX, _layoutHeight * _imageScale.ScaleY);
            // Don't allocate a cross-monitor layered window for particles
            // drifting over the edge of a pin confined to a single display.
            Rect displays = Rect.Empty;
            foreach (var monitor in Screen.AllScreens)
            {
                var b = monitor.Bounds;
                var area = new Rect(b.Left - window.Left, b.Top - window.Top, b.Width, b.Height);
                var overlap = Rect.Intersect(image, area);
                if (overlap.Width > 0 && overlap.Height > 0) displays.Union(area);
            }
            if (displays.IsEmpty) return null;
            var screen = new Native.RECT {
                Left = window.Left + (int)displays.Left, Top = window.Top + (int)displays.Top,
                Right = window.Left + (int)displays.Right, Bottom = window.Top + (int)displays.Bottom
            };
            var visible = displays;
            visible.Intersect(new Rect(0, 0, window.Width, window.Height));
            if (!visible.IntersectsWith(image)) return null;

            // Avoid a full-resolution shadow pass when the pin already
            // exceeds the particle buffer. The image, outline and scale badge
            // still come from the pin, even after its file has been recycled.
            if (image.Width * image.Height > PinDissolveScene.PixelBudget)
                _image.Effect = null;
            var surface = image;
            surface.Inflate(ShadowPadPx, ShadowPadPx);
            surface.Intersect(visible);
            var brush = new VisualBrush(_root) {
                AutoLayoutContent = false, Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.Absolute,
                // VisualBrush already includes the root's opening/zoom offset.
                Viewbox = new Rect(surface.Left / _dpiScale, surface.Top / _dpiScale,
                    surface.Width / _dpiScale, surface.Height / _dpiScale),
                Opacity = Opacity
            };
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open()) dc.DrawRectangle(brush, null, surface);
            var tiles = new[] { new PinPreviewTile { Bounds = image, Opacity = 1, Focus = 1 } };
            return new PinDissolveScene(drawing, tiles, 0, false, _dpiScale, window, screen, distance);
        }
    }
}
