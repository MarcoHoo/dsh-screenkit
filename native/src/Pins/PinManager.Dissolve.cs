using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        // Let adjacent pins finish independently, but bound the number of
        // backing bitmaps and workers when many windows close in succession.
        private const int MaxDissolves = 3;
        private readonly List<PinDissolveWindow> _dissolves = new List<PinDissolveWindow>();

        private bool DissolveEnabled
        {
            get { return _cfg.PinDissolveEnabled &&
                (!_cfg.PinDissolveFollowSystem || SystemParameters.ClientAreaAnimation); }
        }

        internal void OnPinClosing(PinWindow pin, CancelEventArgs e)
        {
            if (_disposed || pin.Exit == PinExit.Cleanup) return;
            // A close racing a recycle request must not add the file back to
            // history or show a successful dismissal before the shell replies.
            if (pin.DeletePending) { e.Cancel = true; return; }
            if (_allHidden || !pin.IsVisible || pin.WindowState == WindowState.Minimized) return;
            TryDissolve(() => pin.CaptureDissolve(_cfg.PinDissolveDistance));
        }

        private bool TryDissolve(Func<PinDissolveScene> capture)
        {
            PinDissolveWindow effect = null;
            try
            {
                if (!CanPreview() || !DissolveEnabled || _dispatcher.HasShutdownStarted) return false;
                var scene = capture();
                if (scene == null) return false;
                if (_dissolves.Count >= MaxDissolves) StopDissolve(_dissolves[0]);
                effect = new PinDissolveWindow(scene);
                _dissolves.Add(effect);
                effect.Closed += delegate { _dissolves.Remove(effect); };
                effect.Play(scene, _cfg.Clone());
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("pin dissolve skipped: " + ex.GetType().Name);
                if (effect != null) StopDissolve(effect);
                return false;
            }
        }

        private void StopDissolve(PinDissolveWindow effect)
        {
            _dissolves.Remove(effect);
            try { effect.Close(); }
            catch (Exception ex) { Log.Warn("pin dissolve close: " + ex.GetType().Name); }
        }

        private void StopDissolve()
        {
            while (_dissolves.Count != 0) StopDissolve(_dissolves[0]);
        }
    }
}
