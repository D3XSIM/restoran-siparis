import { Plus, Trash2 } from 'lucide-react'
import { newId } from '../api'
import { useApp } from '../context'
import { amountInput, parseDifference } from '../format'
import type { OptionGroup, Product } from '../types'
import { Button, Field, Segmented, Select } from '../ui'

type OptionForm = { key: string; name: string; price: string }
export type GroupForm = { key: string; name: string; isMultiple: boolean; options: OptionForm[] }

const emptyOption = (): OptionForm => ({ key: newId(), name: '', price: '' })

export const toForm = (groups: OptionGroup[]): GroupForm[] =>
  groups.map(({ name, isMultiple, options }) => ({
    key: newId(),
    name,
    isMultiple,
    options: options.map((option) => ({ key: newId(), name: option.name, price: option.price === 0 ? '' : amountInput(option.price) })),
  }))

/** Boş bırakılan satırları atlar. Fiyatlardan biri okunamıyorsa null döner. */
export function fromForm(groups: GroupForm[]): OptionGroup[] | null {
  const result = groups
    .map((group) => ({
      name: group.name,
      isMultiple: group.isMultiple,
      options: group.options
        .filter((option) => option.name.trim() !== '' || option.price.trim() !== '')
        .map((option) => ({ name: option.name, price: parseDifference(option.price) ?? NaN })),
    }))
    .filter((group) => group.name.trim() !== '' || group.options.length > 0)
  return result.some((group) => group.options.some((option) => Number.isNaN(option.price))) ? null : result
}

export function OptionsEditor({ groups, others, onChange }: { groups: GroupForm[]; others: Product[]; onChange: (groups: GroupForm[]) => void }) {
  const { currency } = useApp().appearance
  const edit = (key: string, part: Partial<GroupForm>) => onChange(groups.map((group) => (group.key === key ? { ...group, ...part } : group)))
  const editOption = (group: GroupForm, key: string, part: Partial<OptionForm>) =>
    edit(group.key, { options: group.options.map((option) => (option.key === key ? { ...option, ...part } : option)) })

  return (
    <>
      {groups.length === 0 && <p className="hint">Porsiyon, ekstra malzeme veya pişirme derecesi gibi seçimler. Ürüne dokununca garsona sorulur.</p>}
      {groups.length === 0 && others.length > 0 && (
        <Select label="Başka üründen kopyala" value="" onChange={(event) => onChange(toForm(others.find((product) => product.id === Number(event.target.value))?.optionGroups ?? []))}>
          <option value="">Ürün seçin</option>
          {others.map((product) => <option key={product.id} value={product.id}>{product.name}</option>)}
        </Select>
      )}
      {groups.map((group) => (
        <section key={group.key} className="option-group">
          <Field label="Grup adı" value={group.name} maxLength={40} placeholder="Porsiyon" onChange={(event) => edit(group.key, { name: event.target.value })} />
          <Segmented label="Kaç tane seçilebilir" value={group.isMultiple ? 'many' : 'one'}
            options={[{ value: 'one', label: 'Biri seçilir' }, { value: 'many', label: 'Birkaçı seçilebilir' }]}
            onChange={(value) => edit(group.key, { isMultiple: value === 'many' })} />
          {!group.isMultiple && <p className="hint">İlk sıradaki hazır seçili gelir.</p>}
          {group.options.map((option) => (
            <div key={option.key} className="field option-row">
              <input aria-label="Seçenek" placeholder="Seçenek" autoComplete="off" maxLength={40} value={option.name} onChange={(event) => editOption(group, option.key, { name: event.target.value })} />
              <input aria-label={`Fiyat farkı (${currency})`} placeholder={`Fark (${currency})`} autoComplete="off" maxLength={12} value={option.price} onChange={(event) => editOption(group, option.key, { price: event.target.value })} />
              <Button variant="quiet" size="icon" aria-label="Seçeneği sil" onClick={() => edit(group.key, { options: group.options.filter((item) => item !== option) })}><Trash2 aria-hidden /></Button>
            </div>
          ))}
          <footer className="actions">
            <Button variant="quiet" onClick={() => onChange(groups.filter((item) => item !== group))}>Grubu sil</Button>
            <Button onClick={() => edit(group.key, { options: [...group.options, emptyOption()] })}><Plus aria-hidden />Seçenek</Button>
          </footer>
        </section>
      ))}
      <Button onClick={() => onChange([...groups, { key: newId(), name: '', isMultiple: false, options: [emptyOption(), emptyOption()] }])}><Plus aria-hidden />Seçenek grubu</Button>
    </>
  )
}
