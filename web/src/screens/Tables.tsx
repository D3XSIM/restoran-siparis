import { Plus } from 'lucide-react'
import { useState } from 'react'
import { useApp, useMoney } from '../context'
import { hasDraft } from '../draft'
import { formatTime, useNow } from '../format'
import { useLive } from '../live'
import type { Printing, Reservation, Section, TableOrder, Takeaway } from '../types'
import { Button, Empty, Loading, Notice } from '../ui'
import { isExpected, nextToday, Reservations } from './Reservations'

export function Tables() {
  const { role } = useApp()
  const tables = useLive<Section[]>('/tables', ['tables'])
  const takeaways = useLive<Takeaway[]>('/takeaway', ['tables'])
  const reservations = useLive<Reservation[]>('/reservations', ['tables'])
  const printing = useLive<Printing>('/printing', ['printing'])
  const now = useNow()
  const [isReserving, setReserving] = useState(false)

  if (!tables.data || !takeaways.data || !reservations.data) {
    return <Loading error={tables.error ?? takeaways.error ?? reservations.error}
      onRetry={() => void Promise.all([tables.reload(), takeaways.reload(), reservations.reload()])} />
  }
  const expected = reservations.data.filter((item) => isExpected(item, now))
  const sections = tables.data.filter((section) => section.tables.length > 0)
  const hasTakeaways = takeaways.data.length > 0
  return (
    <div className="page">
      <header className="page-head">
        <h1>Masalar</h1>
        {sections.length > 0 && <Button onClick={() => setReserving(true)}>Rezervasyon</Button>}
        <a className="button plain" href="#/paket/yeni"><Plus aria-hidden />Paket{hasDraft('paket-yeni') && <Unsent />}</a>
      </header>
      {printing.data?.kitchenProblem && <Notice tone="warn"><strong>Mutfak fişi çıkmıyor olabilir.</strong> {printing.data.kitchenProblem}. Yeni siparişleri mutfağa siz iletin.</Notice>}
      {hasTakeaways && (
        <section>
          <h2 className="section-title">Paket ve gel-al</h2>
          <ul className="tables">
            {takeaways.data.map(({ id, name, order }) => <li key={id}><Card path={`paket/${id}`} name={name} order={order} isUnsent={hasDraft(`paket-${id}`)} /></li>)}
          </ul>
        </section>
      )}
      {sections.length === 0 && (
        <Empty title="Henüz masa yok">
          <p>{role === 'till' ? <>Masaları <a href="#/admin/masalar">admin panelinden</a> ekleyin.</> : 'Masalar kasadaki admin panelinden eklenir.'}</p>
        </Empty>
      )}
      {sections.map((section) => (
        <section key={section.id}>
          {(sections.length > 1 || hasTakeaways) && <h2 className="section-title">{section.name}</h2>}
          <ul className="tables">
            {section.tables.map(({ id, name, order }) => <li key={id}><Card path={`masa/${id}`} name={name} order={order} reservedAt={nextToday(expected, id, now)?.at} isUnsent={hasDraft(String(id))} /></li>)}
          </ul>
        </section>
      ))}
      {isReserving && <Reservations reservations={expected} sections={sections} onClose={() => setReserving(false)} />}
    </div>
  )
}

/** Sipariş yazılıp gönderilmeden çıkıldıysa veya bağlantı koptuysa unutulmasın. */
const Unsent = () => <span className="unsent-badge">Gönderilmedi</span>

function Card({ path, name, order, reservedAt, isUnsent }: {
  path: string
  name: string
  order: TableOrder | null
  reservedAt?: number
  isUnsent: boolean
}) {
  const money = useMoney()
  return (
    <a href={`#/${path}`} className={order ? 'table busy' : 'table'}>
      <strong>{name}</strong>
      {order
        ? <span className="table-total">{order.remaining > 0 ? money(order.remaining) : 'Ödendi'}</span>
        : <span className="sr-only">Boş</span>}
      {reservedAt !== undefined && <span className="table-reserved">Rezerve {formatTime(reservedAt)}</span>}
      {order && order.readyCount > 0 && <span className="ready-badge">Hazır</span>}
      {isUnsent && <Unsent />}
    </a>
  )
}
