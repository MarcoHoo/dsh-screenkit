import { h, useRef, useState } from '../react.js'
import { inRange, SETTINGS } from '../../config/settings.js'

export function PinCurveDuration({ phase, duration, auto, label, disabled, t, change }) {
  const [text, setText] = useState(null)
  const drag = useRef(null)
  const spec = phase ? SETTINGS.pinPreviewExpandMs : SETTINGS.pinPreviewPressMs
  const { min, max } = spec
  const limit = ms => Math.max(min, Math.min(max, Math.round(ms)))
  const name = label + ' · ' + t('pinCurveDuration')
  const fields = ms => phase ? { pinPreviewExpandMs: ms, pinPreviewExpandAuto: false } : { pinPreviewPressMs: ms }
  function finish() {
    const last = drag.current?.last
    drag.current = null
    if (last != null) change(fields(last))
  }
  return h('div', { className: 'curve-duration' },
    h('span', null, t('pinCurveDuration')),
    h('div', { className: 'curve-range', dir: 'ltr' },
      h('small', null, min),
      h('input', {
        type: 'range', min, max, step: 1, value: duration, disabled, 'aria-label': name,
        'aria-valuetext': auto ? t('pinCurveAuto') + ' · 190–280 ms' : duration + ' ms',
        onPointerDown(e) {
          if (e.button !== 0) return
          drag.current = {}
          e.currentTarget.setPointerCapture(e.pointerId)
        },
        onChange(e) {
          const ms = e.target.valueAsNumber
          if (drag.current) drag.current.last = ms
          change(fields(ms), !drag.current)
        },
        onPointerUp: finish, onLostPointerCapture: finish, onBlur: finish,
      }),
      h('small', null, max)),
    h('label', { className: 'curve-ms', dir: 'ltr' },
      h('input', {
        type: 'number', min, max, step: 1, disabled, 'aria-label': name + ' (ms)',
        value: text ?? (auto ? '' : duration), placeholder: auto ? '≈' + duration : undefined,
        onChange(e) {
          const { value, valueAsNumber: ms } = e.target
          setText(value)
          if (inRange(spec, ms)) change(fields(ms))
        },
        onBlur(e) {
          const ms = e.target.valueAsNumber
          if (Number.isFinite(ms) && !inRange(spec, ms)) change(fields(limit(ms)))
          setText(null)
        },
        onKeyDown(e) {
          if (e.key === 'Enter') {
            e.preventDefault()
            e.currentTarget.blur()
          } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
            e.preventDefault()
            const step = (e.shiftKey ? 10 : 1) * (e.key === 'ArrowUp' ? 1 : -1)
            setText(null)
            change(fields(limit(duration + step)))
          }
        },
      }), 'ms'),
    phase === 1 && h('button', {
      type: 'button', className: 'curve-auto', 'aria-pressed': auto, disabled,
      title: t('pinCurveAuto') + ' · 190–280 ms',
      onClick: () => change({ pinPreviewExpandAuto: !auto }),
    }, t('pinCurveAuto')))
}
