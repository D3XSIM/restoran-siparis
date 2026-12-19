import { api } from '../api'
import { useLive } from '../live'
import type { Printers } from '../types'
import { Button, Loading, Select, toast, useAction } from '../ui'

const KINDS = [
  { key: 'kitchen', label: 'Mutfak fişi', hint: 'Sipariş gönderilince kendiliğinden çıkar.' },
  { key: 'bill', label: 'Hesap', hint: 'Masanın hesabındaki yazdır düğmesiyle çıkar, garson da basabilir.' },
] as const

export function PrinterAdmin() {
  const { data, error, reload, set } = useLive<Printers>('/admin/printers', ['printing'])
  const { busy, run } = useAction()
  if (!data) return <Loading error={error} onRetry={() => void reload()} />

  const select = (key: 'kitchen' | 'bill', name: string) =>
    void run(async () => {
      set(await api.put<Printers>('/admin/printers', { kitchen: data.kitchen, bill: data.bill, [key]: name || null }))
      toast(name ? 'Yazıcı seçildi' : 'Yazdırma kapatıldı')
    })
  const test = (printer: string) =>
    void run(async () => {
      await api.post('/admin/printers/test', { printer })
      toast('Deneme fişi gönderildi')
    })
  return (
    <section className="card form-card">
      <h2>Yazıcı</h2>
      <p className="muted">
        {data.printers.length > 0
          ? "58 veya 80 mm fiş yazıcıları ve Windows'ta kurulu diğer yazıcılar kullanılabilir."
          : "Yazıcı bulunamadı. Yazıcıyı önce Windows'a kurun, sonra listeyi yenileyin."}
      </p>
      {KINDS.map(({ key, label, hint }) => {
        const selected = data[key]
        return (
          <div key={key} className="printer">
            <Select label={label} value={selected ?? ''} disabled={busy} onChange={(event) => select(key, event.target.value)}>
              <option value="">Kapalı</option>
              {selected && !data.printers.includes(selected) && <option value={selected}>{selected} (bulunamadı)</option>}
              {data.printers.map((name) => <option key={name} value={name}>{name}</option>)}
            </Select>
            {selected && <Button disabled={busy} onClick={() => test(selected)}>Dene</Button>}
            <p className="muted">{hint}</p>
          </div>
        )
      })}
      <div><Button variant="quiet" disabled={busy} onClick={() => void run(reload)}>Listeyi yenile</Button></div>
    </section>
  )
}
