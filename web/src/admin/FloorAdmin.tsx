import { Plus } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api'
import { useLive } from '../live'
import type { Section, Table } from '../types'
import { ask, Button, Field, Loading, Modal, onSubmit, Select, useAction } from '../ui'

type Editing = { kind: 'section'; section: Section | null } | { kind: 'tables'; section: Section } | { kind: 'table'; table: Table; section: Section }

export function FloorAdmin() {
  const floor = useLive<Section[]>('/tables', ['tables'])
  const [editing, setEditing] = useState<Editing | null>(null)
  if (!floor.data) return <Loading error={floor.error} onRetry={() => void floor.reload()} />

  // Tek bölümlü işletmede bölüm adı hiçbir yerde görünmez; burada da gösterilmez.
  const only = floor.data.length === 1 ? floor.data[0] : undefined
  const close = () => setEditing(null)
  return (
    <>
      <header className="page-head">
        <h1>Masalar</h1>
        <Button onClick={() => setEditing({ kind: 'section', section: null })}><Plus aria-hidden />Bölüm ekle</Button>
        {only && <Button variant="primary" onClick={() => setEditing({ kind: 'tables', section: only })}><Plus aria-hidden />Masa ekle</Button>}
      </header>
      {floor.data.map((section) => (
        <section key={section.id} className="card">
          {!only && <header className="card-head">
            <h2>{section.name}</h2>
            <Button variant="quiet" onClick={() => setEditing({ kind: 'section', section })}>Düzenle</Button>
            <Button onClick={() => setEditing({ kind: 'tables', section })}><Plus aria-hidden />Masa ekle</Button>
          </header>}
          <div className="chips wrap padded">
            {section.tables.map((table) => (
              <button key={table.id} type="button" onClick={() => setEditing({ kind: 'table', table, section })}>{table.name}</button>
            ))}
            {section.tables.length === 0 && <p className="muted">Bu bölümde masa yok.</p>}
          </div>
        </section>
      ))}
      {editing?.kind === 'section' && <SectionForm section={editing.section} onClose={close} />}
      {editing?.kind === 'tables' && <AddTables section={editing.section} onClose={close} />}
      {editing?.kind === 'table' && <TableForm table={editing.table} section={editing.section} sections={floor.data} onClose={close} />}
    </>
  )
}

function SectionForm({ section, onClose }: { section: Section | null; onClose: () => void }) {
  const [name, setName] = useState(section?.name ?? '')
  const { busy, run } = useAction()
  const save = async () => {
    if (await run(() => (section ? api.put(`/admin/sections/${section.id}`, { name }) : api.post('/admin/sections', { name })))) onClose()
  }
  const remove = async () => {
    if (!section) return
    const sure = await ask({ title: `${section.name} silinsin mi?`, text: 'Bölümde masa varsa önce masaları silmeniz gerekir.', action: 'Sil', danger: true })
    if (sure && (await run(() => api.delete(`/admin/sections/${section.id}`)))) onClose()
  }
  return (
    <Modal title={section ? section.name : 'Yeni bölüm'} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Field label="Bölüm adı" placeholder="Örn. Bahçe" value={name} maxLength={40} required autoFocus onChange={(event) => setName(event.target.value)} />
        <footer className="actions">{section && <Button variant="danger" disabled={busy} onClick={() => void remove()}>Sil</Button>}<Button type="submit" variant="primary" busy={busy}>Kaydet</Button></footer>
      </form>
    </Modal>
  )
}

function AddTables({ section, onClose }: { section: Section; onClose: () => void }) {
  const [count, setCount] = useState('1')
  const { busy, run } = useAction()
  const save = async () => {
    if (await run(() => api.post('/admin/tables', { sectionId: section.id, count: Number(count) }))) onClose()
  }
  return (
    <Modal title={`${section.name}: masa ekle`} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Field label="Kaç masa eklensin?" type="number" min={1} max={100} value={count} required autoFocus hint="Sıradaki boş numaralar verilir, adlarını sonra değiştirebilirsiniz."
          onChange={(event) => setCount(event.target.value)} />
        <footer className="actions"><Button type="submit" variant="primary" busy={busy}>Ekle</Button></footer>
      </form>
    </Modal>
  )
}

function TableForm({ table, section, sections, onClose }: { table: Table; section: Section; sections: Section[]; onClose: () => void }) {
  const [name, setName] = useState(table.name)
  const [sectionId, setSectionId] = useState(section.id)
  const { busy, run } = useAction()
  const save = async () => {
    if (await run(() => api.put(`/admin/tables/${table.id}`, { name, sectionId }))) onClose()
  }
  const remove = async () => {
    const sure = await ask({ title: `${table.name} silinsin mi?`, text: 'Eski hesaplardaki kayıtları korunur.', action: 'Sil', danger: true })
    if (sure && (await run(() => api.delete(`/admin/tables/${table.id}`)))) onClose()
  }
  return (
    <Modal title={table.name} onClose={onClose}>
      <form onSubmit={onSubmit(() => void save())}>
        <Field label="Masa adı" value={name} maxLength={30} required autoFocus onChange={(event) => setName(event.target.value)} />
        {sections.length > 1 && <Select label="Bölüm" value={sectionId} onChange={(event) => setSectionId(Number(event.target.value))}>
          {sections.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
        </Select>}
        <footer className="actions"><Button variant="danger" disabled={busy} onClick={() => void remove()}>Sil</Button><Button type="submit" variant="primary" busy={busy}>Kaydet</Button></footer>
      </form>
    </Modal>
  )
}
