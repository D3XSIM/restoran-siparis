import { ChevronDown, CircleAlert, CircleCheck, LoaderCircle, Minus, Plus, X } from 'lucide-react'
import { useEffect, useId, useRef, useState, type ButtonHTMLAttributes, type FormEvent, type InputHTMLAttributes, type ReactNode } from 'react'
import { errorText } from './api'
import { createStore } from './store'

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'primary' | 'plain' | 'quiet' | 'danger'
  size?: 'normal' | 'large' | 'icon'
  busy?: boolean
}

export function Button({ variant = 'plain', size = 'normal', busy = false, className = '', children, disabled, type = 'button', ...rest }: ButtonProps) {
  return (
    <button type={type} className={`button ${variant} size-${size} ${className}`} disabled={disabled || busy} aria-busy={busy} {...rest}>
      {busy && <LoaderCircle className="spin" aria-hidden />}
      {children}
    </button>
  )
}

type FieldProps = InputHTMLAttributes<HTMLInputElement> & { label: string; hint?: ReactNode }

export function Field({ label, hint, className = '', ...input }: FieldProps) {
  const id = useId()
  return (
    <div className={`field ${className}`}>
      <label htmlFor={id}>{label}</label>
      <input id={id} aria-describedby={hint ? `${id}-hint` : undefined} autoComplete="off" {...input} />
      {hint && <p id={`${id}-hint`} className="hint">{hint}</p>}
    </div>
  )
}

export function Select({ label, children, ...select }: React.SelectHTMLAttributes<HTMLSelectElement> & { label: string }) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <select id={id} {...select}>{children}</select>
    </div>
  )
}

export function Switch({ label, hint, checked, onChange }: { label: string; hint?: string; checked: boolean; onChange: (checked: boolean) => void }) {
  return (
    <label className="switch">
      <span>
        {label}
        {hint && <small>{hint}</small>}
      </span>
      <input type="checkbox" role="switch" checked={checked} onChange={(event) => onChange(event.target.checked)} />
    </label>
  )
}

export function Segmented<T extends string>({ label, value, options, onChange }: {
  label: string
  value: T
  options: { value: T; label: string }[]
  onChange: (value: T) => void
}) {
  const name = useId()
  return (
    <fieldset className="segmented">
      <legend className="sr-only">{label}</legend>
      {options.map((option) => (
        <label key={option.value}>
          <input type="radio" name={name} checked={option.value === value} onChange={() => onChange(option.value)} />
          <span>{option.label}</span>
        </label>
      ))}
    </fieldset>
  )
}

export function Stepper({ label, value, min = 1, max = 99, onChange }: {
  label: string
  value: number
  min?: number
  max?: number
  onChange: (value: number) => void
}) {
  return (
    <div className="stepper" role="group" aria-label={label}>
      <button type="button" aria-label="Azalt" disabled={value <= min} onClick={() => onChange(value - 1)}><Minus aria-hidden /></button>
      <output aria-live="polite">{value}</output>
      <button type="button" aria-label="Artır" disabled={value >= max} onClick={() => onChange(value + 1)}><Plus aria-hidden /></button>
    </div>
  )
}

export function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    // Tarayıcı odağı kapatma düğmesine verir; formda hemen yazılabilsin.
    element?.querySelector<HTMLInputElement>('form input:not([type=file], [type=checkbox], [type=radio])')?.focus()
    return () => element?.close()
  }, [])
  return (
    <dialog
      ref={dialog}
      className="modal"
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault()
        onClose()
      }}
      onMouseDown={(event) => event.target === dialog.current && onClose()}
    >
      <div className="modal-body">
        <header>
          <h2 id={titleId}>{title}</h2>
          <Button variant="quiet" size="icon" aria-label="Kapat" onClick={onClose}><X aria-hidden /></Button>
        </header>
        {children}
      </div>
    </dialog>
  )
}

