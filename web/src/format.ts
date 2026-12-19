import { useEffect, useState } from 'react'
import { serverNow } from './api'
import type { Period } from './types'

const whole = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 0 })
const exact = new Intl.NumberFormat('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** 12000 → "120", 12050 → "120,50" */
export const formatAmount = (kurus: number) => (kurus % 100 === 0 ? whole : exact).format(kurus / 100)

/** "12,50", "12.50", "1.250" ve "1.250,75" yazımlarını kuruşa çevirir; geçersizse null döner. */
export function parseAmount(text: string): number | null {
  let value = text.replace(/[^\d.,]/g, '')
  if (value.includes(',')) value = value.replaceAll('.', '').replace(',', '.')
  else if (/^\d{1,3}(\.\d{3})+$/.test(value)) value = value.replaceAll('.', '')
  if (!/^\d+(\.\d{0,2})?$/.test(value)) return null
  return Math.round(Number(value) * 100)
}

/** Seçeneklerin fiyat farkı: boş 0, "-40" eksi sayılır. */
export function parseDifference(text: string): number | null {
  const value = text.trim()
  if (value === '') return 0
  const amount = parseAmount(value)
  return amount !== null && /^[-−]/.test(value) ? -amount : amount
}

/** Düzenleme kutusunda gösterilecek sade yazım: 12050 → "120,5" değil "120,50", 12000 → "120". */
export const amountInput = (kurus: number) => (kurus % 100 === 0 ? String(kurus / 100) : (kurus / 100).toFixed(2).replace('.', ','))

export function elapsed(since: number, now: number): string {
  const minutes = Math.max(0, Math.floor((now - since) / 60_000))
  if (minutes < 1) return 'yeni'
  if (minutes < 60) return `${minutes} dk`
  const hours = Math.floor(minutes / 60)
  return hours < 24 ? `${hours} sa ${minutes % 60} dk` : `${Math.floor(hours / 24)} gün`
}

const dateTime = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit' })
export const formatDateTime = (ms: number) => dateTime.format(ms)
const time = new Intl.DateTimeFormat('tr-TR', { hour: '2-digit', minute: '2-digit' })
export const formatTime = (ms: number) => time.format(ms)

/** Bu bilgisayarın saatine göre gün: "2026-12-19" */
export function dayOf(ms: number): string {
  const date = new Date(ms)
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()].map((part) => String(part).padStart(2, '0')).join('-')
}

// Takvim günleri "2026-12-19" biçimindedir; saat dilimi günü kaydırmasın diye UTC ile hesaplanır.
const dayFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', weekday: 'long', timeZone: 'UTC' })
export const formatDay = (day: string) => dayFormat.format(new Date(day))
const rangeFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', timeZone: 'UTC' })
const monthFormat = new Intl.DateTimeFormat('tr-TR', { month: 'long', year: 'numeric', timeZone: 'UTC' })

/** "19 Aralık Cumartesi", "14–20 Aralık" veya "Kasım 2026" */
export function formatPeriod(period: Period, from: string, to: string): string {
  if (period === 'day') return formatDay(from)
  return period === 'week' ? rangeFormat.formatRange(new Date(from), new Date(to)) : monthFormat.format(new Date(from))
}

/** Önceki veya sonraki dönemin ilk günü. */
export function shiftPeriod(period: Period, from: string, by: 1 | -1): string {
  const date = new Date(from)
  if (period === 'month') date.setUTCMonth(date.getUTCMonth() + by)
  else date.setUTCDate(date.getUTCDate() + by * (period === 'week' ? 7 : 1))
  return date.toISOString().slice(0, 10)
}

/** Geçen süre yazıları için düzenli aralıkla yenilenen saat. */
export function useNow(interval = 15_000): number {
  const [now, setNow] = useState(serverNow)
  useEffect(() => {
    const timer = setInterval(() => setNow(serverNow()), interval)
    return () => clearInterval(timer)
  }, [interval])
  return now
}
