using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace DshScreenKit
{
    // All geometry is in physical screen pixels, independent of the two
    // windows' DPI, transparent margins and reserved zoom space.
    internal sealed class PinPreviewTransition
    {
        internal readonly Rect From, To;
        internal readonly double Radius, Opacity, DurationMs;
        private readonly double _ratio;
        private readonly IEasingFunction _easing;
        private Action<double> _gallery;

        internal PinPreviewTransition(Rect from, Rect to, double radius, double opacity, Action<double> gallery,
            PinPreviewTiming timing = null)
        {
            From = from;
            To = to;
            Radius = radius;
            Opacity = opacity;
            _gallery = gallery;
            timing = timing ?? PinPreviewTiming.Default;
            _easing = timing.Expand;
            _ratio = to.Width / from.Width;
            DurationMs = timing.ExpandMs ?? (190 + Math.Min(90, 40 * Math.Log(Math.Max(1, _ratio), 2)));
        }

        internal Rect At(double t)
        {
            if (t <= 0) return From;
            if (t >= 1) return To;
            // Ease in log scale so even a tall capture grows gradually. Use
            // the same fraction on all edges, including when near a corner.
            double u = _easing.Ease(t);
            double k = Math.Abs(_ratio - 1) < 0.0001 ? u : (Math.Pow(_ratio, u) - 1) / (_ratio - 1);
            return new Rect(From.X + (To.X - From.X) * k, From.Y + (To.Y - From.Y) * k,
                From.Width + (To.Width - From.Width) * k, From.Height + (To.Height - From.Height) * k);
        }

        internal void FadeGallery(double t)
        {
            if (_gallery == null) return;
            _gallery(Math.Pow(Math.Max(0, 1 - t / 0.55), 2));
            if (t >= 0.55) _gallery = null;
        }
    }
}
