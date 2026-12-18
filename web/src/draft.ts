import { useEffect, useState } from 'react'
import { api, ApiError, newId } from './api'
import type { Category, ChosenOption, Customer, Order, Product } from './types'

/** options eski sürümden kalan taslaklarda bulunmaz. */
export type DraftLine = { key: string; productId: number; quantity: number; note: string; options?: ChosenOption[] }
type Draft = {
  lines: DraftLine[]
  /**
   * Gönderim başladığında verilen kimlik. Yanıt alınamazsa sipariş kasaya ulaşmış olabilir; bu yüzden taslak
   * kilitlenir ve aynı kimlikle yeniden denenir. Sunucu aynı kimliği ikinci kez işlemez.
   */
  submissionId: string | null
  /** Yalnızca henüz açılmamış paket siparişinde bulunur. */
  customer?: Customer
}

const EMPTY: Draft = { lines: [], submissionId: null }
const storageKey = (name: string) => `draft-${name}`

function read(name: string): Draft {
  try {
    const saved = JSON.parse(localStorage.getItem(storageKey(name)) ?? 'null') as Draft | null
    return saved && Array.isArray(saved.lines) ? saved : EMPTY
  } catch {
    return EMPTY
  }
}

/** Bu cihazda gönderilmeyi bekleyen ürün var mı? */
export const hasDraft = (name: string) => read(name).lines.length > 0

/**
 * Henüz gönderilmemiş ürünler. Sayfa kapansa da telefonda saklanır.
 * @param name Saklama adı: masa numarası veya paket siparişi.
 * @param path Ürünlerin gönderileceği adres.
 */
export function useDraft(name: string, path: string) {
  const [draft, setDraft] = useState(() => read(name))
  useEffect(() => {
    if (draft.lines.length > 0) localStorage.setItem(storageKey(name), JSON.stringify(draft))
    else localStorage.removeItem(storageKey(name))
  }, [draft, name])

  const isLocked = draft.submissionId !== null
  const edit = (change: (lines: DraftLine[]) => DraftLine[]) =>
    setDraft((old) => (old.submissionId ? old : { ...old, lines: change(old.lines) }))

  return {
    lines: draft.lines,
    isLocked,
    customer: draft.customer,
    setCustomer: (customer: Customer) => setDraft((old) => (old.submissionId ? old : { ...old, customer })),
    add: (product: Product, options: ChosenOption[] = []) =>
      edit((lines) => {
        const same = lines.find((line) => line.productId === product.id && line.note === '' && JSON.stringify(line.options ?? []) === JSON.stringify(options))
        return same
          ? lines.map((line) => (line === same ? { ...line, quantity: Math.min(99, line.quantity + 1) } : line))
          : [...lines, { key: newId(), productId: product.id, quantity: 1, note: '', options }]
      }),
    setQuantity: (key: string, quantity: number) =>
      edit((lines) => (quantity < 1 ? lines.filter((line) => line.key !== key) : lines.map((line) => (line.key === key ? { ...line, quantity } : line)))),
    setNote: (key: string, note: string) => edit((lines) => lines.map((line) => (line.key === key ? { ...line, note } : line))),
    clear: () => edit(() => []),
    send: async (): Promise<Order> => {
      const submission = { ...draft, submissionId: draft.submissionId ?? newId() }
      setDraft(submission)
      try {
        const order = await api.post<Order>(path, {
          submissionId: submission.submissionId,
          items: submission.lines.map(({ productId, quantity, note, options }) => ({ productId, quantity, note, options })),
          customer: submission.customer,
        })
        setDraft({ ...EMPTY, customer: submission.customer })
        return order
      } catch (error) {
        // Sunucu açıkça reddettiyse sipariş kesinlikle işlenmedi; garson düzeltip yeniden gönderebilir.
        if (error instanceof ApiError && !error.isUncertain) setDraft({ ...submission, submissionId: null })
        throw error
      }
    },
  }
}

export const findProduct = (menu: Category[], id: number) =>
  menu.flatMap((category) => category.products).find((product) => product.id === id)

export const unitPrice = (product: Product, options: ChosenOption[] = []) =>
  product.price + product.optionGroups.reduce((sum, group) => sum + group.options
    .filter((option) => options.some((chosen) => chosen.group === group.name && chosen.name === option.name))
    .reduce((groupSum, option) => groupSum + option.price, 0), 0)

export const draftSum = (menu: Category[], lines: DraftLine[]) =>
  lines.reduce((sum, line) => {
    const product = findProduct(menu, line.productId)
    return product ? sum + unitPrice(product, line.options) * line.quantity : sum
  }, 0)

export const quantityInDraft = (lines: DraftLine[], productId: number) =>
  lines.filter((line) => line.productId === productId).reduce((sum, line) => sum + line.quantity, 0)
