using System;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        private PinPreviewController _preview;
        private string _lastPreviewPath;
        internal string PreviewPositionFile { get; set; }

        internal void ClosePreview()
        {
            StopDissolve();
            if (_preview != null) _preview.Close();
        }

        private bool PlayDissolve(PinPreviewWindow window, bool pin)
        {
            if (_preview == null || !window.Presented) return false;
            return TryDissolve(() => window.CaptureDissolve(_preview.Work, pin, _cfg.PinDissolveDistance));
        }

        // Called by the existing mouse hook on the dispatcher thread. Keep
        // decoding, layout and rendering out of the hook and bind each event
        // to the exact session visible at the time of the wheel input.
        internal bool QueuePreviewWheel(Native.POINT point, int delta)
        {
            var session = _preview;
            if (session == null || delta == 0 || !session.AcceptsWheel(point)) return false;
            var operation = _dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (_preview == session) session.TryScrollAt(point.X, point.Y, delta);
            }));
            return operation.Status != DispatcherOperationStatus.Aborted;
        }

        internal bool TryPreviewWheel(int delta, IntPtr? screenPoint = null)
        {
            if (_preview == null) return false;
            if (!screenPoint.HasValue)
            {
                Native.POINT cursor;
                return Native.GetCursorPos(out cursor) && _preview.TryScrollAt(cursor.X, cursor.Y, delta);
            }
            // WM_MOUSEWHEEL carries signed screen coordinates, including
            // negative origins on a monitor to the left of the primary.
            long point = screenPoint.Value.ToInt64();
            return _preview.TryScrollAt(unchecked((short)point), unchecked((short)(point >> 16)), delta);
        }

        private void PreviewClosed(PinPreviewController session)
        {
            if (_preview != session) return;
            _preview = null;
            // A second hotkey can dismiss the window before its first frame.
            // Keep the previous selection in that case.
            if (session.SelectedPath != null) RememberPreview(session.SelectedPath);
        }

        private void RememberPreview(string path)
        {
            if (path != null && path == _lastPreviewPath) return;
            _lastPreviewPath = path;
            var file = PreviewPositionFile;
            if (file != null) _files.UpdateState(() => PinPreviewPosition.Save(file, path));
        }

        private bool CanPreview()
        {
            return !_disposed && _cfg.ScreenshotEnabled && (_screenshotActive == null || !_screenshotActive());
        }

        private void OnPreviewHotkey()
        {
            Native.POINT cursor;
            if (CanPreview() && Native.GetCursorPos(out cursor)) OpenPreview(cursor);
        }

        private void OpenPreview(Native.POINT cursor)
        {
            try
            {
                Native.RECT work, monitor;
                uint dpi;
                if (!Native.TryGetWorkArea(cursor, out work, out monitor, out dpi) ||
                    work.Width <= 0 || work.Height <= 0)
                    return;
                ClosePreview();
                ConfigureHistory();
                _preview = new PinPreviewController(cursor, work, dpi);
                _preview.PlayDissolve = PlayDissolve;
                _preview.Configure(_cfg);
                _preview.Confirmed += ConfirmPreview;
                _preview.Closed += PreviewClosed;
                _preview.Show(_history, _lastPreviewPath, PreviewPositionFile);
            }
            catch (Exception ex)
            {
                ClosePreview();
                HistoryError("recall", ex);
            }
        }

        private void ConfirmPreview(PinPreviewController session, PinPreviewItem item)
        {
            var cache = _history.Current;
            var existing = _pins.Find(pin =>
                string.Equals(pin.HistoryFilePath, item.Path, StringComparison.OrdinalIgnoreCase));
            if (existing == null && _pins.Count >= MaxPins)
            {
                session.Close();
                PinLimitReached();
                return;
            }
            var load = session.LoadOriginal(_history, item, existing != null);
            ImageFileQueue.Observe(_dispatcher, load, image =>
            {
                if (session != _preview) return;
                if (cache != _history.Current || !CanPreview()) { session.Close(); return; }
                try
                {
                    if (image == null || (existing != null && !_pins.Contains(existing)))
                    {
                        session.Close();
                        // Never substitute a different image for the one selected.
                        if (_notify != null) _notify(PinPreviewController.Caption, UiText.T("pinFailed"));
                        return;
                    }

                    var position = PinPlacement.Centered(session.Cursor, session.Work, image.PixelWidth, image.PixelHeight);
                    var transition = session.TransferTo(new System.Windows.Rect(position.X, position.Y,
                        image.PixelWidth, image.PixelHeight));
                    if (existing != null)
                    {
                        // Works even at the pin limit. Leave all other open
                        // reservations intact and move this pin to the front.
                        ShowHiddenPins(existing);
                        SelectPin(existing);
                        existing.Repin(image, position, transition);
                        existing.HistoryTicket = item.Ticket;
                        _pins.Remove(existing);
                        _pins.Add(existing);
                    }
                    else
                    {
                        var pin = PinBitmap(image, position.X, position.Y, 1.0, "history", transition);
                        if (pin == null) { session.Close(); return; }
                        pin.HistoryTicket = item.Ticket;
                        // Dispatch before yielding back to the next hotkey. A
                        // cancelled/failed preview never touches Alt+W's cache.
                        Observe(_history.Reserve(item.Path), null, "recall");
                    }
                    _lastAction = "pin-preview";
                    _lastError = "";
                }
                catch (Exception ex) { session.Close(); HistoryError("recall", ex); }
            }, ex =>
            {
                if (session != _preview) return;
                session.Close();
                HistoryError("recall", ex);
            });
        }
    }
}
