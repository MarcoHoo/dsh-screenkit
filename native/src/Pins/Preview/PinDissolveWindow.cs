using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DshScreenKit
{
    // A separate click-through HWND can outlive either the preview or a pin.
    internal sealed class PinDissolveWindow : Window
    {
        private static int _nextSeed = Environment.TickCount;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly DispatcherTimer _timeout = new DispatcherTimer();
        private readonly WriteableBitmap _bitmap;
        private PinDissolveField _field;
        private bool _busy, _closed;
        private double _lastFrame = -100;

        internal PinDissolveWindow(PinDissolveScene scene)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            Focusable = false;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = scene.Bounds.Left / scene.DpiScale;
            Top = scene.Bounds.Top / scene.DpiScale;
            Width = scene.Bounds.Width / scene.DpiScale;
            Height = scene.Bounds.Height / scene.DpiScale;
            _bitmap = new WriteableBitmap(scene.Width, scene.Height, 96, 96, PixelFormats.Pbgra32, null);
            Content = new Image { Source = _bitmap, Stretch = Stretch.Fill };
            _timeout.Tick += delegate { Close(); };
        }

        internal void Play(PinDissolveScene scene, HelperConfig settings)
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            long style = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            style |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(style & ~Native.WS_EX_APPWINDOW));
            var bounds = scene.Bounds;
            var pixels = scene.Rasterize();
            Write(pixels);
            // Establish the target DPI before the first visible frame. WPF can
            // remeasure the window when showing it on a different monitor.
            Position(handle, bounds);
            Show();
            Position(handle, bounds);
            HwndSource.FromHwnd(handle).AddHook(WindowProc);
            _clock.Start();
            // Rendering can be suspended when the display sleeps.
            int stagger = scene.Tiles.Length > 1 ? settings.PinDissolveStaggerMs : 0;
            _timeout.Interval = TimeSpan.FromMilliseconds(settings.PinDissolveDurationMs + stagger + 100);
            _timeout.Start();
            var token = _stop.Token;
            int seed = Interlocked.Increment(ref _nextSeed);
            ImageFileQueue.Observe(Dispatcher,
                Task.Run(() => new PinDissolveField(scene, pixels, settings, seed, token), token),
                field => {
                    if (_closed) return;
                    _field = field;
                    CompositionTarget.Rendering += OnFrame;
                }, Failed);
        }

        private static void Position(IntPtr handle, Native.RECT bounds)
        {
            if (!Native.SetWindowPos(handle, new IntPtr(-1), bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                Native.SWP_NOACTIVATE)) throw new InvalidOperationException("Unable to position particle overlay");
        }

        private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int DisplayChanged = 0x007e, DpiChanged = 0x02e0, SettingsChanged = 0x001a, SetWorkArea = 0x002f;
            if (msg == DisplayChanged || msg == DpiChanged ||
                (msg == SettingsChanged && wParam.ToInt64() == SetWorkArea))
                Dispatcher.BeginInvoke(new Action(delegate { if (!_closed) Close(); }));
            return IntPtr.Zero;
        }

        private void OnFrame(object sender, EventArgs args)
        {
            double ms = _clock.Elapsed.TotalMilliseconds;
            if (_closed) return;
            if (ms >= _field.DurationMs) { Close(); return; }
            // At most one frame in flight. Slow machines skip to wall time
            // instead of accumulating stale frames or blocking the UI thread.
            if (_busy || ms - _lastFrame < 12) return;
            _busy = true;
            _lastFrame = ms;
            var field = _field;
            ImageFileQueue.Observe(Dispatcher, Task.Run(() => {
                field.Render((float)(ms / field.DurationMs));
                return field.Frame;
            }), pixels => {
                if (_closed) return;
                _busy = false;
                try { Write(pixels); }
                catch (Exception ex) { Failed(ex); }
            }, Failed);
        }

        private void Write(int[] pixels)
        {
            _bitmap.WritePixels(new Int32Rect(0, 0, _bitmap.PixelWidth, _bitmap.PixelHeight),
                pixels, _bitmap.PixelWidth * 4, 0);
        }

        private void Failed(Exception ex)
        {
            if (_closed) return;
            Log.Warn("pin dissolve stopped: " + ex.GetType().Name);
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            _timeout.Stop();
            CompositionTarget.Rendering -= OnFrame;
            _stop.Cancel();
            _stop.Dispose();
            _field = null;
            base.OnClosed(e);
        }
    }
}
