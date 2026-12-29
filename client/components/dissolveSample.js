import { dissolveNoise, pixelRank } from './dissolveNoise.js'

// The settings sample uses only generated pixels. The short-lived field follows
// PinDissolveField's release wave, per-image timing and curved trajectories.
export const stageWidth = 640, stageHeight = 512
const cards = [
  { w: 206, h: 110, y: 107, sky: '#338abb', light: '#fff1b5', rock: '#036078', near: '#072d4d', sun: 76 },
  { w: 270, h: 144, y: 256, sky: '#6152b7', light: '#ffbb80', rock: '#864c83', near: '#242955', sun: 164 },
  { w: 206, h: 110, y: 405, sky: '#4e56b4', light: '#90f1d6', rock: '#4163a7', near: '#162e5e', sun: 198 },
]

function card(ctx, index, scale = 1, border = false) {
  const { w, h, y, sky, light, rock, near, sun } = cards[index]
  ctx.save()
  ctx.translate(stageWidth / 2, y)
  ctx.scale(scale * w / 270, scale * h / 144)
  ctx.translate(-135, -72)
  ctx.beginPath()
  ctx.roundRect(0, 0, 270, 144, 9)
  if (border) {
    ctx.lineWidth = 6
    ctx.strokeStyle = '#78b1ff'
    ctx.stroke()
  }
  ctx.clip()
  const skyFill = ctx.createLinearGradient(0, 0, 0, 93)
  skyFill.addColorStop(0, sky)
  skyFill.addColorStop(1, light)
  ctx.fillStyle = skyFill
  ctx.fillRect(0, 0, 270, 144)
  ctx.fillStyle = '#fff7d7'
  ctx.beginPath()
  ctx.arc(sun, 58, index === 1 ? 23 : 16, 0, 2 * Math.PI)
  ctx.fill()
  for (let i = 1; i < 25; i++) {
    ctx.globalAlpha = .35 + i % 5 * .1
    ctx.fillRect((i * i * 7 + index * 52) % 270, (i * 19) % 46, 1.5, 1.5)
  }
  function ridge(color, points) {
    ctx.fillStyle = color
    ctx.beginPath()
    ctx.moveTo(0, 144)
    for (const [x, y] of points) ctx.lineTo(x, y)
    ctx.lineTo(270, 144)
    ctx.fill()
  }
  ctx.globalAlpha = .65
  ridge(rock, [[0, 77], [36, 54], [64, 72], [99, 62 + index * 6], [141, 89], [196, 74], [220, 57], [270, 79]])
  ctx.globalAlpha = 1
  ridge(rock, [[0, 51 + 7 * index], [72, 86], [121, 97], [195, 95], [227, 76], [270, 71]])
  const water = ctx.createLinearGradient(0, 94, 0, 144)
  water.addColorStop(0, light)
  water.addColorStop(1, sky)
  ctx.fillStyle = water
  ctx.fillRect(0, 94, 270, 50)
  ctx.fillStyle = '#fff6cd'
  for (let i = 0; i < 9; i++) ctx.fillRect(sun - 16 + i * 1.25 + Math.sin(i * 3) * 6, 96 + i * 3.5, 33 - i * 3, 1.5)
  ridge(near, [[0, 69], [48, 96], [94, 102], [45, 104], [0, 96], [0, 109], [110, 144],
    [169, 144], [241, 116], [270, 107]])
  for (const x of [4, 16, 25, 32, 56, 248, 254, 265]) {
    const height = 35 - Math.min(x, 270 - x) / 2
    for (let k = 0; k < 3; k++) {
      ctx.beginPath()
      const top = 125 - height + k * 9
      ctx.moveTo(x, top)
      ctx.lineTo(x + 6 + k * 2, top + 18)
      ctx.lineTo(x - 6 - k * 2, top + 18)
      ctx.fill()
    }
  }
  ctx.restore()
}

const pinScale = 1.7
export function drawSample(ctx, mode, scale = 1, pressing = true) {
  ctx.clearRect(0, 0, stageWidth, stageHeight)
  if (mode === 'close') return card(ctx, 1, pinScale, true)
  ctx.globalAlpha = .78
  card(ctx, 0)
  card(ctx, 2)
  ctx.globalAlpha = 1
  if (mode !== 'pin' || pressing) card(ctx, 1, scale, true)
}

