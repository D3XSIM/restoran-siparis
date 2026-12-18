import { useState } from 'react'
import { api } from '../api'
import { useDraft } from '../draft'
import { useLive } from '../live'
import { navigate, redirect } from '../route'
import type { Customer, Order, Section } from '../types'
import { Empty, Loading } from '../ui'
import { CustomerModal } from './OrderModals'
import { OrderScreen } from './OrderScreen'

export function TableOrder({ tableId }: { tableId: number }) {
  const path = `/tables/${tableId}`
  const tables = useLive<Section[]>('/tables', ['tables'])
  const order = useLive<Order | null>(`${path}/order`, ['tables'])
  const draft = useDraft(String(tableId), `${path}/items`)

  if (!tables.data || order.data === undefined) {
    return <Loading error={tables.error ?? order.error} onRetry={() => void Promise.all([tables.reload(), order.reload()])} />
  }
  const table = tables.data.flatMap((section) => section.tables).find((item) => item.id === tableId)
  if (!table) return <Gone title="Bu masa artık yok" />
  return <OrderScreen title={table.name} order={order.data} draft={draft} sections={tables.data} onOrder={order.set} />
}

/** Paket siparişi ancak ilk ürünler gönderilince açılır; vazgeçilirse geride kayıt kalmaz. */
export function NewTakeaway() {
  const draft = useDraft('paket-yeni', '/takeaway')
  const [isEditing, setEditing] = useState(!draft.customer)
  const { customer } = draft

  const save = (next: Customer) => {
    draft.setCustomer(next)
    setEditing(false)
  }
  return (
    <>
      <OrderScreen title={customer ? takeawayTitle(customer) : 'Yeni paket'} order={null} draft={draft}
        customer={customer && { value: customer, onEdit: () => setEditing(true) }}
        onOrder={(order) => redirect(`paket/${order.id}`)} />
      {isEditing && <CustomerModal initial={customer} onSave={save} onClose={() => (customer ? setEditing(false) : navigate('masalar'))} />}
    </>
  )
}

export function OpenTakeaway({ orderId }: { orderId: number }) {
  const path = `/takeaway/${orderId}`
  const order = useLive<Order | null>(path, ['tables'])
  const draft = useDraft(`paket-${orderId}`, `${path}/items`)
  const [isEditing, setEditing] = useState(false)

  if (order.data === undefined) return <Loading error={order.error} onRetry={() => void order.reload()} />
  if (!order.data?.customer) return <Gone title="Bu sipariş tamamlandı" />
  const { customer, tableName } = order.data

  const save = async (next: Customer) => {
    order.set(await api.put<Order>(`${path}/customer`, next))
    setEditing(false)
  }
  return (
    <>
      <OrderScreen title={tableName} order={order.data} draft={draft} customer={{ value: customer, onEdit: () => setEditing(true) }} onOrder={order.set} />
      {isEditing && <CustomerModal initial={customer} onSave={save} onClose={() => setEditing(false)} />}
    </>
  )
}

// Gönderilince sunucunun vereceği adla aynı.
const takeawayTitle = ({ name, address }: Customer) => `${address ? 'Paket' : 'Gel-al'}: ${name}`

const Gone = ({ title }: { title: string }) => <Empty title={title}><p><a href="#/masalar">Masalara dön</a></p></Empty>
