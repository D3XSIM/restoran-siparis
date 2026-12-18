import { useState } from 'react'
import { api } from '../api'
import type { RecoveryResult } from '../types'
import { Button, Field, Notice, onSubmit, Switch, toast, useAction } from '../ui'

export function Setup({ onDone }: { onDone: (result: RecoveryResult) => void }) {
  const [businessName, setBusinessName] = useState('')
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [tableCount, setTableCount] = useState('12')
  const [sampleMenu, setSampleMenu] = useState(true)
  const { busy, run } = useAction()

  const save = () => {
    if (password !== repeat) return toast('Şifreler aynı değil.', 'danger')
    void run(async () =>
      onDone(await api.post<RecoveryResult>('/admin/setup', { businessName, password, tableCount: Number(tableCount), sampleMenu })))
  }

  return (
    <main className="gate">
      <form className="panel" onSubmit={onSubmit(save)}>
        <h1>İşletmenizi kuralım</h1>
        <p>Buradaki her şeyi sonra admin panelinden değiştirebilirsiniz.</p>
        <Field label="İşletme adı" value={businessName} maxLength={60} required autoFocus onChange={(e) => setBusinessName(e.target.value)} />
        <Field label="Masa sayısı" type="number" min={1} max={100} value={tableCount} required onChange={(e) => setTableCount(e.target.value)} />
        <div className="columns">
          <Field label="Admin şifresi" type="password" autoComplete="new-password" minLength={6} value={password} required hint="En az 6 karakter"
            onChange={(e) => setPassword(e.target.value)} />
          <Field label="Şifre (tekrar)" type="password" autoComplete="new-password" value={repeat} required onChange={(e) => setRepeat(e.target.value)} />
        </div>
        <Switch label="Örnek menüyü ekle" hint="Çorba, kebap, tatlı, içecek. Kendi ürünlerinizle değiştirirsiniz." checked={sampleMenu} onChange={setSampleMenu} />
        <Button type="submit" variant="primary" size="large" busy={busy}>Kurulumu tamamla</Button>
      </form>
    </main>
  )
}

export function RecoveryCode({ code, onDone }: { code: string; onDone: () => void }) {
  return (
    <main className="gate">
      <div className="panel">
        <h1>Kurtarma kodunuzu yazın</h1>
        <p>Admin şifresini unutursanız yeni şifreyi yalnızca bu kodla belirleyebilirsiniz.</p>
        <p className="recovery-code">{code}</p>
        <Notice tone="warn">Bu kod bir daha gösterilmez. Kâğıda yazıp kasadan ayrı bir yerde saklayın.</Notice>
        <Button variant="primary" size="large" onClick={onDone}>Yazdım, devam et</Button>
      </div>
    </main>
  )
}
