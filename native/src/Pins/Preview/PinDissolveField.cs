using System;
using System.Threading;
using System.Windows;

namespace DshScreenKit
{
    // CPU compositor for the short-lived preview overlay. All coordinates
    // are in buffer pixels and all colours are premultiplied BGRA. A single
    // worker owns both arrays, even when frames are skipped.
    internal sealed class PinDissolveField
    {
        internal const int MaxCells = 112000;
        private struct Grain
        {
            internal int Patch, Color;
            internal float Start, Rate, X, Y, Dx, Dy, BendX, BendY, Size;
        }

        private readonly int _width, _height, _step, _right, _bottom;
        private readonly int[] _still;
        private readonly Grain[] _grains;
        private readonly float _fade, _halfSpread;
        private readonly uint _speckleSeed;
        private int _count;
        internal readonly int[] Frame;
        internal int Count { get { return _count; } }
        internal int ParticleCount { get; private set; }
        internal int DurationMs { get; private set; }

        // The same waves, drift and release times drive the settings sample.
        internal PinDissolveField(PinDissolveScene scene, int[] pixels, HelperConfig cfg, int seed, CancellationToken stop)
        {
            _width = scene.Width;
            _height = scene.Height;
            _still = pixels;
            Frame = new int[pixels.Length];
            _fade = cfg.PinDissolveFade / 100f;
            var r = scene.Source;
            _right = r.X + r.Width;
            _bottom = r.Y + r.Height;
            double scale = scene.PixelsPerDip;
            double size = cfg.PinDissolveSizeTenths * .1 * scale;
            // Limit both the number of moving grains and their combined fill
            // area. Sparse portions of the source never emit particles.
            _step = Math.Max(1, (int)Math.Floor(Math.Max(1.45 * scale, size * .88)));
            while (((r.Width + _step - 1) / _step) * ((r.Height + _step - 1) / _step) > MaxCells) _step++;
            _grains = new Grain[((r.Width + _step - 1) / _step) * ((r.Height + _step - 1) / _step)];

            var tiles = scene.Tiles;
            var random = new Random(seed);
            var fields = new PinDissolveNoise[tiles.Length];
            for (int i = 0; i < fields.Length; i++)
                fields[i] = new PinDissolveNoise(tiles[i].Bounds, scale, random, cfg);
            double travel = cfg.PinDissolveDistance * scale;
            double wind = cfg.PinDissolveWind * .01, swirl = cfg.PinDissolveSwirl * .01;
            double spread = cfg.PinDissolveVariation * .01;
            int stagger = tiles.Length > 1 ? cfg.PinDissolveStaggerMs : 0;
            DurationMs = cfg.PinDissolveDurationMs + stagger;
            // Larger samples still produce one moving grain, but their pixels
            // break away individually over the same 7.5% release window.
            double split = _step > 1 ? .06 : 0;
            _halfSpread = (float)(.5 * split * cfg.PinDissolveDurationMs / DurationMs);
            _speckleSeed = (uint)random.Next();
            int slot = 0;
            for (int y = r.Y; y < _bottom; y += _step)
            {
                stop.ThrowIfCancellationRequested();
                while (slot + 1 < tiles.Length && y > (tiles[slot].Bounds.Bottom + tiles[slot + 1].Bounds.Top) * .5)
                    slot++;
                var tile = tiles[slot];
                var field = fields[slot];
                var bounds = tile.Bounds;
                double delay = tiles.Length > 1 ? (double)stagger * slot / (tiles.Length - 1) : 0;
                int side = scene.Pinning ? Math.Sign(tile.Index - scene.Selected) : 0;
                int blockHeight = Math.Min(_step, _bottom - y);
                for (int x = r.X; x < _right; x += _step)
                {
                    int blockWidth = Math.Min(_step, _right - x);
                    int patch = y * _width + x;
                    int color = pixels[patch + random.Next(blockHeight) * _width + random.Next(blockWidth)];
                    if (color == 0)
                    {
                        // Include one-pixel strokes, antialiased corners and the badge.
                        for (int j = 0; j < blockHeight && color == 0; j++)
                            for (int i = 0; i < blockWidth && color == 0; i++) color = pixels[patch + j * _width + i];
                        if (color == 0) continue;
                    }

                    double cx = x + .5 * blockWidth, cy = y + .5 * blockHeight;
                    double nx = (cx - bounds.Left) / bounds.Width * 2 - 1;
                    double ny = (cy - bounds.Top) / bounds.Height * 2 - 1;
                    double radius = Math.Sqrt(nx * nx + ny * ny);
                    double fx, fy, curl;
                    double shape = field.Sample(cx, cy, out fx, out fy, out curl);
                    double front;
                    switch (cfg.PinDissolvePattern)
                    {
                        case "center": front = radius * .69 + .15 * shape; break;
                        case "edges":
                            double depth = Math.Max(0, 1 - Math.Max(Math.Abs(nx), Math.Abs(ny)));
                            front = depth + (.18 + .72 * depth * (1 - depth)) * shape;
                            break;
                        case "together": front = 0; break;
                        default: front = .46 + .56 * shape; break;
                    }
                    double start = Math.Min(.475, .51 * Math.Max(0, front)) + .5 * split + (.075 - split) * random.NextDouble();
                    double life = Math.Min(1 - start, (.54 + .46 * random.NextDouble()) * (1 - .44 * start));
                    var grain = new Grain {
                        Patch = patch,
                        Start = (float)((delay + start * cfg.PinDissolveDurationMs) / DurationMs),
                        Rate = (float)(DurationMs / (life * cfg.PinDissolveDurationMs))
                    };
                    if (random.Next(100) < cfg.PinDissolveDensity)
                    {
                        double dx = nx / Math.Max(.12, radius), dy = ny / Math.Max(.12, radius);
                        switch (cfg.PinDissolveDirection)
                        {
                            case "up": dx = 0; dy = -1; break;
                            case "down": dx = 0; dy = 1; break;
                            case "left": dx = -1; dy = 0; break;
                            case "right": dx = 1; dy = 0; break;
                            case "smart":
                                if (side != 0) { dx *= .34; dy = side; }
                                else { dx *= .56; dy = dy * .48 - .18; }
                                break;
                        }
                        double speed = .28 + .58 * random.NextDouble();
                        double angle = .16 + wind * .40;
                        grain.X = (float)(x + blockWidth * random.NextDouble() - .5);
                        grain.Y = (float)(y + blockHeight * random.NextDouble() - .5);
                        grain.Dx = (float)(travel * (speed * dx + wind * .42 * fx + angle * (random.NextDouble() - .5)));
                        grain.Dy = (float)(travel * (speed * dy + wind * .42 * fy + angle * (random.NextDouble() - .5)));
                        grain.BendX = (float)(travel * swirl * (.33 * fy + .14 * curl));
                        grain.BendY = (float)(travel * swirl * (-.33 * fx + .13 * curl));
                        grain.Size = (float)(size * (1 + spread * (random.NextDouble() * 1.45 - .77)));
                        grain.Color = color;
                        ParticleCount++;
                    }
                    _grains[_count++] = grain;
                }
            }
        }

