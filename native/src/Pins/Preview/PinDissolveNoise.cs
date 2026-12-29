using System;
using System.Windows;

namespace DshScreenKit
{
    // A stationary field per image. Sample it once at release-map creation,
    // never during playback, so skipping a frame cannot change the contours.
    internal sealed class PinDissolveNoise
    {
        private readonly uint _seed;
        private readonly double _cos, _sin, _left, _top;
        private readonly double _centerX, _centerY, _anchorX, _anchorY, _frequency;
        private readonly bool _transform;

        internal PinDissolveNoise(Rect bounds, double pixelsPerDip, Random random, HelperConfig cfg)
        {
            _seed = (uint)random.Next();
            double angle = random.NextDouble() * 2 * Math.PI;
            // Isotropic features: larger on a big pin, still numerous on a
            // thumbnail. Cap their size so a very long pin keeps local detail.
            double span = Math.Min(bounds.Width, bounds.Height);
            double size = Math.Max(28 * pixelsPerDip, Math.Min(148 * pixelsPerDip, 20 * pixelsPerDip + .115 * span));
            _cos = Math.Cos(angle) / size;
            _sin = Math.Sin(angle) / size;
            _left = bounds.Left;
            _top = bounds.Top;
            // Move the pattern's centre by a fraction of this tile, in screen
            // axes. Zoom keeps that point fixed even with a rotated noise grid.
            _centerX = bounds.Width / 2;
            _centerY = bounds.Height / 2;
            _anchorX = _centerX + bounds.Width * cfg.PinDissolveOffsetX / 100;
            _anchorY = _centerY + bounds.Height * cfg.PinDissolveOffsetY / 100;
            _frequency = 100.0 / cfg.PinDissolveTearScale;
            _transform = cfg.PinDissolvePattern != "together" &&
                (_frequency != 1 || cfg.PinDissolveOffsetX != 0 || cfg.PinDissolveOffsetY != 0);
        }

        // Hash integer coordinates directly instead of repeating a small
        // texture. Keep the same 32-bit arithmetic in the settings preview.
        private static double Corner(uint n)
        {
            unchecked
            {
                n = (n ^ (n >> 16)) * 0x7feb352dU;
                n = (n ^ (n >> 15)) * 0x846ca68bU;
                return (n >> 8) * (2.0 / 16777216) - 1;
            }
        }

        private double Noise(double x, double y, uint layer)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            x -= i;
            y -= j;
            x *= x * (3 - 2 * x);
            y *= y * (3 - 2 * y);
            const uint dx = 0x9e3779b1U, dy = 0x85ebca77U;
            unchecked
            {
                uint h = _seed + layer * 0xc2b2ae3dU + (uint)i * dx + (uint)j * dy;
                double a = Corner(h), b = Corner(h + dy);
                a += (Corner(h + dx) - a) * x;
                b += (Corner(h + dy + dx) - b) * x;
                return a + (b - a) * y;
            }
        }

        private void Warp(double u, double v, out double wx, out double wy, out double fine)
        {
            wx = Noise(.89 * u, .89 * v, 0);
            wy = Noise(.81 * u + .57 * v, .81 * v - .57 * u, 1);
            fine = Noise(4.27 * u + 3.81 * v, 4.27 * v - 3.81 * u, 4);
        }

        internal double Sample(double x, double y, out double fx, out double fy, out double curl)
        {
            x -= _left;
            y -= _top;
            double u = x * _cos - y * _sin, v = x * _sin + y * _cos;
            double wx, wy, fine;
            Warp(u, v, out wx, out wy, out fine);
            fx = 2 * wx / (1 + Math.Abs(wx));
            fy = 2 * wy / (1 + Math.Abs(wy));
            curl = 2 * fine / (1 + Math.Abs(fine));
            // Only the release contour moves. Keep the original air flow and
            // share all three samples on the default path.
            if (_transform)
            {
                x = _centerX + (x - _anchorX) * _frequency;
                y = _centerY + (y - _anchorY) * _frequency;
                u = x * _cos - y * _sin;
                v = x * _sin + y * _cos;
                Warp(u, v, out wx, out wy, out fine);
            }
            double p = u + .48 * wx, q = v + .48 * wy;
            double broad = Noise(p, q, 2);
            double middle = Noise(1.91 * p - 1.18 * q, 1.18 * p + 1.91 * q, 3);
            double detail = Noise(13.7 * u - 5.2 * v, 5.2 * u + 13.7 * v, 5);
            return .60 * broad + .40 * middle + .23 * fine + .12 * detail;
        }
    }
}
