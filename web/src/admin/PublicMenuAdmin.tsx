import { Download } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, download, errorText } from '../api'
import { useApp } from '../context'
import { loadImage } from '../theme'
import type { Appearance } from '../types'
import { Button, Loading, Modal, Notice, Switch, useAction } from '../ui'
import { NetworkAddress, useNetworkAddress } from './NetworkAddress'

export function PublicMenuAdmin({ onClose }: { onClose: () => void }) {
  const { appearance } = useApp()
  const network = useNetworkAddress()
  const [isOn, setOn] = useState<boolean | null>(null)
  const [qr, setQr] = useState<{ url: string; qrImage: string } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const { busy, run } = useAction()

  useEffect(() => {
    api.get<{ isOn: boolean }>('/admin/public-menu').then((state) => setOn(state.isOn), (problem) => setError(errorText(problem)))
  }, [])
  useEffect(() => {
    if (!network.address) return
    let isCurrent = true
    api.get<{ url: string; qrImage: string }>(`/admin/public-menu/qr?address=${network.address}`).then(
      (result) => isCurrent && setQr(result),
      (problem) => isCurrent && setError(errorText(problem)),
    )
    return () => {
      isCurrent = false
    }
  }, [network.address])

  const toggle = (next: boolean) =>
    void run(async () => {
      await api.put('/admin/public-menu', { isOn: next })
      setOn(next)
    })

  return (
    <Modal title="QR menü" onClose={onClose}>
      {error && <Notice tone="danger">{error}</Notice>}
      {isOn === null
        ? !error && <Loading />
        : <Switch label="Müşteriler menüyü telefonundan görsün" hint="Yalnızca bakabilirler, sipariş veremezler." checked={isOn} onChange={toggle} />}
      {isOn && (
        <>
          {qr && (
            <div className="qr">
              <img src={qr.qrImage} alt="Menü QR kodu" />
              <p>Kodu yazdırıp masalara koyun. Müşterinin telefonu <strong>bu bilgisayarla aynı ağda</strong> olmalı, mobil internetle açılmaz.</p>
              <Button variant="primary" busy={busy} onClick={() => void run(async () => download(await drawCard(appearance, qr.qrImage), 'qr-menu.png'))}>
                {!busy && <Download aria-hidden />}Yazdırmak için indir
              </Button>
            </div>
          )}
          <NetworkAddress {...network} />
          <p className="hint">Bilgisayarın ağ adresi değişirse basılı kodlar çalışmaz. Modemden bu bilgisayara sabit IP verin.</p>
        </>
      )}
    </Modal>
  )
}

/** Masaya konacak kart: logo, işletme adı, kod ve ne işe yaradığı. */
async function drawCard({ name, logo }: Appearance, qrImage: string): Promise<Blob> {
  const image = await loadImage(qrImage)
  const mark = logo ? await loadImage(`/media/${logo}`).catch(() => null) : null
  const top = mark ? 200 : 0
  const canvas = document.createElement('canvas')
  canvas.width = 1000
  canvas.height = 1300 + top
  const context = canvas.getContext('2d')!
  context.fillStyle = '#fff'
  context.fillRect(0, 0, canvas.width, canvas.height)
  if (mark) {
    const scale = Math.min(700 / mark.naturalWidth, 190 / mark.naturalHeight)
    const [width, height] = [mark.naturalWidth * scale, mark.naturalHeight * scale]
    context.drawImage(mark, (canvas.width - width) / 2, 50 + (190 - height) / 2, width, height)
  }
  context.imageSmoothingEnabled = false
  context.drawImage(image, 50, top + 200, 900, 900)
  context.fillStyle = '#000'
  context.textAlign = 'center'
  context.font = "700 76px 'Hanken Grotesk Variable', sans-serif"
  context.fillText(name, 500, top + 160, 900)
  context.font = "600 52px 'Hanken Grotesk Variable', sans-serif"
  context.fillText('Menü için kodu okutun', 500, top + 1190, 900)
  return new Promise((resolve, reject) => canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('Görsel hazırlanamadı.')))))
}
