using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    internal static class ScreenshotModuleTests
    {
        private static void Check(bool ok, string operation)
        {
            if (!ok) throw new InvalidOperationException(operation);
        }

        public static void Run()
        {
            var screen = new Native.RECT { Left = -3840, Top = -1080, Right = 1920, Bottom = 2160 };
            var area = SelectionGeometry.Between(2111, 1556, 259, 228);
            var absolute = ScreenshotSession.ScreenArea(screen, area);
            Check(absolute.X == -3581 && absolute.Y == -852 && absolute.Width == 1852 && absolute.Height == 1328, "negative origin");
            foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5, 3 })
            {
                double width = screen.Width / scale, height = screen.Height / scale + .25;
                var dip = SelectionGeometry.ToDip(area, screen.Width, screen.Height, width, height);
                int x, y;
                SelectionGeometry.ToPixels(dip.TopLeft, screen.Width, screen.Height, width, height, out x, out y);
                Check(x == area.X && y == area.Y, "DIP top left");
                SelectionGeometry.ToPixels(dip.BottomRight, screen.Width, screen.Height, width, height, out x, out y);
                Check(x == 2111 && y == 1556 && !SelectionGeometry.Contains(area, x, y), "DIP right edge");
                SelectionGeometry.ToPixels(new Point(-100, height + 500), screen.Width, screen.Height, width, height, out x, out y);
                Check(x == 0 && y == screen.Height, "clamped edges");
                for (int i = 0; i < 8; ++i)
                {
                    var center = SelectionHandles.Center(new Rect(area.X, area.Y, area.Width, area.Height), i);
                    var hit = SelectionHandles.Hit(area, (int)center.X, (int)center.Y, scale);
                    Check((int)hit == i + 1, "eight resize handles");
                    var drag = new SelectionGesture();
                    drag.BeginSelection(Gesture.Resize, area, (int)center.X, (int)center.Y, hit);
                    foreach (int offset in new[] { -9000, -10, 0, 20, 9000 })
                    {
                        var resized = drag.Adjust((int)center.X + offset, (int)center.Y + offset, screen.Width, screen.Height);
                        Check(resized.Width >= 1 && resized.Height >= 1 && resized.X >= 0 && resized.Y >= 0 &&
                            resized.X + resized.Width <= screen.Width && resized.Y + resized.Height <= screen.Height, "clamp crossing edges");
                    }
                    drag.End();
                    Check(drag.Previous == area && drag.Kind == Gesture.None, "restore drag");
                }
            }
            var top = SelectionGeometry.Move(area, -5000, -5000, screen.Width, screen.Height);
            Check(top.Width == area.Width && top.Height == area.Height && top.X == 0 && top.Y == 0, "clamped move");
            Check(SelectionGeometry.Nudge(top, Key.Right, true, false, screen.Width, screen.Height).Width == top.Width + 1, "keyboard resize");
            VerifyCursors();
            VerifyAnnotations();
            VerifySession();
            Console.WriteLine("PASS virtual desktop, seven DPI scales, gestures, annotation history and capture handoff");
        }

        private static int Composite(byte[] andMask, byte[] xorMask, int size, int x, int y, int background)
        {
            int index = y * (andMask.Length / size) + x / 8, bit = 128 >> (x % 8);
            return ((andMask[index] & bit) != 0 ? background : 0) ^ ((xorMask[index] & bit) != 0 ? 255 : 0);
        }

        private static void VerifyCursors()
        {
            foreach (int systemSize in new[] { 32, 40, 48, 64, 96, 128 })
            {
                int size = ScreenshotCursors.MaskSize(systemSize, 0);
                int c = size / 2;
                byte[] andMask, xorMask;
                foreach (bool text in new[] { false, true })
                {
                    ScreenshotCursors.BuildMasks(size, 0, text, out andMask, out xorMask);
                    Check(Composite(andMask, xorMask, size, c, c - 3, 0) == 255 &&
                        Composite(andMask, xorMask, size, c, c + 3, 255) == 0, "invert per pixel");
                    for (int offset = -3; offset <= 3; offset++)
                    {
                        int distance = Math.Abs(offset);
                        int edge = text ? 1 : 2;
                        int expected = distance < edge ? 191 : distance == edge ? 0 : 64;
                        Check(Composite(andMask, xorMask, size, c + offset, c + 4, 64) == expected,
                            "centered cursor fill and single-pixel outline");
                        if (!text) Check(Composite(andMask, xorMask, size, c - 4, c + offset, 64) == expected,
                            "matching crosshair arms");
                    }
                    Check(Composite(andMask, xorMask, size, c + 4, c, 255) == (text ? 255 : 0), "cross vs I-beam");
                }
                for (int d = 1; d <= SettingDefaults.MaxScreenshotStrokeWidth; d++)
                {
                    size = ScreenshotCursors.MaskSize(systemSize, d);
                    Check(size >= d + 2 && size >= systemSize, "room for the full brush ring " + d);
                    c = size / 2;
                    ScreenshotCursors.BuildMasks(size, d, false, out andMask, out xorMask);
                    int lo = c - d / 2, hi = lo + d - 1;
                    Check(Composite(andMask, xorMask, size, lo, c, 0) == 255 &&
                        Composite(andMask, xorMask, size, c, hi, 255) == 0 &&
                        Composite(andMask, xorMask, size, lo - 1, c, 42) == 42 &&
                        Composite(andMask, xorMask, size, c, hi + 1, 42) == 42, "physical brush diameter " + d);
                    if (d >= 5)
                        Check(Composite(andMask, xorMask, size, lo + 1, c, 128) == 0 &&
                            Composite(andMask, xorMask, size, c, c, 42) == 42, "inner outline and clear center " + d);
                    else Check(Composite(andMask, xorMask, size, c + 6, c, 0) == 255, "fine brush locators");
                }
            }
        }

        private static void VerifyAnnotations()
        {
            var rect = AnnotationStroke.Start(ScreenshotTool.Rectangle, Colors.Red, 4, false, 25, 30);
            AnnotationStroke.Update(rect, 87, 83, true);
            double preview = rect.Y2;
            Check(AnnotationStroke.Finish(rect, 87, 83, true) && rect.Y2 == preview && rect.Y2 == 92, "keep constrained shape");
            var line = AnnotationStroke.Start(ScreenshotTool.Line, Colors.Blue, 3, false, 0, 0);
            Check(AnnotationStroke.Finish(line, 81, 73, true) && Math.Abs(line.X2 - line.Y2) < .0001, "snap line");
            Check(AnnotationHitTest.Body(line, 41, 41, 1) && !AnnotationHitTest.Body(line, 75, 3, 1), "line distance");
            Check(AnnotationHitTest.Body(rect, 25, 52, 1) && !AnnotationHitTest.Body(rect, 51, 55, 1), "hollow outline");
            var oval = AnnotationStroke.Start(ScreenshotTool.Ellipse, Colors.Red, 4, true, 10, 10);
            AnnotationStroke.Finish(oval, 210, 110, false);
            Check(AnnotationHitTest.Body(oval, 110, 60, 1) && !AnnotationHitTest.Body(oval, 12, 12, 1), "filled ellipse");
            var arrow = AnnotationStroke.Start(ScreenshotTool.Arrow, Colors.Blue, 12, false, 10, 40);
            AnnotationStroke.Finish(arrow, 210, 40, false);
            Check(AnnotationHitTest.Body(arrow, 160, 60, 1), "arrowhead beyond the shaft");
            foreach (var tool in new[] { ScreenshotTool.Pencil, ScreenshotTool.Marker })
            {
                var stroke = AnnotationStroke.Start(tool, Colors.Red, 12, false, 10, 10);
                Check(AnnotationStroke.Finish(stroke, 210, 210, false), "commit " + tool);
                Check(!AnnotationHitTest.Body(stroke, 110, 110, 1.5) &&
                    AnnotationHitTest.Handle(stroke, 10, 10, 1.5) == -1, "no selection or handles for " + tool);
                var original = AnnotationTransform.Clone(stroke);
                AnnotationTransform.Move(stroke, original, 50, 30, 500, 500);
                Check(AnnotationTransform.SameState(stroke, original), "cannot move " + tool);
                AnnotationTransform.Resize(stroke, original, 4, 80, 70, 500, 500);
                Check(AnnotationTransform.SameState(stroke, original), "cannot resize " + tool);
            }
            var copy = AnnotationTransform.Clone(rect);
            AnnotationTransform.Move(rect, copy, -300, -250, 500, 500);
            Check(rect.X1 == 0 && rect.Y1 == 0, "keep annotation in bounds");
            AnnotationTransform.Restore(copy, rect);
            Check(rect.X1 == 25 && rect.Y1 == 30, "cancel annotation move");
            Check(TextTransform.Scale(new Point(40, 50), 120, 50, 40, 24, 10, 120) == 48, "scale from center");
            Check(TextTransform.Rotate(new Point(), 0, 40, 0, 110, true) == -165, "rotation snap and wrap");
            var history = new AnnotationHistory();
            history.Commit(line);
            Check(history.Delete(line) && history.CanUndo && history.Undo() && history.Items[0] == line, "undo final deletion");
            history.Commit(rect);
            Check(history.Undo() && history.Redo() && history.Items[1] == rect, "redo in order");
            int index = history.BeginTextEdit(line);
            history.CancelTextEdit(line, index);
            Check(history.Items[0] == line && history.Items[1] == rect, "cancel edit in place");
            history.Undo();
            history.Commit(line);
            Check(history.RedoCount == 0, "invalidate redo after commit");
            for (int i = 0; i < 110; i++) history.Commit(new ScreenshotAnnotation { X1 = i });
            Check(history.Items.Count == 100 && history.Items[0].X1 == 10, "bounded document");
            for (int i = 0; i < 100; i++) Check(history.Undo(), "bounded undo");
            Check(!history.CanUndo && history.Items.Count == 12, "evicted layers restored at correct indices");
            for (int i = 0; i < 100; i++) Check(history.Redo(), "bounded redo");
            Check(history.Items.Count == 100 && history.Items[0].X1 == 10 && history.Items[99].X1 == 109,
                "redo restores layer order at capacity");
            Check(history.Clear() && !history.CanUndo && history.RedoCount == 0, "clear history");
        }

        private static void VerifySession()
        {
            int suspend = 0, resume = 0;
            var gate = new ScreenshotSession(() => suspend++, () => resume++);
            gate.Begin();
            gate.RecordingFinished();
            Check(resume == 0 && gate.Active, "preparation failure keeps editor");
            gate.EditorClosed(true);
            gate.EditorClosed(false);
            Check(resume == 0 && gate.Active, "retain through encoding");
            gate.RecordingFinished();
            gate.RecordingFinished();
            Check(resume == 1 && !gate.Active, "resume exactly once");
            gate.Begin();
            gate.EditorClosed(false);
            gate.Dispose();
            Check(suspend == 2 && resume == 2 && !gate.Active, "capture cancellation");
            gate.Begin();
            gate.EditorClosed(true);
            gate.Dispose();
            Check(resume == 3 && !gate.Active, "release on shutdown");
            var failure = new ScreenshotSession(delegate { throw new InvalidOperationException(); }, () => resume++);
            try { failure.Begin(); } catch (InvalidOperationException) { }
            Check(resume == 4 && !failure.Active, "failed startup");
        }
    }
}
