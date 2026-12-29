using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private readonly SelectionGesture _drag = new SelectionGesture();

        private Cursor DrawingCursor(ScreenshotTool tool)
        {
            if (AnnotationStroke.UsesRoundBrush(tool)) return _cursors.Brush(_strokeWidth);
            return tool == ScreenshotTool.Text ? _cursors.Text : _cursors.Cross;
        }

        private void UpdateHoverCursor(int px, int py)
        {
            if (_closing || _exporting || _drag.Kind != Gesture.None) return;
            if (_textEditing)
            {
                int hit = HitTextHandle(px, py);
                if (hit == TextTransform.TextHitTL || hit == TextTransform.TextHitBR) Cursor = Cursors.SizeNWSE;
                else if (hit == TextTransform.TextHitBL) Cursor = Cursors.SizeNESW;
                else if (hit == TextTransform.TextHitRotate || hit == TextTransform.TextHitClose) Cursor = Cursors.Hand;
                else if (hit == TextTransform.TextHitEdge) Cursor = Cursors.SizeAll;
                else Cursor = _cursors.Text;
                return;
            }
            if (_tool != ScreenshotTool.Eraser)
            {
                int ah = AnnotationHitTest.Handle(ActiveAnnotation, px, py, PxPerDip);
                if (ah >= 0)
                {
                    ScreenshotAnnotation active = ActiveAnnotation;
                    if (active != null && (active.Kind == ScreenshotTool.Arrow || active.Kind == ScreenshotTool.Line)) Cursor = Cursors.SizeAll;
                    else Cursor = HandleCursor((ScreenshotHandle)(ah + 1));
                    return;
                }
            }
            ScreenshotHandle h = HitHandle(px, py);
            if (h != ScreenshotHandle.None) { Cursor = HandleCursor(h); return; }
            ScreenshotAnnotation mark = HitAnnotation(px, py);
            if (mark != null) { Cursor = mark.Kind == ScreenshotTool.Text ? _cursors.Text : Cursors.SizeAll; return; }
            if (_hasSelection && _tool == ScreenshotTool.None && PointInSelection(px, py)) { Cursor = Cursors.SizeAll; return; }
            Cursor = _hasSelection && _tool == ScreenshotTool.None ? Cursors.Arrow : DrawingCursor(_tool);
        }

        private bool IsInToolbar(object source)
        {
            DependencyObject d = source as DependencyObject;
            while (d != null)
            {
                if (ReferenceEquals(d, _toolbarStack)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(d); } catch { }
                if (parent == null) { try { parent = LogicalTreeHelper.GetParent(d); } catch { } }
                d = parent;
            }
            return false;
        }

        private bool IsInTextBox(object source)
        {
            if (!_textEditing || _textBox == null) return false;
            DependencyObject d = source as DependencyObject;
            while (d != null)
            {
                if (ReferenceEquals(d, _textBox)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(d); } catch { }
                if (parent == null) { try { parent = LogicalTreeHelper.GetParent(d); } catch { } }
                d = parent;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // mouse and keyboard input
        // ------------------------------------------------------------------
        private void OnRootMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (IsInTextBox(e.OriginalSource)) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            bool accepted = HandlePointerDown(px, py);
            if (accepted && _drag.Kind != Gesture.None) { try { _root.CaptureMouse(); } catch { } }
            if (accepted) e.Handled = true;
        }

        private void OnRootMouseMove(object sender, MouseEventArgs e)
        {
            if (_closing) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            if (_textEditing)
            {
                if (_drag.Kind == Gesture.TextScale || _drag.Kind == Gesture.TextRotate || _drag.Kind == Gesture.TextMove) { HandlePointerMove(px, py); return; }
                if (_drag.Kind == Gesture.None && !IsInToolbar(e.OriginalSource)) UpdateHoverCursor(px, py);
                return;
            }
            if (_drag.Kind == Gesture.None && IsInToolbar(e.OriginalSource)) return;
            HandlePointerMove(px, py);
        }

        private void OnRootMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _drag.Kind == Gesture.None) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            HandlePointerUp(px, py);
            try { _root.ReleaseMouseCapture(); } catch { }
            e.Handled = true;
        }

        private void OnRootMouseRightDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            e.Handled = true;
            if (_textEditing) { CommitActiveText(); return; }
            if (_drag.Kind == Gesture.Annotate)
            {
                HandlePointerUp(_drag.X, _drag.Y);
                try { _root.ReleaseMouseCapture(); } catch { }
                return;
            }
            RaiseCancel();
        }

        private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _videoMode || e.ChangedButton != MouseButton.Middle) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (IsInTextBox(e.OriginalSource)) return;
            if (_textEditing) CommitActiveText();
            if (!_hasSelection || _drag.Kind != Gesture.None) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            if (!PointInSelection(px, py)) return;
            e.Handled = true;
            RaisePin();
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_closing || _textEditing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (_tool != ScreenshotTool.None)
            {
                e.Handled = true;
                CycleWidth(e.Delta > 0 ? 1 : -1);
            }
        }

        private void RestoreSelection()
        {
            _selection = _drag.Previous;
            _hasSelection = _selection.Width > 0 && _selection.Height > 0;
            if (!_hasSelection)
            {
                _hint.Visibility = Visibility.Visible;
                PositionHint();
            }
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_closing || _drag.Kind == Gesture.None) return;
            CancelSelectionFrame();
            if (_drag.Kind == Gesture.TextScale || _drag.Kind == Gesture.TextRotate || _drag.Kind == Gesture.TextMove) { _drag.End(); return; }
            if (_drag.Kind == Gesture.AnnotateResize || _drag.Kind == Gesture.AnnotateMove) { RestoreAnnotationTransform(); _drag.End(); return; }
            if (_drag.Kind == Gesture.Move || _drag.Kind == Gesture.Resize || _drag.Kind == Gesture.Select) RestoreSelection();
            else if (_drag.Kind == Gesture.Annotate) { _preview = null; _annotationLayer.Preview = null; _annotationLayer.InvalidateVisual(); }
            _drag.End();
            UpdateHoverCursor(_drag.X, _drag.Y);
            UpdateSelectionVisual();
            UpdateAnnotationSelectionVisual();
            if (_hasSelection) RebuildToolbar();
        }

        private bool HandlePointerDown(int px, int py)
        {
            if (_recordPreparing || _recordPrompt != null || _drag.Kind != Gesture.None) return false;
            ResetStatus();
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _drag.Track(cx, cy);
            if (_textEditing)
            {
                if (TryBeginTextHandleGesture(cx, cy)) return true;
                CommitActiveText();
            }
            // Match hover priority: visible handles, then the topmost painted
            // annotation. An unselected corner starts a move, never a resize.
            if (_tool != ScreenshotTool.Eraser && TryBeginAnnotationHandleGesture(cx, cy)) return true;
            if (_hasSelection)
            {
                ScreenshotHandle h = HitHandle(cx, cy);
                if (h != ScreenshotHandle.None)
                {
                    DeselectAnnotation();
                    _drag.BeginSelection(Gesture.Resize, _selection, cx, cy, h);
                    return true;
                }
            }
            if (TrySelectAnnotation(cx, cy)) return true;
            DeselectAnnotation();
            if (_hasSelection)
            {
                if (_tool != ScreenshotTool.None)
                {
                    if (_tool == ScreenshotTool.Text) { BeginTextEdit(cx, cy); return true; }
                    BeginAnnotation(cx, cy);
                    return true;
                }
                if (PointInSelection(cx, cy))
                {
                    _drag.BeginSelection(Gesture.Move, _selection, cx, cy);
                    return true;
                }
            }
            // An outside click replaces the previous selection only if it becomes a drag.
            _drag.BeginSelection(Gesture.Select, _hasSelection ? _selection : Int32Rect.Empty, cx, cy);
            _hasSelection = false; _selection = new Int32Rect(0, 0, 0, 0);
            _hint.Visibility = Visibility.Collapsed;
            _toolbarStack.Visibility = Visibility.Collapsed;
            Cursor = _cursors.Cross;
            UpdateSelectionVisual();
            return true;
        }

        private void HandlePointerMove(int px, int py)
        {
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _drag.Track(cx, cy);
            if (_drag.Kind == Gesture.TextScale) { UpdateTextScale(cx, cy); return; }
            if (_drag.Kind == Gesture.TextRotate) { UpdateTextRotate(cx, cy); return; }
            if (_drag.Kind == Gesture.TextMove) { UpdateTextMove(cx, cy); return; }
            if (_drag.Kind == Gesture.AnnotateResize || _drag.Kind == Gesture.AnnotateMove)
            {
                UpdateAnnotationTransform(cx, cy);
                return;
            }
            if (_drag.Kind == Gesture.Select || _drag.Kind == Gesture.Resize || _drag.Kind == Gesture.Move)
            {
                if (_drag.Kind == Gesture.Resize || _drag.Kind == Gesture.Move) AdjustSelection(cx, cy);
                QueueSelectionFrame();
                return;
            }
            if (_drag.Kind == Gesture.Annotate) { UpdateAnnotationPreview(cx, cy); return; }
            UpdateHoverCursor(cx, cy);
        }

        private void HandlePointerUp(int px, int py)
        {
            if (_drag.Kind == Gesture.None) return;
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            CancelSelectionFrame();
            // Mouse-up may precede the next render or even the final MouseMove.
            if (_drag.Kind == Gesture.Resize || _drag.Kind == Gesture.Move) AdjustSelection(cx, cy);
            _drag.Track(cx, cy);
            if (_drag.Kind == Gesture.TextScale)
            {
                _drag.End();
                Log.Info("screenshot: text scaled font=" + FormatFontSize(_textFontSizePx) + "px box=" + (int)Math.Round(_textBoxWidthPx) + "px");
                RefocusTextEditorSoft();
                return;
            }
            if (_drag.Kind == Gesture.TextRotate)
            {
                _drag.End();
                Log.Info("screenshot: text rotated angle=" + Math.Round(_textAngleDeg, 1));
                RefocusTextEditorSoft();
                return;
            }
            if (_drag.Kind == Gesture.TextMove)
            {
                _drag.End();
                Log.Info("screenshot: text moved to " + Math.Round(_textAtPx.X, 1) + "," + Math.Round(_textAtPx.Y, 1));
                RefocusTextEditorSoft();
                return;
            }
            if (_drag.Kind == Gesture.AnnotateResize || _drag.Kind == Gesture.AnnotateMove)
            {
                FinishAnnotationTransform(cx, cy);
                return;
            }
            if (_drag.Kind == Gesture.Select)
            {
                _drag.End();
                Int32Rect drag = _drag.DragRect;
                int x = drag.X, y = drag.Y, w = drag.Width, h = drag.Height;
                if (w >= 1 && h >= 1)
                {
                    _selection = drag; _hasSelection = true;
                    Log.Info("screenshot: selection set " + w + "x" + h + " at " + x + "," + y);
                }
                else RestoreSelection();
                UpdateSelectionVisual();
                if (_hasSelection) RebuildToolbar();
                UpdateHoverCursor(cx, cy);
                return;
            }
            if (_drag.Kind == Gesture.Resize || _drag.Kind == Gesture.Move)
            {
                _drag.End();
                Log.Info("screenshot: selection adjusted " + _selection.Width + "x" + _selection.Height + " at " + _selection.X + "," + _selection.Y);
                UpdateSelectionVisual(); if (ToolbarVisible) PositionToolbar();
                UpdateHoverCursor(cx, cy);
                return;
            }
            if (_drag.Kind == Gesture.Annotate)
            {
                FinishAnnotationPreview(cx, cy);
                _drag.End();
                UpdateHoverCursor(cx, cy);
            }
        }
    }
}
