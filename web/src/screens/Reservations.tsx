import { ChevronRight, Plus } from 'lucide-react'
import { useState } from 'react'
import { api, serverNow } from '../api'
import { dayOf, formatDay, formatTime } from '../format'
import type { Reservation, Section } from '../types'
import { ask, Button, Field, Modal, onSubmit, Select, toast, useAction } from '../ui'

/** Gelmeyen misafirin masası bu süreden sonra "Rezerve" görünmez. */
const LATE = 60 * 60_000
const DAY = 24 * 60 * 60_000

export const isExpected = (reservation: Reservation, now: number) => reservation.at + LATE > now

/** Masa kartında yalnızca bugünün sıradaki rezervasyonu yazar. Gece yarısından sonrası da bugünden sayılır. */
export function nextToday(reservations: Reservation[], tableId: number, now: number): Reservation | undefined {
  const end = new Date(now)
  if (end.getHours() >= 5) end.setDate(end.getDate() + 1)
  end.setHours(5, 0, 0, 0)
  return reservations.find((item) => item.tableId === tableId && !item.hasArrived && isExpected(item, now) && item.at < end.getTime())
}

function dayText(at: number): string {
  const day = dayOf(at)
  if (day === dayOf(serverNow())) return 'Bugün'
  return day === dayOf(serverNow() + DAY) ? 'Yarın' : formatDay(day)
}

type Props = { reservations: Reservation[]; sections: Section[]; onClose: () => void }

export function Reservations({ reservations, sections, onClose }: Props) {
  const [editing, setEditing] = useState<Reservation | 'new' | null>(null)
  if (editing) {
    return <ReservationForm key="form" reservation={editing === 'new' ? null : editing} sections={sections} onClose={() => setEditing(null)} />
  }
  return (
    <Modal key="list" title="Rezervasyonlar" onClose={onClose}>
      {reservations.length === 0 && <p className="modal-text">Yazılmış rezervasyon yok.</p>}
      <ul className="rows plain-rows">
        {reservations.map((item) => (
          <li key={item.id}>
            <button type="button" className="row-button" onClick={() => setEditing(item)}>
              <span className="row-text">
                <strong>{formatTime(item.at)} {item.name}</strong>
                <small>{[dayText(item.at), item.tableName, item.note].filter(Boolean).join(', ')}</small>
              </span>
              <ChevronRight aria-hidden />
            </button>
          </li>
        ))}
      </ul>
      <footer className="actions"><Button variant="primary" onClick={() => setEditing('new')}><Plus aria-hidden />Yeni rezervasyon</Button></footer>
    </Modal>
  )
}

function ReservationForm({ reservation, sections, onClose }: { reservation: Reservation | null; sections: Section[]; onClose: () => void }) {
  const [form, setForm] = useState({
    name: reservation?.name ?? '',
    tableId: reservation ? String(reservation.tableId) : '',
    day: dayOf(reservation?.at ?? serverNow()),
    time: reservation ? formatTime(reservation.at) : '',
    note: reservation?.note ?? '',
  })
  const { busy, run } = useAction()
  const change = (part: Partial<typeof form>) => setForm((old) => ({ ...old, ...part }))

  const save = async () => {
    const body = { name: form.name, tableId: Number(form.tableId), at: new Date(`${form.day}T${form.time}`).getTime(), note: form.note }
    const saved = await run(() => (reservation ? api.put(`/reservations/${reservation.id}`, body) : api.post('/reservations', body)))
    if (!saved) return
    toast('Rezervasyon kaydedildi')
    onClose()
  }
  const remove = async () => {
    if (!reservation) return
    const sure = await ask({ title: 'Rezervasyon silinsin mi?', text: `${reservation.name}, ${dayText(reservation.at)} ${formatTime(reservation.at)}`, action: 'Sil', danger: true })
    if (sure && (await run(() => api.delete(`/reservations/${reservation.id}`)))) onClose()
  }
  const filled = sections.filter((section) => section.tables.length > 0)
  return (
    <Modal title={reservation ? 'Rezervasyon' : 'Yeni rezervasyon'} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Field label="İsim" value={form.name} maxLength={60} required onChange={(event) => change({ name: event.target.value })} />
        <Select label="Masa" value={form.tableId} required onChange={(event) => change({ tableId: event.target.value })}>
          <option value="" disabled>Seçin</option>
          {filled.map((section) => {
            const tables = section.tables.map((table) => <option key={table.id} value={table.id}>{table.name}</option>)
            return filled.length > 1 ? <optgroup key={section.id} label={section.name}>{tables}</optgroup> : tables
          })}
        </Select>
        <div className="columns">
          <Field label="Gün" type="date" value={form.day} min={dayOf(serverNow() - DAY)} required onChange={(event) => change({ day: event.target.value })} />
          <Field label="Saat" type="time" value={form.time} required onChange={(event) => change({ time: event.target.value })} />
        </div>
        <Field label="Not" value={form.note} maxLength={200} placeholder="Örn. 4 kişi, telefon" onChange={(event) => change({ note: event.target.value })} />
        <footer className="actions">
          {reservation && <Button variant="danger" disabled={busy} onClick={() => void remove()}>Sil</Button>}
          <Button type="submit" variant="primary" busy={busy}>Kaydet</Button>
        </footer>
      </form>
    </Modal>
  )
}
