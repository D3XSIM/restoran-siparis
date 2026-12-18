import { useState } from 'react'
import { api } from '../api'
import type { Product } from '../types'
import { Button, Field, Modal, onSubmit, Segmented, toast, useAction } from '../ui'

const LABELS = { add: 'Gelen adet', remove: 'Eksilen adet', set: 'Sayılan adet' } as const

export function StockForm({ product, onClose }: { product: Product; onClose: () => void }) {
  const [kind, setKind] = useState<keyof typeof LABELS>('add')
  const [value, setValue] = useState('')
  const { busy, run } = useAction()
  const save = async () => {
    const amount = Number(value)
    const body = kind === 'set' ? { setTo: amount } : { change: kind === 'add' ? amount : -amount }
    if (!(await run(() => api.post(`/admin/products/${product.id}/stock`, body)))) return
    toast('Stok güncellendi')
    onClose()
  }
  return (
    <Modal title={`${product.name}: ${product.stock} adet`} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Segmented label="Stok işlemi" value={kind} onChange={setKind}
          options={[{ value: 'add', label: 'Mal geldi' }, { value: 'remove', label: 'Fire' }, { value: 'set', label: 'Sayım' }]} />
        <Field label={LABELS[kind]} type="number" min={kind === 'set' ? 0 : 1} step={1} value={value} required autoFocus onChange={(event) => setValue(event.target.value)} />
        <footer className="actions"><Button type="submit" variant="primary" busy={busy}>Kaydet</Button></footer>
      </form>
    </Modal>
  )
}
