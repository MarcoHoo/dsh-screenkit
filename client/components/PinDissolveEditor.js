import { h, useRef, useState } from '../react.js'
import { DEFAULTS, SETTINGS } from '../../config/settings.js'
import { useAnimationSettings } from '../hooks/useAnimationSettings.js'
import { ChevronDown, ChevronRight } from './Icons.js'
import { PinDissolvePreview } from './PinDissolvePreview.js'
import { Switch } from './Switch.js'

// Presets affect the look, never the user's motion or enable preferences.
const fields = Object.keys(SETTINGS).filter(k => k.startsWith('pinDissolve') && SETTINGS[k].type !== 'boolean')
const tearFields = ['pinDissolveTearScale', 'pinDissolveOffsetX', 'pinDissolveOffsetY']
const appearance = settings => Object.fromEntries(fields.map(k => [k, settings[k]]))
const natural = {
  pinDissolveDurationMs: 650, pinDissolveSizeTenths: 15, pinDissolveDensity: 80,
  pinDissolveDistance: 100, pinDissolveWind: 45, pinDissolveDirection: 'smart', pinDissolvePattern: 'patches',
  pinDissolveTearScale: 100, pinDissolveOffsetX: 0, pinDissolveOffsetY: 0,
  pinDissolveSwirl: 55, pinDissolveFade: 50, pinDissolveVariation: 60, pinDissolveStaggerMs: 45,
}
const presets = {
  defaults: appearance(DEFAULTS),
  natural,
  dust: {
    ...natural, pinDissolveDurationMs: 950, pinDissolveSizeTenths: 10, pinDissolveDensity: 95,
    pinDissolveDistance: 75, pinDissolveWind: 25, pinDissolveDirection: 'up',
    pinDissolveSwirl: 35, pinDissolveFade: 60, pinDissolveVariation: 40, pinDissolveStaggerMs: 70,
  },
  sand: {
    ...natural, pinDissolveDurationMs: 850, pinDissolveSizeTenths: 18, pinDissolveDensity: 90,
    pinDissolveDistance: 205, pinDissolveWind: 68, pinDissolveDirection: 'right',
    pinDissolveSwirl: 38, pinDissolveFade: 32, pinDissolveVariation: 75, pinDissolveStaggerMs: 90,
  },
  burst: {
    ...natural, pinDissolveDurationMs: 360, pinDissolveSizeTenths: 26, pinDissolveDensity: 88,
    pinDissolveDistance: 145, pinDissolveWind: 32, pinDissolveDirection: 'outward', pinDissolvePattern: 'together',
    pinDissolveSwirl: 18, pinDissolveFade: 70, pinDissolveVariation: 80, pinDissolveStaggerMs: 0,
  },
}

function Choice({ label, value, options, disabled, select }) {
  return h('label', { className: 'dissolve-choice' }, h('span', null, label),
    h('span', { className: 'dsh-screenkit-selectWrap' },
      h('select', {
        className: 'dsh-screenkit-select', 'aria-label': label, title: options[value], value, disabled,
        onChange: e => select(e.target.value),
      }, ...Object.entries(options).map(([id, name]) => h('option', { key: id, value: id }, name))),
      h('span', { className: 'dsh-screenkit-chevron' }, h(ChevronDown))))
}

function Slider({ field, label, value, disabled, change, unit = '%', factor = 1 }) {
  const [text, setText] = useState(null)
  const drag = useRef(null)
  const { min, max } = SETTINGS[field]
  const limit = n => Math.max(min, Math.min(max, Math.round(n * factor)))
  const number = value / factor
  function finish() {
    const last = drag.current?.last
    drag.current = null
    if (last != null) change({ [field]: last })
  }
  return h('div', { className: 'dissolve-slider' },
    h('span', null, label),
    h('input', {
      type: 'range', 'aria-label': label, 'aria-valuetext': number + ' ' + unit, dir: 'ltr',
      min: min / factor, max: max / factor, value: number, step: 1 / factor, disabled,
      onPointerDown(e) {
        if (e.button !== 0 || disabled) return
        drag.current = {}
        e.currentTarget.setPointerCapture(e.pointerId)
      },
      onChange(e) {
        const next = limit(e.target.valueAsNumber)
        if (drag.current) drag.current.last = next
        change({ [field]: next }, !drag.current)
      },
      onPointerUp: finish, onLostPointerCapture: finish, onPointerCancel: finish, onBlur: finish,
    }),
    h('label', { dir: 'ltr', className: 'dissolve-number' },
      h('input', {
        type: 'number', 'aria-label': label + ' (' + unit + ')', value: text ?? number, disabled,
        min: min / factor, max: max / factor, step: 1 / factor,
        onChange: e => setText(e.target.value),
        onBlur(e) {
          const n = e.target.valueAsNumber
          if (Number.isFinite(n) && limit(n) !== value) change({ [field]: limit(n) })
          setText(null)
        },
        onKeyDown(e) {
          if (e.key === 'Enter') { e.preventDefault(); e.currentTarget.blur() }
          if (e.key === 'Escape') { e.preventDefault(); setText(null) }
        },
      }), unit))
}

