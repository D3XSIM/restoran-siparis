import { Banknote, CreditCard } from 'lucide-react'
import { useState } from 'react'
import { api, ApiError, newId } from '../api'
import { useApp, useMoney } from '../context'
import { amountInput, parseAmount } from '../format'
import type { Order, PaymentMethod } from '../types'
import { Button, Field, Modal, Notice, toast, useAction } from '../ui'

type Attempt = { paymentId: string; method: PaymentMethod; amount: number }

/** Çoğu hesap tek seferde ödenir: iki büyük düğme yeter. Bölme ve para üstü isteyince açılır. */
export function PaymentModal({ order, onClose, onDone }: { order: Order; onClose: () => void; onDone: (order: Order) => void }) {
  const { currency } = useApp().appearance
  const money = useMoney()
  const [hasDetails, setDetails] = useState(false)
  const [text, setText] = useState(() => amountInput(order.remaining))
  const [received, setReceived] = useState('')
  // Yanıtı alınamayan ödeme; kaydedilmiş olabileceği için yalnızca aynı kimlikle yeniden denenir.
  const [unconfirmed, setUnconfirmed] = useState<Attempt | null>(null)
  const { busy, run } = useAction()

  const amount = hasDetails ? parseAmount(text) : order.remaining
  const isValid = amount !== null && amount > 0 && amount <= order.remaining
  const change = isValid ? (parseAmount(received) ?? 0) - amount : 0
  const unserved = order.items.filter((item) => item.status !== 'served' && item.status !== 'cancelled').reduce((sum, item) => sum + item.quantity, 0)

  const pay = (attempt: Attempt) =>
    void run(async () => {
      try {
        const next = await api.post<Order>(`/orders/${order.id}/payments`, attempt)
        if (next.isOpen) toast(next.remaining > 0 ? `${money(attempt.amount)} alındı, kalan ${money(next.remaining)}` : `${money(attempt.amount)} alındı`)
        onDone(next)
      } catch (error) {
        setUnconfirmed(error instanceof ApiError && error.isUncertain ? attempt : null)
        throw error
      }
    })
  const start = (method: PaymentMethod) => {
    if (isValid) pay({ paymentId: newId(), method, amount })
    else toast(amount !== null && amount > order.remaining ? 'Tutar kalan hesaptan fazla olamaz.' : 'Geçerli bir tutar girin.', 'danger')
  }

  if (unconfirmed) {
    return (
      <Modal title="Ödeme doğrulanamadı" onClose={onClose}>
        <Notice tone="warn">{money(unconfirmed.amount)} ödemesinin kaydedildiği doğrulanamadı. Tekrar deneyin; ödeme iki kez yazılmaz.</Notice>
        <footer className="actions"><Button variant="primary" busy={busy} onClick={() => pay(unconfirmed)}>Tekrar dene</Button></footer>
      </Modal>
    )
  }
  return (
    <Modal title={`${order.tableName} ödemesi`} onClose={onClose}>
      <p className="pay-total">{money(isValid ? amount : order.remaining)}</p>
      {hasDetails ? (
        <>
          <div className="chips wrap" role="group" aria-label="Hesabı böl">
            <button type="button" onClick={() => setText(amountInput(order.remaining))}>Tamamı</button>
            {[2, 3, 4].map((people) => <button key={people} type="button" onClick={() => setText(amountInput(Math.ceil(order.remaining / people)))}>{people} kişi</button>)}
          </div>
          <div className="columns">
            <Field label={`Alınacak tutar (${currency})`} inputMode="decimal" value={text} onFocus={(event) => event.target.select()} onChange={(event) => setText(event.target.value)} />
            <Field label={`Verilen nakit (${currency})`} inputMode="decimal" value={received} onChange={(event) => setReceived(event.target.value)} />
          </div>
          {change > 0 && <p className="pay-change">Para üstü <strong>{money(change)}</strong></p>}
        </>
      ) : <Button variant="quiet" onClick={() => setDetails(true)}>Hesabı böl veya para üstü hesapla</Button>}
      {unserved > 0 && !order.customer && amount === order.remaining && <Notice tone="warn">{unserved} ürün henüz servis edilmedi.</Notice>}
      <footer className="actions even pay-buttons">
        <Button variant="primary" size="large" busy={busy} onClick={() => start('cash')}><Banknote aria-hidden />Nakit</Button>
        <Button variant="primary" size="large" busy={busy} onClick={() => start('card')}><CreditCard aria-hidden />Kart</Button>
      </footer>
    </Modal>
  )
}