        // t is monotonic, measured from the first frame, independent of FPS.
        internal void Render(float t)
        {
            if (t <= 0) { Array.Copy(_still, Frame, Frame.Length); return; }
            for (int i = 0; i < _count; i++)
            {
                if (_grains[i].Patch < 0 || t < _grains[i].Start - _halfSpread) continue;
                int offset = _grains[i].Patch;
                int w = Math.Min(_step, _right - offset % _width);
                int h = Math.Min(_step, _bottom - offset / _width);
                if (t >= _grains[i].Start + _halfSpread)
                {
                    _grains[i].Patch = -1;
                    for (int y = 0; y < h; y++, offset += _width)
                        for (int x = offset; x < offset + w; x++) _still[x] = 0;
                    continue;
                }
                int threshold = (int)(128 + 128 * (t - _grains[i].Start) / _halfSpread);
                for (int y = 0; y < h; y++, offset += _width)
                    for (int x = offset; x < offset + w; x++)
                    {
                        // Fixed pixel order across frames, including skipped frames.
                        uint rank = unchecked(((uint)x ^ _speckleSeed) * 0x9e3779b1U);
                        rank = unchecked((rank ^ (rank >> 16)) * 0x85ebca77U);
                        if ((rank >> 24) < threshold) _still[x] = 0;
                    }
            }
            Array.Copy(_still, Frame, Frame.Length);
            if (t >= 1) return;
            for (int i = 0; i < _count; i++)
            {
                if (t < _grains[i].Start || _grains[i].Color == 0) continue;
                var g = _grains[i];
                float age = (t - g.Start) * g.Rate;
                if (age >= 1) { _grains[i].Color = 0; continue; }
                float drift = age * (1.55f - .55f * age);
                float curl = 4 * age * (1 - age);
                float x = g.X + g.Dx * drift + g.BendX * curl;
                float y = g.Y + g.Dy * drift + g.BendY * curl;
                float fade = Math.Min(1, (1 - age) / (.32f + .68f * _fade));
                fade *= fade * (3 - 2 * fade);
                float size = g.Size * (1 - .55f * age * age);
                Scatter(x, y, size, g.Color, fade);
            }
        }

        // Subpixel coverage avoids snapping and flicker with particles smaller
        // than a pixel. Larger grains have a soft, round edge.
        private void Scatter(float x, float y, float size, int color, float fade)
        {
            if (size <= 1.6f)
            {
                if (x < 0 || y < 0 || x >= _width - 1 || y >= _height - 1) return;
                int ix = (int)x, iy = (int)y;
                int p = iy * _width + ix;
                float a = x - ix, b = y - iy;
                float energy = size * fade * 260;
                Blend(p, color, (int)((1 - a) * (1 - b) * energy));
                Blend(p + 1, color, (int)(a * (1 - b) * energy));
                Blend(p + _width, color, (int)((1 - a) * b * energy));
                Blend(p + _width + 1, color, (int)(a * b * energy));
                return;
            }
            float radius = .5f * size + .46f;
            int left = Math.Max(0, (int)(x - radius)), right = Math.Min(_width - 1, (int)(x + radius));
            int top = Math.Max(0, (int)(y - radius)), bottom = Math.Min(_height - 1, (int)(y + radius));
            float scale = 256 * fade / (2 * radius - 1);
            for (int j = top; j <= bottom; j++)
            {
                float band = radius * radius - (j - y) * (j - y);
                for (int i = left; i <= right; i++)
                {
                    float delta = band - (i - x) * (i - x);
                    if (delta > 0) Blend(j * _width + i, color, (int)Math.Min(256 * fade, delta * scale));
                }
            }
        }

        private void Blend(int index, int color, int amount)
        {
            if (amount <= 0) return;
            uint a = (uint)Math.Min(256, amount);
            uint src = (uint)color, dst = (uint)Frame[index];
            uint inverse = 256 - (((src >> 24) * a + 255) >> 8);
            const uint mask = 0x00ff00ff;
            uint rb = (((src & mask) * a + (dst & mask) * inverse) >> 8) & mask;
            uint ag = (((src >> 8) & mask) * a + ((dst >> 8) & mask) * inverse) & ~mask;
            Frame[index] = (int)(rb | ag);
        }
    }
}
