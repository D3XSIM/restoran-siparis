import { ChevronLeft, ChevronRight, Download } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, download, serverNow } from '../api'
import { useMoney } from '../context'
import { formatDay, formatPeriod, formatTime, formatDateTime, shiftPeriod } from '../format'
import { useLive } from '../live'
import type { ExternalBackup, Period, Report } from '../types'
import { Button, Loading, More, Notice, Segmented, useAction } from '../ui'

const TOP = 10
const DAY = 86_400_000
const PERIODS: { value: Period; label: string }[] = [{ value: 'day', label: 'Gün' }, { value: 'week', label: 'Hafta' }, { value: 'month', label: 'Ay' }]
const CURRENT = { day: 'Bugün', week: 'Bu hafta', month: 'Bu ay' }

export function ReportAdmin() {
  const [period, setPeriod] = useState<Period>('day')
  // null: bugün. Günün hangi saatte başladığını sunucu bilir.
  const [date, setDate] = useState<string | null>(null)
  const query = `period=${period}${date ? `&date=${date}` : ''}`
  // Konu verilmez: sürekli yenilenen rapor, unutulan admin oturumunu açık tutardı.
  const { data, error, reload } = useLive<Report>(`/admin/reports?${query}`, [])
  // Yeni dönem yüklenirken sayfa boşalıp zıplamasın diye eskisi ekranda kalır.
  const [shown, setShown] = useState<Report>()
  useEffect(() => {
    if (data) setShown(data)
  }, [data])
  const { busy, run } = useAction()
  const money = useMoney()

  const report = data ?? shown
  if (!report || error) return <Loading error={error} onRetry={() => void reload()} />
  const isCurrent = report.to >= report.today
  const goTo = (day: string) => setDate(day >= report.today ? null : day)
  const openDay = (day: string) => {
    setPeriod('day')
    goTo(day)
  }
  const exportExcel = () =>
    void run(async () => download(await api.blob(`/admin/reports/excel?${query}`), `rapor-${report.from}${report.from === report.to ? '' : `-${report.to}`}.xlsx`))

  return (
    <>
      <header className="page-head">
        <h1>Rapor</h1>
        <div className="day-picker">
          <Button size="icon" aria-label="Önceki" onClick={() => goTo(shiftPeriod(report.period, report.from, -1))}><ChevronLeft aria-hidden /></Button>
          <strong aria-live="polite">{isCurrent ? CURRENT[report.period] : formatPeriod(report.period, report.from, report.to)}</strong>
          <Button size="icon" aria-label="Sonraki" disabled={isCurrent} onClick={() => goTo(shiftPeriod(report.period, report.from, 1))}><ChevronRight aria-hidden /></Button>
        </div>
      </header>
      <BackupWarning />
      <Segmented label="Dönem" value={period} onChange={setPeriod} options={PERIODS} />

      {report.openCount > 0 && <Notice tone="warn">{report.openCount} hesap hâlâ açık: {money(report.openAmount)}. Ödenince ciroya eklenir.</Notice>}

      <section className="card form-card report-total">
        <div><h2>Ciro</h2><p>{money(report.cash + report.card)}</p></div>
        <dl>
          <div><dt>Nakit</dt><dd>{money(report.cash)}</dd></div>
          <div><dt>Kart</dt><dd>{money(report.card)}</dd></div>
          <div><dt>Kapanan hesap</dt><dd>{report.orderCount}</dd></div>
          {report.discount > 0 && <div><dt>Yapılan indirim</dt><dd>{money(report.discount)}</dd></div>}
          {report.voided > 0 && <div><dt>Geri alınan ödeme</dt><dd>{money(report.voided)}</dd></div>}
        </dl>
      </section>

      <List title="Günler" rows={report.days.filter((day) => day.orderCount > 0 || day.cash + day.card > 0).map((day) => (
        <li key={day.date}>
          <button type="button" className="row-button" onClick={() => openDay(day.date)}>
            <strong>{formatDay(day.date)}</strong><span>{money(day.cash + day.card)}</span><ChevronRight aria-hidden />
          </button>
        </li>
      ))} />
      {/* Aynı adda iki ürün olabilir, bu yüzden anahtar sıradır. */}
      <List title="En çok satanlar" rows={report.products.map(({ name, quantity, amount }, index) => (
        <li key={index}><span className="quantity">{quantity}</span><strong className="row-text">{name}</strong><span>{money(amount)}</span></li>
      ))} />
      {report.waiters.length > 1 && <List title="Siparişi alan" rows={report.waiters.map(({ name, amount }) => (
        <li key={name}><strong className="row-text">{name}</strong><span>{money(amount)}</span></li>
      ))} />}
      <List title="İptaller" rows={report.cancelled.map((item) => (
        <li key={item.id}>
          <span className="quantity">{item.quantity}</span>
          <div className="row-text">
            <strong>{item.productName}</strong>
            <small>{[(report.period === 'day' ? formatTime : formatDateTime)(item.cancelledAt), item.tableName, item.reason, item.cancelledBy].filter(Boolean).join(', ')}</small>
          </div>
          <span>{money(item.amount)}</span>
        </li>
      ))} />

      <div><Button busy={busy} onClick={exportExcel}>{!busy && <Download aria-hidden />}Excel dosyası indir</Button></div>
    </>
  )
}

/** Uzun listenin devamını kapalı tutar, boş listeyi hiç göstermez. */
function List({ title, rows }: { title: string; rows: React.ReactNode[] }) {
  if (rows.length === 0) return null
  return (
    <section className="card form-card report-list">
      <h2>{title}</h2>
      <ul className="rows plain-rows">{rows.slice(0, TOP)}</ul>
      {rows.length > TOP && <More title={`Diğer ${rows.length - TOP} satır`}><ul className="rows plain-rows">{rows.slice(TOP)}</ul></More>}
    </section>
  )
}

/** Bellek günlerdir takılı değilse işletme sahibi bunu en sık açtığı sayfada görsün. */
function BackupWarning() {
  const { data: backup } = useLive<ExternalBackup>('/admin/backups/external', [])
  if (!backup?.isOn || serverNow() - (backup.copiedAt ?? 0) < DAY) return null
  return <Notice tone="warn">Yedek bir günden uzun süredir USB belleğe kopyalanmadı. <a href="#/admin/ayarlar">Yedek ayarlarına bakın</a></Notice>
}
