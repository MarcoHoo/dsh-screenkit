import { h, useEffect, useRef, useState } from '../react.js'
import { parseCurves } from '../../config/preview-curves.js'
import { DEFAULTS } from '../../config/settings.js'
import { ChevronRight } from './Icons.js'
import { PinCurveDuration } from './PinCurveDuration.js'
import { PinCurvePreview, SAMPLE_EXPAND_MS } from './PinCurvePreview.js'

const clamp = n => Math.max(0, Math.min(1, n))
const x = n => 34 + n * 264
const y = n => 174 - n * 154
const coordinates = ['X1', 'Y1', 'X2', 'Y2']

function CurveGraph({ points, disabled, update, label, t, marker }) {
  const drag = useRef(null)
  const [x1, y1, x2, y2] = points
  const position = e => new DOMPoint(e.clientX, e.clientY).matrixTransform(e.currentTarget.getScreenCTM().inverse())
  function start(e) {
    if (disabled || e.button !== 0 || drag.current) return
    const index = e.target.getAttribute('data-handle')
    if (index === null) return
    const i = Number(index)
    e.currentTarget.setPointerCapture(e.pointerId)
    drag.current = { i, id: e.pointerId, at: position(e), points, latest: points }
    e.preventDefault()
  }
  function move(e) {
    const d = drag.current
    if (!d || d.id !== e.pointerId || disabled) return
    const p = position(e)
    const next = d.points.slice()
    next[d.i] = +clamp(next[d.i] + (p.x - d.at.x) / 264).toFixed(3)
    next[d.i + 1] = +clamp(next[d.i + 1] - (p.y - d.at.y) / 154).toFixed(3)
    d.latest = next
    update(next, false)
  }
  function finish(e) {
    if (drag.current?.id !== e.pointerId) return
    const { latest } = drag.current
    drag.current = null
    update(latest, true)
  }
  return h('svg', {
    className: 'dsh-screenkit-curveGraph', viewBox: '0 0 320 202', role: 'img', 'aria-label': label, direction: 'ltr',
    onPointerDown: start, onPointerMove: move, onPointerUp: finish, onLostPointerCapture: finish,
  },
  ...[0, .25, .5, .75, 1].map(n => h('path', {
    key: n, d: 'M' + x(n) + ' 20V174 M34 ' + y(n) + 'H298', className: 'curve-grid',
  })),
  h('path', { d: 'M34 174L298 20', stroke: 'currentColor', opacity: .38, strokeDasharray: '4 5' }),
  h('text', { x: 8, y: 23 }, '100%'),
  h('text', { x: 17, y: 178 }, '0%'),
  h('text', { x: 34, y: 192, textAnchor: 'middle' }, '0'),
  h('text', { x: 298, y: 192, textAnchor: 'middle' }, '100%'),
  h('text', { x: 166, y: 192, textAnchor: 'middle' }, t('pinCurveTime')),
  h('text', { transform: 'translate(17 97) rotate(-90)', textAnchor: 'middle' }, t('pinCurveProgress')),
  h('path', { className: 'curve-trace', d: 'M34 174C' + [x(x1), y(y1), x(x2), y(y2), 298, 20].join(' ') }),
  h('circle', { className: 'curve-marker', ref: marker, r: 5, opacity: 0, pointerEvents: 'none' }),
  ...[0, 2].map(i => h('g', { key: 'p' + i, className: i ? 'curve-b' : 'curve-a' },
    h('line', { x1: x(i / 2), y1: y(i / 2), x2: x(points[i]), y2: y(points[i + 1]), stroke: 'currentColor', strokeWidth: 1.5 }),
    h('circle', { cx: x(i / 2), cy: y(i / 2), r: 3, fill: 'currentColor' }),
    h('circle', { cx: x(points[i]), cy: y(points[i + 1]), r: 7, stroke: 'white', strokeWidth: 2, fill: 'currentColor' }),
    h('circle', { cx: x(points[i]), cy: y(points[i + 1]), r: 13, fill: 'transparent', 'data-handle': i }))))
}

function Coordinate({ name, value, onChange, disabled }) {
  const [draft, setDraft] = useState(null)
  return h('label', { className: name.endsWith('1') ? 'curve-a' : 'curve-b' },
    name, h('input', {
      type: 'number', min: 0, max: 1, step: 'any', disabled, value: draft ?? +value.toFixed(3),
      onChange(e) {
        const { value, valueAsNumber: n } = e.target
        setDraft(value)
        if (n >= 0 && n <= 1) onChange(+n.toFixed(6))
      },
      title: String(value),
      onBlur: () => setDraft(null),
      onKeyDown(e) {
        if (e.key === 'Enter') {
          e.preventDefault()
          e.currentTarget.blur()
        } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
          e.preventDefault()
          const delta = (e.shiftKey ? .1 : .01) * (e.key === 'ArrowUp' ? 1 : -1)
          setDraft(null)
          onChange(+clamp(value + delta).toFixed(3))
        }
      },
    }))
}

