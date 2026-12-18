import { Download } from 'lucide-react'
import { useCallback, useEffect, useState } from 'react'
import { api, errorText } from '../api'
import { formatDateTime } from '../format'
import type { Backup } from '../types'
import { ask, Button, Loading, More, toast, useAction } from '../ui'

const LONG = 10 * 60_000

export function BackupAdmin() {
  const [backups, setBackups] = useState<Backup[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const { busy, run } = useAction()

  const load = useCallback(async () => {
    try {
      setBackups(await api.get<Backup[]>('/admin/backups'))
      setError(null)
    } catch (problem) {
      setError(errorText(problem))
    }
  }, [])
  useEffect(() => void load(), [load])
  if (!backups) return <Loading error={error} onRetry={() => void load()} />

  const last = Math.max(0, ...backups.map((backup) => backup.createdAt))
  const createAndDownload = () =>
    void run(async () => {
      const { name } = await api.post<{ name: string }>('/admin/backups', {}, LONG)
      const url = URL.createObjectURL(await api.blob(`/admin/backups/${name}`))
      Object.assign(document.createElement('a'), { href: url, download: name }).click()
      setTimeout(() => URL.revokeObjectURL(url), 60_000)
      await load()
      toast('Yedek alındı')
    })
  const restore = async (label: string, request: () => Promise<unknown>) => {
    const sure = await ask({
      title: 'Yedeğe dönülsün mü?',
      text: `Menü, masalar, siparişler ve görünüm şu yedekteki hâline döner: ${label}. Ondan sonra girilen her şey kaybolur. Şu anki durum önce yedeklenir. Admin şifresi ve cihazlar değişmez.`,
      action: 'Yedeğe dön',
      danger: true,
    })
    if (!sure) return
    void run(async () => {
      await request()
      await load()
      toast('Yedek geri yüklendi')
    })
  }
  const restoreFile = (file: File | undefined) => {
    if (!file) return
    const form = new FormData()
    form.append('file', file)
    void restore(file.name, () => api.post('/admin/restore', form, LONG))
  }

  return (
    <section className="card form-card">
      <h2>Yedek</h2>
      <p className="muted">
        Program her gün kendiliğinden yedek alır. {last > 0 && `Son yedek: ${formatDateTime(last)}. `}
        Bilgisayar bozulursa diye ara sıra indirip USB belleğe koyun.
      </p>
      <div><Button variant="primary" busy={busy} onClick={createAndDownload}>{!busy && <Download aria-hidden />}Yedeği indir</Button></div>
      <More title="Eski bir yedeğe dön">
        <ul className="rows plain-rows">
          {backups.map((backup) => (
            <li key={backup.name}>
              <span className="row-text">{formatDateTime(backup.createdAt)}</span>
              <Button disabled={busy} onClick={() => void restore(formatDateTime(backup.createdAt), () => api.post(`/admin/restore/${backup.name}`, {}, LONG))}>Geri yükle</Button>
            </li>
          ))}
          <li>
            <span className="row-text">USB bellekteki yedek dosyası</span>
            <label className="button plain size-normal file-button" aria-busy={busy}>
              Dosya seç
              <input type="file" accept=".zip" className="sr-only" disabled={busy} onChange={(event) => { restoreFile(event.target.files?.[0]); event.target.value = '' }} />
            </label>
          </li>
        </ul>
      </More>
    </section>
  )
}
