import { h, useEffect, useRef, useState } from '../react.js'
import { curveProgress, parseCurves } from '../../config/preview-curves.js'
import { SAMPLE_EXPAND_MS } from './PinCurvePreview.js'
import { dissolveSample, drawSample, stageHeight, stageWidth } from './dissolveSample.js'

export function PinDissolvePreview({ settings, tearDraft, replay, t }) {
  const canvas = useRef(null)
  // Replay creates a new contour. Speed and parameter changes reuse it for comparison.
  const seed = useRef(1363)
  const last = useRef({ replay, play: 0 })
  const [speed, setSpeed] = useState(1)
  const [mode, setMode] = useState('all')
  const [play, setPlay] = useState(0)
  const enabled = settings.pinDissolveEnabled
  const start = () => setPlay(n => n + 1)
  useEffect(() => {
    const ctx = canvas.current?.getContext('2d', { willReadFrequently: true })
    if (!ctx) return
    const manual = last.current.play !== play
    const changed = last.current.replay !== replay
    last.current = { replay, play }
    const pin = mode === 'pin'
    const reset = () => drawSample(ctx, mode)
    const reduced = settings.pinDissolveFollowSystem && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
    if (!enabled || (!manual && ((!changed && !tearDraft) || reduced))) { reset(); return }
    const [press, expand] = parseCurves(settings.pinPreviewCurves)
    const pressMs = pin ? settings.pinPreviewPressMs : 0
    const expandMs = settings.pinPreviewExpandAuto ? SAMPLE_EXPAND_MS : settings.pinPreviewExpandMs
    const stagger = mode === 'close' ? 0 : settings.pinDissolveStaggerMs
    const duration = Math.max(settings.pinDissolveDurationMs + stagger, pin ? expandMs : 0)
    const zoom = ms => .955 * Math.pow(2 / .955, curveProgress(expand, ms / expandMs))
    // Compare the same contour at a fixed time throughout a drag. Only the
    // committed value starts playback and goes to the host.
    if (tearDraft) {
      const frame = requestAnimationFrame(() => {
        const ms = settings.pinDissolveDurationMs * .25 + stagger * .5
        dissolveSample(ctx, settings, mode, seed.current)(ms, zoom(ms))
      })
      return () => cancelAnimationFrame(frame)
    }
    const draw = dissolveSample(ctx, settings, mode, seed.current)
    reset()
    let first, frame, timer
    function tick(now) {
      first ??= now
      const ms = (now - first) * speed - pressMs
      if (ms < 0) drawSample(ctx, mode, 1 - .045 * curveProgress(press, 1 + ms / pressMs))
      else draw(ms, zoom(ms))
      if (ms < duration) frame = requestAnimationFrame(tick)
      else timer = setTimeout(reset, 750)
    }
    frame = requestAnimationFrame(tick)
    return () => { cancelAnimationFrame(frame); clearTimeout(timer) }
  }, [play, replay, enabled, mode, speed, tearDraft])
  return h('div', { className: 'dissolve-preview' },
    h('div', { className: 'dsh-screenkit-segmented' },
      ...[['all', t('pinDissolveAll')], ['pin', t('pinDissolvePin')], ['close', t('pinDissolveClose')]].map(([id, label]) => h('button', {
        key: id, type: 'button', className: 'dsh-screenkit-segment', disabled: !enabled, 'aria-pressed': mode === id,
        onClick: () => { setMode(id); start() },
      }, label))),
    h('canvas', { ref: canvas, width: stageWidth, height: stageHeight, 'aria-hidden': true }),
    h('div', { className: 'dissolve-playback' },
      h('button', { type: 'button', className: 'dissolve-replay', disabled: !enabled,
        onClick: () => { seed.current++; start() } },
        h('svg', { width: 12, height: 12, viewBox: '0 0 12 12', fill: 'currentColor', 'aria-hidden': true },
          h('path', { d: 'M2 1L11 6 2 11Z' })), t('pinCurveReplay')),
      h('div', { className: 'dsh-screenkit-segmented', dir: 'ltr' },
        ...[1, .5, .25].map(n => h('button', {
          key: n, type: 'button', className: 'dsh-screenkit-segment', disabled: !enabled, 'aria-pressed': speed === n,
          onClick: () => { setSpeed(n); start() },
        }, n + '×')))))
}