function motion(cfg, index, x, y, random, field) {
  const tile = cards[index]
  const scale = cfg.single ? pinScale : 1
  const nx = (x - stageWidth / 2) * 2 / (tile.w * scale), ny = (y - tile.y) * 2 / (tile.h * scale)
  const r = Math.hypot(nx, ny)
  const { fx, fy, curl, shape } = field(x - stageWidth / 2 + tile.w * scale / 2, y - tile.y + tile.h * scale / 2)
  let front = .46 + .56 * shape
  switch (cfg.pinDissolvePattern) {
    case 'center': front = r * .69 + .15 * shape; break
    case 'edges': {
      const depth = Math.max(0, 1 - Math.max(Math.abs(nx), Math.abs(ny)))
      front = depth + (.18 + .72 * depth * (1 - depth)) * shape
      break
    }
    case 'together': front = 0; break
  }
  const start = Math.min(.475, .51 * Math.max(0, front)) + .03 + .015 * random()
  const life = Math.min(1 - start, (.54 + .46 * random()) * (1 - .44 * start))
  const speed = .28 + .58 * random()
  let dx = nx / Math.max(.12, r), dy = ny / Math.max(.12, r)
  switch (cfg.pinDissolveDirection) {
    case 'up': dx = 0; dy = -1; break
    case 'down': dx = 0; dy = 1; break
    case 'left': dx = -1; dy = 0; break
    case 'right': dx = 1; dy = 0; break
    case 'smart':
      if (cfg.pin && index !== 1) { dx *= .34; dy = index - 1 }
      else { dx *= .56; dy = dy * .48 - .18 }
  }
  const wind = cfg.pinDissolveWind * .01, swirl = cfg.pinDissolveSwirl * .01
  const distance = cfg.pinDissolveDistance, angle = .16 + wind * .40
  return {
    start: cfg.pinDissolveStaggerMs * index / 2 + start * cfg.pinDissolveDurationMs,
    life: life * cfg.pinDissolveDurationMs,
    dx: distance * (speed * dx + wind * .42 * fx + angle * (random() - .5)),
    dy: distance * (speed * dy + wind * .42 * fy + angle * (random() - .5)),
    bendX: distance * swirl * (.33 * fy + .14 * curl),
    bendY: distance * swirl * (-.33 * fx + .13 * curl),
    size: cfg.pinDissolveSizeTenths * .1 * (1 + cfg.pinDissolveVariation * .01 * (random() * 1.45 - .77)),
  }
}

export function dissolveSample(ctx, settings, mode, seed = 1363) {
  const cfg = { ...settings, pin: mode === 'pin', single: mode === 'close' }
  if (cfg.single) cfg.pinDissolveStaggerMs = 0
  drawSample(ctx, mode, 1, false)
  const source = ctx.getImageData(0, 0, stageWidth, stageHeight)
  const pixels = new Uint32Array(source.data.buffer)
  const step = Math.max(2, Math.floor(.088 * cfg.pinDissolveSizeTenths))
  const grains = []
  const random = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296
  const scale = cfg.single ? pinScale : 1
  const fields = cards.map(card => dissolveNoise(card.w * scale, card.h * scale, random, cfg))
  const speckleSeed = Math.floor(random() * 0x80000000)
  const halfSpread = .03 * cfg.pinDissolveDurationMs
  for (let y = 0; y < stageHeight; y += step) {
    const index = cfg.single ? 1 : y < 174 ? 0 : y < 338 ? 1 : 2
    for (let x = 0; x < stageWidth; x += step) {
      const offset = y * stageWidth + x
      // Check the whole patch to include antialiased strokes at card edges.
      let p = -1
      for (let j = 0; j < step && p < 0; j++) {
        const row = offset + j * stageWidth
        for (let i = row; i < row + step; i++) {
          if (pixels[i]) { p = i * 4; break }
        }
      }
      if (p < 0) continue
      const grain = motion(cfg, index, x + step / 2, y + step / 2, random, fields[index])
      grain.offset = offset
      grain.x = x + step * random() - .5
      grain.y = y + step * random() - .5
      grain.color = random() * 100 < cfg.pinDissolveDensity
        ? 'rgb(' + source.data[p] + ',' + source.data[p + 1] + ',' + source.data[p + 2] + ')' : ''
      grain.alpha = source.data[p + 3] / 255
      grains.push(grain)
    }
  }
  const fadeTime = .32 + .0068 * cfg.pinDissolveFade
  return (ms, scale) => {
    for (const grain of grains) {
      if (grain.offset < 0 || ms < grain.start - halfSpread) continue
      const threshold = Math.floor(128 + 128 * (ms - grain.start) / halfSpread)
      for (let j = 0, i = grain.offset; j < step; j++, i += stageWidth) {
        if (threshold >= 256) pixels.fill(0, i, i + step)
        else for (let k = i; k < i + step; k++) if (pixelRank(k, speckleSeed) < threshold) pixels[k] = 0
      }
      if (threshold >= 256) grain.offset = -1
    }
    ctx.putImageData(source, 0, 0)
    for (const g of grains) {
      if (!g.color || ms < g.start) continue
      const age = (ms - g.start) / g.life
      if (age >= 1) continue
      const drift = age * (1.55 - .55 * age), curl = 4 * age * (1 - age)
      const f = Math.min(1, (1 - age) / fadeTime)
      const size = g.size * (1 - .55 * age * age)
      ctx.globalAlpha = f * f * (3 - 2 * f) * g.alpha
      ctx.fillStyle = g.color
      const x = g.x + g.dx * drift + g.bendX * curl, y = g.y + g.dy * drift + g.bendY * curl
      if (size <= 2) ctx.fillRect(x - size / 2, y - size / 2, size, size)
      else {
        ctx.beginPath()
        ctx.arc(x, y, size / 2, 0, Math.PI * 2)
        ctx.fill()
      }
    }
    ctx.globalAlpha = 1
    if (cfg.pin) card(ctx, 1, scale)
  }
}
