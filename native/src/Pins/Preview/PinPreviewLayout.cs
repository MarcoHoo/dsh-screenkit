using System;
using System.Windows;

namespace DshScreenKit
{
    internal struct PinPreviewTile
    {
        internal int Index;
        internal Rect Bounds;
        internal double Opacity, Focus;

        internal double CornerRadius(double scale)
        {
            return Math.Min((7.5 + 2.5 * Focus) * scale, Math.Min(Bounds.Width, Bounds.Height) * 0.12);
        }
    }

    // Physical pixels relative to the work area of just one monitor. A fixed
    // pivot keeps a narrow portrait and a wide capture under the same cursor.
    internal sealed class PinPreviewLayout
    {
        private readonly double _width, _height, _gap, _margin;
        internal readonly double X, Y, Scale, MaxWidth, MaxHeight;
        private readonly PinPreviewTile[] _start = new PinPreviewTile[6];
        private readonly PinPreviewTile[] _end = new PinPreviewTile[6];
        internal readonly PinPreviewTile[] Tiles = new PinPreviewTile[6];
        internal int Count { get; private set; }

        internal static Native.RECT Viewport(Native.POINT cursor, Native.RECT work, double scale)
        {
            // Only allocate a layered strip. Never use virtual desktop bounds,
            // even for negative coordinates or vertically offset monitors.
            // Leave a gutter for the index badge next to a one-line capture.
            int width = Math.Min(work.Width, (int)Math.Ceiling(640 * scale));
            int left = Math.Max(work.Left, Math.Min(work.Right - width, cursor.X - width / 2));
            return new Native.RECT { Left = left, Right = left + width, Top = work.Top, Bottom = work.Bottom };
        }

        internal PinPreviewLayout(int width, int height, double scale, int cursorX, int cursorY)
        {
            Scale = scale;
            _width = width;
            _height = height;
            _margin = Math.Min(16 * scale, Math.Min(width, height) * 0.035);
            _gap = Math.Min(16 * scale, height * 0.02);
            MaxWidth = Math.Min(420 * scale, width - 2 * _margin);
            MaxHeight = Math.Min(300 * scale, height * 0.30);
            double guardX = MaxWidth / 2 + _margin;
            double guardY = MaxHeight / 2 + _margin + Math.Min(MaxHeight * 0.52, height * 0.15);
            X = Math.Max(guardX, Math.Min(width - guardX, cursorX));
            Y = Math.Max(guardY, Math.Min(height - guardY, cursorY));
        }

        internal Size Fit(int width, int height)
        {
            double ratio = Math.Min(1, Math.Min(MaxWidth / width, MaxHeight / height));
            return new Size(width * ratio, height * ratio);
        }

        private static double Mix(double a, double b, double t) { return a + (b - a) * t; }

        // Interpolate edges between two complete, non-overlapping arrangements.
        // A different height on either side therefore cannot cause a collision
        // halfway through a step. Both arrangements use the actual aspect ratios.
        internal void Arrange(int length, double position, Func<int, Size> size)
        {
            if (length == 0) { Count = 0; return; }
            int a = (int)Math.Floor(position), b = (int)Math.Ceiling(position);
            int first = Math.Max(0, a - 2);
            Count = Math.Min(length, b + 3) - first;
            Place(_start, first, a, size);
            if (a != b) Place(_end, first, b, size);
            double t = position - a;
            double fade = t * t * (3 - 2 * t);
            for (int i = 0; i < Count; i++)
            {
                var p = _start[i];
                if (a != b)
                {
                    var q = _end[i];
                    var r = p.Bounds;
                    var s = q.Bounds;
                    p.Bounds = new Rect(Mix(r.X, s.X, t), Mix(r.Y, s.Y, t),
                        Mix(r.Width, s.Width, t), Mix(r.Height, s.Height, t));
                    p.Opacity = Mix(p.Opacity, q.Opacity, fade);
                    p.Focus = Mix(p.Focus, q.Focus, fade);
                }
                Tiles[i] = p;
            }
        }

