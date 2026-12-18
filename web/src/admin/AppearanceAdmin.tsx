import { useEffect, useId, useState } from 'react'
import { api } from '../api'
import { useApp } from '../context'
import { defaultBackground } from '../theme'
import type { Appearance } from '../types'
import { Button, Field, More, onSubmit, Segmented, toast, useAction } from '../ui'
import { ImagePicker } from './ImagePicker'

const DEFAULT_ACCENT = '#1F6F54'
const ACCENTS = [DEFAULT_ACCENT, '#B3261E', '#C75B12', '#8A5A00', '#1B5FA8', '#5B3FA3', '#A62B64', '#2B2F33']
const FONT_SCALES = [{ value: '90', label: 'Küçük' }, { value: '100', label: 'Normal' }, { value: '115', label: 'Büyük' }, { value: '130', label: 'Çok büyük' }]

export function AppearanceAdmin() {
  const { appearance, setPreview } = useApp()
  const [draft, setDraft] = useState(appearance)
  const { busy, run } = useAction()

  // Değişiklikler kaydedilene kadar yalnızca bu ekranda görünür.
  useEffect(() => setPreview(draft), [draft, setPreview])
  useEffect(() => () => setPreview(null), [setPreview])

  const change = (part: Partial<Appearance>) => setDraft((old) => ({ ...old, ...part }))
  const save = () =>
    void run(async () => {
      await api.put('/admin/appearance', draft)
      toast('Görünüm tüm cihazlara uygulandı')
    })
  const reset = () => change({ theme: 'light', accentColor: DEFAULT_ACCENT, backgroundColor: null, backgroundImage: null, fontScale: 100 })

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
          <span className="label">Tema</span>
          <Segmented label="Tema" value={draft.theme} onChange={(theme) => change({ theme })} options={[{ value: 'light', label: 'Açık' }, { value: 'dark', label: 'Koyu' }]} />
        </div>
        <ColorField label="Ana renk" value={draft.accentColor} presets={ACCENTS} onChange={(accentColor) => change({ accentColor })} />
        <ColorField label="Arka plan rengi" value={draft.backgroundColor ?? defaultBackground(draft.theme)} onChange={(backgroundColor) => change({ backgroundColor })} />
        <More title="Diğer ayarlar">
          <ImagePicker label="Arka plan resmi" value={draft.backgroundImage} onChange={(backgroundImage) => change({ backgroundImage })} />
          <div className="field">
            <span className="label">Yazı boyutu</span>
            <Segmented label="Yazı boyutu" value={String(draft.fontScale)} options={FONT_SCALES} onChange={(scale) => change({ fontScale: Number(scale) })} />
          </div>
          <Field label="Para birimi" value={draft.currency} maxLength={4} required onChange={(event) => change({ currency: event.target.value })} />
          <div><Button onClick={reset}>Varsayılan renklere dön</Button></div>
        </More>
      </section>
    </form>
  )
}

function ColorField({ label, value, presets = [], onChange }: {
  label: string
  value: string
  presets?: string[]
  onChange: (color: string) => void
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
      </div>
    </div>
  )
}
