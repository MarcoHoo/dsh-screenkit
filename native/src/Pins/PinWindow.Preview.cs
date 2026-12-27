using System;
using System.Windows;
using System.Windows.Media;

namespace DshScreenKit
{
    internal sealed partial class PinWindow
    {
        private PinPreviewTransition _opening;
        private TimeSpan _openingStart;
        private RectangleGeometry _openingClip;

        internal void ShowPin(PinPreviewTransition transition)
        {
            if (transition == null) { Show(); return; }
            _opening = transition;
            _openingStart = TimeSpan.MinValue;
            _image.Effect = null;
            _openingClip = new RectangleGeometry();
            _image.Clip = _openingClip;
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
            ReserveViewport();
            Show();
            if (_opening != null && IsVisible) CompositionTarget.Rendering += OnOpeningFrame;
        }

        // A single layered HWND contains both endpoints. During the animation
        // only visual transforms change. The logical image stays at 100%.
        private void PrepareOpeningViewport()
        {
            var union = Rect.Union(_opening.From, _opening.To);
            _viewportLeft = (int)Math.Floor(union.Left);
            _viewportTop = (int)Math.Floor(union.Top);
            _viewportWidth = Math.Max(_viewportWidth, (int)Math.Ceiling(union.Right) - _viewportLeft);
            _viewportHeight = Math.Max(_viewportHeight, (int)Math.Ceiling(union.Bottom) - _viewportTop);
            _openingClip.Rect = new Rect(0, 0, _widthPx / _dpiScale, _heightPx / _dpiScale);
            ApplyOpening(0);
        }

        private void OnOpeningFrame(object sender, EventArgs e)
        {
            if (_opening == null) return;
            TimeSpan frame = ((RenderingEventArgs)e).RenderingTime;
            if (_openingStart == TimeSpan.MinValue)
            {
                // Keep the thumbnail under the pin through its first render.
                _openingStart = frame;
                return;
            }
            double t = (frame - _openingStart).TotalMilliseconds / _opening.DurationMs;
            if (t <= 0) return;
            if (t >= 1) { FinishOpening(); return; }
            ApplyOpening(t);
            _opening.FadeGallery(t);
        }

        private void ApplyOpening(double t)
        {
            var r = _opening.At(t);
            _edgeOffset.X = (r.Left - _viewportLeft) / _dpiScale;
            _edgeOffset.Y = (r.Top - _viewportTop) / _dpiScale;
            _imageScale.ScaleX = r.Width / _widthPx;
            _imageScale.ScaleY = r.Height / _heightPx;
            double radius = _opening.Radius * (1 - t) * (1 - t) / _dpiScale;
            _openingClip.RadiusX = radius / _imageScale.ScaleX;
            _openingClip.RadiusY = radius / _imageScale.ScaleY;
            _image.Opacity = 1 - (1 - _opening.Opacity) * Math.Max(0, 1 - 3 * t);
            _border.Opacity = _scaleBadge.Opacity = Math.Max(0, (t - 0.62) / 0.38);
        }

        private void FinishOpening()
        {
            if (_opening == null) return;
            CompositionTarget.Rendering -= OnOpeningFrame;
            var transition = _opening;
            _opening = null;
            _image.Clip = _openingClip = null;
            _image.Opacity = _border.Opacity = _scaleBadge.Opacity = 1;
            _edgeOffset.X = _edgeOffset.Y = 0;
            _imageScale.ScaleX = _imageScale.ScaleY = 1;
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            _image.Effect = _shadow;
            transition.FadeGallery(1);
            if (!IsVisible || _hwnd == IntPtr.Zero) return;
            if (_viewportLeft != _leftPx || _viewportTop != _topPx) ReserveViewport();
            if (_selected) BeginPinFlash();
        }
    }
}
