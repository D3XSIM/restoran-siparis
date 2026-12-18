import { Plus } from 'lucide-react'
import { useApp, useMoney } from '../context'
import { useLive } from '../live'
import type { Section, TableOrder, Takeaway } from '../types'
import { Empty, Loading } from '../ui'

export function Tables() {
  const { role } = useApp()
  const tables = useLive<Section[]>('/tables', ['tables'])
  const takeaways = useLive<Takeaway[]>('/takeaway', ['tables'])

  if (!tables.data || !takeaways.data) {
    return <Loading error={tables.error ?? takeaways.error} onRetry={() => void Promise.all([tables.reload(), takeaways.reload()])} />
  }
  const sections = tables.data.filter((section) => section.tables.length > 0)
  const hasTakeaways = takeaways.data.length > 0
  return (
    <div className="page">
      <header className="page-head">
        <h1>Masalar</h1>
        <a className="button plain" href="#/paket/yeni"><Plus aria-hidden />Paket</a>
      </header>
      {hasTakeaways && (
        <section>
          <h2 className="section-title">Paket ve gel-al</h2>
          <ul className="tables">
            {takeaways.data.map(({ id, name, order }) => <li key={id}><Card path={`paket/${id}`} name={name} order={order} /></li>)}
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
            {section.tables.map(({ id, name, order }) => <li key={id}><Card path={`masa/${id}`} name={name} order={order} /></li>)}
          </ul>
        </section>
      ))}
    </div>
  )
}

function Card({ path, name, order }: { path: string; name: string; order: TableOrder | null }) {
  const money = useMoney()
  return (
    <a href={`#/${path}`} className={order ? 'table busy' : 'table'}>
      <strong>{name}</strong>
      {order
        ? <span className="table-total">{order.remaining > 0 ? money(order.remaining) : 'Ödendi'}</span>
        : <span className="sr-only">Boş</span>}
      {order && order.readyCount > 0 && <span className="ready-badge">Hazır</span>}
    </a>
  )
}
