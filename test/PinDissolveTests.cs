using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal static class PinDissolveTests
    {
        private static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Preview particles: " + test);
        }

        private static ImageBrush Brush(int color)
        {
            var data = Enumerable.Repeat(color, 64).ToArray();
            var source = BitmapSource.Create(8, 8, 96, 96, PixelFormats.Pbgra32, null, data, 32);
            var brush = new ImageBrush(source);
            brush.Freeze();
            return brush;
        }

        private static PinDissolveScene Capture(bool pin, double scale, int count, double position, int distance)
        {
            int w = (int)(640 * scale), h = (int)(960 * scale);
            var layout = new PinPreviewLayout(w, h, scale, w / 2, h / 2);
            layout.Arrange(count, position, i => layout.Fit((int)(348 * scale), (int)(156 * scale)));
            var brushes = new[] { Brush(unchecked((int)0xffff0000)), Brush(unchecked((int)0xff00ff00)),
                Brush(unchecked((int)0xff0000ff)) };
            var surface = new PinPreviewWindow.Surface(layout, i => brushes[i % 3]);
            var work = new Native.RECT { Left = -w, Top = -h / 3, Right = 0, Bottom = h - h / 3 };
            surface.Update((int)Math.Floor(position + .5), count, false, null, work, "11:20:01");
            var entrance = Matrix.Identity;
            if (position % 1 != 0) entrance.ScaleAt(.96, .96, w / 2, h / 2);
            var scene = surface.CaptureDissolve(work, entrance, pin, distance);
            if (scene == null) return null;
            Check(scene.Width * scene.Height <= PinDissolveScene.PixelBudget && scene.Bounds.Left >= work.Left &&
                scene.Bounds.Top >= work.Top && scene.Bounds.Right <= work.Right && scene.Bounds.Bottom <= work.Bottom,
                "bounds in a negative-origin monitor and pixel budget");
            return scene;
        }

        private static void CheckScene(bool pin)
        {
            var cfg = new HelperConfig();
            var scene = Capture(pin, 1, 3, 1, cfg.PinDissolveDistance);
            Check(scene.Tiles.Select(t => t.Index).SequenceEqual(pin ? new[] { 0, 2 } : new[] { 0, 1, 2 }),
                "only the selected image is excluded on pin");
            var pixels = scene.Rasterize();
            int center = (-320 - scene.Bounds.Left) + (160 - scene.Bounds.Top) * scene.Width;
            Check(pixels[center] == (pin ? 0 : unchecked((int)0xff00ff00)), "selected image at its original position");
            if (pin)
                for (int y = -80; y <= 80; y++)
                    for (int x = -184; x <= 184; x++)
                        Check(pixels[center + y * scene.Width + x] == 0, "no duplicate, outline or time badge");
            var original = (int[])pixels.Clone();
            var field = new PinDissolveField(scene, pixels, cfg, 50, CancellationToken.None);
            Check(field.Count > 1000 && field.Count <= PinDissolveField.MaxCells &&
                Math.Abs(100.0 * field.ParticleCount / field.Count - cfg.PinDissolveDensity) < 5, "bounded density");
            Check(field.DurationMs == cfg.PinDissolveDurationMs, "default cards start together");
            field.Render(0);
            Check(field.Frame.SequenceEqual(original), "first frame unchanged");
            field.Render(.48f);
            Check(!field.Frame.SequenceEqual(original) && field.Frame.Any(p => p != 0), "progressive release");
            foreach (uint color in field.Frame.Select(p => (uint)p))
            {
                uint alpha = color >> 24;
                Check((color >> 16 & 255) <= alpha && (color >> 8 & 255) <= alpha && (color & 255) <= alpha,
                    "premultiplied alpha");
            }
            field.Render(1);
            Check(field.Frame.All(p => p == 0), "transparent last frame");
        }

        // Compare the still-image mask, without counting airborne grains.
        private static double Difference(int[] pixels, PinDissolveScene scene, int dx, int dy)
        {
            var r = scene.Source;
            int changed = 0, samples = 0;
            for (int y = r.Y; y < r.Y + r.Height - dy; y += 2)
                for (int x = r.X; x < r.X + r.Width - dx; x += 2)
                {
                    int i = y * scene.Width + x;
                    if (pixels[i] != pixels[i + dy * scene.Width + dx]) changed++;
                    samples++;
                }
            return (double)changed / samples;
        }

        private static void CheckTearTransform()
        {
            // Non-square, offset tile on a high-DPI scene, with a rotated sampler.
            var bounds = new Rect(37, 21, 1600, 960);
            var cfg = new HelperConfig { PinDissolvePattern = "patches", PinDissolveTearScale = 100 };
            var original = new PinDissolveNoise(bounds, 1.5, new Random(56), cfg);
            double fx, fy, curl, x, y, c;
            double centre = original.Sample(837, 501, out fx, out fy, out curl);
            foreach (int scale in new[] { 25, 100, 300 })
            {
                cfg.PinDissolveTearScale = scale;
                cfg.PinDissolveOffsetX = cfg.PinDissolveOffsetY = 0;
                var zoom = new PinDissolveNoise(bounds, 1.5, new Random(56), cfg);
                Check(zoom.Sample(837, 501, out x, out y, out c) == centre, "scale about the tile centre");
                cfg.PinDissolveOffsetX = 25;
                cfg.PinDissolveOffsetY = -10;
                var shifted = new PinDissolveNoise(bounds, 1.5, new Random(56), cfg);
                Check(shifted.Sample(1237, 405, out x, out y, out c) == centre, "zoom about the shifted centre");
                double expected = original.Sample(837 + 1200.0 / scale, 501 - 2400.0 / scale, out x, out y, out c);
                double shape = shifted.Sample(1249, 381, out x, out y, out c);
                Check(Math.Abs(expected - shape) < 1e-10, "scale and offset in image axes");
                original.Sample(1249, 381, out fx, out fy, out curl);
                Check(x == fx && y == fy && c == curl, "wind and swirl stay in place");
            }
        }

        private static void CheckLargePin()
        {
            var rect = new Rect(0, 0, 1600, 1360);
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open()) dc.DrawRectangle(Brushes.White, null, rect);
            var desktop = new Native.RECT { Left = -1100, Top = -390, Right = 2740, Bottom = 1770 };
            var cfg = new HelperConfig { PinDissolvePattern = "patches" };
            var scene = new PinDissolveScene(drawing, new[] { new PinPreviewTile { Bounds = rect } },
                0, false, 1.5, new Native.RECT(), desktop, cfg.PinDissolveDistance);
            var original = scene.Rasterize();
            var mask = (int[])original.Clone();
            var field = new PinDissolveField(scene, mask, cfg, 193, CancellationToken.None);
            field.Render(.245f);
            // The old horizontal/vertical waves repeated at these offsets.
            int dx = (int)Math.Round(scene.PixelsPerDip * 42 * 2 * Math.PI);
            int dy = (int)Math.Round(scene.PixelsPerDip * 35 * 2 * Math.PI);
            Check(Difference(mask, scene, dx, 0) > .36 && Difference(mask, scene, 0, dy) > .36,
                "large pin does not repeat in rows or columns");
            Check(Difference(mask, scene, 1, 0) < .2, "neighbouring pixels still form coherent patches");
            var stepped = new PinDissolveField(scene, (int[])original.Clone(), cfg, 193, CancellationToken.None);
            stepped.Render(.12f);
            stepped.Render(.245f);
            Check(stepped.Frame.SequenceEqual(field.Frame), "skipping frames keeps the same contour and grain paths");

            cfg.PinDissolvePattern = "edges";
            var r = scene.Source;
            foreach (int seed in new[] { 193, 534 })
            {
                var edges = (int[])original.Clone();
                field = new PinDissolveField(scene, edges, cfg, seed, CancellationToken.None);
                field.Render(.211f);
                double sum = 0, squares = 0;
                int columns = 0;
                // Measure the erosion depth across the central half of the
                // upper edge. Exclude corners so the sides cannot bias it.
                for (int x = r.Width / 4; x < r.Width * 3 / 4; x++)
                {
                    int depth = 0;
                    for (int y = 0; y < r.Height / 2; y++)
                        if (edges[(r.Y + y) * scene.Width + r.X + x] == 0) depth++;
                    sum += depth;
                    squares += depth * depth;
                    columns++;
                }
                double mean = sum / columns;
                Check(mean > .06 * r.Height && mean < .32 * r.Height, "edges retreat before the centre");
                Check(Math.Sqrt(squares / columns - mean * mean) > .022 * r.Height, "varied edge depths");
                Check(edges[(r.Y + r.Height / 2) * scene.Width + r.X + r.Width / 2] != 0,
                    "pin centre still intact");
            }
        }

        internal static void Run()
        {
            CheckTearTransform();
            CheckLargePin();
            CheckScene(false);
            CheckScene(true);
            Check(Capture(true, 1, 1, 0, 100) == null, "no neighbours, no overlay");
            var scene = Capture(false, 1, 1, 0, 100);
            var cfg = new HelperConfig { PinDissolveDurationMs = 200, PinDissolveStaggerMs = 200 };
            var field = new PinDissolveField(scene, scene.Rasterize(), cfg, 13, CancellationToken.None);
            Check(field.DurationMs == 200, "no delay on one image");
            var directions = new[] { "up", "down", "left", "right", "outward", "smart" };
            var patterns = new[] { "center", "edges", "together", "patches" };
            for (int i = 0; i < directions.Length; i++)
            {
                cfg.PinDissolvePattern = patterns[i % patterns.Length];
                cfg.PinDissolveTearScale = i % 2 == 0 ? 25 : 300;
                cfg.PinDissolveOffsetX = i % 2 == 0 ? -100 : 100;
                cfg.PinDissolveOffsetY = -cfg.PinDissolveOffsetX;
                cfg.PinDissolveDirection = directions[i];
                cfg.PinDissolveSizeTenths = i % 2 == 0 ? 5 : 60;
                cfg.PinDissolveDensity = i % 2 == 0 ? 10 : 100;
                cfg.PinDissolveWind = cfg.PinDissolveSwirl = cfg.PinDissolveVariation = 100;
                cfg.PinDissolveDistance = 300;
                scene = Capture(true, i % 2 == 0 ? 1.5 : 3, 6, 2.7, cfg.PinDissolveDistance);
                Check(scene.Tiles.All(tile => tile.Index != 3), "moving selection excluded");
                field = new PinDissolveField(scene, scene.Rasterize(), cfg, i, CancellationToken.None);
                Check(field.DurationMs == 400, "stagger bounded over all visible cards");
                Check(field.Count <= PinDissolveField.MaxCells && field.ParticleCount > 0, "high DPI cost limit");
                field.Render(.45f);
                field.Render(.85f);
                field.Render(1);
                Check(field.Frame.All(p => p == 0), "clean exit at limits");
            }
            Console.WriteLine("PASS preview particle source, alpha, neighbours, frame budgets, high DPI and parameter limits");
        }
    }
}
