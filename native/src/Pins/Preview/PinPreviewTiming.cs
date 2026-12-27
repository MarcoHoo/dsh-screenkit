using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media.Animation;

namespace DshScreenKit
{
    internal sealed class PinPreviewTiming
    {
        private static readonly Regex Coordinate = new Regex(@"\A(?:0(?:\.[0-9]{1,6})?|1(?:\.0{1,6})?)\z");
        internal static readonly PinPreviewTiming Default = Parse(SettingDefaults.DefaultPinPreviewCurves);
        internal readonly IEasingFunction Press, Expand;
        internal readonly int PressMs;
        internal readonly int? ExpandMs;

        private PinPreviewTiming(Cubic press, Cubic expand, int pressMs, int? expandMs)
        {
            Press = press;
            Expand = expand;
            PressMs = pressMs;
            ExpandMs = expandMs;
        }

        internal static PinPreviewTiming Parse(string value,
            int pressMs = SettingDefaults.DefaultPinPreviewPressMs,
            int expandMs = SettingDefaults.DefaultPinPreviewExpandMs,
            bool autoExpand = SettingDefaults.DefaultPinPreviewExpandAuto)
        {
            if (value == null || value.Length > 71) return null;
            var phases = value.Trim().Split('|');
            if (phases.Length != 2) return null;
            var press = ReadCurve(phases[0]);
            var expand = ReadCurve(phases[1]);
            return press == null || expand == null ? null :
                new PinPreviewTiming(press, expand, pressMs, autoExpand ? (int?)null : expandMs);
        }

        private static Cubic ReadCurve(string phase)
        {
            var coords = phase.Split(',');
            if (coords.Length != 4) return null;
            var points = new double[4];
            for (int i = 0; i < coords.Length; i++)
            {
                if (!Coordinate.IsMatch(coords[i])) return null;
                points[i] = double.Parse(coords[i], CultureInfo.InvariantCulture);
            }
            return new Cubic(points);
        }

        // Match config/preview-curves.js even when the two handles coincide.
        private sealed class Cubic : IEasingFunction
        {
            private readonly double[] _points;
            internal Cubic(double[] points) { _points = points; }

            private static double Sample(double t, double a, double b)
            {
                double s = 1 - t;
                return t * (3 * s * (s * a + t * b) + t * t);
            }

            public double Ease(double normalizedTime)
            {
                if (normalizedTime <= 0) return 0;
                if (normalizedTime >= 1) return 1;
                double low = 0, high = 1;
                for (int i = 0; i < 24; i++)
                {
                    double t = (low + high) / 2;
                    if (Sample(t, _points[0], _points[2]) < normalizedTime) low = t;
                    else high = t;
                }
                return Sample((low + high) / 2, _points[1], _points[3]);
            }
        }
    }
}
