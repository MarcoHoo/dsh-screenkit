import { DEFAULTS } from '../../config/settings.js'

// Keep this sampler in sync with PinDissolveNoise. Each new image has its own
// seed and rotation. The contours stay fixed throughout a single animation.
function corner(n) {
  n = Math.imul(n ^ (n >>> 16), 0x7feb352d)
  n = Math.imul(n ^ (n >>> 15), 0x846ca68b)
  return (n >>> 8) * (2 / 16777216) - 1
}

function noise(x, y, seed) {
  const i = Math.floor(x), j = Math.floor(y)
  x -= i
  y -= j
  x *= x * (3 - 2 * x)
  y *= y * (3 - 2 * y)
  const dx = 0x9e3779b1, dy = 0x85ebca77
  const h = seed + Math.imul(i, dx) + Math.imul(j, dy)
  let a = corner(h), b = corner(h + dy)
  a += (corner(h + dx) - a) * x
  b += (corner(h + dy + dx) - b) * x
  return a + (b - a) * y
}

export function dissolveNoise(width, height, random, cfg = {}) {
  const seed = Math.floor(random() * 0x80000000)
  const angle = random() * 2 * Math.PI
  const span = Math.min(width, height)
  const size = Math.max(28, Math.min(148, 20 + .115 * span))
  const cos = Math.cos(angle) / size, sin = Math.sin(angle) / size
  const layer = 0xc2b2ae3d
  const frequency = 100 / (cfg.pinDissolveTearScale ?? DEFAULTS.pinDissolveTearScale)
  const cx = width / 2, cy = height / 2
  const ax = cx + width * (cfg.pinDissolveOffsetX ?? 0) / 100
  const ay = cy + height * (cfg.pinDissolveOffsetY ?? 0) / 100
  const transform = cfg.pinDissolvePattern !== 'together' && (frequency !== 1 || ax !== cx || ay !== cy)
  function warp(x, y) {
    const u = x * cos - y * sin, v = x * sin + y * cos
    const wx = noise(.89 * u, .89 * v, seed)
    const wy = noise(.81 * u + .57 * v, .81 * v - .57 * u, seed + layer)
    const fine = noise(4.27 * u + 3.81 * v, 4.27 * v - 3.81 * u, seed + 4 * layer)
    return { u, v, wx, wy, fine }
  }
  return (x, y) => {
    const wind = warp(x, y)
    // Anchor the same part of the pattern at the translated image centre.
    const { u, v, wx, wy, fine } = transform ? warp(cx + (x - ax) * frequency, cy + (y - ay) * frequency) : wind
    const p = u + .48 * wx, q = v + .48 * wy
    const broad = noise(p, q, seed + 2 * layer)
    const middle = noise(1.91 * p - 1.18 * q, 1.18 * p + 1.91 * q, seed + 3 * layer)
    const detail = noise(13.7 * u - 5.2 * v, 5.2 * u + 13.7 * v, seed + 5 * layer)
    return {
      fx: 2 * wind.wx / (1 + Math.abs(wind.wx)), fy: 2 * wind.wy / (1 + Math.abs(wind.wy)),
      curl: 2 * wind.fine / (1 + Math.abs(wind.fine)),
      shape: .60 * broad + .40 * middle + .23 * fine + .12 * detail,
    }
  }
}

export function pixelRank(offset, seed) {
  const n = Math.imul(offset ^ seed, 0x9e3779b1)
  return Math.imul(n ^ (n >>> 16), 0x85ebca77) >>> 24
}
