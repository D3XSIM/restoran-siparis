import { ChevronLeft, ChevronRight } from 'lucide-react'
import { useState } from 'react'
import { useMoney } from '../context'
import { formatDay, formatTime, shiftDay } from '../format'
import { useLive } from '../live'
import type { DailyReport } from '../types'
import { Button, Loading, More, Notice } from '../ui'

const TOP = 10

export function ReportAdmin() {
  // null: bugün. Günün hangi saatte başladığını sunucu bilir.
  const [date, setDate] = useState<string | null>(null)
  // Konu verilmez: sürekli yenilenen rapor, unutulan admin oturumunu açık tutardı.
  const { data: report, error, reload } = useLive<DailyReport>(`/admin/reports/daily${date ? `?date=${date}` : ''}`, [])
  const money = useMoney()

  if (!report) return <Loading error={error} onRetry={() => void reload()} />
  const isToday = report.date === report.today
  const goTo = (day: string) => setDate(day === report.today ? null : day)
  // Aynı adda iki ürün olabilir, bu yüzden anahtar sıradır.
  const row = ({ name, quantity, amount }: DailyReport['products'][number], index: number) => (
    <li key={index}><span className="quantity">{quantity}</span><strong className="row-text">{name}</strong><span>{money(amount)}</span></li>
  )
  return (
    <>
      <header className="page-head">
        <h1>Gün sonu</h1>
        <div className="day-picker">
          <Button size="icon" aria-label="Önceki gün" onClick={() => goTo(shiftDay(report.date, -1))}><ChevronLeft aria-hidden /></Button>
          <strong aria-live="polite">{isToday ? 'Bugün' : formatDay(report.date)}</strong>
          <Button size="icon" aria-label="Sonraki gün" disabled={isToday} onClick={() => goTo(shiftDay(report.date, 1))}><ChevronRight aria-hidden /></Button>
        </div>
      </header>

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

      {report.products.length > 0 && (
        <section className="card form-card report-list">
          <h2>En çok satanlar</h2>
          <ul className="rows plain-rows">{report.products.slice(0, TOP).map(row)}</ul>
          {report.products.length > TOP && <More title={`Diğer ${report.products.length - TOP} ürün`}><ul className="rows plain-rows">{report.products.slice(TOP).map(row)}</ul></More>}
        </section>
      )}

      {report.cancelled.length > 0 && (
        <section className="card form-card report-list">
          <h2>İptaller</h2>
          <ul className="rows plain-rows">
            {report.cancelled.map((item) => (
              <li key={item.id}>
                <span className="quantity">{item.quantity}</span>
                <div className="row-text">
                  <strong>{item.productName}</strong>
                  <small>{[formatTime(item.cancelledAt), item.tableName, item.reason, item.cancelledBy].filter(Boolean).join(', ')}</small>
                </div>
                <span>{money(item.amount)}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  )
}
