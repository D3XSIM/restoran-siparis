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

  const root = document.documentElement
  root.dataset.theme = appearance.theme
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
    '--bg-image': appearance.backgroundImage ? `url("/media/${appearance.backgroundImage}")` : 'none',
  }
  for (const [name, value] of Object.entries(variables)) root.style.setProperty(name, value)
  document.title = appearance.name
}
