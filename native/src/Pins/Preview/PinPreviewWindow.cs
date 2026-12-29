using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DshScreenKit
{
    // One layered window, one drawing surface. All input and painting share
    // the same viewport, including the gaps between moving images.
    internal sealed class PinPreviewWindow : Window
    {
        internal readonly Native.RECT BoundsPx;
        private readonly Surface _surface;
        private IntPtr _handle;
        private bool _watchDisplay, _transferring;
        private TaskCompletionSource<bool> _press;
        internal const double PressedScale = 0.955;
        internal PinPreviewTiming Timing = PinPreviewTiming.Default;
        internal Task PressFinished { get { return _press == null ? Task.CompletedTask : _press.Task; } }
        internal event Action<int> WheelInput;
        internal event Action DismissRequested;
        internal bool Transferring { get { return _transferring; } }
        internal double TransferOpacity { get; private set; }
        internal bool Presented { get; private set; }

        internal PinPreviewWindow(Native.RECT bounds, PinPreviewLayout layout, Func<int, ImageBrush> image)
        {
            BoundsPx = bounds;
            Title = "DSH · " + PinPreviewController.Caption;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = true;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Topmost = true;
            AllowsTransparency = true;
            // Zero-alpha pixels in a layered HWND pass wheel/clicks through
            // to the window below. Keep the strip interactive between tiles.
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.Left / layout.Scale;
            Top = bounds.Top / layout.Scale;
            Width = bounds.Width / layout.Scale;
            Height = bounds.Height / layout.Scale;
            Content = _surface = new Surface(layout, image);
            _surface.RenderTransformOrigin = new Point(layout.X / bounds.Width, layout.Y / bounds.Height);
            Deactivated += delegate {
                if (!_watchDisplay || _transferring) return;
                if (DismissRequested != null) DismissRequested();
                else Close();
            };
        }

        internal void ShowPreview()
        {
            _handle = new WindowInteropHelper(this).EnsureHandle();
            long style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE,
                new IntPtr((style | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW));
            // WPF can initially measure a window on the primary display's DPI.
            // Set physical bounds before painting and check after the DPI handoff.
            Position();
            Show();
            Position();
            Native.RECT actual = Native.GetWindowRectSafe(_handle);
            if (actual.Left != BoundsPx.Left || actual.Top != BoundsPx.Top ||
                actual.Width != BoundsPx.Width || actual.Height != BoundsPx.Height)
                throw new InvalidOperationException("Unable to place preview on the requested display");
            _watchDisplay = true;
            HwndSource.FromHwnd(_handle).AddHook(WindowProc);
            if (!Activate()) Native.SetForegroundWindow(_handle);
            Keyboard.Focus(this);
        }

        internal bool AcceptsWheel(Native.POINT point)
        {
            // The first wheel can arrive before the first click or mouse move.
            // The preview may be under the pointer without keyboard focus.
            return _watchDisplay && !_transferring && BoundsPx.Contains(point.X, point.Y) &&
                (Native.GetForegroundWindow() == _handle || Native.WindowFromPoint(point) == _handle);
        }

        private void Position()
        {
            if (!Native.SetWindowPos(_handle, new IntPtr(-1), BoundsPx.Left, BoundsPx.Top,
                BoundsPx.Width, BoundsPx.Height, Native.SWP_NOACTIVATE))
                throw new InvalidOperationException("Unable to position preview");
        }

        private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // WPF can still route a wheel event to the last pin under a
            // stationary pointer. Consume this HWND's message exactly once.
            if (msg == Native.WM_MOUSEWHEEL && !_transferring && WheelInput != null)
            {
                handled = true;
                WheelInput(unchecked((short)(wParam.ToInt64() >> 16)));
                return IntPtr.Zero;
            }
            const int DisplayChanged = 0x007e, DpiChanged = 0x02e0, SettingsChanged = 0x001a, SetWorkArea = 0x002f;
            if (_watchDisplay && (msg == DisplayChanged || msg == DpiChanged ||
                (msg == SettingsChanged && wParam.ToInt64() == SetWorkArea)))
                Dispatcher.BeginInvoke(new Action(delegate { if (_watchDisplay) Close(); }));
            return IntPtr.Zero;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            _watchDisplay = false;
            if (_press != null) _press.TrySetCanceled();
            base.OnClosing(e);
        }

        internal Point CursorPoint(MouseEventArgs e)
        {
            Point p = e.GetPosition(_surface);
            return new Point(p.X * BoundsPx.Width / Math.Max(1, _surface.ActualWidth),
                p.Y * BoundsPx.Height / Math.Max(1, _surface.ActualHeight));
        }

        // Mouse-down and Enter use the same clock. A short click completes
        // the press before expanding, and a held click stays depressed.
        internal void BeginPress()
        {
            if (_press != null || !Presented || !SystemParameters.ClientAreaAnimation) return;
            // An immediate Enter should still move inward even if the
            // gallery's entrance zoom has not reached its resting scale.
            var entrance = _surface.RenderTransform as ScaleTransform;
            if (entrance != null && entrance.ScaleX < 1)
                _surface.RenderTransform = new ScaleTransform(entrance.ScaleX, entrance.ScaleY);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _press = completion;
            var clock = PressClock(PressedScale, Timing.PressMs);
            clock.Completed += delegate { completion.TrySetResult(true); };
            _surface.SetPressClock(clock);
        }

        internal void CancelPress()
        {
            if (_press == null) return;
            _press.TrySetCanceled();
            _press = null;
            _surface.SetPressClock(PressClock(1, 85));
            var entrance = _surface.RenderTransform as ScaleTransform;
            if (entrance != null && entrance.ScaleX < 1) Grow(entrance.ScaleX, 85);
        }

        private AnimationClock PressClock(double scale, int milliseconds)
        {
            return new DoubleAnimation(_surface.PressTransform.ScaleX, scale, TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction = scale == PressedScale ? Timing.Press :
                    new QuadraticEase { EasingMode = EasingMode.EaseOut }
            }.CreateClock();
        }

        // Tiles are already in physical pixels. Apply the entrance zoom around
        // its actual pivot before translating to screen coordinates. Rounding
        // two corners independently would distort very narrow screenshots.
        private Matrix EntranceTransform()
        {
            var matrix = _surface.RenderTransform.Value;
            var origin = _surface.RenderTransformOrigin;
            var zoom = Matrix.Identity;
            zoom.ScaleAt(matrix.M11, matrix.M22, origin.X * BoundsPx.Width, origin.Y * BoundsPx.Height);
            return zoom;
        }

        internal PinDissolveScene CaptureDissolve(Native.RECT work, bool pin, int distance)
        {
            return Presented ? _surface.CaptureDissolve(work, EntranceTransform(), pin, distance) : null;
        }

        internal Rect BeginTransfer(Rect tile)
        {
            tile.Transform(_surface.PressTransform.Value);
            tile.Transform(EntranceTransform());
            tile.Offset(BoundsPx.Left, BoundsPx.Top);
            _transferring = true;
            _surface.RenderTransform = new MatrixTransform(_surface.RenderTransform.Value);
            TransferOpacity = _surface.Opacity;
            _surface.Opacity = TransferOpacity;
            _surface.BeginAnimation(OpacityProperty, null);
            // The pin now owns input, even while neighbouring images fade.
            long style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, new IntPtr(style | Native.WS_EX_TRANSPARENT));
            return tile;
        }

        internal void FadeGallery(double opacity)
        {
            _surface.RemoveSelection();
            _surface.Opacity = opacity * TransferOpacity;
        }

        private void Grow(double from, int milliseconds)
        {
            var scale = new ScaleTransform();
            _surface.RenderTransform = scale;
            var grow = new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }

        internal void Paint(int selected, int count, bool moving, string message, string time = null, bool hideInfo = false)
        {
            if (count > 0 && !Presented)
            {
                Presented = true;
                if (SystemParameters.ClientAreaAnimation)
                {
                    Grow(0.94, 175);
                    _surface.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(115)) {
                        FillBehavior = FillBehavior.Stop
                    });
                }
            }
            _surface.Update(selected, count, moving, message, BoundsPx, time, hideInfo);
        }

        internal sealed class Surface : FrameworkElement
        {
            private readonly PinPreviewLayout _layout;
            private readonly Func<int, ImageBrush> _image;
            private readonly Pen _edge, _focus;
            private readonly Pen[] _glow;
            private readonly Brush _panel = Brush(211, 22, 27, 36);
            private readonly Brush _placeholder = Brush(175, 45, 51, 62);
            private readonly Typeface _font = new Typeface(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            private FormattedText _text;
            private string _message, _time;
            private bool _hideInfo;
            private Rect _badge;
            private double _padX, _padY;
            private int _selected = -1, _count;
            private Native.RECT _bounds;
            private bool _moving;
            private bool _transferred;
            internal readonly ScaleTransform PressTransform = new ScaleTransform();

            internal void SetPressClock(AnimationClock clock)
            {
                PressTransform.ApplyAnimationClock(ScaleTransform.ScaleXProperty, clock);
                PressTransform.ApplyAnimationClock(ScaleTransform.ScaleYProperty, clock);
            }

            internal void RemoveSelection()
            {
                if (_transferred) return;
                _transferred = true;
                InvalidateVisual();
            }

            internal Surface(PinPreviewLayout layout, Func<int, ImageBrush> image)
            {
                _layout = layout;
                _image = image;
                ClipToBounds = true;
                _edge = Stroke(Brush(86, 255, 255, 255), 1);
                _focus = Stroke(Brush(249, 54, 139, 255), 2 * layout.Scale);
                _glow = new[] {
                    Stroke(Brush(12, 43, 140, 255), 18 * layout.Scale),
                    Stroke(Brush(23, 43, 140, 255), 11 * layout.Scale),
                    Stroke(Brush(50, 43, 140, 255), 6 * layout.Scale)
                };
                RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            }

            private static Brush Brush(byte a, byte r, byte g, byte b)
            {
                var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
                brush.Freeze();
                return brush;
            }

            private static Pen Stroke(Brush brush, double thickness)
            {
                var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                return pen;
            }

            internal void Update(int selected, int count, bool moving, string message, Native.RECT bounds, string time,
                bool hideInfo = false)
            {
                _bounds = bounds;
                if (_moving != moving)
                {
                    _moving = moving;
                    RenderOptions.SetBitmapScalingMode(this, moving ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
                }
                if (_selected != selected || _count != count || _message != message || _time != time || _hideInfo != hideInfo)
                {
                    _selected = selected;
                    _count = count;
                    _message = message;
                    _time = time;
                    _hideInfo = hideInfo;
                    _text = null;
                    if (message != null || !hideInfo)
                    {
                        string label = message ?? ((selected + 1) + " / " + count +
                            (time == null ? "" : "   ·   " + time));
                        _text = Format(label, message == null ? 12 : 14);
                        _padX = Math.Min(bounds.Width * 0.1, (message == null ? 7 : 13) * _layout.Scale);
                        _padY = (message == null ? 3 : 7) * _layout.Scale;
                        // An unusually narrow work area can be smaller than
                        // a full date. Fit the complete line without truncating it.
                        double available = Math.Max(1, bounds.Width - 2 * _padX - 2);
                        if (_text.Width > available)
                            _text.SetFontSize((message == null ? 12 : 14) * _layout.Scale * available / _text.Width);
                    }
                }
                _badge = Rect.Empty;
                if (_text != null)
                {
                    var size = new Size(Math.Ceiling(_text.Width + 2 * _padX), Math.Ceiling(_text.Height + 2 * _padY));
                    _badge = message == null ? _layout.PlaceBadge(selected, size) :
                        new Rect(Math.Max(0, Math.Min(bounds.Width - size.Width, _layout.X - size.Width / 2)),
                            Math.Max(0, Math.Min(bounds.Height - size.Height, _layout.Y - size.Height / 2)), size.Width, size.Height);
                }
                InvalidateVisual();
            }

            private FormattedText Format(string label, double size)
            {
                return new FormattedText(label, UiText.Culture, _message == null ? FlowDirection.LeftToRight : UiText.Direction,
                    _font, size * _layout.Scale, Brushes.White, 1);
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (_bounds.Width <= 0 || _bounds.Height <= 0) return;
                dc.PushTransform(new ScaleTransform(ActualWidth / _bounds.Width, ActualHeight / _bounds.Height));
                DrawGallery(dc, _transferred, null);
                dc.Pop();
            }

            // Reuse the actual drawing commands at the current scroll position.
            // Do not sample the desktop or re-read images from the history folder.
            internal PinDissolveScene CaptureDissolve(Native.RECT work, Matrix entrance, bool pin, int distance)
            {
                if (_message != null || _count == 0 || Opacity <= 0) return null;
                var tiles = new List<PinPreviewTile>(_layout.Count);
                var drawing = new DrawingGroup();
                using (var dc = drawing.Open())
                {
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, _bounds.Width, _bounds.Height)));
                    dc.PushOpacity(Opacity);
                    dc.PushTransform(new MatrixTransform(entrance));
                    DrawGallery(dc, pin, tiles);
                }
                if (tiles.Count == 0 || drawing.Bounds.IsEmpty) return null;
                for (int i = 0; i < tiles.Count; i++)
                {
                    var tile = tiles[i];
                    tile.Bounds.Transform(entrance);
                    tiles[i] = tile;
                }
                return new PinDissolveScene(drawing, tiles.ToArray(), _selected, pin, _layout.Scale, _bounds, work, distance);
            }

            private void DrawGallery(DrawingContext dc, bool omitSelected, List<PinPreviewTile> capture)
            {
                double labelOpacity = 1;
                bool labelInside = false;
                Transform press = PressTransform;
                if (_message == null)
                {
                    for (int i = 0; i < _layout.Count; i++)
                    {
                        var tile = _layout.Tiles[i];
                        if (tile.Opacity <= 0.001 || tile.Bounds.Width <= 0 || tile.Bounds.Height <= 0) continue;
                        var image = _image(tile.Index);
                        if (tile.Index == _selected)
                        {
                            if (omitSelected) continue;
                            labelOpacity = Math.Max(0, tile.Focus * 2 - 1);
                            labelInside = !_badge.IsEmpty && tile.Bounds.Contains(_badge);
                            PressTransform.CenterX = tile.Bounds.X + tile.Bounds.Width / 2;
                            PressTransform.CenterY = tile.Bounds.Y + tile.Bounds.Height / 2;
                            if (capture != null) press = new MatrixTransform(PressTransform.Value);
                            dc.PushTransform(press);
                            DrawTile(dc, tile, image);
                            dc.Pop();
                            if (capture != null) tile.Bounds.Transform(PressTransform.Value);
                        }
                        else if (image != null) DrawTile(dc, tile, image);
                        else continue;
                        if (capture != null) capture.Add(tile);
                    }
                }
                if (!omitSelected && !_badge.IsEmpty && labelOpacity > 0)
                {
                    if (labelInside) dc.PushTransform(press);
                    dc.PushOpacity(labelOpacity);
                    double radius = 5 * _layout.Scale;
                    dc.DrawRoundedRectangle(_panel, null, _badge, radius, radius);
                    dc.DrawText(_text, new Point(_badge.X + _padX, _badge.Y + _padY));
                    dc.Pop();
                    if (labelInside) dc.Pop();
                }
            }

            private void DrawTile(DrawingContext dc, PinPreviewTile tile, Brush source)
            {
                Rect r = tile.Bounds;
                // The short side caps the radius for a one-line crop or a tall
                // strip. Keep the active outline concentric with the image.
                double radius = tile.CornerRadius(_layout.Scale);
                dc.PushOpacity(tile.Opacity);
                if (tile.Focus > 0)
                {
                    dc.PushOpacity(tile.Focus);
                    foreach (var pen in _glow) dc.DrawRoundedRectangle(null, pen, r, radius, radius);
                    dc.Pop();
                }
                dc.DrawRoundedRectangle(source ?? _placeholder, _edge, r, radius, radius);
                if (tile.Focus > 0)
                {
                    dc.PushOpacity(tile.Focus);
                    double offset = _focus.Thickness / 2;
                    r.Inflate(offset, offset);
                    dc.DrawRoundedRectangle(null, _focus, r, radius + offset, radius + offset);
                    dc.Pop();
                }
                dc.Pop();
            }
        }
    }
}
