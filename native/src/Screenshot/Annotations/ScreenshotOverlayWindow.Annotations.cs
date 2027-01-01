using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private readonly AnnotationHistory _history = new AnnotationHistory();
        private IList<ScreenshotAnnotation> _annotations { get { return _history.Items; } }
        private ScreenshotAnnotation _preview;
        private ScreenshotAnnotation _selectedAnnotation;
        private readonly Border[] _annotationHandleEls = new Border[8];
        private ScreenshotAnnotation _annotationTransformStart;
        private int _annotationHandleIndex = -1;

        private void DeleteActiveAnnotation()
        {
            if (_drag.Kind != Gesture.None || ActiveAnnotation == null || !_history.Delete(ActiveAnnotation)) return;
            _selectedAnnotation = null;
            RefreshHistoryControls("delete");
        }

        private void Undo() { NavigateHistory(false); }
        private void Redo() { NavigateHistory(true); }

        private void NavigateHistory(bool redo)
        {
            if (_drag.Kind != Gesture.None || _textEditing || _videoMode) return;
            int selected = _annotations.IndexOf(_selectedAnnotation);
            if (!(redo ? _history.Redo() : _history.Undo())) return;
            // A transform swaps the version at the same depth. Undoing a
            // drawing must not select the mark now underneath it.
            if (selected >= 0 && !_annotations.Contains(_selectedAnnotation))
            {
                _selectedAnnotation = selected == _history.ReplacedIndex ? _annotations[selected] : null;
                if (_selectedAnnotation != null) UseAnnotationTool(_selectedAnnotation);
            }
            RefreshHistoryControls(redo ? "redo" : "undo");
        }

        private void ClearAllAnnotations()
        {
            if (_drag.Kind != Gesture.None || _textEditing || !_history.Clear()) return;
            _selectedAnnotation = null;
            _preview = null;
            _annotationTransformStart = null;
            _annotationHandleIndex = -1;
            _annotationLayer.Preview = null;
            RefreshHistoryControls("clear");
        }

        private void RefreshHistoryControls(string action)
        {
            Log.Info("screenshot: " + action + " total=" + _annotations.Count + " redo=" + _history.RedoCount);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ResetStatus();
            RebuildToolbar();
            UpdateHoverCursor(_drag.X, _drag.Y);
        }

        // ------------------------------------------------------------------
        // Selection is independent of paint order.
        // ------------------------------------------------------------------
        private bool CanEditAnnotations
        {
            get { return _hasSelection && !_videoMode && !_textEditing && _preview == null && ScreenshotAnnotation.IsEditableTool(_tool); }
        }

        private ScreenshotAnnotation ActiveAnnotation
        {
            get { return CanEditAnnotations ? _selectedAnnotation : null; }
        }

        private void DeselectAnnotation()
        {
            if (_selectedAnnotation == null) return;
            _selectedAnnotation = null;
            UpdateAnnotationSelectionVisual();
        }

        private void UpdateAnnotationSelectionVisual()
        {
            for (int i = 0; i < 8; i++) if (_annotationHandleEls[i] != null) _annotationHandleEls[i].Visibility = Visibility.Collapsed;
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null) return;
            Point[] pts = AnnotationTransform.Handles(a);
            double kx = RootW / _snapshot.PixelWidth, ky = RootH / _snapshot.PixelHeight;
            int n = Math.Min(pts.Length, 8);
            for (int i = 0; i < n; i++)
            {
                Border h = _annotationHandleEls[i];
                Canvas.SetLeft(h, pts[i].X * kx - 5.0);
                Canvas.SetTop(h, pts[i].Y * ky - 5.0);
                h.Visibility = Visibility.Visible;
            }
        }

        private ScreenshotAnnotation HitAnnotation(int px, int py)
        {
            if (!CanEditAnnotations) return null;
            double scale = PxPerDip;
            for (int i = _annotations.Count - 1; i >= 0; i--)
            {
                ScreenshotAnnotation a = _annotations[i];
                if (AnnotationHitTest.Body(a, px, py, scale, _snapshot))
                    return a.IsSelectable ? a : null;
            }
            return null;
        }

        private bool TryBeginAnnotationHandleGesture(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            int hit = AnnotationHitTest.Handle(a, px, py, PxPerDip);
            if (a == null || hit < 0) return false;
            _annotationTransformStart = AnnotationTransform.Clone(a);
            _annotationHandleIndex = hit;
            _drag.Begin(Gesture.AnnotateResize, px, py);
            return true;
        }

        private bool TrySelectAnnotation(int px, int py)
        {
            ScreenshotAnnotation a = HitAnnotation(px, py);
            if (a == null) return false;
            if (a.Kind == ScreenshotTool.Text)
            {
                BeginEditExistingText(a);
                return true;
            }
            if (a != _selectedAnnotation)
            {
                _selectedAnnotation = a;
                UseAnnotationTool(a);
                UpdateAnnotationSelectionVisual();
                RebuildToolbar();
            }
            _annotationTransformStart = AnnotationTransform.Clone(a);
            _drag.Begin(Gesture.AnnotateMove, px, py);
            Cursor = Cursors.SizeAll;
            return true;
        }

        private void UpdateAnnotationTransform(int px, int py)
        {
            ScreenshotAnnotation active = ActiveAnnotation;
            if (active == null || _annotationTransformStart == null) return;
            int dx = px - _drag.StartX, dy = py - _drag.StartY;
            if (dx == 0 && dy == 0)
            {
                if (AnnotationTransform.SameState(active, _annotationTransformStart)) return;
                AnnotationTransform.Restore(_annotationTransformStart, active);
            }
            else if (_drag.Kind == Gesture.AnnotateResize)
                AnnotationTransform.Resize(active, _annotationTransformStart, _annotationHandleIndex,
                    dx, dy, _snapshot.PixelWidth, _snapshot.PixelHeight);
            else
                AnnotationTransform.Move(active, _annotationTransformStart,
                    dx, dy, _snapshot.PixelWidth, _snapshot.PixelHeight);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        private void FinishAnnotationTransform(int px, int py)
        {
            UpdateAnnotationTransform(px, py);
            bool resize = _drag.Kind == Gesture.AnnotateResize;
            _drag.End();
            bool changed = ActiveAnnotation != null && _history.RecordEdit(ActiveAnnotation, _annotationTransformStart);
            _annotationTransformStart = null;
            _annotationHandleIndex = -1;
            if (changed) RefreshHistoryControls(resize ? "resize" : "move");
            else UpdateHoverCursor(px, py);
        }

        private void RestoreAnnotationTransform()
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a != null && _annotationTransformStart != null) AnnotationTransform.Restore(_annotationTransformStart, a);
            _annotationTransformStart = null; _annotationHandleIndex = -1;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        // ------------------------------------------------------------------
        // annotation gestures
        // ------------------------------------------------------------------
        private void BeginAnnotation(int px, int py)
        {
            ScreenshotAnnotation a = AnnotationStroke.Start(_tool, _currentColor, _strokeWidth, _shapeFilled, px, py);
            _preview = a;
            _annotationLayer.Preview = a;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            _drag.Begin(Gesture.Annotate, px, py);
            Cursor = DrawingCursor(a.Kind);
        }

        private void UpdateAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            AnnotationStroke.Update(_preview, px, py, shift);
            _annotationLayer.InvalidateVisual();
        }

        private void FinishAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            ScreenshotAnnotation a = _preview;
            bool keep = AnnotationStroke.Finish(a, px, py, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            _preview = null; _annotationLayer.Preview = null;
            if (keep)
            {
                _history.Commit(a);
                Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);

                _annotationLayer.InvalidateVisual();
                RebuildToolbar();
            }
            else _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }
    }
}
