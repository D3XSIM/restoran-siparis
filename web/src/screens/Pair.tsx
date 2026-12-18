import { useState } from 'react'
import { api, errorText } from '../api'
import { Brand } from '../Brand'
import { setDeviceToken } from '../session'
import type { Appearance } from '../types'
import { Button, Field, Notice, onSubmit } from '../ui'

/** QR kod okutulunca açılan ekran. */
export function Pair({ appearance, code, onDone }: { appearance: Appearance; code: string; onDone: () => void }) {
  const [name, setName] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const pair = async () => {
    setBusy(true)
    setError(null)
    try {
      const { token } = await api.post<{ token: string }>('/pair', { code, deviceName: name })
      setDeviceToken(token)
      onDone()
    } catch (problem) {
      setError(errorText(problem))
      setBusy(false)
    }
  }

  return (
    <main className="gate">
      <form className="panel" onSubmit={onSubmit(() => void pair())}>
        <Brand appearance={appearance} />
        <h1>Bu cihazı ekle</h1>
        <p>Siparişlerde kimin girdiği bu adla görünür.</p>
        <Field label="Adınız" placeholder="Örn. Ayşe, mutfaksa Mutfak" value={name} maxLength={40} required autoFocus
          onChange={(event) => setName(event.target.value)} />
        {error && <Notice tone="danger">{error}</Notice>}
        <Button type="submit" variant="primary" size="large" busy={busy}>Cihazı ekle</Button>
      </form>
    </main>
  )
}

export function Unpaired({ appearance }: { appearance: Appearance }) {
  return (
    <main className="gate">
      <div className="panel">
        <Brand appearance={appearance} />
        <h1>Bu cihaz eşleştirilmemiş</h1>
        <ol className="steps">
          <li>Kasada <strong>Admin</strong> bölümünden <strong>Cihazlar</strong> sayfasını açın.</li>
          <li><strong>Cihaz ekle</strong> düğmesine basın.</li>
          <li>Çıkan QR kodu bu telefonun kamerasıyla okutun.</li>
        </ol>
      </div>
    </main>
  )
}
