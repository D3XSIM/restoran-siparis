import { Pencil, Printer, Send, Trash2, Undo2 } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api'
import { useApp, useMoney } from '../context'
import { findProduct, type DraftLine, type useDraft } from '../draft'
import { useLive } from '../live'
import { navigate } from '../route'
import type { Category, Customer, Order, OrderItem, Payment, Printing, Section } from '../types'
import { ask, Button, Modal, Notice, Stepper, toast, useAction } from '../ui'
import { CancelModal, DiscountModal, MoveModal, NoteModal } from './OrderModals'
import { PaymentModal } from './PaymentModal'

const METHOD_TEXT = { cash: 'Nakit', card: 'Kart' } as const

type Props = {
  menu: Category[]
  sections?: Section[]
  customer?: { value: Customer; onEdit: () => void }
  order: Order | null
  draft: ReturnType<typeof useDraft>
  draftTotal: number
  sending: boolean
  onSend: () => void
  onOrder: (order: Order) => void
}
type Dialog =
  | { kind: 'payment' | 'more' | 'discount' | 'move' }
  | { kind: 'note'; line: DraftLine }
  | { kind: 'cancel'; item: OrderItem }

/** Masanın veya paketin hesabı: üstte gönderilmemiş ürünler, altta gönderilenler ve toplam. */
export function Bill({ menu, sections, customer, order, draft, draftTotal, sending, onSend, onOrder }: Props) {
  const isTill = useApp().role === 'till'
  const money = useMoney()
  const { busy, run } = useAction()
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const printing = useLive<Printing>('/printing', ['printing'])
  const close = () => setDialog(null)
  const finish = (next: Order) => {
    close()
    onOrder(next)
  }

  const items = order?.items.filter((item) => item.status !== 'cancelled') ?? []
  const ready = items.filter((item) => item.status === 'ready')
  const servedText = customer ? 'Teslim edildi' : 'Servis edildi'
  // Ödenmiş paketi kasa tek düğmeyle teslim edip kapatır.
  const canHandOver = isTill && customer !== undefined && order?.remaining === 0
  const closeOrder = async (current: Order) => {
    const unready = items.filter((item) => item.status === 'waiting' || item.status === 'preparing').length
    const sure = !customer || unready === 0
      || (await ask({ title: 'Teslim edildi mi?', text: 'Mutfakta henüz hazır denmeyen ürünler var. Sipariş yine de kapanır.', action: 'Teslim edildi' }))
    if (sure) void run(async () => onOrder(await api.post<Order>(`/orders/${current.id}/close`)))
  }
  const print = (current: Order) =>
    void run(async () => {
      await api.post(`/orders/${current.id}/print`)
      toast('Hesap yazdırılıyor')
    })
  // Tek seçenek varsa doğrudan düğme olur, birkaçı varsa "Diğer" altında toplanır.
  const choices: { text: string; run: () => void }[] = []
  if (order && sections) choices.push({ text: 'Taşı veya birleştir', run: () => setDialog({ kind: 'move' }) })
  if (order && isTill && (sections || order.remaining > 0)) choices.push({ text: 'İndirim', run: () => setDialog({ kind: 'discount' }) })
  const serve = () =>
    void run(async () => {
      await api.post('/items/status', { itemIds: ready.map((item) => item.id), status: 'served' })
      toast(servedText)
    })
  const voidPayment = async (payment: Payment) => {
    const sure = await ask({ title: 'Ödeme geri alınsın mı?', text: `${METHOD_TEXT[payment.method]} ${money(payment.amount)} hesaptan çıkarılacak.`, action: 'Geri al', danger: true })
    if (sure) void run(async () => onOrder(await api.post<Order>(`/payments/${payment.id}/void`)))
  }
  const maxFor = (line: DraftLine) => {
    const product = findProduct(menu, line.productId)
    if (!product?.trackStock) return 99
    const others = draft.lines.filter((other) => other.productId === line.productId && other !== line)
    return Math.min(99, product.stock - others.reduce((sum, other) => sum + other.quantity, 0))
  }

  return (
    <div className="bill">
      <div className="bill-scroll">
        {customer && (
          <button type="button" className="customer" disabled={draft.isLocked} onClick={customer.onEdit}>
            <span>
              {customer.value.phone && <strong>{customer.value.phone}</strong>}
              {customer.value.address && <span>{customer.value.address}</span>}
              {!customer.value.phone && !customer.value.address && <span>Telefon veya adres ekle</span>}
            </span>
            <Pencil aria-hidden />
          </button>
        )}
        {draft.lines.length > 0 && (
          <section className="draft">
            {draft.isLocked && !sending && <Notice tone="warn">Yanıt gelmedi. <strong>Tekrar dene</strong>'ye basın, sipariş iki kez girilmez.</Notice>}
            <ul>
              {draft.lines.map((line) => {
                const name = findProduct(menu, line.productId)?.name ?? 'Menüden kaldırılmış ürün'
                return (
                  <li key={line.key}>
                    <button type="button" className="line-name" disabled={draft.isLocked} onClick={() => setDialog({ kind: 'note', line })}>
                      <strong>{name}</strong>
                      {line.options && line.options.length > 0 && <span className="item-options">{line.options.map((option) => option.name).join(', ')}</span>}
                      {line.note ? <span className="item-note">{line.note}</span> : <small>Not ekle</small>}
                    </button>
                    {draft.isLocked
                      ? <strong>{line.quantity}</strong>
                      : <Stepper label={`${name} adedi`} value={line.quantity} min={0} max={maxFor(line)} onChange={(quantity) => draft.setQuantity(line.key, quantity)} />}
                  </li>
                )
              })}
            </ul>
            <Button variant="primary" size="large" busy={sending} onClick={onSend}>
              {!sending && <Send aria-hidden />}{draft.isLocked ? 'Tekrar dene' : 'Gönder'} <span className="button-amount">{money(draftTotal)}</span>
            </Button>
            {customer && !order && !draft.isLocked && <Button variant="quiet" onClick={() => { draft.clear(); navigate('masalar') }}>Siparişi sil</Button>}
          </section>
        )}

        {items.length > 0 && (
          <section>
            {ready.length > 0 && !canHandOver && <Button variant="plain" size="large" className="serve" busy={busy} onClick={serve}>{servedText}</Button>}
            <ul>
              {items.map((item) => (
                <li key={item.id}>
                  <span className="quantity">{item.quantity}</span>
                  <div className="line-name">
                    <strong>{item.productName}</strong>
                    {item.options && <span className="item-options">{item.options}</span>}
                    {item.note && <span className="item-note">{item.note}</span>}
                    {item.status === 'ready' && <span className="status ready">Hazır</span>}
                  </div>
                  <span className="line-price">{money(item.unitPrice * item.quantity)}</span>
                  {(isTill || !item.forKitchen || item.status === 'waiting') && (
                    <Button variant="quiet" size="icon" aria-label={`${item.productName}: iptal et`} onClick={() => setDialog({ kind: 'cancel', item })}><Trash2 aria-hidden /></Button>
                  )}
                </li>
              ))}
            </ul>
            <p className="muted">Siparişi alan: {[...new Set(items.map((item) => item.createdBy))].join(', ')}</p>
          </section>
        )}
        {!order && draft.lines.length === 0 && <div className="bill-empty"><h2>{customer ? 'Sipariş boş' : 'Masa boş'}</h2><p>Eklemek için ürüne dokunun.</p></div>}
      </div>

      {order && (
        <footer className="totals">
          <dl>
            {order.discount > 0 && <div><dt>İndirim</dt><dd>−{money(order.discount)}</dd></div>}
            {order.payments.map((payment) => (
              <div key={payment.id}>
                <dt>{METHOD_TEXT[payment.method]}
                  {isTill && <Button variant="quiet" size="icon" aria-label="Ödemeyi geri al" onClick={() => void voidPayment(payment)}><Undo2 aria-hidden /></Button>}
                </dt>
                <dd>−{money(payment.amount)}</dd>
              </div>
            ))}
            <div className="grand"><dt>{order.paid > 0 ? 'Kalan' : 'Toplam'}</dt><dd>{money(order.remaining)}</dd></div>
          </dl>
          {draft.lines.length === 0 && <div className="actions">
            {printing.data?.canPrintBill && <Button size="large" aria-label="Hesabı yazdır" busy={busy} onClick={() => print(order)}>{!busy && <Printer aria-hidden />}{!isTill && 'Yazdır'}</Button>}
            {choices.length === 1 && choices.map((choice) => <Button key={choice.text} size="large" onClick={choice.run}>{choice.text}</Button>)}
            {choices.length > 1 && <Button size="large" onClick={() => setDialog({ kind: 'more' })}>Diğer</Button>}
            {isTill && (order.remaining > 0
              ? <Button variant="primary" size="large" onClick={() => setDialog({ kind: 'payment' })}>Ödeme al</Button>
              : <Button variant="primary" size="large" busy={busy} onClick={() => void closeOrder(order)}>{customer ? 'Teslim edildi' : 'Hesabı kapat'}</Button>)}
          </div>}
        </footer>
      )}

      {dialog?.kind === 'note' && <NoteModal initial={dialog.line.note} onClose={close} onSave={(note) => { draft.setNote(dialog.line.key, note); close() }} />}
      {dialog?.kind === 'cancel' && <CancelModal item={dialog.item} onClose={close} onDone={finish} />}
      {order && dialog?.kind === 'more' && (
        <Modal title={order.tableName} onClose={close}>
          <div className="choices">
            {choices.map((choice) => <Button key={choice.text} size="large" onClick={choice.run}>{choice.text}</Button>)}
          </div>
        </Modal>
      )}
      {order && dialog?.kind === 'discount' && <DiscountModal order={order} onClose={close} onDone={finish} />}
      {order && sections && dialog?.kind === 'move' && (
        <MoveModal sections={sections} order={order} onClose={close} onMoved={(moved) => navigate(`masa/${moved.tableId}`)} />
      )}
      {order && dialog?.kind === 'payment' && <PaymentModal order={order} onClose={close} onDone={finish} />}
    </div>
  )
}
