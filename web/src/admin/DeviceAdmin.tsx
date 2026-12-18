import { ChefHat, Monitor, Plus, Smartphone, Trash2 } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { api, errorText, serverNow } from '../api'
import { elapsed, useNow } from '../format'
import { useLive } from '../live'
import type { Device, Pairing, Role } from '../types'
import { ask, Button, Loading, Modal, Notice, Segmented, Select, toast, useAction } from '../ui'

const ROLES = {
  waiter: { label: 'Garson', icon: Smartphone, hint: 'Masaları görür, sipariş alır. Ödeme alamaz.' },
  kitchen: { label: 'Mutfak', icon: ChefHat, hint: 'Yalnızca hazırlanacak siparişleri görür.' },
  till: { label: 'Kasa', icon: Monitor, hint: 'Ödeme alır ve şifreyle admin paneline girer.' },
} as const

export function DeviceAdmin() {
  const devices = useLive<Device[]>('/admin/devices', ['devices'])
  const now = useNow()
  const { run } = useAction()
  const [isAdding, setAdding] = useState(false)
  if (!devices.data) return <Loading error={devices.error} onRetry={() => void devices.reload()} />

  const remove = async (device: Device) => {
    const sure = await ask({ title: `${device.name} kaldırılsın mı?`, text: 'Cihaz hemen erişimini kaybeder. Yeniden kullanmak için QR kod okutulmalı.', action: 'Kaldır', danger: true })
    if (sure) void run(() => api.delete(`/admin/devices/${device.id}`))
  }
  return (
    <>
      <header className="page-head">
        <h1>Cihazlar</h1>
        <Button variant="primary" onClick={() => setAdding(true)}><Plus aria-hidden />Cihaz ekle</Button>
      </header>
      <section className="card">
        <ul className="rows">
          {devices.data.map((device) => {
            const role = ROLES[device.role]
            const seen = elapsed(device.lastSeenAt, now)
            return (
              <li key={device.id}>
                <role.icon className="row-icon" aria-hidden />
                <div className="row-text">
                  <strong>{device.name}</strong>
                  <small>{role.label}{device.isLocal ? ', bu bilgisayar' : `, son bağlantı ${seen === 'yeni' ? 'az önce' : `${seen} önce`}`}</small>
                </div>
                {!device.isLocal && <Button variant="quiet" size="icon" aria-label={`${device.name}: kaldır`} onClick={() => void remove(device)}><Trash2 aria-hidden /></Button>}
              </li>
            )
          })}
        </ul>
      </section>
      {isAdding && <AddDevice count={devices.data.length} onClose={() => setAdding(false)} />}
    </>
  )
}

function AddDevice({ count, onClose }: { count: number; onClose: () => void }) {
  const [role, setRole] = useState<Role>('waiter')
  const [addresses, setAddresses] = useState<string[] | null>(null)
  const [address, setAddress] = useState('')
  const [pairing, setPairing] = useState<Pairing | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)
  const initialCount = useRef(count)

  useEffect(() => {
    api.get<{ addresses: string[] }>('/admin/network').then(
      (network) => {
        setAddresses(network.addresses)
        setAddress(network.addresses[0] ?? '')
      },
      (problem) => setError(errorText(problem)),
    )
  }, [])

  useEffect(() => {
    if (!address) return
    let isCurrent = true
    let timer: ReturnType<typeof setTimeout> | undefined
    setPairing(null)
    api.post<Pairing>('/admin/devices/pairing', { role, address }).then(
      (result) => {
        if (!isCurrent) return
        setPairing(result)
        setError(null)
        // Kodun süresi dolunca ekrandaki QR kendiliğinden yenilenir.
        timer = setTimeout(() => setAttempt((old) => old + 1), Math.max(1000, result.expiresAt - serverNow() - 5000))
      },
      (problem) => isCurrent && setError(errorText(problem)),
    )
    return () => {
      isCurrent = false
      clearTimeout(timer)
    }
  }, [role, address, attempt])

  useEffect(() => {
    if (count <= initialCount.current) return
    toast('Cihaz eklendi')
    onClose()
  }, [count, onClose])

  return (
    <Modal title="Cihaz ekle" onClose={onClose}>
      <Segmented label="Cihaz türü" value={role} onChange={setRole}
        options={(['waiter', 'kitchen', 'till'] as const).map((value) => ({ value, label: ROLES[value].label }))} />
      <p className="modal-text">{ROLES[role].hint}</p>
      {error && <Notice tone="danger">{error}</Notice>}
      {addresses?.length === 0 && <Notice tone="warn">Bu bilgisayar bir ağa bağlı görünmüyor. Wi-Fi'ye veya modeme bağlanıp bu pencereyi yeniden açın.</Notice>}
      {address && (
        <div className="qr">
          {pairing ? <img src={pairing.qrImage} alt="Eşleştirme QR kodu" /> : <div className="qr-empty"><Loading /></div>}
          <p>Telefonu <strong>aynı Wi-Fi'ye</strong> bağlayın, kamerayla bu kodu okutun. Kod bir kez kullanılır.</p>
        </div>
      )}
      {addresses && addresses.length > 1 && (
        <Select label="Telefon açamıyorsa başka bir adres deneyin" value={address} onChange={(event) => setAddress(event.target.value)}>
          {addresses.map((item) => <option key={item} value={item}>{item}</option>)}
        </Select>
      )}
    </Modal>
  )
}
