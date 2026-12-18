import { useCallback, useEffect, useRef, useState } from 'react'
import { api, errorText } from '../api'
import { Brand } from '../Brand'
import { formatAmount } from '../format'
import type { Appearance, OptionGroup, PublicCategory } from '../types'
import { Empty, Loading } from '../ui'

/** Müşterinin QR kodla açtığı, yalnızca bakılan menü. Cihazın eşleşmiş olması gerekmez. */
export function PublicMenu({ appearance }: { appearance: Appearance }) {
  const [menu, setMenu] = useState<PublicCategory[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const sections = useRef<(HTMLElement | null)[]>([])
  const money = (kurus: number) => `${appearance.currency}${formatAmount(kurus)}`

  const load = useCallback(async () => {
    try {
      setMenu(await api.get<PublicCategory[]>('/public/menu'))
      setError(null)
    } catch (problem) {
      setError(errorText(problem))
    }
  }, [])
  // Müşteri canlı bağlantı kuramaz; telefonuna her dönüşünde fiyatlar ve tükenenler tazelenir.
  useEffect(() => {
    const refresh = () => {
      if (document.visibilityState === 'visible') void load()
    }
    refresh()
    document.addEventListener('visibilitychange', refresh)
    return () => document.removeEventListener('visibilitychange', refresh)
  }, [load])

  const describe = (group: OptionGroup) =>
    `${group.name}: ${group.options.map(({ name, price }) => (price === 0 ? name : `${name} (${price > 0 ? '+' : '−'}${money(Math.abs(price))})`)).join(', ')}`

  return (
    <div className="app">
      <header className="topbar"><Brand appearance={appearance} /></header>
      <main>
        {!menu && <Loading error={error} onRetry={() => void load()} />}
        {menu?.length === 0 && <Empty title="Menü hazırlanıyor" />}
        {menu && menu.length > 0 && (
          <div className="page public-menu">
            {menu.length > 1 && (
              <nav className="chips" aria-label="Kategoriler">
                {menu.map((category, index) => (
                  <button key={index} type="button" onClick={() => sections.current[index]?.scrollIntoView()}>{category.name}</button>
                ))}
              </nav>
            )}
            {menu.map((category, index) => (
              <section key={index} ref={(element) => { sections.current[index] = element }}>
                <h2 className="section-title">{category.name}</h2>
                <ul className="card rows">
                  {category.products.map((product, position) => (
                    <li key={position}>
                      {product.image && <img className="thumb" src={`/media/${product.image}`} alt="" loading="lazy" />}
                      <div className="row-text">
                        <strong>{product.name}</strong>
                        {product.description && <small>{product.description}</small>}
                        {product.optionGroups.map((group) => <small key={group.name}>{describe(group)}</small>)}
                      </div>
                      {product.isSoldOut ? <span className="tag">Tükendi</span> : <span className="price">{money(product.price)}</span>}
                    </li>
                  ))}
                </ul>
              </section>
            ))}
          </div>
        )}
      </main>
    </div>
  )
}
