import { Armchair, ChartColumn, LogOut, Palette, Settings, Smartphone, UtensilsCrossed } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, errorText } from '../api'
import { navigate } from '../route'
import { adminToken } from '../session'
import type { RecoveryResult, Update } from '../types'
import { Button, Field, Modal, Notice, onSubmit } from '../ui'
import { RecoveryCode } from '../screens/Setup'
import { AppearanceAdmin } from './AppearanceAdmin'
import { BackupAdmin } from './BackupAdmin'
import { DeviceAdmin } from './DeviceAdmin'
import { FloorAdmin } from './FloorAdmin'
import { MenuAdmin } from './MenuAdmin'
import { ReportAdmin } from './ReportAdmin'
import { SecurityAdmin } from './SecurityAdmin'

const PAGES = [
  { id: 'rapor', label: 'Rapor', icon: ChartColumn, page: ReportAdmin },
  { id: 'menu', label: 'Menü', icon: UtensilsCrossed, page: MenuAdmin },
  { id: 'masalar', label: 'Masalar', icon: Armchair, page: FloorAdmin },
  { id: 'cihazlar', label: 'Cihazlar', icon: Smartphone, page: DeviceAdmin },
  { id: 'gorunum', label: 'Görünüm', icon: Palette, page: AppearanceAdmin },
  { id: 'ayarlar', label: 'Yedek ve şifre', icon: Settings, page: SettingsAdmin },
]

function SettingsAdmin() {
  return <><header className="page-head"><h1>Yedek ve şifre</h1></header><BackupAdmin /><SecurityAdmin /></>
}

const lock = () => {
  if (!adminToken.get()) return
  void api.post('/admin/logout').catch(() => undefined)
  adminToken.set(null)
}

export function Admin({ tab }: { tab: string | undefined }) {
  const token = adminToken.use()
  const [wasOpen, setWasOpen] = useState(token !== null)
  const [recoveryCode, setRecoveryCode] = useState<string | null>(null)
  const [update, setUpdate] = useState<Update | null>(null)

  useEffect(() => {
    if (!token) return
    setWasOpen(true)
    // Alınamazsa panel bu bilgi olmadan da çalışır.
    api.get<Update>('/admin/update').then(setUpdate, () => undefined)
  }, [token])
  // Kasayı herkes kullandığı için admin bölümünden çıkınca panel kilitlenir.
  useEffect(() => lock, [])

  if (recoveryCode) return <RecoveryCode code={recoveryCode} onDone={() => setRecoveryCode(null)} />
  const login = <Login onRecovered={setRecoveryCode} />
  if (!token && !wasOpen) return <div className="gate"><div className="panel"><h1>Admin paneli</h1>{login}</div></div>

  const current = PAGES.find((page) => page.id === tab) ?? PAGES[0]!
  const Page = current.page
  return (
    <div className="admin">
      <nav className="admin-nav" aria-label="Admin bölümleri">
        {PAGES.map(({ id, label, icon: Icon }) => (
          <a key={id} href={`#/admin/${id}`} aria-current={id === current.id ? 'page' : undefined}><Icon aria-hidden />{label}</a>
        ))}
        <button type="button" onClick={() => navigate('masalar')}><LogOut aria-hidden />Çık</button>
      </nav>
      <div key={current.id} className="admin-page">
        {update?.latest && (
          <Notice>
            Yeni sürüm hazır: {update.latest}. <a href={update.downloadPage} target="_blank" rel="noreferrer">İndirin</a> ve açın, verileriniz silinmez.
          </Notice>
        )}
        <Page />
        {update && current.id === 'ayarlar' && <p className="muted">Sürüm {update.current}</p>}
      </div>
      {/* Süre dolduğunda yarım kalan form kaybolmasın diye panel arkada açık kalır. */}
      {!token && <Modal title="Oturum süresi doldu" onClose={() => navigate('masalar')}>{login}</Modal>}
    </div>
  )
}

function Login({ onRecovered }: { onRecovered: (code: string) => void }) {
  const [isRecovering, setRecovering] = useState(false)
  const [password, setPassword] = useState('')
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const submit = async () => {
    setBusy(true)
    setError(null)
    try {
      if (isRecovering) {
        const result = await api.post<RecoveryResult>('/admin/recover', { recoveryCode: code, newPassword: password })
        onRecovered(result.recoveryCode)
        adminToken.set(result.adminToken)
      } else {
        adminToken.set((await api.post<{ token: string }>('/admin/login', { password })).token)
      }
    } catch (problem) {
      setError(errorText(problem))
      setBusy(false)
    }
  }
  const toggle = () => {
    setRecovering(!isRecovering)
    setPassword('')
    setError(null)
  }
  return (
    <form onSubmit={onSubmit(() => void submit())}>
      {isRecovering && <Field label="Kurtarma kodu" value={code} required autoFocus placeholder="XXXX-XXXX-XXXX-XXXX" onChange={(event) => setCode(event.target.value)} />}
      <Field key={String(isRecovering)} label={isRecovering ? 'Yeni şifre' : 'Admin şifresi'} type="password" autoComplete={isRecovering ? 'new-password' : 'current-password'}
        minLength={isRecovering ? 6 : undefined} value={password} required autoFocus={!isRecovering} onChange={(event) => setPassword(event.target.value)} />
      {error && <Notice tone="danger">{error}</Notice>}
      <footer className="actions">
        <Button variant="quiet" onClick={toggle}>{isRecovering ? 'Şifreyle gir' : 'Şifremi unuttum'}</Button>
        <Button type="submit" variant="primary" busy={busy}>{isRecovering ? 'Şifreyi değiştir' : 'Giriş yap'}</Button>
      </footer>
    </form>
  )
}
