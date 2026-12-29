using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DshScreenKit
{
    // Short-lived: a second invocation creates a new session on the current
    // display, even when the previous directory scan has not finished.
    internal sealed class PinPreviewController
    {
        internal static string Caption { get { return UiText.T("pinPreview"); } }
        private readonly PinPreviewWindow _window;
        private readonly PinPreviewLayout _layout;
        private readonly PinPreviewLoader _loader;
        private readonly PinPreviewMotion _motion = new PinPreviewMotion();
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly DispatcherTimer _notice = new DispatcherTimer();
        private readonly Func<int, Size> _size;
        private List<PinPreviewItem> _items;
        private bool _closed, _confirming, _rendering, _pressed, _dragging, _dismissing;
        private Point _pressPoint;
        private PinPreviewItem _pressItem;
        private double _pressPosition;
        private int _pendingWheel;
        private string _info = SettingDefaults.DefaultPinPreviewInfo;
        private int _requested = -1, _destination = -1;
        private TimeSpan _lastFrame;

        internal readonly Native.POINT Cursor;
        internal readonly Native.RECT Work;
        internal event Action<PinPreviewController, PinPreviewItem> Confirmed;
        internal event Action<PinPreviewController> Closed;
        internal Func<PinPreviewWindow, bool, bool> PlayDissolve;
        internal string SelectedPath { get; private set; }
        internal CancellationToken Stop { get { return _stop.Token; } }
        internal bool Contains(int x, int y) { return _window.BoundsPx.Contains(x, y); }
        private static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
        private bool Ready { get { return !_closed && !_confirming && _items != null && _items.Count > 0; } }

        internal PinPreviewController(Native.POINT cursor, Native.RECT work, uint dpi)
        {
            Cursor = cursor;
            Work = work;
            double scale = dpi / 96.0;
            var bounds = PinPreviewLayout.Viewport(cursor, work, scale);
            _layout = new PinPreviewLayout(bounds.Width, bounds.Height, scale, cursor.X - bounds.Left, cursor.Y - bounds.Top);
            _loader = new PinPreviewLoader(_layout, Stop, OnThumbnail);
            _size = i => _loader.SizeOf(_items[i]);
            _window = new PinPreviewWindow(bounds, _layout, i => _loader.ImageOf(_items[i]));
            _window.PreviewKeyDown += KeyDown;
            _window.DismissRequested += Dismiss;
            _window.WheelInput += Scroll;
            _window.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                e.Handled = true;
                Scroll(e.Delta);
            };
            _window.PreviewMouseLeftButtonDown += Press;
            _window.PreviewMouseMove += Drag;
            _window.PreviewMouseLeftButtonUp += Release;
            _window.LostMouseCapture += delegate { if (_pressed) EndDrag(true); };
            _window.PreviewMouseRightButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                e.Handled = true;
                Dismiss();
            };
            _window.Closed += delegate { Cleanup(); };
            _notice.Tick += delegate {
                _notice.Stop();
                if (_confirming) { _window.Cursor = Cursors.AppStarting; return; }
                if (_items == null || _items.Count > 0) _window.Paint(0, 0, false, "…");
                else Close();
            };
        }

        internal void Configure(HelperConfig cfg)
        {
            _window.Timing = PinPreviewTiming.Parse(cfg.PinPreviewCurves, cfg.PinPreviewPressMs,
                cfg.PinPreviewExpandMs, cfg.PinPreviewExpandAuto) ?? PinPreviewTiming.Default;
            if (_info == cfg.PinPreviewInfo) return;
            _info = cfg.PinPreviewInfo;
            if (Ready) Render();
        }

        internal void Show(PinHistoryStore history, string previous, string positionFile = null)
        {
            _window.ShowPreview();
            if (_closed) return;
            _notice.Interval = TimeSpan.FromMilliseconds(150);
            _notice.Start();
            ImageFileQueue.Observe(_window.Dispatcher, PinPreviewPosition.Load(history, previous, positionFile, Stop), page =>
            {
                if (_closed) return;
                _items = page.Items;
                if (_items.Count == 0) { ShowNotice(UiText.T("pinPreviewEmpty")); return; }
                _motion.Reset(_items.Count, page.Index);
                if (_pendingWheel != 0) _motion.Wheel(_pendingWheel, Now);
                Render();
            }, error =>
            {
                if (_closed) return;
                Log.Warn("pin preview scan failed: " + error.GetType().Name);
                ShowNotice(UiText.T("pinFailed"));
            });
        }

        private void ShowNotice(string text)
        {
            _notice.Stop();
            _items = new List<PinPreviewItem>();
            _loader.Clear();
            StopRendering();
            _window.Paint(0, 0, false, text);
            _notice.Interval = TimeSpan.FromMilliseconds(1200);
            _notice.Start();
        }

        private void OnThumbnail(PinPreviewItem item, bool loaded)
        {
            if (!Ready) return;
            if (!loaded)
            {
                // A disappearing/corrupt neighbour must not change the
                // identity of the selection or be retried on every frame.
                int index = _items.IndexOf(item);
                if (index < 0) return;
                _items.RemoveAt(index);
                if (_items.Count == 0) { ShowNotice(UiText.T("pinPreviewEmpty")); return; }
                _motion.RemoveAt(index);
                _requested = -1;
                if (_pressPosition > index) _pressPosition = Math.Max(index, _pressPosition - 1);
            }
            Render();
        }

        private void Render()
        {
            int selected = _motion.Selected;
            int destination = (int)Math.Round(_motion.Target);
            if (!_confirming && (_requested != selected || _destination != destination))
            {
                _requested = selected;
                _destination = destination;
                _loader.Request(_items, selected, destination);
            }
            _layout.Arrange(_items.Count, _motion.Position, _size);
            if (_window.Presented || _loader.ImageOf(_items[selected]) != null)
            {
                _notice.Stop();
                string time = _info == "index-time" ? _items[selected].TimeLabel : null;
                _window.Paint(selected, _items.Count, _motion.Active || _dragging, null, time, _info == "none");
                // Match the blue outline, even during a fling or a drag.
                SelectedPath = _items[selected].Path;
            }
            if (!_motion.Active) StopRendering();
            else if (!_rendering)
            {
                _rendering = true;
                _lastFrame = TimeSpan.MinValue;
                CompositionTarget.Rendering += OnFrame;
            }
        }

        private void OnFrame(object sender, EventArgs e)
        {
            TimeSpan time = ((RenderingEventArgs)e).RenderingTime;
            if (!_rendering || _lastFrame == time) return;
            _lastFrame = time;
            _motion.Advance(Now);
            Render();
        }

        private void StopRendering()
        {
            if (!_rendering) return;
            _rendering = false;
            CompositionTarget.Rendering -= OnFrame;
        }

        internal bool AcceptsWheel(Native.POINT point)
        {
            return !_closed && !_confirming && _window.AcceptsWheel(point);
        }

        internal bool TryScrollAt(int x, int y, int delta)
        {
            if (_closed || _window.Transferring || !Contains(x, y)) return false;
            Scroll(delta);
            return true;
        }

        private void Scroll(int delta)
        {
            if (_pressed || delta == 0) return;
            // A directory on a slow drive can still be loading when the
            // first wheel notch arrives. Apply it to the restored selection.
            if (_items == null) { _pendingWheel += delta; return; }
            if (!Ready) return;
            _motion.Wheel(delta, Now);
            Render();
        }

        private void KeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { e.Handled = true; Dismiss(); return; }
            if (_pressed) return;
            if (key == Key.Enter && Ready)
            {
                e.Handled = true;
                if (!e.IsRepeat) Confirm();
            }
            else if (key == Key.Up || key == Key.Down)
            {
                e.Handled = true;
                int step = key == Key.Up ? -1 : 1;
                if (_items == null) { _pendingWheel -= step * 120; return; }
                if (!Ready) return;
                _motion.Step(step, Now);
                Render();
            }
        }

        private void Press(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (!Ready) { if (!_confirming) Close(); return; }
            _pressPoint = _window.CursorPoint(e);
            _pressPosition = _motion.Position;
            int index = _layout.HitTest(_pressPoint);
            if (index >= 0 && _loader.ImageOf(_items[index]) == null) return;
            _pressItem = index >= 0 ? _items[index] : null;
            _pressed = _window.CaptureMouse();
            if (_pressed && index == _motion.Selected)
            {
                // Hold the clicked frame and its original hit area, even
                // when a wheel animation had not quite settled.
                StopRendering();
                _motion.Jump(_pressPosition);
                _window.BeginPress();
            }
        }

        private void Drag(object sender, MouseEventArgs e)
        {
            if (!_pressed || !Ready) return;
            double dy = _window.CursorPoint(e).Y - _pressPoint.Y;
            if (!_dragging && Math.Abs(dy) < 5 * _layout.Scale) return;
            if (!_dragging) _window.CancelPress();
            _dragging = true;
            _motion.Jump(_pressPosition - dy / (_layout.MaxHeight * 0.67));
            Render();
        }

        private void EndDrag(bool lostCapture = false)
        {
            _pressed = false;
            _window.ReleaseMouseCapture();
            if (!_dragging && !lostCapture) return;
            _dragging = false;
            CancelPress();
        }

        private void CancelPress()
        {
            _window.CancelPress();
            if (!Ready) return;
            _motion.MoveTo(_motion.Selected, Now);
            Render();
        }

        private void Release(object sender, MouseButtonEventArgs e)
        {
            if (!_pressed) return;
            e.Handled = true;
            bool dragged = _dragging;
            EndDrag();
            if (dragged || !Ready) return;
            if (_pressItem == null) { Dismiss(); return; }
            int index = _layout.HitTest(_window.CursorPoint(e));
            if (index < 0 || _items[index] != _pressItem) { CancelPress(); return; }
            if (index == _motion.Selected) Confirm();
            else
            {
                _window.CancelPress();
                _motion.MoveTo(index, Now);
                Render();
            }
        }

        private void Confirm()
        {
            int index = _motion.Selected;
            // Enter can confirm the original before the first thumbnail arrives.
            SelectedPath = _items[index].Path;
            _confirming = true;
            if (_loader.ImageOf(_items[index]) != null) _window.BeginPress();
            _loader.StopPrefetch();
            // Preserve the frame the user confirmed, including a partially
            // scrolled tile. Snapping to its resting slot would cause a jump.
            StopRendering();
            _notice.Stop();
            // A deliberately long press is not a slow image load.
            _notice.Interval = TimeSpan.FromMilliseconds(Math.Max(150, _window.Timing.PressMs + 50));
            _notice.Start();
            Confirmed(this, _items[index]);
        }

        internal async Task<BitmapSource> LoadOriginal(PinHistoryStore history, PinPreviewItem item, bool repin)
        {
            // Decode in parallel with the press. A slow disk should not
            // delay the feedback, nor should a fast disk skip it.
            var press = _window.PressFinished;
            var image = await history.LoadPreviewOriginal(item, repin, Stop).ConfigureAwait(false);
            if (image != null) await press.ConfigureAwait(false);
            return image;
        }

        internal PinPreviewTransition TransferTo(Rect destination)
        {
            _notice.Stop();
            if (!_closed && SystemParameters.ClientAreaAnimation && _window.Presented &&
                _loader.ImageOf(_items[_motion.Selected]) != null)
            {
                for (int i = 0; i < _layout.Count; i++)
                {
                    var tile = _layout.Tiles[i];
                    if (tile.Index != _motion.Selected) continue;
                    var from = _window.BeginTransfer(tile.Bounds);
                    double radius = tile.CornerRadius(_layout.Scale) * from.Width / tile.Bounds.Width;
                    Action<double> fade = FadeGallery;
                    if (PlayDissolve != null && PlayDissolve(_window, true))
                    {
                        fade = null;
                        Close();
                    }
                    return new PinPreviewTransition(from, destination, radius, tile.Opacity * _window.TransferOpacity,
                        fade, _window.Timing);
                }
            }
            // The effect can be enabled separately in a reduced-motion session.
            // Keep the original's instant placement in that case.
            if (!_closed && PlayDissolve != null) PlayDissolve(_window, true);
            Close();
            return null;
        }

        private void FadeGallery(double opacity)
        {
            if (_closed) return;
            if (opacity <= 0) Close();
            else _window.FadeGallery(opacity);
        }

        // Only an explicit dismissal gets particles. A re-open, display
        // change, screenshot, error or shutdown must close immediately.
        internal void Dismiss()
        {
            if (_closed || _dismissing || _window.Transferring) return;
            _dismissing = true;
            try { if (PlayDissolve != null) PlayDissolve(_window, false); }
            finally { Close(); }
        }

        internal void Close()
        {
            if (_closed) return;
            try { _window.Close(); }
            finally { Cleanup(); }
        }

        private void Cleanup()
        {
            if (_closed) return;
            _closed = true;
            StopRendering();
            _notice.Stop();
            _stop.Cancel();
            _stop.Dispose();
            _loader.Clear();
            if (Closed != null) Closed(this);
        }
    }
}
