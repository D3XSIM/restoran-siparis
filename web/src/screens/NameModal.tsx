import { useState } from 'react'
import { api } from '../api'
import { Button, Field, Modal, onSubmit, toast, useAction } from '../ui'

/** Telefonu başka bir garson devralınca adını yazar; önceki siparişler eski adla kalır. */
export function NameModal({ name, onClose }: { name: string; onClose: () => void }) {
  const [value, setValue] = useState(name)
  const { busy, run } = useAction()
  const save = () =>
    void run(async () => {
      await api.put('/me', { name: value })
      toast('Ad değişti')
      onClose()
    })
  return (
    <Modal title="Garson adı" onClose={onClose}>
      <form onSubmit={onSubmit(save)}>
        <Field label="Adınız" value={value} maxLength={40} required hint="Bundan sonraki siparişler bu adla yazılır." onChange={(event) => setValue(event.target.value)} />
        <footer className="actions"><Button type="submit" variant="primary" busy={busy}>Kaydet</Button></footer>
      </form>
    </Modal>
  )
}
