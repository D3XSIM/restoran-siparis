import { ChevronRight, Plus, QrCode } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api'
import { useApp, useMoney } from '../context'
import { amountInput, parseAmount } from '../format'
import { useLive } from '../live'
import type { Category, Product } from '../types'
import { ask, Button, Empty, Field, Loading, Modal, More, Notice, onSubmit, Select, Switch, toast, useAction } from '../ui'
import { ImagePicker } from './ImagePicker'
import { fromForm, OptionsEditor, toForm } from './OptionsEditor'
import { PublicMenuAdmin } from './PublicMenuAdmin'
import { StockForm } from './StockForm'

type Editing =
  | { kind: 'category'; category: Category | null }
  | { kind: 'product'; product: Product | null; categoryId: number }
  | { kind: 'stock'; product: Product }
  | { kind: 'qr' }

const isLow = (product: Product) => product.trackStock && product.stock <= product.lowStockThreshold
const askDelete = (name: string) =>
  ask({ title: `${name} silinsin mi?`, text: 'Menüden kalkar. Eski hesaplardaki kayıtları korunur.', action: 'Sil', danger: true })

export function MenuAdmin() {
  const menu = useLive<Category[]>('/menu', ['menu'])
  const money = useMoney()
  const [editing, setEditing] = useState<Editing | null>(null)
  const [selected, setSelected] = useState<number | 'last' | null>(null)
  if (!menu.data) return <Loading error={menu.error} onRetry={() => void menu.reload()} />
  const categories = menu.data
  const low = categories.flatMap((category) => category.products).filter(isLow)
  const category = selected === 'last' ? categories.at(-1) : categories.find((item) => item.id === selected) ?? categories[0]
  const close = () => setEditing(null)

  return (
    <>
      <header className="page-head">
        <h1>Menü</h1>
        {category && <Button onClick={() => setEditing({ kind: 'qr' })}><QrCode aria-hidden />QR menü</Button>}
        {category && <Button variant="primary" onClick={() => setEditing({ kind: 'product', product: null, categoryId: category.id })}><Plus aria-hidden />Ürün ekle</Button>}
      </header>
      {low.length > 0 && <Notice tone="warn">Stoku azalan: {low.map((product) => `${product.name} (${product.stock})`).join(', ')}</Notice>}
      {categories.length === 0 && <Empty title="Menü boş"><p>Önce "Çorbalar" gibi bir kategori ekleyin.</p></Empty>}
      <div className="chips wrap" role="group" aria-label="Kategoriler">
        {categories.map((item) => (
          <button key={item.id} type="button" aria-pressed={item === category} onClick={() => setSelected(item.id)}>{item.name}</button>
        ))}
        <button type="button" className="add" onClick={() => setEditing({ kind: 'category', category: null })}>+ Kategori</button>
      </div>
      {category && (
        <section className="card">
          <header className="card-head">
            <h2>{category.name}</h2>
            <Button variant="quiet" onClick={() => setEditing({ kind: 'category', category })}>Düzenle</Button>
          </header>
          {category.products.length === 0 && <Empty title="Bu kategoride ürün yok" />}
          <ul className="rows">
            {category.products.map((product) => (
              <li key={product.id}>
                <button type="button" className="row-button" onClick={() => setEditing({ kind: 'product', product, categoryId: category.id })}>
                  {product.image && <img className="thumb" src={`/media/${product.image}`} alt="" loading="lazy" />}
                  <strong>{product.name}</strong>
                  {!product.isAvailable && <span className="tag">Satışta değil</span>}
                  <span className="price">{money(product.price)}</span>
                  <ChevronRight aria-hidden />
                </button>
                {product.trackStock && (
                  <Button className={isLow(product) ? 'stock low' : 'stock'} onClick={() => setEditing({ kind: 'stock', product })}>Stok {product.stock}</Button>
                )}
              </li>
            ))}
          </ul>
        </section>
      )}
      {editing?.kind === 'category' && <CategoryForm category={editing.category} categories={categories} onClose={close} onCreated={() => setSelected('last')} />}
      {editing?.kind === 'product' && <ProductForm product={editing.product} categoryId={editing.categoryId} categories={categories} onClose={close} />}
      {editing?.kind === 'qr' && <PublicMenuAdmin onClose={close} />}
      {editing?.kind === 'stock' && <StockForm product={editing.product} onClose={close} />}
    </>
  )
}