export function PinDissolveEditor({ value, disabled, t, setFields }) {
  const { settings, draft, change, replay } = useAnimationSettings(value, disabled, setFields)
  const tearDraft = draft && tearFields.some(field => field in draft) ? draft : null
  const [open, setOpen] = useState(false)
  const custom = useRef(null)
  const enabled = settings.pinDissolveEnabled
  const locked = disabled || !enabled
  const preset = Object.keys(presets).find(id => fields.every(k => settings[k] === presets[id][k])) ?? 'custom'
  function pick(id) {
    if (preset === 'custom') custom.current = appearance(settings)
    return change(id === 'custom' ? custom.current : presets[id])
  }
  const slider = (field, label, unit, factor) => h(Slider, {
    field, value: settings[field], label, unit, factor, change,
    disabled: locked || (settings.pinDissolvePattern === 'together' && tearFields.includes(field)),
  })
  const choice = (field, label, options) => h(Choice, {
    label, value: settings[field], options, disabled: locked, select: next => change({ [field]: next }),
  })
  return h('details', {
    className: 'dsh-screenkit-advanced dsh-screenkit-dissolve',
    onToggle(e) { if (e.target === e.currentTarget) setOpen(e.currentTarget.open) },
  },
  h('summary', null,
    h('span', { className: 'dsh-screenkit-advancedArrow' }, h(ChevronRight)),
    h('span', { className: 'dsh-screenkit-advancedTitle' }, t('pinDissolveTitle')),
    h('span', { className: 'dsh-screenkit-advancedDesc' }, t('pinDissolveHint'))),
  h('div', { className: 'dsh-screenkit-advancedBody' },
    h(Switch, {
      label: t('pinDissolveEnable'), checked: enabled, disabled,
      onChange: next => change({ pinDissolveEnabled: next }),
    }),
    h('label', { className: 'dissolve-motion' },
      h('input', { type: 'checkbox', checked: settings.pinDissolveFollowSystem, disabled: locked,
        onChange: e => change({ pinDissolveFollowSystem: e.target.checked }) }),
      h('span', null, t('pinDissolveSystem')),
      h('span', { className: 'dsh-screenkit-hint' }, t('pinDissolveSystemHint'))),
    h('div', { className: 'dissolve-columns' },
      h('div', { className: 'dissolve-controls' },
        h('div', { className: 'dissolve-presets' },
          h(Choice, {
            label: t('pinDissolvePreset'), value: preset, disabled: locked, select: pick, options: {
              defaults: t('pinDissolveDefault'), natural: t('pinDissolveNatural'), dust: t('pinDissolveDust'),
              sand: t('pinDissolveSand'), burst: t('pinDissolveBurst'),
              ...((preset === 'custom' || custom.current) && { custom: t('custom') }),
            },
          }),
          h('button', { className: 'dissolve-reset', type: 'button', disabled: locked, onClick: () => pick('defaults') },
            t('pinDissolveReset'))),
        slider('pinDissolveDurationMs', t('pinCurveDuration'), 'ms'),
        slider('pinDissolveSizeTenths', t('pinDissolveSize'), 'px', 10),
        slider('pinDissolveDensity', t('pinDissolveDensity')),
        slider('pinDissolveDistance', t('pinDissolveDistance'), 'px'),
        slider('pinDissolveWind', t('pinDissolveWind')),
        h('details', { className: 'dissolve-more' },
          h('summary', null, h(ChevronRight), t('advancedTitle')),
          choice('pinDissolveDirection', t('pinDissolveDirection'), {
            smart: t('pinDissolveSmart'), up: t('pinDissolveUp'), down: t('pinDissolveDown'),
            left: t('pinDissolveLeft'), right: t('pinDissolveRight'), outward: t('pinDissolveOutward'),
          }),
          choice('pinDissolvePattern', t('pinDissolvePattern'), {
            patches: t('pinDissolvePatches'), center: t('pinDissolveCenter'),
            edges: t('pinDissolveEdges'), together: t('pinDissolveTogether'),
          }),
          slider('pinDissolveTearScale', t('pinDissolveTearScale')),
          slider('pinDissolveOffsetX', t('pinDissolveOffsetX')),
          slider('pinDissolveOffsetY', t('pinDissolveOffsetY')),
          slider('pinDissolveSwirl', t('pinDissolveSwirl')),
          slider('pinDissolveFade', t('pinDissolveFade')),
          slider('pinDissolveVariation', t('pinDissolveVariation')),
          slider('pinDissolveStaggerMs', t('pinDissolveStagger'), 'ms'))),
      open && h(PinDissolvePreview, { settings, tearDraft, replay, t }))))
}
