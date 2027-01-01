using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private Border MakeStyleChoice(string icon, bool active, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.Width = 31.5; b.Height = 31;
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tooltip;
            b.SnapsToDevicePixels = true;
            b.Child = ScreenshotToolbarIcons.Make(icon, active ? WhiteBrush : IconBrush, 17);
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; CommitActiveText(); onClick();
            };
            return b;
        }

        private Border MakeTextStyleChoice(string text, bool active, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.Height = 31;
            b.Padding = new Thickness(12, 0, 12, 0);
            b.Margin = new Thickness(0, 0, 2, 0);
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tooltip;
            b.SnapsToDevicePixels = true;
            TextBlock t = Ui.Text(text, 12.5, FontWeights.Medium, active ? WhiteBrush : IconBrush);
            t.FlowDirection = UiText.Direction;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; CommitActiveText(); onClick(); };
            return b;
        }

        private StackPanel BuildWidthSlider(bool enabled = true, Ellipse dot = null)
        {
            string label = WidthLabel();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent,
                IsEnabled = enabled, Opacity = enabled ? 1 : .45, Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                ToolTip = label + " (" + MinWidthPx + "–" + MaxWidthPx + " px)" };
            var slider = new StrokeWidthSlider(label, _strokeWidth, BlueBrush, SetStrokeWidth);
            var number = Ui.Text("", 13, FontWeights.Medium, IconBrush);
            number.Width = 31;
            number.TextAlignment = TextAlignment.Center;
            number.VerticalAlignment = VerticalAlignment.Center;
            number.Margin = new Thickness(0, 0, 4, 0);
            Action update = delegate
            {
                number.Text = slider.Value.ToString("0");
                if (dot == null) return;
                double size = 3.0 + (slider.Value - MinWidthPx) * (8.0 / (MaxWidthPx - MinWidthPx));
                dot.Width = dot.Height = size;
                Canvas.SetLeft(dot, (33 - size) / 2.0);
                Canvas.SetTop(dot, (31 - size) / 2.0);
            };
            update();
            slider.ValueChanged += delegate { update(); };
            row.Children.Add(slider);
            row.Children.Add(number);
            row.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                if (!slider.IsMouseCaptured) CycleWidth(e.Delta > 0 ? 1 : -1);
            };
            return row;
        }

        private void AddStrengthControl(StackPanel row)
        {
            string label = WidthLabel();
            Border strength = MakeTextStyleChoice(label, false,
                label + " " + _strokeWidth + " px (1–" + MaxWidthPx + " px) · " + UiText.T("clickAdjust"),
                delegate { CycleWidth(1); });
            strength.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; CycleWidth(e.Delta > 0 ? 1 : -1); };
            row.Children.Add(strength);
            row.Children.Add(BuildWidthSlider());
        }

        private void AddRedactionControls(StackPanel row)
        {
            row.Children.Add(MakeTextStyleChoice(UiText.T("mosaic"), _tool == ScreenshotTool.Mosaic, UiText.Shortcut("mosaic", "Tab"), delegate { SetTool(ScreenshotTool.Mosaic); }));
            row.Children.Add(MakeTextStyleChoice(UiText.T("blur"), _tool == ScreenshotTool.Blur, UiText.Shortcut("blur", "Tab"), delegate { SetTool(ScreenshotTool.Blur); }));
            row.Children.Add(MakeSep());
            AddStrengthControl(row);
        }

        private void AddEraserControls(StackPanel row)
        {
            AddStrengthControl(row);
            row.Children.Add(MakeSep());
            TextBlock hint = Ui.Text(UiText.T("eraseHint"), 12, FontWeights.Medium, IconBrush);
            hint.FlowDirection = UiText.Direction;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = new Thickness(4, 0, 10, 0);
            row.Children.Add(hint);
        }

        private Border BuildStylePanel()
        {
            if (_tool == ScreenshotTool.Text) return BuildTextStylePanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (_tool == ScreenshotTool.Mosaic || _tool == ScreenshotTool.Blur) AddRedactionControls(row);
            else if (_tool == ScreenshotTool.Eraser) AddEraserControls(row);
            else AddDrawingControls(row);
            return StylePanel(new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly });
        }

        private void AddDrawingControls(StackPanel row)
        {
            // In Snipaste the stroke-width tile and the solid-fill tile are mutually exclusive:
            // when a shape is filled, the thickness tile is NOT selected (white with a dark dot);
            // clicking it returns to outline mode. Other tools always keep thickness selected.
            bool thicknessActive = !((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled);
            Border thick = new Border();
            thick.Width = 33; thick.Height = 31;
            thick.Background = thicknessActive ? BlueBrush : Brushes.Transparent;
            thick.Cursor = Cursors.Hand;
            thick.ToolTip = thicknessActive
                ? (UiText.T("stroke") + " " + _strokeWidth + " px (1–" + MaxWidthPx + " px) · " + UiText.T("clickAdjust") + " / 1·2 / [·]")
                : (UiText.T("stroke"));
            Canvas dotCanvas = new Canvas();
            Ellipse dotEl = new Ellipse { Fill = thicknessActive ? WhiteBrush : IconBrush };
            dotCanvas.Children.Add(dotEl);
            thick.Child = dotCanvas;
            thick.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; CommitActiveText();
                if ((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled)
                {
                    _shapeFilled = false;
                    Log.Info("screenshot: shape fill=False (thickness selected)");
                    SetStatus(UiText.T("fill") + " · " + UiText.T("heroOff"), false);
                    RebuildToolbar();
                }
                else CycleWidth(1);
            };
            thick.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true; CommitActiveText();
                if ((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled) return; // fill is a separate style; no thickness adjustment while selected
                CycleWidth(e.Delta > 0 ? 1 : -1);
            };
            row.Children.Add(thick);
            row.Children.Add(BuildWidthSlider(thicknessActive, dotEl));

            if (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse)
            {
                row.Children.Add(MakeStyleChoice("fill-shape", _shapeFilled, _shapeFilled ? UiText.T("fill") + " · " + UiText.T("heroOn") : UiText.T("fill") + " · " + UiText.T("heroOff"), delegate { ToggleShapeFill(); }));
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("rectangle", _tool == ScreenshotTool.Rectangle, UiText.Shortcut("rectangle", "Tab"), delegate { SetTool(ScreenshotTool.Rectangle); }));
                row.Children.Add(MakeStyleChoice("ellipse", _tool == ScreenshotTool.Ellipse, UiText.Shortcut("ellipse", "Tab"), delegate { SetTool(ScreenshotTool.Ellipse); }));
                row.Children.Add(MakeSep());
            }
            else if (_tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line)
            {
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("arrow", _tool == ScreenshotTool.Arrow, UiText.Shortcut("arrow", "Tab"), delegate { SetTool(ScreenshotTool.Arrow); }));
                row.Children.Add(MakeStyleChoice("line", _tool == ScreenshotTool.Line, UiText.Shortcut("line", "Tab"), delegate { SetTool(ScreenshotTool.Line); }));
                row.Children.Add(MakeSep());
            }
            else
            {
                row.Children.Add(MakeSep());
            }

            Border current = new Border();
            current.Width = 30; current.Height = 26;
            current.Background = Sb(_currentColor);
            current.BorderBrush = Sb(0xFF8A8A8A);
            current.BorderThickness = new Thickness(1);
            current.Margin = new Thickness(2, 0, 4, 0);
            current.VerticalAlignment = VerticalAlignment.Center;
            current.ToolTip = UiText.T("color") + (IsInSwatches(_currentColor) ? "" : " · " + UiText.T("custom"));
            row.Children.Add(current);

            UniformGrid grid = new UniformGrid();
            grid.Rows = 2; grid.Columns = 10;
            grid.Width = 152; grid.Height = 31;
            grid.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < Swatches.Length; i++)
            {
                Color col = Swatches[i];
                Border sb = new Border();
                sb.Background = Sb(col);
                sb.Margin = new Thickness(1.4, 1.3, 1.4, 1.3);
                sb.Cursor = Cursors.Hand;
                sb.ToolTip = HexOf(col);
                bool selectedSwatch = SameColor(col, _currentColor);
                sb.BorderBrush = selectedSwatch ? BlueBrush : Sb(0xFF9A9A9A);
                sb.BorderThickness = new Thickness(selectedSwatch ? 1.6 : 0.5);
                sb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; CommitActiveText(); SetColor(col); };
                grid.Children.Add(sb);
            }
            row.Children.Add(grid);
        }

        private static bool SameColor(Color a, Color b) { return a.R == b.R && a.G == b.G && a.B == b.B; }
        private static bool IsInSwatches(Color c)
        {
            for (int i = 0; i < Swatches.Length; i++) if (SameColor(Swatches[i], c)) return true;
            return false;
        }
        private static string HexOf(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        private void ActivateToolGroup(string group)
        {
            ScreenshotTool next = ScreenshotTool.None;
            if (group == "shape") next = (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) ? ScreenshotTool.None : _lastShapeTool;
            else if (group == "arrow") next = (_tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line) ? ScreenshotTool.None : _lastLineTool;
            else if (group == "pencil") next = _tool == ScreenshotTool.Pencil ? ScreenshotTool.None : ScreenshotTool.Pencil;
            else if (group == "marker") next = _tool == ScreenshotTool.Marker ? ScreenshotTool.None : ScreenshotTool.Marker;
            else if (group == "text") next = _tool == ScreenshotTool.Text ? ScreenshotTool.None : ScreenshotTool.Text;
            else if (group == "mosaic") next = (_tool == ScreenshotTool.Mosaic || _tool == ScreenshotTool.Blur) ? ScreenshotTool.None : _lastMosaicTool;
            else if (group == "eraser") next = _tool == ScreenshotTool.Eraser ? ScreenshotTool.None : ScreenshotTool.Eraser;
            SetTool(next);
        }

        private void ConvertActiveRedactionKind(ScreenshotTool target)
        {
            if (target != ScreenshotTool.Mosaic && target != ScreenshotTool.Blur) return;
            ScreenshotAnnotation active = _preview != null ? _preview : ActiveAnnotation;
            if (active == null || (active.Kind != ScreenshotTool.Mosaic && active.Kind != ScreenshotTool.Blur) || active.Kind == target) return;
            string previous = active.Kind.ToString();
            var before = _preview == null ? AnnotationTransform.Clone(active) : null;
            active.Kind = target;
            if (before != null) _history.RecordEdit(active, before);
            Log.Info("screenshot: active redaction " + previous + " -> " + target);
            _annotationLayer.InvalidateVisual();
        }

        // Selecting an existing mark changes the toolbar without converting
        // the previous selection or changing the order of the document.
        private void UseAnnotationTool(ScreenshotAnnotation mark)
        {
            RememberTool(mark.Kind);
            _currentColor = mark.Color;
            _strokeWidth = (int)Math.Round(mark.WidthPx);
            if (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse)
                _shapeFilled = mark.Filled;
        }

        private void RememberTool(ScreenshotTool t)
        {
            if (t == ScreenshotTool.Rectangle || t == ScreenshotTool.Ellipse) _lastShapeTool = t;
            if (t == ScreenshotTool.Arrow || t == ScreenshotTool.Line) _lastLineTool = t;
            if (t == ScreenshotTool.Mosaic || t == ScreenshotTool.Blur) _lastMosaicTool = t;
            _tool = t;
        }

        private void SetTool(ScreenshotTool t)
        {
            if (_drag.Kind == Gesture.AnnotateMove || _drag.Kind == Gesture.AnnotateResize) return;
            ScreenshotTool previousTool = _tool;
            RememberTool(t);
            if ((previousTool == ScreenshotTool.Mosaic || previousTool == ScreenshotTool.Blur) && (t == ScreenshotTool.Mosaic || t == ScreenshotTool.Blur) && previousTool != t)
                ConvertActiveRedactionKind(t);
            else if (previousTool != t) DeselectAnnotation();
            Log.Info("screenshot: tool " + _tool);
            ResetStatus();
            RebuildToolbar();
            UpdateHoverCursor(_drag.X, _drag.Y);
        }

        private bool ToggleVariant()
        {
            if (_tool == ScreenshotTool.Rectangle) { SetTool(ScreenshotTool.Ellipse); return true; }
            if (_tool == ScreenshotTool.Ellipse) { SetTool(ScreenshotTool.Rectangle); return true; }
            if (_tool == ScreenshotTool.Arrow) { SetTool(ScreenshotTool.Line); return true; }
            if (_tool == ScreenshotTool.Line) { SetTool(ScreenshotTool.Arrow); return true; }
            if (_tool == ScreenshotTool.Mosaic) { SetTool(ScreenshotTool.Blur); return true; }
            if (_tool == ScreenshotTool.Blur) { SetTool(ScreenshotTool.Mosaic); return true; }
            return false;
        }

        private string WidthLabel()
        {
            if (_tool == ScreenshotTool.Mosaic) return UiText.T("grain");
            if (_tool == ScreenshotTool.Blur) return UiText.T("blurStrength");
            if (_tool == ScreenshotTool.Eraser) return UiText.T("eraserSize");
            return UiText.T("stroke");
        }

        private void SyncActiveRedactionStrength()
        {
            // Only the currently active mosaic/blur box (or the one being dragged) follows the strength.
            ScreenshotAnnotation active = _preview != null ? _preview : ActiveAnnotation;
            if (active == null || (active.Kind != ScreenshotTool.Mosaic && active.Kind != ScreenshotTool.Blur)) return;
            // The strength label/panel only exists in the mosaic/blur tool group; do not alter an active
            // redaction box when the user is adjusting another tool's stroke width.
            if (_preview == null && _tool != ScreenshotTool.Mosaic && _tool != ScreenshotTool.Blur) return;
            if (Math.Abs(active.WidthPx - _strokeWidth) <= 0.001) return;
            var before = _preview == null ? AnnotationTransform.Clone(active) : null;
            active.WidthPx = _strokeWidth;
            if (before != null) _history.RecordEdit(active, before);
            _annotationLayer.InvalidateVisual();
        }

        private void CycleWidth(int delta)
        {
            SetStrokeWidth(_strokeWidth + delta * WidthStepPx);
        }

        private void SetStrokeWidth(int next)
        {
            if (_drag.Kind == Gesture.AnnotateMove || _drag.Kind == Gesture.AnnotateResize) return;
            if (next > MaxWidthPx) next = MaxWidthPx;
            if (next < MinWidthPx) next = MinWidthPx;
            if (next == _strokeWidth)
            {
                SetStatus(WidthLabel() + " " + _strokeWidth + " px (" + MinWidthPx + "–" + MaxWidthPx + " px)", false);
                return;
            }
            _strokeWidth = next;
            if (_preview != null && AnnotationStroke.UsesRoundBrush(_preview.Kind))
            {
                // A live stroke has one width. Keep its preview and tip in
                // sync even when the wheel turns with the button held down.
                _preview.WidthPx = next;
                _annotationLayer.InvalidateVisual();
                Cursor = _cursors.Brush(next);
            }
            else
            {
                SyncActiveRedactionStrength();
                UpdateHoverCursor(_drag.X, _drag.Y);
            }
            Log.Info("screenshot: width " + _strokeWidth + "px");
            SetStatus(WidthLabel() + " " + _strokeWidth + " px", false);
            RebuildToolbar();
        }

        private void SetColor(Color c) { _currentColor = c; ResetStatus(); if (_textEditing && _tool == ScreenshotTool.Text) ApplyTextStyleToEditor(); RebuildToolbar(); }

        private void ToggleShapeFill()
        {
            _shapeFilled = !_shapeFilled;
            Log.Info("screenshot: shape fill=" + _shapeFilled);
            SetStatus(_shapeFilled ? UiText.T("fill") + " · " + UiText.T("heroOn") : UiText.T("fill") + " · " + UiText.T("heroOff"), false);
            RebuildToolbar();
        }
    }
}
