import { Download } from 'lucide-react'
import { useCallback, useEffect, useState } from 'react'
import { api, download, errorText } from '../api'
import { formatDateTime } from '../format'
import type { Backup, ExternalBackup } from '../types'
import { ask, Button, Loading, More, Notice, Select, toast, useAction } from '../ui'

const LONG = 10 * 60_000

export function BackupAdmin() {
  const [backups, setBackups] = useState<Backup[] | null>(null)
  const [external, setExternal] = useState<ExternalBackup | null>(null)
  const [error, setError] = useState<string | null>(null)
  const { busy, run } = useAction()

  const load = useCallback(async () => {
    try {
      setExternal(await api.get<ExternalBackup>('/admin/backups/external'))
      setBackups(await api.get<Backup[]>('/admin/backups'))
      setError(null)
    } catch (problem) {
      setError(errorText(problem))
    }
  }, [])
  useEffect(() => void load(), [load])
  if (!backups || !external) return <Loading error={error} onRetry={() => void load()} />

  const last = Math.max(0, ...backups.map((backup) => backup.createdAt))
  const createAndDownload = () =>
    void run(async () => {
      const { name } = await api.post<{ name: string }>('/admin/backups', {}, LONG)
      download(await api.blob(`/admin/backups/${name}`), name)
      await load()
      toast('Yedek alındı')
    })
  const selectDrive = (root: string) =>
    void run(async () => {
      setExternal(await api.put<ExternalBackup>('/admin/backups/external', { root }, LONG))
      toast(root ? 'Yedek belleğe kopyalandı' : 'Belleğe kopyalama kapatıldı')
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
        Bilgisayar bozulursa diye bir USB bellek takılı bırakın veya ara sıra yedeği indirin.
      </p>
      <Select label="USB belleğe kendiliğinden kopyala" value={external.current ?? (external.isOn ? 'missing' : '')} disabled={busy} onChange={(event) => selectDrive(event.target.value)}>
        <option value="">Kapalı</option>
        {external.isOn && !external.current && <option value="missing" disabled>Bellek takılı değil</option>}
        {external.drives.map((drive) => <option key={drive.root} value={drive.root}>{drive.name}</option>)}
      </Select>
      {external.current && external.copiedAt && <p className="muted">Saatte bir yenilenir. Son kopya: {formatDateTime(external.copiedAt)}</p>}
      {external.isOn && !external.current && <Notice tone="warn">Yedek belleği takılı değil. {external.copiedAt && `Son kopya: ${formatDateTime(external.copiedAt)}.`}</Notice>}
      {!external.current && <div className="inline-note"><span className="muted">Belleği takın, sonra listeyi yenileyin.</span><Button variant="quiet" disabled={busy} onClick={() => void run(load)}>Yenile</Button></div>}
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
