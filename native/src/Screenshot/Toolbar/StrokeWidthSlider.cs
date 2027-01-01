using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    // Keep the style panel mounted during a drag. Committing once on release
    // also gives a selected mosaic or blur a single undo step.
    internal sealed class StrokeWidthSlider : Slider
    {
        private const double TrackWidth = 100, Inset = 11, Radius = 7;
        private readonly Action<int> _commit;
        private readonly Pen _rim;
        private bool _tracking;
        private double _offset, _start;

        public StrokeWidthSlider(string label, int value, Brush accent, Action<int> commit)
        {
            OverridesDefaultStyle = true;
            Focusable = false;
            Cursor = Cursors.Hand;
            Width = TrackWidth + 2 * Inset;
            Height = 31;
            Minimum = SettingDefaults.MinScreenshotStrokeWidth;
            Maximum = SettingDefaults.MaxScreenshotStrokeWidth;
            SmallChange = TickFrequency = 1;
            IsSnapToTickEnabled = true;
            Value = value;
            Foreground = accent;
            _rim = new Pen(accent, 1.5);
            _rim.Freeze();
            AutomationProperties.SetName(this, label);
            _commit = commit;
        }

        private double Span { get { return Math.Max(1, ActualWidth - 2 * Inset); } }
        private double Center { get { return Inset + Span * (Value - Minimum) / (Maximum - Minimum); } }

        protected override void OnRender(DrawingContext dc)
        {
            double y = ActualHeight / 2, x = Center;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            dc.DrawRoundedRectangle(Brushes.Silver, null, new Rect(Inset, y - 1.5, Span, 3), 1.5, 1.5);
            dc.DrawRoundedRectangle(Foreground, null, new Rect(Inset, y - 1.5, x - Inset, 3), 1.5, 1.5);
            dc.DrawEllipse(Brushes.White, _rim, new Point(x, y), Radius, Radius);
        }

        protected override void OnValueChanged(double oldValue, double newValue)
        {
            base.OnValueChanged(oldValue, newValue);
            InvalidateVisual();
            if (!_tracking && _commit != null) _commit((int)Math.Round(newValue));
        }

        internal void Press(double x)
        {
            _tracking = true;
            _start = Value;
            // Grabbing the edge of the thumb should not change the width.
            _offset = Math.Abs(x - Center) <= Radius ? x - Center : 0;
            DragTo(x);
        }

        internal void DragTo(double x)
        {
            if (!_tracking) return;
            double fraction = Math.Max(0, Math.Min(1, (x - _offset - Inset) / Span));
            Value = Math.Round(Minimum + fraction * (Maximum - Minimum), MidpointRounding.AwayFromZero);
        }

        internal void Release(double x)
        {
            if (!_tracking) return;
            DragTo(x);
            _tracking = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (Value != _start) _commit((int)Value);
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (CaptureMouse()) Press(e.GetPosition(this).X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_tracking) return;
            e.Handled = true;
            DragTo(e.GetPosition(this).X);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            Release(e.GetPosition(this).X);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_tracking) { Value = _start; _tracking = false; }
            base.OnLostMouseCapture(e);
        }
    }
}
