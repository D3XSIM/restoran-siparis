import { useState } from 'react'
import { api } from '../api'
import { adminToken } from '../session'
import { Button, Field, Modal, onSubmit, toast, useAction } from '../ui'

export function SecurityAdmin() {
  const [isChanging, setChanging] = useState(false)
  return (
    <section className="card form-card">
      <h2>Admin şifresi</h2>
      <div><Button onClick={() => setChanging(true)}>Şifreyi değiştir</Button></div>
      {isChanging && <PasswordForm onClose={() => setChanging(false)} />}
    </section>
  )
}

function PasswordForm({ onClose }: { onClose: () => void }) {
  const [form, setForm] = useState({ currentPassword: '', newPassword: '', repeat: '' })
  const { busy, run } = useAction()
  const change = (part: Partial<typeof form>) => setForm((old) => ({ ...old, ...part }))

  const save = () => {
    if (form.newPassword !== form.repeat) return toast('Yeni şifreler aynı değil.', 'danger')
    void run(async () => {
      const { token } = await api.post<{ token: string }>('/admin/password', form)
      adminToken.set(token)
      toast('Şifre değişti')
      onClose()
    })
  }
  return (
    <Modal title="Şifreyi değiştir" onClose={onClose}>
      <form onSubmit={onSubmit(save)}>
        <Field label="Mevcut şifre" type="password" autoComplete="current-password" value={form.currentPassword} required onChange={(event) => change({ currentPassword: event.target.value })} />
        <Field label="Yeni şifre" type="password" autoComplete="new-password" minLength={6} value={form.newPassword} required hint="En az 6 karakter" onChange={(event) => change({ newPassword: event.target.value })} />
        <Field label="Yeni şifre (tekrar)" type="password" autoComplete="new-password" value={form.repeat} required onChange={(event) => change({ repeat: event.target.value })} />
        <footer className="actions"><Button type="submit" variant="primary" busy={busy}>Kaydet</Button></footer>
      </form>
    </Modal>
  )
}
