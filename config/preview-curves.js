// One form value keeps both halves of a gesture together during live saves.
// Control points are x1,y1,x2,y2 for the press, then the expansion.
export const DEFAULT_CURVES = '0.099,0.768,0.795,0.232|0.315,0,0.088,1'
const coordinate = /^(?:0(?:\.\d{1,6})?|1(?:\.0{1,6})?)$/

export function normalizeCurves(raw) {
  if (typeof raw !== 'string' || raw.length > 71) return DEFAULT_CURVES
  const phases = raw.trim().split('|')
  if (phases.length !== 2 || !phases.every(phase => {
    const values = phase.split(',')
    return values.length === 4 && values.every(n => coordinate.test(n))
  })) return DEFAULT_CURVES
  return phases.join('|')
}

export function parseCurves(raw) {
  return normalizeCurves(raw).split('|').map(phase => phase.split(',').map(Number))
}

function sample(t, a, b) {
  const s = 1 - t
  return t * (3 * s * (s * a + t * b) + t * t)
}

// Time is x, not the parameter along the path. Bisection also handles
// coincident handles and vertical tangents without dividing by a slope.
export function curveProgress([x1, y1, x2, y2], time) {
  if (time <= 0 || time >= 1) return time <= 0 ? 0 : 1
  let low = 0, high = 1
  for (let i = 0; i < 24; i++) {
    const t = (low + high) / 2
    if (sample(t, x1, x2) < time) low = t
    else high = t
  }
  return sample((low + high) / 2, y1, y2)
}
