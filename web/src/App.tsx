import { ChefHat, LayoutGrid, Settings, UserRound } from 'lucide-react'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { Admin } from './admin/Admin'
import { api, errorText } from './api'
import { Brand } from './Brand'
import { ConnectionStatus } from './ConnectionStatus'
import { AppContext, useApp } from './context'
import { startLive, useTopics } from './live'
import { navigate, useRoute } from './route'
import { Kitchen } from './screens/Kitchen'
import { NameModal } from './screens/NameModal'
import { Pair, Unpaired } from './screens/Pair'
import { PublicMenu } from './screens/PublicMenu'
import { RecoveryCode, Setup } from './screens/Setup'
import { NewTakeaway, OpenTakeaway, TableOrder } from './screens/OrderPages'
import { Tables } from './screens/Tables'
import { adminToken, deviceToken } from './session'
import { applyTheme } from './theme'
import type { Appearance, RecoveryResult, Role } from './types'
import { Confirmation, Empty, Loading, Toasts } from './ui'

export function App({ pairingCode }: { pairingCode: string | null }) {
  return (
    <>
      <Session initialCode={pairingCode} />
      <Confirmation />
      <Toasts />
    </>
  )
}

function Session({ initialCode }: { initialCode: string | null }) {
  const token = deviceToken.use()
  const [page] = useRoute()
  const [code, setCode] = useState(initialCode)
  const [saved, setSaved] = useState<Appearance | null>(null)
  const [preview, setPreview] = useState<Appearance | null>(null)
  const [me, setMe] = useState<{ role: Role; name: string } | null>(null)
  const [recoveryCode, setRecoveryCode] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const loadAppearance = async () => {
    try {
      setSaved(await api.get<Appearance>('/public'))
      setError(null)
    } catch (problem) {
      setError(errorText(problem))
    }
  }
  const loadMe = async () => {
    try {
      setMe(await api.get('/me'))
    } catch (problem) {
      setError(errorText(problem))
    }
  }

  useEffect(() => void loadAppearance(), [])
  useEffect(() => {
    setMe(null)
    if (!token) return
    void loadMe()
    return startLive()
  }, [token])
  useTopics(['appearance'], () => void loadAppearance())
  // Cihaz listesi değiştiyse bu cihaz kaldırılmış olabilir; /me bunu 401 ile bildirir.
  useTopics(['devices'], () => void loadMe())

  const appearance = preview ?? saved
  useEffect(() => {
    if (appearance) applyTheme(appearance)
  }, [appearance])

  const state = useMemo(
    () => (appearance && me ? { appearance, role: me.role, deviceName: me.name, setPreview } : null),
    [appearance, me],
  )

  if (!appearance) return <Loading error={error} onRetry={() => void loadAppearance()} />
  if (page === 'menu') return <PublicMenu appearance={appearance} />
  if (code) return <Pair appearance={appearance} code={code} onDone={() => setCode(null)} />
  if (!token) return <Unpaired appearance={appearance} />
  if (recoveryCode) return <RecoveryCode code={recoveryCode} onDone={() => setRecoveryCode(null)} />
  if (!state) return <Loading error={error} onRetry={() => void loadMe()} />
  if (!appearance.setupDone) {
    if (state.role !== 'till') return <Empty title="Kurulum bekleniyor"><p>Önce kasadaki ilk kurulum tamamlanmalı.</p></Empty>
    const finish = (result: RecoveryResult) => {
      adminToken.set(result.adminToken)
      setRecoveryCode(result.recoveryCode)
      navigate('admin/menu')
    }
    return <Setup onDone={finish} />
  }
  return <AppContext value={state}><Shell /></AppContext>
}

function Shell() {
  const { role } = useApp()
  const [page, argument] = useRoute()

  if (role === 'kitchen') return <Frame><Kitchen /></Frame>
  if (page === 'masa' && Number(argument) > 0) return <TableOrder key={argument} tableId={Number(argument)} />
  if (page === 'paket' && argument === 'yeni') return <NewTakeaway />
  if (page === 'paket' && Number(argument) > 0) return <OpenTakeaway key={argument} orderId={Number(argument)} />
  if (role === 'till' && page === 'mutfak') return <Frame><Kitchen /></Frame>
  if (role === 'till' && page === 'admin') return <Frame><Admin tab={argument} /></Frame>
  return <Frame><Tables /></Frame>
}

function Frame({ children }: { children: ReactNode }) {
  const { appearance, role, deviceName } = useApp()
  const [page] = useRoute()
  const [isRenaming, setRenaming] = useState(false)
  const links = [
    { path: 'masalar', label: 'Masalar', icon: LayoutGrid, active: page !== 'mutfak' && page !== 'admin' },
    { path: 'mutfak', label: 'Mutfak', icon: ChefHat, active: page === 'mutfak' },
    { path: 'admin', label: 'Admin', icon: Settings, active: page === 'admin' },
  ]
  return (
    <div className="app">
      <header className="topbar">
        <Brand appearance={appearance} />
        <ConnectionStatus />
        {role === 'till' && (
          <nav aria-label="Ana menü">
            {links.map(({ path, label, icon: Icon, active }) => (
              <a key={path} href={`#/${path}`} aria-current={active ? 'page' : undefined}><Icon aria-hidden />{label}</a>
            ))}
          </nav>
        )}
        {role === 'waiter' && (
          <button type="button" className="me" aria-label={`Garson: ${deviceName}. Değiştir`} onClick={() => setRenaming(true)}>
            <UserRound aria-hidden /><span>{deviceName}</span>
          </button>
        )}
      </header>
      {isRenaming && <NameModal name={deviceName} onClose={() => setRenaming(false)} />}
      <main>{children}</main>
    </div>
  )
}
