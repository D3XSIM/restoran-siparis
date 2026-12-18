import { useState } from 'react'
import { api } from '../api'
import { useApp, useMoney } from '../context'
import { amountInput, parseAmount } from '../format'
import type { Customer, Order, OrderItem, Section } from '../types'
import { Button, Field, Modal, onSubmit, Segmented, Stepper, toast, useAction } from '../ui'

const NOTES = ['Soğansız', 'Acısız', 'Acılı', 'Az pişmiş', 'Çok pişmiş', 'Paket']
const REASONS = ['Müşteri vazgeçti', 'Yanlış girildi', 'Ürün kalmadı']

export function NoteModal({ initial, onClose, onSave }: { initial: string; onClose: () => void; onSave: (note: string) => void }) {
  const [note, setNote] = useState(initial)
  const append = (text: string) => setNote((old) => (old ? `${old}, ${text.toLocaleLowerCase('tr')}` : text))
  return (
    <Modal title="Mutfağa not" onClose={onClose}>
      <form onSubmit={onSubmit(() => onSave(note.trim()))}>
        <div className="chips wrap">{NOTES.map((text) => <button key={text} type="button" onClick={() => append(text)}>{text}</button>)}</div>
        <Field label="Not" value={note} maxLength={200} autoFocus onChange={(event) => setNote(event.target.value)} />
        <footer className="actions">
          <Button type="submit" variant="primary">Kaydet</Button>
        </footer>
      </form>
    </Modal>
  )
}

export function CustomerModal({ initial, onClose, onSave }: {
  initial?: Customer
  onClose: () => void
  onSave: (customer: Customer) => void | Promise<void>
}) {
  const [form, setForm] = useState(initial ?? { name: '', phone: '', address: '' })
  const { busy, run } = useAction()
  const change = (part: Partial<Customer>) => setForm((old) => ({ ...old, ...part }))
  const save = () => {
    const customer = { name: form.name.trim(), phone: form.phone.trim(), address: form.address.trim() }
    if (!customer.name) return toast('Müşteri adını yazın.', 'danger')
    void run(async () => onSave(customer))
  }
  return (
    <Modal title={initial ? 'Müşteri' : 'Yeni paket'} onClose={onClose}>
      <form onSubmit={onSubmit(save)}>
        <Field label="Müşteri adı" value={form.name} maxLength={60} required onChange={(event) => change({ name: event.target.value })} />
        <Field label="Telefon" type="tel" value={form.phone} maxLength={30} onChange={(event) => change({ phone: event.target.value })} />
        <Field label="Adres" value={form.address} maxLength={300} hint="Müşteri gelip alacaksa boş bırakın." onChange={(event) => change({ address: event.target.value })} />
        <footer className="actions"><Button type="submit" variant="primary" busy={busy}>{initial ? 'Kaydet' : 'Ürünleri seç'}</Button></footer>
      </form>
    </Modal>
  )
}

export function CancelModal({ item, onClose, onDone }: { item: OrderItem; onClose: () => void; onDone: (order: Order) => void }) {
  const [quantity, setQuantity] = useState(item.quantity)
  const [reason, setReason] = useState('')
  const { busy, run } = useAction()
  return (
    <Modal title={`${item.productName} iptali`} onClose={onClose}>
      <form onSubmit={onSubmit(() => void run(async () => onDone(await api.post<Order>(`/items/${item.id}/cancel`, { quantity, reason }))))}>
        {item.quantity > 1 && (
          <div className="row-field"><span>Kaç adet iptal edilsin?</span><Stepper label="İptal adedi" value={quantity} max={item.quantity} onChange={setQuantity} /></div>
        )}
        <div className="chips wrap" role="group" aria-label="İptal nedeni">
          {REASONS.map((text) => <button key={text} type="button" aria-pressed={reason === text} onClick={() => setReason(reason === text ? '' : text)}>{text}</button>)}
        </div>
        <footer className="actions">
          <Button type="submit" variant="danger" busy={busy}>İptal et</Button>
        </footer>
      </form>
    </Modal>
  )
}

export function DiscountModal({ order, onClose, onDone }: { order: Order; onClose: () => void; onDone: (order: Order) => void }) {
  const { currency } = useApp().appearance
  const [kind, setKind] = useState<'percent' | 'amount'>(order.discountAmount > 0 ? 'amount' : 'percent')
  const [value, setValue] = useState(() =>
    order.discountAmount > 0 ? amountInput(order.discountAmount) : order.discountPercent > 0 ? String(order.discountPercent) : '')
  const { busy, run } = useAction()

  const save = (percent: number, amount: number) =>
    void run(async () => onDone(await api.post<Order>(`/orders/${order.id}/discount`, { percent, amount })))
  const submit = () => {
    const percent = Number(value)
    const amount = parseAmount(value)
    if (kind === 'percent' && Number.isInteger(percent) && percent > 0 && percent <= 100) return save(percent, 0)
    if (kind === 'amount' && amount) return save(0, amount)
    toast(kind === 'percent' ? '1 ile 100 arasında tam sayı girin.' : 'Geçerli bir tutar girin.', 'danger')
  }
  return (
    <Modal title="İndirim" onClose={onClose}>
      <form onSubmit={onSubmit(submit)}>
        <Segmented label="İndirim türü" value={kind} onChange={(next) => { setKind(next); setValue('') }}
          options={[{ value: 'percent', label: 'Yüzde' }, { value: 'amount', label: 'Tutar' }]} />
        {kind === 'percent' && <div className="chips wrap">{[5, 10, 15, 20, 50].map((percent) => <button key={percent} type="button" aria-pressed={value === String(percent)} onClick={() => setValue(String(percent))}>%{percent}</button>)}</div>}
        <Field label={kind === 'percent' ? 'İndirim (%)' : `İndirim (${currency})`} inputMode="decimal" value={value} autoFocus onChange={(event) => setValue(event.target.value)} />
        <footer className="actions">
          {order.discount > 0 && <Button disabled={busy} onClick={() => save(0, 0)}>İndirimi kaldır</Button>}
          <Button type="submit" variant="primary" busy={busy}>Uygula</Button>
        </footer>
      </form>
    </Modal>
  )
}

export function MoveModal({ order, sections, onClose, onMoved }: {
  order: Order
  sections: Section[]
  onClose: () => void
  onMoved: (order: Order) => void
}) {
  const money = useMoney()
  const { busy, run } = useAction()
  const free = sections.map((section) => ({ ...section, tables: section.tables.filter((table) => !table.order) })).filter((section) => section.tables.length > 0)
  return (
    <Modal title="Hesabı taşı" onClose={onClose}>
      <p className="modal-text">{order.tableName} hesabı ({money(order.remaining)}) hangi boş masaya taşınsın?</p>
      {free.length === 0 && <p className="modal-text">Şu anda boş masa yok.</p>}
      {free.map((section) => (
        <section key={section.id}>
          <h3 className="section-title">{section.name}</h3>
          <div className="chips wrap">
            {section.tables.map((table) => (
              <button key={table.id} type="button" disabled={busy}
                onClick={() => void run(async () => onMoved(await api.post<Order>(`/orders/${order.id}/move`, { tableId: table.id })))}>{table.name}</button>
            ))}
          </div>
        </section>
      ))}
    </Modal>
  )
}
