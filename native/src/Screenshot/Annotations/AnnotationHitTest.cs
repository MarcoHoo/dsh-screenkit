using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal static class AnnotationHitTest
    {
        public static int Handle(ScreenshotAnnotation a, int px, int py, double scale)
        {
            if (a == null) return -1;
            Point[] pts = AnnotationTransform.Handles(a);
            double radius = 10.0 * scale;
            double best = radius * radius; int hit = -1;
            for (int i = 0; i < pts.Length && i < 8; i++)
            {
                double dx = px - pts[i].X, dy = py - pts[i].Y; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = i; }
            }
            return hit;
        }

        public static bool Body(ScreenshotAnnotation a, int px, int py, double scale, BitmapSource snapshot = null)
        {
            if (a == null) return false;
            // Fixed ink lets clicks through. Erased pixels still block hits on older marks.
            if (!a.IsSelectable && a.Kind != ScreenshotTool.Eraser) return false;
            if (a.Kind == ScreenshotTool.Text) return Text(a, px, py, scale);
            var point = new Point(px, py);
            double tol = 4.0 * scale;
            // Never render a blur or mosaic just to check the cursor.
            if (a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur)
                return Rect.Inflate(AnnotationTransform.Bounds(a), tol, tol).Contains(point);

            // Use the same vector paths as export, including arrowheads.
            // Hollow interiors stay available for drawing.
            var drawing = a.GetDrawing(snapshot);
            if (a.Kind == ScreenshotTool.Eraser)
            {
                // DrawEraser restores the snapshot inside a PushClip group.
                foreach (Drawing child in drawing.Children)
                {
                    var clip = child as DrawingGroup;
                    if (clip != null && clip.ClipGeometry != null && clip.ClipGeometry.FillContains(point)) return true;
                }
                return false;
            }
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
                tol = Math.Max(tol, 8.0 * scale - a.WidthPx / 2);
            Rect bounds = drawing.Bounds;
            if (bounds.IsEmpty || !Rect.Inflate(bounds, tol, tol).Contains(point)) return false;
            foreach (Drawing child in drawing.Children)
            {
                var part = child as GeometryDrawing;
                if (part == null) continue;
                if (part.Brush != null && part.Geometry.FillContains(point)) return true;
                var pen = new Pen(Brushes.Black, (part.Pen == null ? 0 : part.Pen.Thickness) + 2 * tol);
                pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
                pen.LineJoin = PenLineJoin.Round;
                if (part.Geometry.StrokeContains(pen, point)) return true;
            }
            return false;
        }

        public static bool Text(ScreenshotAnnotation a, int px, int py, double scale)
        {
            if (a == null || a.Kind != ScreenshotTool.Text) return false;
            double W = Math.Max(1.0, a.TextWidthPx);
            double H = 2.0 * (a.CenterY - a.Y);
            if (H < 1.0) H = Math.Max(a.FontSizePx * 1.3, 20.0 * scale);
            double cx = a.CenterX, cy = a.CenterY;
            if (Math.Abs(cx) < 0.001 && Math.Abs(cy) < 0.001) { cx = a.X + W / 2.0; cy = a.Y + H / 2.0; }
            double rad = a.AngleDeg * Math.PI / 180.0, cos = Math.Cos(rad), sin = Math.Sin(rad);
            double dx = px - cx, dy = py - cy;
            double ux = cos * dx + sin * dy, uy = -sin * dx + cos * dy;
            double pad = 4.0 * scale;
            return Math.Abs(ux) <= W / 2.0 + pad && Math.Abs(uy) <= H / 2.0 + pad;
        }
    }
}