        private void Place(PinPreviewTile[] tiles, int first, int selected, Func<int, Size> size)
        {
            Size center = size(selected);
            int slot = selected - first;
            tiles[slot] = new PinPreviewTile {
                Index = selected, Opacity = 1, Focus = 1,
                Bounds = new Rect(X - center.Width / 2, Y - center.Height / 2, center.Width, center.Height)
            };
            double area = Math.Max(center.Width * center.Height, MaxWidth * MaxHeight * 0.12);
            for (int direction = -1; direction <= 1; direction += 2)
            {
                double offset = center.Height / 2;
                double remaining = (direction < 0 ? Y : _height - Y) - offset - _margin;
                for (int distance = 1; distance <= 3; distance++)
                {
                    int i = slot + direction * distance;
                    if (i < 0 || i >= Count) break;
                    Size image = size(first + i);
                    // Limit area as well as dimensions so a landscape neighbour
                    // doesn't dominate a portrait. Keep tiny neighbours legible.
                    double factor = distance == 1 ? 0.78 : distance == 2 ? 0.59 : 0.45;
                    factor *= Math.Min(1, Math.Sqrt(area / (image.Width * image.Height)));
                    double opacity = distance == 1 ? 0.56 : distance == 2 ? 0.235 : 0;
                    double needed = _gap + image.Height * factor;
                    double fit = Math.Max(0, Math.Min(1, remaining / needed));
                    if (distance == 1 && i + direction >= 0 && i + direction < Count)
                    {
                        Size next = size(first + i + direction);
                        double both = needed + _gap + next.Height * 0.59 *
                            Math.Min(1, Math.Sqrt(area / (next.Width * next.Height)));
                        fit = Math.Min(fit, Math.Max(0.86, remaining / both));
                    }
                    // At an edge, fade the outermost neighbour away instead of
                    // letting a sliver of it spill onto an adjacent monitor.
                    opacity *= Math.Max(0, Math.Min(1, (fit - 0.18) / 0.45));
                    double w = image.Width * factor * fit, h = image.Height * factor * fit;
                    offset += _gap * fit;
                    tiles[i] = new PinPreviewTile {
                        Index = first + i, Opacity = opacity,
                        Bounds = new Rect(X - w / 2, Y + direction * offset - (direction < 0 ? h : 0), w, h)
                    };
                    offset += h;
                    remaining -= needed * fit;
                }
            }
        }

        // Place the entire measured label after arranging the pictures. The
        // label never changes the selected image's size or the scroll pivot.
        internal Rect PlaceBadge(int selected, Size size)
        {
            int slot = 0;
            while (slot < Count && Tiles[slot].Index != selected) slot++;
            if (slot == Count) return Rect.Empty;
            Rect r = Tiles[slot].Bounds;
            double w = size.Width, h = size.Height, gap = 9 * Scale;
            double x = r.Left + 7 * Scale, y = r.Top + 7 * Scale;
            if (r.Width < 2 * w || r.Height < 2 * h)
            {
                y = r.Top - Math.Max(0, (h - r.Height) / 2);
                if (r.Left >= w + gap || r.Right + gap + w <= _width)
                {
                    x = r.Left >= w + gap ? r.Left - gap - w : r.Right + gap;
                    if (r.Height < h)
                    {
                        MakeRoom(slot, -1, y - 3 * Scale);
                        MakeRoom(slot, 1, y + h + 3 * Scale);
                    }
                }
                else
                {
                    // A short, wide capture may leave no horizontal gutter.
                    // Reserve a row above it without moving the focus.
                    x = r.Left;
                    y = r.Top - gap - h;
                    if (y < 0) y = r.Bottom + gap;
                    if (y < r.Top) MakeRoom(slot, -1, y - gap);
                    else MakeRoom(slot, 1, y + h + gap);
                }
            }
            return new Rect(Math.Max(0, Math.Min(_width - w, Math.Round(x))),
                Math.Max(0, Math.Min(_height - h, Math.Round(y))), w, h);
        }

        private void MakeRoom(int slot, int direction, double edge)
        {
            for (int i = slot + direction; i >= 0 && i < Count; i += direction)
            {
                var tile = Tiles[i];
                Rect r = tile.Bounds;
                edge = Math.Max(0, Math.Min(_height, edge));
                if (direction < 0 ? r.Bottom <= edge : r.Top >= edge) break;
                double available = direction < 0 ? edge : _height - edge;
                double fit = r.Height <= available ? 1 : available / r.Height;
                double w = r.Width * fit, h = r.Height * fit;
                tile.Bounds = new Rect(X - w / 2, direction < 0 ? edge - h : edge, w, h);
                tile.Opacity *= fit;
                Tiles[i] = tile;
                edge += direction * (h + _gap);
            }
        }

        internal int HitTest(Point point)
        {
            for (int i = 0; i < Count; i++)
                if (Tiles[i].Opacity >= 0.08 && Tiles[i].Bounds.Contains(point)) return Tiles[i].Index;
            // A very thin capture can scale below one physical pixel. Expand
            // its input target into the gap, never over another visible image.
            for (int i = 0; i < Count; i++)
            {
                var tile = Tiles[i];
                if (tile.Opacity < 0.08) continue;
                var target = tile.Bounds;
                target.Inflate(Math.Max(0, 12 * Scale - target.Width / 2),
                    Math.Min(_gap / 2, Math.Max(0, 12 * Scale - target.Height / 2)));
                if (target.Contains(point)) return tile.Index;
            }
            return -1;
        }
    }
}
