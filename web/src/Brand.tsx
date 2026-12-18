import type { Appearance } from './types'

export function Brand({ appearance }: { appearance: Appearance }) {
  return (
    <div className="brand">
      {appearance.logo
        ? <img src={`/media/${appearance.logo}`} alt="" />
        : <span className="monogram" aria-hidden>{appearance.name.charAt(0).toLocaleUpperCase('tr')}</span>}
      <strong>{appearance.name}</strong>
    </div>
  )
}
