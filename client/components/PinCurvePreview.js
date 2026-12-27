import { h, useEffect, useRef, useState } from '../react.js'
import { curveProgress } from '../../config/preview-curves.js'

// A self-contained sample keeps the settings page independent of private history.
function Landscape({ thumb }) {
  return h('svg', { ref: thumb, className: 'curve-picture', viewBox: '0 0 240 144', 'aria-hidden': true },
    h('defs', null,
      h('linearGradient', { id: 'dsh-curve-sky', x2: '0%', y2: '100%' },
        h('stop', { stopColor: '#596bca' }), h('stop', { offset: '.5', stopColor: '#eea2aa' }),
        h('stop', { offset: '1', stopColor: '#ffe093' })),
      h('linearGradient', { id: 'dsh-curve-water', x2: '0%', y2: '100%' },
        h('stop', { stopColor: '#f9b89f' }), h('stop', { offset: '.35', stopColor: '#a195d6' }),
        h('stop', { offset: '1', stopColor: '#4152a1' }))),
    h('path', { fill: 'url(#dsh-curve-sky)', d: 'M0 0H240V90H0Z' }),
    h('circle', { cx: 151, cy: 64, r: 23, fill: '#fff6c2' }),
    h('path', { fill: '#fff1d3', opacity: .55, d: 'M15 45l55-3 27 3Zm96-13 38-2 26 2Zm56 19 51-3 19 3Z' }),
    h('path', { fill: '#ac7da4', d: 'M0 72l46-11 33 6 18-7 53 22 50-21 40 4v28H0Z' }),
    h('path', { fill: '#635899', d: 'M0 68l29-7 24 11 11-2 58 19 48-9 51-21 19 6v31H0Z' }),
    h('path', { fill: 'url(#dsh-curve-water)', d: 'M0 88H240V144H0Z' }),
    h('path', { stroke: '#ffe3b0', strokeWidth: 1.7, opacity: .9, d: 'M133 90h36m-28 4h24m-35 4h25m-9 5h18m-23 6h12m-18 7h11m9 8h7' }),
    h('path', { fill: '#323d79', d: 'M0 49l12 5 22 20 30 5 36 14H0Zm240 12-26 18-21 5-15 6h62Z' }),
    h('path', { fill: '#17264f', d: 'M0 98l23 8 21 10 31 8 37 20H0Zm240 7-18 5-17 12-54 22h89Z' }),
    ...[[10, 106, 1.3], [22, 110, .9], [37, 118, .64], [45, 120, .9], [66, 128, .46],
      [202, 127, .6], [213, 124, .9], [230, 116, 1.45], [239, 111, 1.1]].map(([x, y, s]) =>
      h('path', { key: x, transform: 'translate(' + x + ' ' + y + ') scale(' + s + ')', fill: '#17264f',
        d: 'M0-37l5 13h-2l5 10h-3l6 12H2V4h-4v-6h-9l6-12h-3l5-10h-2Z' })))
}

// A 2x pin uses the same physical scale ratio and duration rule as the helper.
const pressed = .955
const ratio = 2 / pressed
export const SAMPLE_EXPAND_MS = 190 + 40 * Math.log2(ratio)

export function PinCurvePreview({ curves, pressMs, expandMs, replay, phase, showProgress, t }) {
  const [speed, setSpeed] = useState(1)
  const [play, setPlay] = useState(0)
  const picture = useRef(null)
  const gallery = useRef(null)
  useEffect(() => {
    if (!play && !replay) return
    const [press, expand] = curves
    const duration = pressMs + expandMs
    let frame, timer, start
    const image = picture.current, neighbors = gallery.current
    function draw(now) {
      if (start == null) start = now
      const ms = (now - start) * speed
      const pressing = ms < pressMs
      const progress = Math.min(1, Math.max(0, (ms - pressMs) / expandMs))
      const time = pressing ? ms / pressMs : progress
      const eased = curveProgress(pressing ? press : expand, time)
      const scale = pressing ? 1 - (1 - pressed) * eased : pressed * Math.pow(ratio, eased)
      if (phase === (pressing ? 0 : 1)) showProgress(time, eased)
      else showProgress(null)
      image.style.transform = 'scale(' + scale + ')'
      neighbors.style.opacity = Math.pow(Math.max(0, 1 - progress / .55), 2)
      if (ms < duration) frame = requestAnimationFrame(draw)
      else timer = setTimeout(reset, 900)
    }
    function reset() {
      showProgress(null)
      image.style.transform = ''
      neighbors.style.opacity = ''
    }
    frame = requestAnimationFrame(draw)
    return () => { cancelAnimationFrame(frame); clearTimeout(timer); reset() }
  }, [play, replay, speed, phase])
  return h('div', { className: 'curve-panel' },
    h('div', { className: 'curve-stage', 'aria-hidden': true },
      h('div', { ref: gallery, className: 'curve-neighbors' }), h(Landscape, { thumb: picture })),
    h('div', { className: 'curve-actions' },
      h('button', { className: 'curve-replay', type: 'button', onClick: () => setPlay(n => n + 1) },
        h('svg', { width: 12, height: 12, viewBox: '0 0 12 12', fill: 'currentColor' }, h('path', { d: 'M2 1L11 6 2 11Z' })),
        t('pinCurveReplay')),
      h('div', { className: 'curve-switch' },
        ...[1, .25].map(n => h('button', {
          key: n, type: 'button', 'aria-pressed': speed === n, onClick: () => { setSpeed(n); setPlay(i => i + 1) },
        }, n + '×')))))
}
