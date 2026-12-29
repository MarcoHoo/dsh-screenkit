using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        internal void OpenForTest()
        {
            Native.POINT cursor;
            if (Native.GetCursorPos(out cursor)) PreviewShortcut.Pressed();
            else
            {
                // An isolated Win32 test desktop has no physical mouse.
                var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                OpenPreview(new Native.POINT(area.Left + area.Width / 2, area.Top + area.Height / 2));
            }
        }

        internal string PreviewSelectionForTest
        {
            get { return _preview == null ? null : _preview.SelectedPath; }
        }
    }

    internal sealed partial class PinWindow
    {
        internal PinPreviewTransition OpeningForTest { get { return _opening; } }
        internal Rect ImageBoundsForTest()
        {
            return new Rect(_image.PointToScreen(new Point(0, 0)),
                _image.PointToScreen(new Point(_image.ActualWidth, _image.ActualHeight)));
        }
    }

    internal static class PinPreviewTests
    {
        private static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Screenshot preview: " + test);
        }

        internal static void Run(string root)
        {
            CheckLayout();
            CheckMotion();
            CheckTransition();
            CheckCorners();
            CheckInfo();
            PinDissolveTests.Run();
            CheckHistory(Directory.CreateDirectory(Path.Combine(root, "preview")).FullName);
        }

        private static void CheckTransition()
        {
            var timing = PinPreviewTiming.Default;
            Check(timing.PressMs == 40 && timing.ExpandMs == 100, "default preview durations");
            Check(Math.Abs(timing.Press.Ease(.1691875) - .37225) < .000001 &&
                Math.Abs(timing.Press.Ease(.7711875) - .62775) < .000001, "default press curve");
            Check(Math.Abs(timing.Expand.Ease(.160890625) - .15625) < .000001 &&
                Math.Abs(timing.Expand.Ease(.503296875) - .84375) < .000001, "default expansion curve");
            var legacy = PinPreviewTiming.Parse("0.333333,0.666667,0.666667,1|0.333333,1,0.666667,1", 80, 233, true);
            for (int i = 0; i <= 100; i++)
            {
                double t = i / 100.0;
                Check(Math.Abs(legacy.Press.Ease(t) - (1 - Math.Pow(1 - t, 2))) < 0.000001, "legacy press easing");
                Check(Math.Abs(legacy.Expand.Ease(t) - (1 - Math.Pow(1 - t, 3))) < 0.000001, "legacy pin easing");
            }
            Check(PinPreviewTiming.Parse("0,0,1,1|0,NaN,1,1") == null, "invalid custom timing");
            var custom = PinPreviewTiming.Parse("0,1,0,1|0,0,1,1");
            Check(Math.Abs(custom.Press.Ease(.125) - .875) < 0.000001, "vertical tangent");
            foreach (var end in new[] { new Rect(-1920, 0, 1440, 720), new Rect(-90, -5400, 90, 8000),
                new Rect(-120, 815, 120, 60), new Rect(1950, -1440, 8000, 60) })
            {
                double scale = PinPreviewWindow.PressedScale * Math.Min(1, 320 / Math.Max(end.Width, end.Height));
                var start = new Rect(end.Left + 88.5, end.Bottom - 320, end.Width * scale, end.Height * scale);
                double fade = 1;
                var transition = new PinPreviewTransition(start, end, 6, 1, value => fade = value);
                Check(transition.DurationMs == 100, "default fixed expansion at any zoom ratio");
                var automatic = new PinPreviewTransition(start, end, 6, 1, null, legacy);
                Check(automatic.DurationMs >= 190 && automatic.DurationMs <= 280, "automatic expansion timing");
                foreach (int ms in new[] { 50, 100, 310, 500 })
                {
                    var manual = PinPreviewTiming.Parse(SettingDefaults.DefaultPinPreviewCurves, 120, ms);
                    var fixedTime = new PinPreviewTransition(start, end, 6, 1, null, manual);
                    Check(fixedTime.DurationMs == ms && fixedTime.At(.5) == transition.At(.5),
                        "manual time is independent of image ratio and preserves curve");
                }
                Check(transition.At(0) == start && transition.At(1) == end, "exact transfer endpoints");
                var viewport = Rect.Union(start, end);
                viewport.Inflate(0.001, 0.001);
                double lastWidth = start.Width;
                for (int i = 0; i <= 120; i++)
                {
                    double t = i / 120.0;
                    var r = transition.At(t);
                    Check(viewport.Contains(r) && Math.Abs(r.Width / r.Height - end.Width / end.Height) < 0.0001,
                        "no clipping or distortion during transfer");
                    Check(r.Width >= lastWidth, "expands without a second press or overshoot");
                    lastWidth = r.Width;
                    transition.FadeGallery(t);
                    if (i >= 66) Check(fade == 0, "gallery fades before pin settles");
                }
            }
            Console.WriteLine("PASS pin transfer endpoints, proportional scaling, small images, long strips and gallery fade");
        }

        private static void CheckLayout()
        {
            int frames = 0;
            foreach (var work in new[] {
                new Native.RECT { Left = -1920, Top = -60, Right = 0, Bottom = 980 },
                new Native.RECT { Left = 760, Top = -1440, Right = 3320, Bottom = -48 },
                new Native.RECT { Left = 0, Top = 0, Right = 768, Bottom = 1280 }
            })
            foreach (double scale in new[] { 1, 1.25, 1.5, 2, 3 })
            foreach (int x in new[] { work.Left, work.Left + work.Width / 2, work.Right - 1 })
            foreach (int y in new[] { work.Top, work.Top + work.Height / 2, work.Bottom - 1 })
            {
                var bounds = PinPreviewLayout.Viewport(new Native.POINT(x, y), work, scale);
                Check(bounds.Left >= work.Left && bounds.Right <= work.Right &&
                    bounds.Top >= work.Top && bounds.Bottom <= work.Bottom, "cross-monitor viewport");
                var layout = new PinPreviewLayout(bounds.Width, bounds.Height, scale, x - bounds.Left, y - bounds.Top);
                var sizes = new[] { layout.Fit(3840, 2160), layout.Fit(1, 10000), layout.Fit(31, 17),
                    layout.Fit(900, 900), layout.Fit(10000, 1), layout.Fit(1080, 4320), layout.Fit(1600, 1200) };
                Check(sizes[2] == new Size(31, 17), "upscaled tiny image");
                Check(Math.Abs(sizes[1].Height / sizes[1].Width - 10000) < 0.001, "cropped tall capture");
                for (int step = 0; step <= (sizes.Length - 1) * 16; step++)
                {
                    double position = step / 16.0, bottom = 0;
                    layout.Arrange(sizes.Length, position, i => sizes[i]);
                    int selected = (int)Math.Floor(position + .5);
                    var badge = layout.PlaceBadge(selected, new Size(Math.Min(bounds.Width - 1, 185 * scale), 23 * scale));
                    Check(badge.Left >= 0 && badge.Top >= 0 && badge.Bottom <= bounds.Height &&
                        badge.Right <= bounds.Width, "time badge outside monitor");
                    frames++;
                    if (step == 0) Check(layout.Tiles[0].Index == 0 && layout.Tiles[0].Focus == 1, "newest first");
                    for (int i = 0; i < layout.Count; i++)
                    {
                        var tile = layout.Tiles[i];
                        var r = tile.Bounds;
                        if (tile.Opacity > 0 && r.IntersectsWith(badge))
                            Check(selected == tile.Index && r.Contains(badge), "label overlaps another image or crosses its edge");
                        var original = sizes[tile.Index];
                        Check(r.Top >= bottom - 0.001 && r.Left >= -0.001 && r.Right <= bounds.Width + 0.001 &&
                            r.Bottom <= bounds.Height + 0.001, "overlap or overflow");
                        Check(Math.Abs(r.Height * original.Width - r.Width * original.Height) < 0.001, "aspect ratio");
                        if (position == tile.Index)
                        {
                            Check(tile.Focus == 1 && tile.Opacity == 1 && r.Size == original, "selected dimensions");
                            Check(layout.HitTest(new Point(layout.X, layout.Y)) == tile.Index, "fixed pivot");
                            if (tile.Index == 1) Check(layout.HitTest(new Point(layout.X + 6 * scale, layout.Y)) == 1,
                                "input target for a thin capture");
                        }
                        bottom = r.Bottom;
                    }
                }
            }
            Console.WriteLine("PASS preview mixed aspect ratios, work areas, edges and DPI, frames=" + frames);
        }

        private static void CheckMotion()
        {
            var motion = new PinPreviewMotion();
            motion.Reset(600, 0);
            motion.Wheel(120, 0);
            Check(!motion.Active && motion.Selected == 0, "upper limit");
            for (int i = 0; i < 320; i++) { motion.Wheel(-120, i * .01); motion.Advance(i * .01 + .009); }
            motion.Advance(4);
            Check(!motion.Active && motion.Selected == 320, "rapid scrolling beyond a cache page");
            for (int i = 0; i < 8; i++) motion.Wheel(-15, 5 + i * .01);
            motion.Advance(5.3);
            motion.Advance(6);
            Check(motion.Selected == 321 && !motion.Active, "fractional wheel");
            motion.Wheel(120, 7);
            motion.Advance(7.06);
            double before = motion.Position;
            motion.Wheel(-120, 7.06);
            motion.Advance(7.08);
            Check(motion.Position > before, "reverse while moving");
            motion.RemoveAt(2);
            motion.Advance(8);
            Check(motion.Selected == 320, "skip a broken earlier image");
            motion.Jump(2.8);
            motion.MoveTo(motion.Selected, 9);
            motion.Advance(10);
            Check(motion.Position == 3 && !motion.Active, "snap after drag");
            motion.Step(999, 11);
            motion.Advance(12);
            Check(motion.Selected == 598 && !motion.Active, "lower limit");
            Console.WriteLine("PASS preview wheel, trackpad, reversal, drag, corrupt neighbour and limits");
        }

        private static int Alpha(BitmapSource source, int x, int y)
        {
            var pixel = new byte[4];
            source.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        }

        private static void CheckCorners()
        {
            var layout = new PinPreviewLayout(640, 960, 1, 320, 480);
            var source = PinManager.MakeDevPattern(320, 144);
            var brush = new ImageBrush(source);
            brush.Freeze();
            var surface = new PinPreviewWindow.Surface(layout, i => brush);
            layout.Arrange(5, 2, i => layout.Fit(source.PixelWidth, source.PixelHeight));
            var bounds = new Native.RECT { Right = 640, Bottom = 960 };
            surface.Update(2, 5, false, null, bounds, "11:20:01");
            surface.Measure(new Size(640, 960));
            surface.Arrange(new Rect(0, 0, 640, 960));
            var bitmap = new RenderTargetBitmap(640, 960, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(surface);
            for (int i = 0; i < layout.Count; i++)
            {
                var tile = layout.Tiles[i];
                var rect = tile.Bounds;
                int middle = Alpha(bitmap, 320, (int)(rect.Top + rect.Height / 2));
                int corner = Alpha(bitmap, (int)Math.Ceiling(rect.Left), (int)Math.Ceiling(rect.Top));
                Check(middle > 40 && corner < middle / 2, "rounded image and border at index " + tile.Index);
            }
            Check(Alpha(source, 0, 0) == 255, "the original PNG keeps its corners");
            Console.WriteLine("PASS five rounded preview frames and unchanged source pixels");
        }

        private static void CheckInfo()
        {
            var layout = new PinPreviewLayout(640, 960, 1, 320, 480);
            var bounds = new Native.RECT { Right = 640, Bottom = 960 };
            var brush = new ImageBrush(PinManager.MakeDevPattern(60, 240));
            brush.Freeze();
            var surface = new PinPreviewWindow.Surface(layout, i => brush);
            Action arrange = () => layout.Arrange(18, 1, i => layout.Fit(60, 240));
            Func<BitmapSource> paint = () => {
                surface.Measure(new Size(640, 960));
                surface.Arrange(new Rect(0, 0, 640, 960));
                surface.UpdateLayout();
                var result = new RenderTargetBitmap(640, 960, 96, 96, PixelFormats.Pbgra32);
                result.Render(surface);
                return result;
            };
            // Change modes without changing the selected image or the count.
            arrange();
            surface.Update(1, 18, false, null, bounds, null);
            var index = paint();
            Check(Alpha(index, 260, 370) > 160 && Alpha(index, 180, 370) == 0, "number only");
            arrange();
            surface.Update(1, 18, false, null, bounds, "2025-08-16 15:32");
            var full = paint();
            Check(Alpha(full, 260, 370) > 160 && Alpha(full, 145, 370) > 160, "full time beside a narrow image");
            arrange();
            surface.Update(1, 18, false, null, bounds, null, true);
            var hidden = paint();
            Check(Alpha(hidden, 260, 370) == 0 && Alpha(hidden, 320, 480) == 255, "hide only the badge");
            surface.Update(0, 0, false, "…", bounds, null, true);
            Check(Alpha(paint(), 320, 480) > 160, "keep notices when info is hidden");
            layout.Arrange(3, 1, i => layout.Fit(420, 12));
            var above = layout.PlaceBadge(1, new Size(180, 24));
            Check(above.Bottom < layout.Tiles[1].Bounds.Top && layout.Tiles[0].Bounds.Bottom < above.Top,
                "full label above a wide strip");
            Console.WriteLine("PASS preview number, full date, hidden info, notices and label placement");
        }

        private static string Save(string dir, int index, int width, int height)
        {
            string timestamp = new DateTime(2001, 2, 3).AddMinutes(index)
                .ToString(PinHistoryCleanup.DateFormat, CultureInfo.InvariantCulture);
            string file = Path.Combine(dir, PinHistoryCleanup.Prefix + timestamp + ".png");
            File.WriteAllBytes(file, ScreenCaptureService.EncodePng(PinManager.MakeDevPattern(width, height)));
            return file;
        }

        private static void CheckHistory(string dir)
        {
            var queue = new ImageFileQueue();
            var store = new PinHistoryStore(queue);
            store.Configure(dir, 0);
            var token = CancellationToken.None;
            Check(store.Browse(token).Result.Count == 0, "empty history");
            string oldest = Save(dir, 1, 360, 140);
            string selected = Save(dir, 2, 80, 1600);
            string latest = Save(dir, 3, 1024, 512);
            File.WriteAllText(Path.Combine(dir, "unrelated.png"), "test");
            var items = store.Browse(token).Result;
            Check(items.Count == 3 && items[0].Path == latest && items[1].Path == selected &&
                items[1].TimeLabel.EndsWith("00:02"), "order and capture time");
            Check(store.LoadPreviewOriginal(items[0], false, new CancellationToken(true)).Result == null, "cancelled read");
            Check(store.LoadPreviewOriginal(items[1], false, token).Result.PixelHeight == 1600 &&
                store.LoadPreviewOriginal(items[1], false, token).Result != null, "reading is non-consuming");
            Check(store.Reserve(selected).Result && store.LoadPreviewOriginal(items[1], true, token).Result != null &&
                store.LoadPreviewOriginal(items[1], false, token).Result == null, "repin owns only one reservation");
            Check(store.Take().Result.HistoryPath == latest && store.Take().Result.HistoryPath == oldest,
                "Alt+W skips open pins and keeps descending order");
            string position = Path.Combine(dir, "preview.position");
            File.WriteAllText(position, "damaged");
            Check(PinPreviewPosition.Load(store, null, position, token).Result.Index == 0, "ignore invalid position");
            Check(PinPreviewPosition.Save(position, selected) && new FileInfo(position).Length == 32,
                "store only the selection identifier");
            var ticket = new PinHistoryTicket();
            var save = store.Save(PinManager.MakeDevPattern(8, 9), ticket);
            items = store.Browse(token).Result;
            Check(items.Count == 4 && items[0].Path == save.Result && PinPreviewItem.ResumeIndex(items, selected) == 2,
                "preview retains open pins and restores by path after insert");
            Check(PinPreviewPosition.Load(store, null, position, token).Result.Index == 2 &&
                PinPreviewPosition.Load(store, oldest, position, token).Result.Index == 3,
                "restore across restart and prefer the current session");
            File.Delete(selected);
            Check(store.LoadPreviewOriginal(items[2], true, token).Result == null &&
                PinPreviewItem.ResumeIndex(store.Browse(token).Result, selected) == 0 &&
                PinPreviewPosition.Load(store, null, position, token).Result.Index == 0, "deleted selection");
            File.WriteAllText(oldest, "damaged");
            Check(store.LoadPreviewOriginal(items[3], true, token).Result == null, "changed file");
            var current = store.Browse(token).Result;
            var layout = new PinPreviewLayout(640, 960, 1, 320, 480);
            int complete = 0, skipped = 0;
            var loader = new PinPreviewLoader(layout, token, (item, ok) => { complete++; if (!ok) skipped++; });
            loader.Request(current, 1, 1);
            PinHistoryTests.PumpUntil(() => complete == 3);
            var brush = loader.ImageOf(current[1]);
            Check(skipped == 1 && loader.ImageOf(current[2]) == null && brush != null && brush.IsFrozen &&
                ((BitmapSource)brush.ImageSource).PixelWidth == 420, "corrupt neighbour and bounded decoding");
            loader.Clear();
            Check(loader.ImageOf(current[1]) == null, "release thumbnail cache");
            store.Configure(Path.Combine(dir, "another"), 0);
            Check(store.LoadPreviewOriginal(items[0], true, token).Result == null, "folder change");
            Console.WriteLine("PASS preview history, cancellation, repin, resume, folder change, damaged PNG and Alt+W");
        }

        // Opt-in desktop check. Raise events only on the window under test.
        // No cursor movement, clipboard writes or keyboard input to other apps.
        private static PinPreviewWindow Open(PinManager manager, string expected)
        {
            manager.OpenForTest();
            var window = Application.Current.Windows.OfType<PinPreviewWindow>().SingleOrDefault();
            Check(window != null && window.IsVisible, "preview window opens");
            PinHistoryTests.PumpUntil(() => window.Presented);
            Check(manager.PreviewSelectionForTest == expected, "reopened at " + Path.GetFileName(expected));
            var rect = Native.GetWindowRectSafe(new WindowInteropHelper(window).Handle);
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
            Check(rect.Left >= screen.Left && rect.Top >= screen.Top && rect.Right <= screen.Right &&
                rect.Bottom <= screen.Bottom, "one real work area");
            return window;
        }

        private static void KeyPress(Window window, Key key)
        {
            var ev = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            window.RaiseEvent(ev);
            Check(ev.Handled, "key not handled: " + key);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        private static void CheckPinWheel(PinManager manager, PinWindow pin, string first, string second)
        {
            Check(pin.Selected && pin.ScaleFactor == 1, "selected pin before preview");
            var gallery = Open(manager, first);
            var bounds = gallery.BoundsPx;
            int x = bounds.Left + bounds.Width / 2, y = bounds.Top + bounds.Height / 2;
            // Freshly pinned image, then Alt+E with a stationary pointer.
            // No window wheel message, WPF mouse move or click is delivered.
            var cursor = new Native.POINT(x, y);
            Check(manager.QueuePreviewWheel(cursor, 120), "first wheel taken before HWND routing");
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            PinHistoryTests.PumpUntil(() => elapsed.ElapsedMilliseconds > 400);
            Check(manager.PreviewSelectionForTest == second && pin.ScaleFactor == 1 && pin.Selected,
                "immediate wheel after pin and reopen, without clicking a neighbour");
            for (int i = 0; i < 4; i++)
                Check(manager.QueuePreviewWheel(cursor, -30), "queue high-resolution wheel");
            PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == first);
            Check(!manager.QueuePreviewWheel(new Native.POINT(bounds.Left - 1, y), 120), "outside gallery passes through");
            Check(manager.QueuePreviewWheel(cursor, 120), "queue before rapid reopen");
            gallery = Open(manager, first);
            elapsed.Restart();
            PinHistoryTests.PumpUntil(() => elapsed.ElapsedMilliseconds > 400);
            Check(manager.PreviewSelectionForTest == first, "old wheel cannot scroll a new session");
            bounds = gallery.BoundsPx;
            x = bounds.Left + bounds.Width / 2;
            y = bounds.Top + bounds.Height / 2;
            var point = new IntPtr((x & 0xffff) | (y << 16));
            // Direct messages are still a fallback if the hook is unavailable.
            var previewHandle = new WindowInteropHelper(gallery).Handle;
            var pinHandle = new WindowInteropHelper(pin).Handle;
            SendMessage(previewHandle, Native.WM_MOUSEWHEEL, new IntPtr(120 << 16), point);
            elapsed.Restart();
            PinHistoryTests.PumpUntil(() => elapsed.ElapsedMilliseconds > 400);
            Check(manager.PreviewSelectionForTest == second && pin.ScaleFactor == 1, "one preview notch, no pin zoom");
            for (int i = 0; i < 4; i++)
                SendMessage(pinHandle, Native.WM_MOUSEWHEEL, new IntPtr(-30 << 16), point);
            PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == first);
            Check(pin.ScaleFactor == 1 && pin.PinOpacity == 1, "fractional wheel from active pin reaches preview");
            Check(!manager.TryPreviewWheel(120,
                new IntPtr(((bounds.Left - 1) & 0xffff) | (y << 16))), "leave input outside the preview alone");
            KeyPress(gallery, Key.Escape);
            Check(!manager.TryPreviewWheel(120, point) && !manager.QueuePreviewWheel(new Native.POINT(x, y), 120),
                "release wheel on close");
            Console.WriteLine("PASS pin then reopen, first wheel without HWND delivery, session isolation, high-resolution wheel and fallback");
        }

        private static void CheckDisplays(string dir)
        {
            // Use real per-monitor work areas without moving the user's cursor.
            var store = new PinHistoryStore(new ImageFileQueue());
            store.Configure(dir, 0);
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var area = screen.WorkingArea;
                uint dpi = 0;
                foreach (var point in new[] { new Native.POINT(area.Left, area.Top),
                    new Native.POINT(area.Right - 1, area.Bottom - 1) })
                {
                    Native.RECT work, monitor;
                    Check(Native.TryGetWorkArea(point, out work, out monitor, out dpi), "monitor lookup");
                    var session = new PinPreviewController(point, work, dpi);
                    try
                    {
                        session.Show(store, null);
                        var window = Application.Current.Windows.OfType<PinPreviewWindow>().Single();
                        PinHistoryTests.PumpUntil(() => window.Presented);
                        var handle = new WindowInteropHelper(window).Handle;
                        var rect = Native.GetWindowRectSafe(handle);
                        Check(System.Windows.Forms.Screen.FromHandle(handle).DeviceName == screen.DeviceName &&
                            rect.Left >= area.Left && rect.Right <= area.Right && rect.Top >= area.Top &&
                            rect.Bottom <= area.Bottom && rect.Contains(point.X, point.Y), "actual monitor corner");
                    }
                    finally { session.Close(); }
                }
                Console.WriteLine("PASS preview at both edges of " + screen.DeviceName + " " +
                    area.Width + "x" + area.Height + " dpi=" + dpi);
            }
        }

        private static void CheckOpening(PinWindow pin, PinPreviewWindow gallery)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                Check(pin.OpeningForTest == null && !gallery.IsVisible, "respect disabled Windows animations");
                return;
            }
            var opening = pin.OpeningForTest;
            Check(opening != null && gallery.IsVisible, "pin appears before gallery goes away");
            Check(opening.DurationMs == 370, "live manual expansion in the real pin");
            Check(Math.Abs(opening.At(.5).Width - Math.Sqrt(opening.From.Width * opening.To.Width)) < .001,
                "live linear expansion uses log scale");
            var press = ((PinPreviewWindow.Surface)gallery.Content).PressTransform;
            Check(Math.Abs(press.ScaleX - PinPreviewWindow.PressedScale) < 0.0001 &&
                press.ScaleX == press.ScaleY, "Enter completes the press before expansion");
            var expected = new Rect(pin.LeftPx, pin.TopPx, pin.WidthPx, pin.HeightPx);
            Check(opening.To == expected && opening.From.Height < expected.Height, "starts at thumbnail size");
            double last = 0;
            int frames = 0;
            bool valid = true;
            PinHistoryTests.PumpUntil(() =>
            {
                if (pin.OpeningForTest == null) return true;
                var rect = pin.ImageBoundsForTest();
                valid &= rect.Height >= last - 1 && rect.Height <= expected.Height + 1 &&
                    Math.Abs(rect.Width - rect.Height * expected.Width / expected.Height) <= 2;
                if (rect.Height > last + 0.5) frames++;
                last = rect.Height;
                return false;
            });
            var result = pin.ImageBoundsForTest();
            Check(valid, "actual pin geometry");
            Check(frames >= 2 && !gallery.IsVisible && (expected.TopLeft - result.TopLeft).Length <= 2 &&
                (expected.BottomRight - result.BottomRight).Length <= 2 && pin.ScaleFactor == 1, "pin lands at full size");
            Console.WriteLine("PASS real WPF transfer, sampled sizes=" + frames + " start=" + opening.From +
                " end=" + result + " duration=" + Math.Round(opening.DurationMs) + "ms");
        }

        internal static PinDissolveWindow Overlay()
        {
            return Application.Current.Windows.OfType<PinDissolveWindow>().SingleOrDefault();
        }

        private static int[] ReadOverlay(PinDissolveWindow window)
        {
            var bitmap = (BitmapSource)((System.Windows.Controls.Image)window.Content).Source;
            var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            return pixels;
        }

        private static void CheckDissolve(string dir, string selected)
        {
            var cfg = new HelperConfig {
                PinSaveDir = dir, PinHistoryRetention = "forever", PinDissolveFollowSystem = false
            };
            using (var manager = new PinManager(null, cfg, null, null, null))
            {
                manager.ApplyConfig(null);
                var gallery = Open(manager, selected);
                gallery.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                    { RoutedEvent = UIElement.MouseLeaveEvent });
                Check(gallery.IsVisible && Overlay() == null, "moving away leaves the preview open");
                var bounds = gallery.BoundsPx;
                manager.HandlePinMouseDown(bounds.Left - 1, bounds.Top);
                var overlay = Overlay();
                Check(!gallery.IsVisible && overlay != null && overlay.IsVisible && !overlay.IsActive &&
                    manager.Count == 0, "outside click starts a non-activating overlay");
                var handle = new WindowInteropHelper(overlay).Handle;
                long flags = Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                Check((Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64() & flags) == flags &&
                    !manager.QueuePreviewWheel(new Native.POINT(bounds.Left + 1, bounds.Top + 1), -120),
                    "click-through overlay releases the wheel");
                gallery = Open(manager, selected);
                Check(!overlay.IsVisible && Overlay() == null, "Alt+E cancels previous dissolve");
                for (int i = 0; i < 6; i++)
                {
                    KeyPress(gallery, Key.Escape);
                    overlay = Overlay();
                    Check(overlay != null, "effect on rapid dismissal");
                    gallery = Open(manager, selected);
                    Check(!overlay.IsVisible && Overlay() == null, "cancel in-flight field on rapid reopen");
                }
                KeyPress(gallery, Key.Escape);
                Check(Overlay() != null && manager.Count == 0, "Escape dissolves without pinning");
                var before = cfg.Clone();
                cfg.PinDissolveEnabled = false;
                manager.ApplyConfig(before);
                Check(Overlay() == null, "disabling cancels the effect");
                gallery = Open(manager, selected);
                KeyPress(gallery, Key.Escape);
                Check(!gallery.IsVisible && Overlay() == null, "disabled dismissal");
                before = cfg.Clone();
                cfg.PinDissolveEnabled = true;
                cfg.PinDissolveFollowSystem = true;
                manager.ApplyConfig(before);
                gallery = Open(manager, selected);
                KeyPress(gallery, Key.Escape);
                Check((Overlay() != null) == SystemParameters.ClientAreaAnimation, "honour Windows animations");
                before = cfg.Clone();
                cfg.PinDissolveFollowSystem = false;
                manager.ApplyConfig(before);
                gallery = Open(manager, selected);
                gallery.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonDownEvent });
                Check(Overlay() != null && manager.Count == 0, "right-click dismisses");
                overlay = Overlay();
                var initial = ReadOverlay(overlay);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                PinHistoryTests.PumpUntil(() => clock.ElapsedMilliseconds >= 350);
                var middleFrame = ReadOverlay(overlay);
                Check(overlay.IsVisible && middleFrame.Any(p => p != 0) && !initial.SequenceEqual(middleFrame),
                    "native compositor animates before timeout");
                PinHistoryTests.PumpUntil(() => Overlay() == null);
                gallery = Open(manager, selected);
                KeyPress(gallery, Key.Down);
                PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest != selected);
                string middle = manager.PreviewSelectionForTest;
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                PinHistoryTests.PumpUntil(() => elapsed.ElapsedMilliseconds > 300);
                Check(Overlay() == null, "browsing never dissolves");
                KeyPress(gallery, Key.Enter);
                PinHistoryTests.PumpUntil(() => manager.Count == 1);
                var pin = manager.PinByIndex(0);
                Check(!gallery.IsVisible && Overlay() != null && pin.HistoryFilePath == middle &&
                    pin.IsVisible, "pin owns the selection while neighbours dissolve");
                Check(!SystemParameters.ClientAreaAnimation || pin.OpeningForTest != null,
                    "dissolve respects the original expansion clock");
                int x = pin.LeftPx, y = pin.TopPx;
                pin.DevDragBegin(x, y);
                pin.DevDragMove(x + 9, y + 2);
                pin.DevDragEnd();
                Check(pin.LeftPx == x + 9 && pin.TopPx == y + 2 && Overlay() != null, "immediate drag");
                manager.PinShortcut.Pressed();
                Check(Overlay() == null, "Alt+W cancels dissolve");
                PinHistoryTests.PumpUntil(() => manager.Count == 2);
                Check(manager.PinByIndex(1).HistoryFilePath == selected && Directory.GetFiles(dir, "*.png").Length == 3,
                    "only the middle pin is reserved, all files preserved");
                KeyPress(Open(manager, middle), Key.Escape);
                Check(Overlay() != null, "effect before shutdown");
            }
            Check(Overlay() == null, "dispose releases overlay");
            Console.WriteLine("PASS mouse leave, outside click, Escape, right click, pin while dissolving, settings and cancellation");
        }

        private static uint OverlayPixel(PinDissolveWindow overlay, int[] pixels, double x, double y)
        {
            var window = Native.GetWindowRectSafe(new WindowInteropHelper(overlay).Handle);
            var bitmap = (BitmapSource)((System.Windows.Controls.Image)overlay.Content).Source;
            int px = (int)((x - window.Left) * bitmap.PixelWidth / window.Width);
            int py = (int)((y - window.Top) * bitmap.PixelHeight / window.Height);
            Check(px >= 0 && px < bitmap.PixelWidth && py >= 0 && py < bitmap.PixelHeight, "overlay covers pin");
            return (uint)pixels[py * bitmap.PixelWidth + px];
        }

        private static void CheckPinDissolveGeometry(PinManager manager, BitmapSource image, int x, int y)
        {
            // Close immediately, before the selected thumbnail reaches its
            // destination. The two locations do not overlap.
            var from = new Rect(x + 350, y + 80, 160, 90);
            var to = new Rect(x, y, 320, 180);
            var transition = new PinPreviewTransition(from, to, 10, .8, null);
            var pin = manager.PinBitmap(image, x, y, 1, "test", transition);
            pin.UpdateLayout();
            pin.DevKey("esc");
            var overlay = Overlay();
            Check(overlay != null, "close during expansion");
            var pixels = ReadOverlay(overlay);
            uint green = OverlayPixel(overlay, pixels, from.Left + 120, from.Top + 22);
            Check(Math.Abs((int)(green >> 24) - 204) <= 2 && ((green >> 8) & 255) > 200,
                "close at the current expansion frame " + green.ToString("X8"));
            manager.ClosePreview();
            foreach (var monitor in System.Windows.Forms.Screen.AllScreens)
            {
                var b = monitor.Bounds;
                if (b.Width < 360 || b.Height < 210) continue;
                pin = manager.PinBitmap(image, b.Right - 330, b.Top + 10, 1, "test");
                pin.UpdateLayout();
                var rect = pin.ImageBoundsForTest();
                manager.DeletePin(pin);
                overlay = Overlay();
                Check(overlay != null, "monitor edge dissolve");
                var bounds = Native.GetWindowRectSafe(new WindowInteropHelper(overlay).Handle);
                Check(bounds.Left >= b.Left && bounds.Top >= b.Top && bounds.Right <= b.Right &&
                    bounds.Bottom <= b.Bottom, "pin drift stays on its display");
                green = OverlayPixel(overlay, ReadOverlay(overlay), rect.Left + 240, rect.Top + 45);
                Check((green & 0xffffff) == 0x00ff00, "monitor edge position and colour");
                manager.ClosePreview();

                var right = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(other =>
                    other.Bounds.Left == b.Right && other.Bounds.Width >= 160 &&
                    Math.Min(other.Bounds.Bottom, b.Bottom) - Math.Max(other.Bounds.Top, b.Top) >= 200);
                if (right == null) continue;
                int top = Math.Max(right.Bounds.Top, b.Top) + 10;
                pin = manager.PinBitmap(image, b.Right - 160, top, 1, "test");
                manager.DeletePin(pin);
                overlay = Overlay();
                pixels = ReadOverlay(overlay);
                Check((OverlayPixel(overlay, pixels, b.Right - 80, top + 135) & 0xffffff) == 0x0000ff &&
                    (OverlayPixel(overlay, pixels, b.Right + 80, top + 135) & 0xffffff) == 0xffff00,
                    "a pin across adjacent displays keeps both halves");
                manager.ClosePreview();
                Console.WriteLine("PASS pin dissolve across " + monitor.DeviceName + " and " + right.DeviceName);
            }
        }

        private static void CheckPinDissolve(string dir)
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            int x = area.Left + area.Width / 3, y = area.Top + area.Height / 3;
            var image = PinManager.MakeDevPattern(320, 180);
            var cfg = new HelperConfig { PinSaveDir = dir, PinHistoryRetention = "forever",
                PinDissolveFollowSystem = false, PinDissolveStaggerMs = 200 };
            bool capturing = false;
            using (var manager = new PinManager(null, cfg, null, () => capturing, null))
            {
                manager.ApplyConfig(null);
                var pin = manager.PinBitmap(image, x, y, 1.5, "test");
                pin.DevKey("1");
                pin.DevKey("3");
                pin.RestoreOpacity(.6);
                pin.UpdateLayout();
                Rect rect = pin.ImageBoundsForTest();
                Check(pin.DevKey("ctrl+w") && !pin.IsVisible && manager.Count == 0, "Ctrl+W closes the real pin immediately");
                var overlay = Overlay();
                Check(overlay != null && overlay.IsVisible && !overlay.IsActive && !overlay.IsHitTestVisible,
                    "pin closes into a non-interactive overlay");
                var pixels = ReadOverlay(overlay);
                uint blue = OverlayPixel(overlay, pixels, rect.Left + rect.Width * .75, rect.Top + rect.Height * .25);
                uint green = OverlayPixel(overlay, pixels, rect.Left + rect.Width * .25, rect.Top + rect.Height * .75);
                Check(Math.Abs((int)(blue >> 24) - 153) <= 2 && (blue & 255) > 150 && (blue & 0xffff00) == 0 &&
                    ((green >> 8) & 255) > 150 && (green & 0xff00ff) == 0, "pin transform and opacity " +
                    blue.ToString("X8") + " " + green.ToString("X8"));
                Check(OverlayPixel(overlay, pixels, rect.Right + 36, rect.Top + rect.Height * .5) == 0,
                    "spare zoom area and desktop are transparent");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                PinHistoryTests.PumpUntil(() => clock.ElapsedMilliseconds > 340);
                Check(overlay.IsVisible && !pixels.SequenceEqual(ReadOverlay(overlay)), "pin release has moving particles");
                PinHistoryTests.PumpUntil(() => Overlay() == null);
                Check(manager.InspectRecall().Count == 1, "normal close remains recallable");

                pin = manager.PinBitmap(image, x, y, 1, "clipboard");
                manager.DeletePin(pin);
                Check(Overlay() != null && manager.Count == 0 && manager.InspectRecall().Count == 1,
                    "clipboard delete dissolves without adding history");
                manager.PinBitmap(image, x + 80, y, 1, "test").DevKey("esc");
                Check(Application.Current.Windows.OfType<PinDissolveWindow>().Count() == 2,
                    "rapid closes finish independently");
                var previous = cfg.Clone();
                cfg.PinDissolveEnabled = false;
                manager.ApplyConfig(previous);
                manager.PinBitmap(image, x, y, 1, "test").Close();
                manager.DeletePin(manager.PinBitmap(image, x, y, 1, "clipboard"));
                Check(Overlay() == null && manager.Count == 0, "disabled cancels existing and skips new pin effects");
                previous = cfg.Clone();
                cfg.PinDissolveEnabled = true;
                manager.ApplyConfig(previous);
                capturing = true;
                manager.PinBitmap(image, x, y, 1, "test").Close();
                Check(Overlay() == null, "no pin overlay during capture");
                capturing = false;
                pin = manager.PinBitmap(image, x, y, 1, "test");
                manager.ToggleHideAllPins();
                pin.Close();
                Check(Overlay() == null, "hidden pins never resurface");
                manager.PinBitmap(image, x, y, 1, "test").Close();
                Check(Overlay() != null, "window-level close dissolves");
                manager.ToggleHideAllPins();
                Check(Overlay() == null, "hide command stops particles when the last pin was closed");
                manager.PinBitmap(image, x, y, 1, "test").Close();
                manager.PinBitmap(image, x, y, 1, "test");
                manager.CloseAllPins();
                Check(Overlay() == null && manager.Count == 0, "bulk cleanup stops all overlays");
                CheckPinDissolveGeometry(manager, image, x, y);
            }
            Console.WriteLine("PASS pin close, opacity, rotation, flip, zoom, clipboard discard, rapid close and cleanup");
        }

        internal static void RunDesktop()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dsh-preview-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var cfg = new HelperConfig { PinSaveDir = dir, PinHistoryRetention = "forever", PinDissolveEnabled = false };
                string first = Save(dir, 1, 240, 1440);
                string second = Save(dir, 2, 300, 128);
                string position = Path.Combine(dir, "preview.position");
                CheckDisplays(dir);
                bool capturing = true;
                using (var manager = new PinManager(null, cfg, null, () => capturing, null))
                {
                    manager.PreviewPositionFile = position;
                    manager.ApplyConfig(null);
                    manager.PreviewShortcut.Pressed();
                    Check(!(bool)manager.DevState()["previewOpen"], "suppress during capture");
                    capturing = false;
                    var window = Open(manager, second);
                    var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                        { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                    window.RaiseEvent(wheel);
                    Check(wheel.Handled, "wheel routed");
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == first);
                    manager.HandlePinMouseDown(window.BoundsPx.Left - 1, window.BoundsPx.Top);
                    Check(!window.IsVisible && manager.Count == 0, "outside click closes without pinning");
                    manager.OpenForTest();
                    manager.ClosePreview(); // Before the directory scan can present a frame.
                    window = Open(manager, first);
                    var before = cfg.Clone();
                    cfg.PinPreviewCurves = "0,1,0,1|0,0,1,1";
                    cfg.PinPreviewPressMs = 200;
                    cfg.PinPreviewExpandAuto = false;
                    cfg.PinPreviewExpandMs = 370;
                    manager.ApplyConfig(before);
                    Check(window.Timing.PressMs == 200, "live press duration");
                    Check(window.IsVisible && Math.Abs(window.Timing.Press.Ease(.125) - .875) < .000001,
                        "apply new press easing to the open preview");
                    KeyPress(window, Key.Enter);
                    PinHistoryTests.PumpUntil(() => manager.Count == 1);
                    var pin = manager.PinByIndex(0);
                    Check(pin.HistoryFilePath == first && pin.WidthPx == 240 && pin.HeightPx == 1440, "selected original");
                    CheckOpening(pin, window);
                    var edited = cfg.Clone();
                    cfg.PinPreviewCurves = before.PinPreviewCurves;
                    cfg.PinPreviewPressMs = before.PinPreviewPressMs;
                    cfg.PinPreviewExpandAuto = before.PinPreviewExpandAuto;
                    cfg.PinPreviewExpandMs = before.PinPreviewExpandMs;
                    manager.ApplyConfig(edited);
                    string latest = Save(dir, 3, 400, 200);
                    CheckPinWheel(manager, pin, first, second);
                    pin.DevWheel(1200, false);
                    PinHistoryTests.PumpUntil(() => pin.ScaleFactor > 1);
                    pin.RestoreOpacity(.6);
                    pin.SetClickThrough(true);
                    window = Open(manager, first);
                    KeyPress(window, Key.Up);
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == second);
                    KeyPress(window, Key.Escape);
                    Check(!window.IsVisible && manager.Count == 1, "Escape does not pin");
                    Check(manager.InspectRecall().Select(item => item.HistoryPath).SequenceEqual(new[] { latest, second }),
                        "cancelled selection stays available to Alt+W in its original order");
                    window = Open(manager, second);
                    KeyPress(window, Key.Down);
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == first);
                    window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                        { RoutedEvent = UIElement.PreviewMouseRightButtonDownEvent });
                    Check(!window.IsVisible && manager.Count == 1, "right-click does not pin");
                    window = Open(manager, first);
                    KeyPress(window, Key.Enter);
                    PinHistoryTests.PumpUntil(() => pin.OpeningForTest != null || !window.IsVisible);
                    Check(!SystemParameters.ClientAreaAnimation || pin.OpeningForTest != null, "repin transition");
                    Check(!manager.QueuePreviewWheel(new Native.POINT(window.BoundsPx.Left + 1, window.BoundsPx.Top + 1), -120),
                        "pin owns wheel as soon as expansion starts");
                    pin.DevWheel(-120, false);
                    Check(pin.OpeningForTest == null && !window.IsVisible, "wheel takes over during transfer");
                    PinHistoryTests.PumpUntil(() => pin.ScaleFactor < 1);
                    pin.DevResetSizeAndOpacity();
                    Check(manager.Count == 1 && manager.PinByIndex(0) == pin && pin.IsVisible && !pin.ClickThrough &&
                        pin.PinOpacity == 1 && pin.ScaleFactor == 1 && pin.HistoryFilePath == first,
                        "resume the same image, restore defaults, no duplicates");
                    manager.PinShortcut.Pressed();
                    PinHistoryTests.PumpUntil(() => manager.Count == 2);
                    Check(manager.PinByIndex(1).HistoryFilePath == latest && manager.PinByIndex(1).OpeningForTest == null,
                        "Alt+W order and immediate display preserved");
                    window = Open(manager, first);
                    KeyPress(window, Key.Up);
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == second);
                    KeyPress(window, Key.Down);
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == first);
                    KeyPress(window, Key.Enter);
                    PinHistoryTests.PumpUntil(() => pin.OpeningForTest != null || !window.IsVisible);
                    int left = pin.LeftPx, top = pin.TopPx;
                    pin.DevDragBegin(left, top);
                    pin.DevDragMove(left + 7, top + 5);
                    pin.DevDragEnd();
                    Check(pin.OpeningForTest == null && !window.IsVisible && pin.LeftPx == left + 7 &&
                        pin.TopPx == top + 5, "drag takes over after confirming a moving selection");
                    Check(manager.Count == 2 && manager.PinByIndex(1) == pin && Directory.GetFiles(dir, "*.png").Length == 3,
                        "Alt+W does not replace the preview selection or duplicate history");
                    window = Open(manager, first);
                    KeyPress(window, Key.Up);
                    PinHistoryTests.PumpUntil(() => manager.PreviewSelectionForTest == second);
                    window = Open(manager, second); // Repeated Alt+E while still open.
                    window.Close(); // Window-level close, as on deactivation.
                }
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    manager.PreviewPositionFile = position;
                    manager.ApplyConfig(null);
                    var window = Open(manager, second);
                    var previous = cfg.Clone();
                    cfg.PinSaveDir = Path.Combine(dir, "empty");
                    manager.ApplyConfig(previous);
                    Check(!window.IsVisible, "directory change dismisses preview");
                }
                Check(!File.Exists(position), "directory change clears saved selection");
                CheckDissolve(dir, Directory.GetFiles(dir, "*.png").OrderByDescending(f => f).First());
                CheckPinDissolve(Path.Combine(dir, "pin-exit"));
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine("PASS preview outside click, Escape, right click, repeated hotkey, restart, Enter, repin and Alt+W");
        }
    }
}
