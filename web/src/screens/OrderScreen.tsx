import { ArrowLeft, Search, Send, X } from 'lucide-react'
import { useState } from 'react'
import { useMoney } from '../context'
import { ConnectionStatus } from '../ConnectionStatus'
import { draftSum, quantityInDraft, type useDraft } from '../draft'
import { elapsed, useNow } from '../format'
import { useLive } from '../live'
import { navigate } from '../route'
import type { Category, Customer, Order, Product, Section } from '../types'
import { Button, Empty, Loading, toast, useAction } from '../ui'
import { Bill } from './Bill'
import { OptionsModal } from './OptionsModal'

/** Bundan kısa menülerde aranan ürün kategoriden hemen bulunur; arama düğmesi gösterilmez. */
const SEARCH_FROM = 30

/** Aramada "corba" yazınca "Çorba" da bulunsun. */
const normalize = (text: string) => text.toLocaleLowerCase('tr').normalize('NFD').replace(/\p{M}/gu, '').replaceAll('ı', 'i')

type Props = {
  title: string
  order: Order | null
  draft: ReturnType<typeof useDraft>
  /** Hesabın taşınabileceği masalar; paket siparişinde yoktur. */
  sections?: Section[]
  customer?: { value: Customer; onEdit: () => void }
  onOrder: (order: Order) => void
}

export function OrderScreen({ title, order: current, draft, sections, customer, onOrder: onChange }: Props) {
  const menu = useLive<Category[]>('/menu', ['menu'])
  const money = useMoney()
  const now = useNow()
  const { busy, run } = useAction()
  const [search, setSearch] = useState<string | null>(null)
  const [categoryId, setCategoryId] = useState<number | null>(null)
  const [isBillOpen, setBillOpen] = useState(false)
  const [choosing, setChoosing] = useState<Product | null>(null)

  if (!menu.data) return <Loading error={menu.error} onRetry={() => void menu.reload()} />
  const menuData = menu.data
  const categories = menuData.filter((category) => category.products.length > 0)
  const category = categories.find((item) => item.id === categoryId) ?? categories[0]
  const isLongMenu = categories.reduce((sum, item) => sum + item.products.length, 0) >= SEARCH_FROM
  const query = normalize(search?.trim() ?? '')
  const products = query === ''
    ? category?.products ?? []
    : categories.flatMap((item) => item.products).filter((product) => normalize(product.name).includes(query))
  const draftTotal = draftSum(menuData, draft.lines)
  const draftCount = draft.lines.reduce((sum, line) => sum + line.quantity, 0)

  const send = () =>
    void run(async () => {
      onChange(await draft.send())
      toast('Sipariş gönderildi')
      setBillOpen(false)
    })
  const onOrder = (next: Order) => {
    if (next.isOpen) return onChange(next)
    toast(`${next.tableName} kapatıldı`)
    navigate('masalar')
  }

  return (
    <div className="order-screen">
      <section className="menu" aria-label="Menü">
        <header className="order-head">
          <a className="button plain size-icon" href="#/masalar" aria-label="Masalara dön"><ArrowLeft aria-hidden /></a>
          {search === null ? (
            <>
              <h1>{title}</h1>
              {current && <span className="order-age">{elapsed(current.openedAt, now)}</span>}
              <ConnectionStatus />
              {isLongMenu && <Button size="icon" aria-label="Ürün ara" onClick={() => setSearch('')}><Search aria-hidden /></Button>}
            </>
          ) : (
            <>
              <input className="search" type="search" placeholder="Ürün ara" aria-label="Ürün ara" autoFocus value={search} onChange={(event) => setSearch(event.target.value)} />
              <Button size="icon" aria-label="Aramayı kapat" onClick={() => setSearch(null)}><X aria-hidden /></Button>
            </>
          )}
        </header>
        {query === '' && (
          <div className="chips" role="group" aria-label="Kategoriler">
            {categories.map((item) => (
              <button key={item.id} type="button" aria-pressed={item === category} onClick={() => setCategoryId(item.id)}>{item.name}</button>
            ))}
          </div>
        )}
        <div className="products-scroll">
          {products.length === 0 && <Empty title={query ? 'Eşleşen ürün yok' : 'Menü boş'}>{!query && <p>Ürünler admin panelinden eklenir.</p>}</Empty>}
          <ul className="products">
            {products.map((product) => (
              <li key={product.id}>
                <ProductCard product={product} inDraft={quantityInDraft(draft.lines, product.id)} locked={draft.isLocked} 
                  onAdd={() => (product.optionGroups.length > 0 ? setChoosing(product) : draft.add(product))} />
              </li>
            ))}
          </ul>
        </div>
      </section>

      <aside className={isBillOpen ? 'bill-panel open' : 'bill-panel'} aria-label="Hesap">
        <button type="button" className="bill-close" onClick={() => setBillOpen(false)}><ArrowLeft aria-hidden />{title}</button>
        <Bill menu={menuData} sections={sections} customer={customer} order={current} draft={draft} draftTotal={draftTotal} sending={busy} onSend={send} onOrder={onOrder} />
      </aside>

      {choosing && <OptionsModal product={choosing} onClose={() => setChoosing(null)} onAdd={(options) => { draft.add(choosing, options); setChoosing(null) }} />}

      <div className="bill-bar">
        {(current || draftCount > 0) && <Button size="large" onClick={() => setBillOpen(true)}>Hesap {money((current?.remaining ?? 0) + draftTotal)}</Button>}
        {draftCount > 0 && <Button variant="primary" size="large" busy={busy} onClick={send}>{!busy && <Send aria-hidden />}{draft.isLocked ? 'Tekrar dene' : `Gönder (${draftCount})`}</Button>}
      </div>
    </div>
  )
}

function ProductCard({ product, inDraft, locked, onAdd }: { product: Product; inDraft: number; locked: boolean; onAdd: () => void }) {
  const money = useMoney()
  const isSoldOut = product.trackStock && product.stock === 0
  const isLow = product.trackStock && product.stock <= product.lowStockThreshold
  const left = product.trackStock ? product.stock - inDraft : Infinity
  const isSellable = product.isAvailable && left > 0 && inDraft < 99
  return (
    <button type="button" className={inDraft > 0 ? 'product chosen' : 'product'} disabled={!isSellable || locked} onClick={onAdd}>
      {product.image && <img src={`/media/${product.image}`} alt="" loading="lazy" />}
      <span className="product-text">
        <strong>{product.name}</strong>
        {!product.isAvailable || isSoldOut
          ? <span className="tag">{isSoldOut ? 'Tükendi' : 'Satışta değil'}</span>
          : <span className="price">{money(product.price)}</span>}
        {product.isAvailable && !isSoldOut && isLow && <span className="tag warn">Son {product.stock}</span>}
      </span>
      {inDraft > 0 && <span className="count" aria-label={`${inDraft} adet seçili`}>{inDraft}</span>}
    </button>
  )
}
