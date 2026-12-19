import { useEffect, useId, useState, type ReactNode } from 'react'
import { api, errorText } from '../api'
import { useApp } from '../context'
import { defaultBackground } from '../theme'
import type { Appearance, ReceiptText } from '../types'
import { Button, Field, More, onSubmit, Segmented, toast, useAction } from '../ui'
import { ImagePicker } from './ImagePicker'
import { ReceiptCard } from './ReceiptCard'

const DEFAULT_ACCENT = '#1F6F54'
const ACCENTS = [DEFAULT_ACCENT, '#B3261E', '#C75B12', '#8A5A00', '#1B5FA8', '#5B3FA3', '#A62B64', '#2B2F33']
/** Birbirine uyan hazır renk takımları. Arka planı boş olan, temanın kendi zeminini kullanır. */
const LOOKS: { name: string; theme: Appearance['theme']; accentColor: string; backgroundColor: string | null }[] = [
  { name: 'Zümrüt', theme: 'light', accentColor: DEFAULT_ACCENT, backgroundColor: null },
  { name: 'Kahve', theme: 'light', accentColor: '#7A4B2A', backgroundColor: '#F3ECE3' },
  { name: 'Nar', theme: 'light', accentColor: '#A3243B', backgroundColor: '#F8EFEE' },
  { name: 'Deniz', theme: 'light', accentColor: '#1B5FA8', backgroundColor: '#EAF1F7' },
  { name: 'Gece', theme: 'dark', accentColor: '#E0A030', backgroundColor: null },
  { name: 'Lacivert', theme: 'dark', accentColor: '#5B8DEF', backgroundColor: '#0F1420' },
]
const CORNERS: { value: Appearance['corners']; label: string }[] = [{ value: 'square', label: 'Köşeli' }, { value: 'normal', label: 'Normal' }, { value: 'round', label: 'Yuvarlak' }]
const FONT_SCALES = [{ value: '90', label: 'Küçük' }, { value: '100', label: 'Normal' }, { value: '115', label: 'Büyük' }, { value: '130', label: 'Çok büyük' }]

export function AppearanceAdmin() {
  const { appearance, setPreview } = useApp()
  const [draft, setDraft] = useState(appearance)
  const [receipt, setReceipt] = useState<ReceiptText | null>(null)
  const { busy, run } = useAction()

  // Değişiklikler kaydedilene kadar yalnızca bu ekranda görünür.
  useEffect(() => setPreview(draft), [draft, setPreview])
  useEffect(() => () => setPreview(null), [setPreview])
  useEffect(() => {
    api.get<ReceiptText>('/admin/receipt').then(setReceipt, (problem) => toast(errorText(problem), 'danger'))
  }, [])

  const change = (part: Partial<Appearance>) => setDraft((old) => ({ ...old, ...part }))
  const save = () =>
    void run(async () => {
      if (receipt) await api.put('/admin/receipt', receipt)
      await api.put('/admin/appearance', draft)
      toast('Görünüm tüm cihazlara uygulandı')
    })
  const reset = () => change({ theme: 'light', accentColor: DEFAULT_ACCENT, backgroundColor: null, backgroundImage: null, fontScale: 100, tableColor: null, corners: 'normal' })

  const isLook = (look: (typeof LOOKS)[number]) =>
    look.theme === draft.theme && look.accentColor === draft.accentColor && look.backgroundColor === draft.backgroundColor && !draft.tableColor

  return (
    <form onSubmit={onSubmit(save)}>
      <header className="page-head">
        <h1>Görünüm</h1>
        <Button type="submit" variant="primary" busy={busy}>Kaydet</Button>
      </header>
      <section className="card form-card">
        <Field label="İşletme adı" value={draft.name} maxLength={60} required onChange={(event) => change({ name: event.target.value })} />
        <ImagePicker label="Logo" value={draft.logo} onChange={(logo) => change({ logo })} />
        <div className="field">
          <span className="label" id="looks">Hazır görünüm</span>
          <div className="looks" role="group" aria-labelledby="looks">
            {LOOKS.map(({ name, ...look }) => (
              <button key={name} type="button" className="look" aria-pressed={isLook({ name, ...look })} onClick={() => change({ ...look, tableColor: null })}>
                <span style={{ background: look.backgroundColor ?? defaultBackground(look.theme) }}>
                  <i style={{ background: look.accentColor }} />
                  <i style={{ background: look.theme === 'dark' ? '#1B221E' : '#FFFFFF' }} />
                </span>
                {name}
              </button>
            ))}
          </div>
        </div>
        <div className="field">
          <span className="label">Tema</span>
          <Segmented label="Tema" value={draft.theme} onChange={(theme) => change({ theme })} options={[{ value: 'light', label: 'Açık' }, { value: 'dark', label: 'Koyu' }]} />
        </div>
        <ColorField label="Ana renk" value={draft.accentColor} presets={ACCENTS} onChange={(accentColor) => change({ accentColor })} />
        <ColorField label="Arka plan rengi" value={draft.backgroundColor ?? defaultBackground(draft.theme)} onChange={(backgroundColor) => change({ backgroundColor })} />
        <More title="Diğer ayarlar">
          <ColorField label="Dolu masa rengi" value={draft.tableColor ?? draft.accentColor} onChange={(tableColor) => change({ tableColor })}>
            {draft.tableColor
              ? <Button variant="quiet" onClick={() => change({ tableColor: null })}>Ana renge dön</Button>
              : <span className="muted">Ana renkle aynı</span>}
          </ColorField>
          <div className="field">
            <span className="label">Köşeler</span>
            <Segmented label="Köşeler" value={draft.corners} onChange={(corners) => change({ corners })} options={CORNERS} />
          </div>
          <ImagePicker label="Arka plan resmi" value={draft.backgroundImage} onChange={(backgroundImage) => change({ backgroundImage })} />
          <div className="field">
            <span className="label">Yazı boyutu</span>
            <Segmented label="Yazı boyutu" value={String(draft.fontScale)} options={FONT_SCALES} onChange={(scale) => change({ fontScale: Number(scale) })} />
          </div>
          <Field label="Para birimi" value={draft.currency} maxLength={4} required onChange={(event) => change({ currency: event.target.value })} />
          <div><Button onClick={reset}>Varsayılan görünüme dön</Button></div>
        </More>
      </section>
      {receipt && <ReceiptCard appearance={draft} value={receipt} onChange={setReceipt} />}
    </form>
  )
}

function ColorField({ label, value, presets = [], onChange, children }: {
  label: string
  value: string
  presets?: string[]
  onChange: (color: string) => void
  children?: ReactNode
}) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <div className="colors">
        <input id={id} type="color" value={value.toLowerCase()} onChange={(event) => onChange(event.target.value.toUpperCase())} />
        {presets.map((color) => (
          <button key={color} type="button" className="swatch" style={{ background: color }} aria-label={`${color} rengini seç`} aria-pressed={color === value.toUpperCase()} onClick={() => onChange(color)} />
        ))}
        {children}
      </div>
    </div>
  )
}
