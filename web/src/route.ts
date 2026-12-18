import { useSyncExternalStore } from 'react'

const subscribe = (listener: () => void) => {
  addEventListener('hashchange', listener)
  return () => removeEventListener('hashchange', listener)
}

/** Adres: #/masalar, #/masa/5, #/paket/yeni, #/paket/12, #/mutfak, #/admin/menu. Müşterinin QR menüsü #/menu. Telefonun geri tuşu böylece çalışır. */
export const useRoute = () => useSyncExternalStore(subscribe, () => location.hash).replace(/^#\//, '').split('/')

export const navigate = (path: string) => {
  location.hash = `#/${path}`
}

/** Geri tuşu bırakılan sayfaya dönmez. */
export const redirect = (path: string) => location.replace(`#/${path}`)