function CategoryForm({ category, categories, onClose, onCreated }: {
  category: Category | null
  categories: Category[]
  onClose: () => void
  onCreated: () => void
}) {
  const currentIndex = category ? categories.findIndex((item) => item.id === category.id) : categories.length
  const [name, setName] = useState(category?.name ?? '')
  const [sendToKitchen, setSendToKitchen] = useState(category?.sendToKitchen ?? true)
  const [index, setIndex] = useState(currentIndex)
  const { busy, run } = useAction()

  const save = async () => {
    const body = { name, sendToKitchen }
    const isSaved = await run(async () => {
      if (!category) return api.post('/admin/categories', body)
      await api.put(`/admin/categories/${category.id}`, body)
      if (index === currentIndex) return
      const ids = categories.map((item) => item.id).filter((id) => id !== category.id)
      ids.splice(index, 0, category.id)
      await api.post('/admin/categories/order', { ids })
    })
    if (!isSaved) return
    if (!category) onCreated()
    onClose()
  }
  const remove = async () => {
    if (category && (await askDelete(category.name)) && (await run(() => api.delete(`/admin/categories/${category.id}`)))) onClose()
  }
  return (
    <Modal title={category ? category.name : 'Yeni kategori'} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Field label="Kategori adı" value={name} maxLength={60} required autoFocus onChange={(event) => setName(event.target.value)} />
        {category && categories.length > 1 && (
          <Select label="Menüdeki sırası" value={index} onChange={(event) => setIndex(Number(event.target.value))}>
            {categories.map((item, position) => <option key={item.id} value={position}>{position + 1}</option>)}
          </Select>
        )}
        <Switch label="Mutfağa gönder" hint="Şişe su gibi hazırlanmayan ürünler için kapatın. Mutfak ekranına ve fişine düşmezler." checked={sendToKitchen} onChange={setSendToKitchen} />
        <footer className="actions">
          {category && <Button variant="danger" disabled={busy} onClick={() => void remove()}>Sil</Button>}
          <Button type="submit" variant="primary" busy={busy}>Kaydet</Button>
        </footer>
      </form>
    </Modal>
  )
}

function ProductForm({ product, categoryId, categories, onClose }: { product: Product | null; categoryId: number; categories: Category[]; onClose: () => void }) {
  const { currency } = useApp().appearance
  const [form, setForm] = useState({
    categoryId,
    name: product?.name ?? '',
    description: product?.description ?? '',
    price: product ? amountInput(product.price) : '',
    image: product?.image ?? null,
    isAvailable: product?.isAvailable ?? true,
    trackStock: product?.trackStock ?? false,
    initialStock: '0',
    lowStockThreshold: String(product?.lowStockThreshold ?? 5),
    optionGroups: toForm(product?.optionGroups ?? []),
  })
  const { busy, run } = useAction()
  const others = categories.flatMap((category) => category.products).filter((item) => item.id !== product?.id && item.optionGroups.length > 0)
  const change = (part: Partial<typeof form>) => setForm((old) => ({ ...old, ...part }))

  const save = async () => {
    const price = parseAmount(form.price)
    if (price === null) return toast('Geçerli bir fiyat girin. Örnek: 120 veya 120,50', 'danger')
    const optionGroups = fromForm(form.optionGroups)
    if (!optionGroups) return toast('Seçeneklerde geçerli bir fiyat farkı girin. Örnek: 20 veya -40', 'danger')
    const body = { ...form, optionGroups, price, initialStock: Number(form.initialStock), lowStockThreshold: Number(form.lowStockThreshold) }
    if (await run(() => (product ? api.put(`/admin/products/${product.id}`, body) : api.post('/admin/products', body)))) onClose()
  }
  const remove = async () => {
    if (product && (await askDelete(product.name)) && (await run(() => api.delete(`/admin/products/${product.id}`)))) onClose()
  }
  return (
    <Modal title={product ? product.name : 'Yeni ürün'} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <div className="columns">
          <Field label="Ürün adı" value={form.name} maxLength={80} required autoFocus onChange={(event) => change({ name: event.target.value })} />
          <Field label={`Fiyat (${currency})`} inputMode="decimal" value={form.price} required onChange={(event) => change({ price: event.target.value })} />
        </div>
        <ImagePicker label="Görsel" value={form.image} onChange={(image) => change({ image })} />
        <Switch label="Satışta" checked={form.isAvailable} onChange={(isAvailable) => change({ isAvailable })} />
        <More title={form.optionGroups.length > 0 ? `Seçenekler (${form.optionGroups.length})` : 'Seçenekler'}>
          <OptionsEditor groups={form.optionGroups} others={others} onChange={(optionGroups) => change({ optionGroups })} />
        </More>
        <More title="Stok ve kategori">
          <Switch label="Stok takibi" hint="Satıldıkça düşer, bitince satışa kapanır." checked={form.trackStock} onChange={(trackStock) => change({ trackStock })} />
          {form.trackStock && (
            <div className="columns">
              {!product && <Field label="Eldeki adet" type="number" min={0} value={form.initialStock} required onChange={(event) => change({ initialStock: event.target.value })} />}
              <Field label="Kaç kalınca uyarsın?" type="number" min={0} value={form.lowStockThreshold} required onChange={(event) => change({ lowStockThreshold: event.target.value })} />
            </div>
          )}
          <Select label="Kategori" value={form.categoryId} onChange={(event) => change({ categoryId: Number(event.target.value) })}>
            {categories.map((category) => <option key={category.id} value={category.id}>{category.name}</option>)}
          </Select>
        </More>
        <footer className="actions">
          {product && <Button variant="danger" disabled={busy} onClick={() => void remove()}>Sil</Button>}
          <Button type="submit" variant="primary" busy={busy}>Kaydet</Button>
        </footer>
      </form>
    </Modal>
  )
}