export function PinCurveEditor({ value, disabled, t, setFields }) {
  const [phase, setPhase] = useState(1)
  const [local, setLocal] = useState(null)
  const [draft, setDraft] = useState(null)
  const [replay, setReplay] = useState(0)
  const saving = useRef(false)
  const pending = useRef(null)
  const marker = useRef(null)
  const settings = { ...value, ...local, ...draft }
  const { pinPreviewPressMs: pressMs, pinPreviewExpandAuto: auto } = settings
  const expandMs = auto ? SAMPLE_EXPAND_MS : settings.pinPreviewExpandMs
  const curves = parseCurves(settings.pinPreviewCurves)
  const points = curves[phase]
  const labels = [t('pinCurvePress'), t('pinCurveExpand')]
  // A drag updates the readout locally. Merge pending fields so rapid edits
  // in different phases survive even while a previous host write is in flight.
  async function change(next, commit = true) {
    if (disabled) return
    if (!commit) { setDraft(next); return }
    setDraft(null)
    setLocal(current => ({ ...current, ...next }))
    setReplay(n => n + 1)
    pending.current = { ...pending.current, ...next }
    if (saving.current) return
    saving.current = true
    while (pending.current !== null) {
      const current = pending.current
      pending.current = null
      await setFields(current)
    }
    saving.current = false
    setLocal(null)
  }
  function update(next, commit = true) {
    const encoded = curves.map((pair, i) => (i === phase ? next : pair).join(',')).join('|')
    void change({ pinPreviewCurves: encoded }, commit)
  }
  function reset() {
    return change({
      pinPreviewCurves: DEFAULTS.pinPreviewCurves, pinPreviewPressMs: DEFAULTS.pinPreviewPressMs,
      pinPreviewExpandAuto: DEFAULTS.pinPreviewExpandAuto, pinPreviewExpandMs: DEFAULTS.pinPreviewExpandMs,
    })
  }
  function showProgress(time, progress) {
    if (!marker.current) return
    marker.current.style.opacity = time == null ? 0 : 1
    if (time == null) return
    marker.current.setAttribute('cx', x(time))
    marker.current.setAttribute('cy', y(progress))
  }
  useEffect(() => {
    if (disabled) {
      pending.current = null
      setDraft(null)
      setLocal(null)
    }
  }, [disabled])
  return h('details', { className: 'dsh-screenkit-advanced dsh-screenkit-curves' },
    h('summary', null,
      h('span', { className: 'dsh-screenkit-advancedArrow' }, h(ChevronRight)),
      h('span', { className: 'dsh-screenkit-advancedTitle' }, t('pinCurveTitle')),
      h('span', { className: 'dsh-screenkit-advancedDesc' }, t('pinCurveHint'))),
    h('div', { className: 'dsh-screenkit-advancedBody' },
      h('div', { className: 'curve-toolbar' },
        h('div', { className: 'curve-switch' },
          ...labels.map((label, i) => h('button', {
            type: 'button', key: i, 'aria-pressed': phase === i, onClick: () => setPhase(i),
          }, label, h('small', { dir: 'ltr' }, (i ? (auto ? '190–280' : expandMs) : pressMs) + ' ms')))),
        h('button', { className: 'curve-reset', type: 'button', disabled, onClick: reset },
          h('svg', { viewBox: '0 0 16 16', width: 14, height: 14, fill: 'none', stroke: 'currentColor', strokeWidth: 1.5 },
            h('path', { d: 'M2 2v4h4M2.5 6a5.8 5.8 0 1 1 .2 5', strokeLinejoin: 'round', strokeLinecap: 'round' })),
          t('pinCurveReset'))),
      h(PinCurveDuration, {
        key: phase, phase, label: labels[phase], duration: phase ? Math.round(expandMs) : pressMs,
        auto: phase === 1 && auto, disabled, t, change,
      }),
      h('div', { className: 'curve-columns' },
        h('div', { className: 'curve-panel' },
          h(CurveGraph, { points, label: labels[phase], disabled, update, t, marker }),
          h('div', { className: 'curve-coords' },
            ...coordinates.map((name, i) => h(Coordinate, {
              key: phase + name, name, value: points[i], disabled,
              onChange(n) { const next = points.slice(); next[i] = n; update(next) },
            })))),
        h(PinCurvePreview, { curves, t, replay, phase, showProgress, pressMs, expandMs }))))
}
