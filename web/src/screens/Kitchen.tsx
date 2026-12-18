import { Check, Volume2 } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { api } from '../api'
import { elapsed, useNow } from '../format'
import { useLive } from '../live'
import type { ItemStatus, KitchenItem, KitchenTicket } from '../types'
import { Button, Empty, Loading, useAction } from '../ui'

const LATE_AFTER = 20 * 60_000

export function Kitchen() {
  const { data: tickets, error, reload } = useLive<KitchenTicket[]>('/kitchen', ['kitchen'])
  const sound = useNewTicketSound(tickets)
  const now = useNow()
  const { busy, run } = useAction()

  if (!tickets) return <Loading error={error} onRetry={() => void reload()} />

  const setStatus = (items: KitchenItem[], status: ItemStatus) =>
    void run(async () => {
      await api.post('/items/status', { itemIds: items.map((item) => item.id), status })
      await reload()
    })
  const open = tickets.filter((ticket) => ticket.items.some((item) => item.status !== 'ready'))
  const done = tickets.filter((ticket) => ticket.items.every((item) => item.status === 'ready'))

  return (
    <div className="page">
      <header className="page-head">
        <h1>Mutfak</h1>
        {!sound.enabled && <Button variant="primary" onClick={sound.enable}><Volume2 aria-hidden />Sesi aç</Button>}
      </header>
      {tickets.length === 0 && <Empty title="Mutfak boş"><p>Yeni siparişler buraya kendiliğinden düşer.</p></Empty>}
      <div className="tickets">
        {[...open, ...done].map((ticket) => (
          <Ticket key={ticket.id} ticket={ticket} now={now} busy={busy} onStatus={setStatus} />
        ))}
      </div>
    </div>
  )
}

function Ticket({ ticket, now, busy, onStatus }: {
  ticket: KitchenTicket
  now: number
  busy: boolean
  onStatus: (items: KitchenItem[], status: ItemStatus) => void
}) {
  const unfinished = ticket.items.filter((item) => item.status !== 'ready')
  const isDone = unfinished.length === 0
  const isLate = !isDone && now - ticket.createdAt > LATE_AFTER
  return (
    <article className={`ticket ${isDone ? 'done' : ''} ${isLate ? 'late' : ''}`}>
      <header>
        <h2>{ticket.tableName}</h2>
        <strong className="ticket-age">{isDone ? 'Hazır' : elapsed(ticket.createdAt, now)}</strong>
        <span>{ticket.createdBy}</span>
      </header>
      <ul>
        {ticket.items.map((item) => (
          <li key={item.id}>
            <button type="button" disabled={busy} aria-pressed={item.status === 'ready'}
              onClick={() => onStatus([item], item.status === 'ready' ? 'preparing' : 'ready')}>
              <span className="quantity">{item.quantity}</span>
              <span>
                <strong>{item.productName}</strong>
                {item.options && <span className="item-options">{item.options}</span>}
                {item.note && <span className="item-note">{item.note}</span>}
              </span>
              {item.status === 'ready' && <Check aria-hidden />}
            </button>
          </li>
        ))}
      </ul>
      {!isDone && (
        <footer>
          <Button variant="primary" size="large" disabled={busy} onClick={() => onStatus(unfinished, 'ready')}>Hazır</Button>
        </footer>
      )}
    </article>
  )
}

/** Yeni sipariş düşünce iki kısa ses çalar. Tarayıcılar sesi ancak ekrana bir kez dokunulduktan sonra açar. */
function useNewTicketSound(tickets: KitchenTicket[] | undefined) {
  const audio = useRef<AudioContext | null>(null)
  const known = useRef<Set<string> | null>(null)
  const [enabled, setEnabled] = useState(false)

  const enable = () => {
    audio.current ??= new AudioContext()
    void audio.current.resume().then(() => {
      setEnabled(true)
      if (audio.current) chime(audio.current)
    })
  }
  useEffect(() => () => void audio.current?.close(), [])
  useEffect(() => {
    if (!tickets) return
    const isNew = known.current !== null && tickets.some((ticket) => !known.current!.has(ticket.id))
    known.current = new Set(tickets.map((ticket) => ticket.id))
    if (isNew && audio.current?.state === 'running') chime(audio.current)
  }, [tickets])
  return { enabled, enable }
}

function chime(audio: AudioContext) {
  for (const [delay, frequency] of [[0, 880], [0.22, 1175]] as const) {
    const start = audio.currentTime + delay
    const oscillator = audio.createOscillator()
    const gain = audio.createGain()
    oscillator.frequency.value = frequency
    gain.gain.setValueAtTime(0.0001, start)
    gain.gain.exponentialRampToValueAtTime(0.5, start + 0.02)
    gain.gain.exponentialRampToValueAtTime(0.0001, start + 0.35)
    oscillator.connect(gain).connect(audio.destination)
    oscillator.start(start)
    oscillator.stop(start + 0.4)
  }
}