export function Notice({ tone = 'info', children }: { tone?: 'info' | 'warn' | 'danger' | 'ok'; children: ReactNode }) {
  return <div className={`notice ${tone}`} role={tone === 'danger' ? 'alert' : undefined}>{children}</div>
}

export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="empty">
      <h2>{title}</h2>
      {children}
    </div>
  )
}

export function Loading({ error, onRetry }: { error?: string | null; onRetry?: () => void }) {
  if (!error) return <div className="loading" role="status"><LoaderCircle className="spin" aria-hidden /><span className="sr-only">Yükleniyor</span></div>
  return (
    <Empty title="Veri alınamadı">
      <p>{error}</p>
      {onRetry && <Button variant="primary" onClick={onRetry}>Tekrar dene</Button>}
    </Empty>
  )
}

/** Seyrek kullanılan ayarları kapalı tutar. İçindeki bir alan hatalıysa kendiliğinden açılır. */
export function More({ title, children }: { title: string; children: ReactNode }) {
  return (
    <details className="more" onInvalidCapture={(event) => { event.currentTarget.open = true }}>
      <summary>{title}<ChevronDown aria-hidden /></summary>
      <div>{children}</div>
    </details>
  )
}

/* ---- Bildirimler ---- */

type Toast = { id: number; text: string; tone: 'ok' | 'danger' }
const toasts = createStore<Toast[]>([])
let nextToast = 1

export function toast(text: string, tone: Toast['tone'] = 'ok') {
  const id = nextToast++
  toasts.set([...toasts.get().slice(-2), { id, text, tone }])
  setTimeout(() => toasts.set(toasts.get().filter((item) => item.id !== id)), tone === 'ok' ? 2500 : 6000)
}

export const toastError = (error: unknown) => toast(errorText(error), 'danger')

export function Toasts() {
  const items = toasts.use()
  const layer = useRef<HTMLDivElement>(null)
  // Açık bir pencerenin (dialog) altında kalmaması için her bildirimde en üst katmana alınır.
  useEffect(() => {
    const element = layer.current
    if (!element?.showPopover) return
    if (element.matches(':popover-open')) element.hidePopover()
    if (items.length > 0) element.showPopover()
  }, [items])
  return (
    <div ref={layer} popover="manual" className="toasts" aria-live="polite">
      {items.map((item) => (
        <div key={item.id} className={`toast ${item.tone}`}>
          {item.tone === 'ok' ? <CircleCheck aria-hidden /> : <CircleAlert aria-hidden />}
          {item.text}
        </div>
      ))}
    </div>
  )
}

/* ---- Onay penceresi ---- */

type Question = { title: string; text: string; action: string; danger?: boolean; resolve: (yes: boolean) => void }
const question = createStore<Question | null>(null)

export const ask = (options: Omit<Question, 'resolve'>) =>
  new Promise<boolean>((resolve) => question.set({ ...options, resolve }))

export function Confirmation() {
  const current = question.use()
  if (!current) return null
  const answer = (yes: boolean) => {
    question.set(null)
    current.resolve(yes)
  }
  return (
    <Modal title={current.title} onClose={() => answer(false)}>
      <p className="modal-text">{current.text}</p>
      <footer className="actions">
        <Button onClick={() => answer(false)}>Vazgeç</Button>
        <Button variant={current.danger ? 'danger' : 'primary'} autoFocus onClick={() => answer(true)}>{current.action}</Button>
      </footer>
    </Modal>
  )
}

/** Düğmeye çift basmayı engeller ve hatayı bildirim olarak gösterir. Başarılıysa true döner. */
export function useAction() {
  const [busy, setBusy] = useState(false)
  const running = useRef(false)
  const run = async (work: () => Promise<unknown>): Promise<boolean> => {
    if (running.current) return false
    running.current = true
    setBusy(true)
    try {
      await work()
      return true
    } catch (error) {
      toastError(error)
      return false
    } finally {
      running.current = false
      setBusy(false)
    }
  }
  return { busy, run }
}

export const onSubmit = (action: () => void) => (event: FormEvent) => {
  event.preventDefault()
  action()
}
