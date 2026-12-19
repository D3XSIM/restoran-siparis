import type { Appearance } from './types'

type Rgb = [number, number, number]

const PALETTES = {
  light: { bg: '#EEF1ED', surface: '#FFFFFF' },
  dark: { bg: '#111613', surface: '#1B221E' },
}
const INK: Rgb = [20, 29, 24]
const PAPER: Rgb = [245, 248, 246]
const READABLE = 4.5

export const defaultBackground = (theme: Appearance['theme']) => PALETTES[theme].bg

const parse = (hex: string): Rgb => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) as Rgb
const css = (color: Rgb) => `rgb(${color.map(Math.round).join(' ')})`
const mix = (a: Rgb, b: Rgb, share: number) => a.map((value, i) => value + (b[i]! - value) * share) as Rgb

function luminance(color: Rgb): number {
  const [r, g, b] = color.map((value) => {
    const c = value / 255
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  }) as Rgb
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

function contrast(a: Rgb, b: Rgb): number {
  const [low, high] = [luminance(a), luminance(b)].sort((x, y) => x - y) as [number, number]
  return (high + 0.05) / (low + 0.05)
}

const readableOn = (background: Rgb) => (contrast(INK, background) >= contrast(PAPER, background) ? INK : PAPER)

/** Rengi, zemin üzerinde okunana kadar koyulaştırır veya açar. */
function adjustFor(background: Rgb, color: Rgb, target = READABLE): Rgb {
  const toward = readableOn(background)
  for (let share = 0; share < 1; share += 0.05) {
    const candidate = mix(color, toward, share)
    if (contrast(candidate, background) >= target) return candidate
  }
  return toward
}

/** İşletmenin seçtiği renkleri uygular. Yazı renkleri zemine göre hesaplandığından her seçimde okunur kalır. */
export function applyTheme(appearance: Appearance) {
  const palette = PALETTES[appearance.theme]
  const surface = parse(palette.surface)
  const background = parse(appearance.backgroundColor ?? palette.bg)
  const accent = parse(appearance.accentColor)
  const onBackground = readableOn(background)
  const accentText = adjustFor(surface, accent)
  const table = parse(appearance.tableColor ?? appearance.accentColor)

  const root = document.documentElement
  root.dataset.theme = appearance.theme
  root.dataset.corners = appearance.corners
  root.style.fontSize = `${appearance.fontScale}%`
  const variables: Record<string, string> = {
    '--bg': css(background),
    '--on-bg': css(onBackground),
    '--on-bg-muted': css(adjustFor(background, mix(onBackground, background, 0.35))),
    '--accent': css(accent),
    '--on-accent': css(readableOn(accent)),
    '--accent-text': css(accentText),
    // Beyaz kart üstünde beyaz düğme gibi seçimlerde sınır çizgisi düğmeyi görünür tutar.
    '--accent-line': css(contrast(accent, surface) < 1.6 ? accentText : accent),
    '--table': css(table),
    '--on-table': css(readableOn(table)),
    '--table-line': css(contrast(table, surface) < 1.6 ? adjustFor(surface, table) : table),
    '--bg-image': appearance.backgroundImage ? `url("/media/${appearance.backgroundImage}")` : 'none',
  }
  for (const [name, value] of Object.entries(variables)) root.style.setProperty(name, value)
  document.title = appearance.name
  void showLogo(appearance.logo, surface)
}

export async function loadImage(url: string): Promise<HTMLImageElement> {
  const image = new Image()
  image.src = url
  await image.decode()
  return image
}

const DEFAULT_ICON = '/favicon.svg'
const ICON_SIZE = 128
let shownLogo = ''

/** Logoyu sekmenin simgesi yapar, kasa penceresi de simgesini buradan alır. Zeminde seçilmeyen logonun arkasına zemin koyar. */
async function showLogo(logo: string | null, surface: Rgb) {
  const key = `${logo} ${surface}`
  if (key === shownLogo) return
  shownLogo = key
  const canvas = logo ? await drawIcon(`/media/${logo}`).catch(() => null) : null
  if (key !== shownLogo) return
  const link = document.querySelector<HTMLLinkElement>('link[rel=icon]')!
  link.type = canvas ? 'image/png' : 'image/svg+xml'
  link.href = canvas ? canvas.toDataURL('image/png') : DEFAULT_ICON
  const plate = canvas && findPlate(canvas, surface)
  document.documentElement.style.setProperty('--logo-plate', plate ? css(plate) : 'transparent')
}

/** Geniş veya uzun logolar kare simgeye bozulmadan sığdırılır. */
async function drawIcon(url: string): Promise<HTMLCanvasElement> {
  const image = await loadImage(url)
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = ICON_SIZE
  const scale = ICON_SIZE / Math.max(image.naturalWidth, image.naturalHeight)
  const [width, height] = [image.naturalWidth * scale, image.naturalHeight * scale]
  canvas.getContext('2d')!.drawImage(image, (ICON_SIZE - width) / 2, (ICON_SIZE - height) / 2, width, height)
  return canvas
}

/** Saydam zeminli logonun kenarları yüzeyde kayboluyorsa, onları gösterecek zemin rengini döner. */
function findPlate(canvas: HTMLCanvasElement, surface: Rgb): Rgb | null {
  const { data } = canvas.getContext('2d')!.getImageData(0, 0, ICON_SIZE, ICON_SIZE)
  const alpha = (x: number, y: number) => data[(y * ICON_SIZE + x) * 4 + 3]!
  const edges: Rgb[] = []
  for (let y = 2; y < ICON_SIZE - 2; y++) {
    for (let x = 2; x < ICON_SIZE - 2; x++) {
      const isEdge = alpha(x, y) > 200 && [alpha(x - 2, y), alpha(x + 2, y), alpha(x, y - 2), alpha(x, y + 2)].some((value) => value < 60)
      if (isEdge) edges.push([...data.subarray((y * ICON_SIZE + x) * 4, (y * ICON_SIZE + x) * 4 + 3)] as Rgb)
    }
  }
  const hiddenOn = (background: Rgb) => edges.filter((color) => contrast(color, background) < 1.8).length
  const plate = readableOn(surface)
  const hidden = hiddenOn(surface)
  return hidden > edges.length * 0.2 && hiddenOn(plate) < hidden ? plate : null
}
