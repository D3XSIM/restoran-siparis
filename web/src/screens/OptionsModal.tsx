import { useState } from 'react'
import { useMoney } from '../context'
import { unitPrice } from '../draft'
import type { ChosenOption, Product } from '../types'
import { Button, Modal, onSubmit } from '../ui'

/** Tek seçimli gruplarda ilk seçenek hazır seçili gelir. */
const defaults = (product: Product): ChosenOption[] =>
  product.optionGroups.flatMap(({ name, isMultiple, options }) => (isMultiple ? [] : options.slice(0, 1).map((option) => ({ group: name, name: option.name }))))

export function OptionsModal({ product, onClose, onAdd }: { product: Product; onClose: () => void; onAdd: (options: ChosenOption[]) => void }) {
  const money = useMoney()
  const [chosen, setChosen] = useState(() => defaults(product))
  const isChosen = (group: string, name: string) => chosen.some((option) => option.group === group && option.name === name)
  // Seçim sırası ne olursa olsun menü sırasıyla gönderilir; aynı seçimler hesapta tek satırda toplanır.
  const inOrder = product.optionGroups.flatMap((group) =>
    group.options.filter((option) => isChosen(group.name, option.name)).map((option) => ({ group: group.name, name: option.name })))

  return (
    <Modal title={product.name} onClose={onClose}>
      <form onSubmit={onSubmit(() => onAdd(inOrder))}>
        {product.optionGroups.map((group) => (
          <fieldset key={group.name} className="options">
            <legend>{group.name}</legend>
            {group.options.map(({ name, price }) => (
              <label key={name}>
                <input type={group.isMultiple ? 'checkbox' : 'radio'} name={group.name} checked={isChosen(group.name, name)}
                  onChange={(event) => setChosen((old) => [
                    ...old.filter((option) => option.group !== group.name || (group.isMultiple && option.name !== name)),
                    ...(event.target.checked ? [{ group: group.name, name }] : []),
                  ])} />
                <span>{name}</span>
                {price !== 0 && <span className="price">{price > 0 ? '+' : '−'}{money(Math.abs(price))}</span>}
              </label>
            ))}
          </fieldset>
        ))}
        <footer className="actions even">
          <Button type="submit" variant="primary" size="large">Ekle <span className="button-amount">{money(unitPrice(product, inOrder))}</span></Button>
        </footer>
      </form>
    </Modal>
  )
}
