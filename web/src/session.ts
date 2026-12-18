import { createStore } from './store'

const TOKEN_KEY = 'device-token'

export const deviceToken = createStore<string | null>(localStorage.getItem(TOKEN_KEY))
/** Admin oturumu bilerek yalnızca bellekte durur: sayfa yenilenince şifre yeniden istenir. */
export const adminToken = createStore<string | null>(null)

export function setDeviceToken(token: string | null) {
  if (token) localStorage.setItem(TOKEN_KEY, token)
  else localStorage.removeItem(TOKEN_KEY)
  deviceToken.set(token)
}

/** Adresteki tek seferlik bilgileri okur ve geçmişte kalmasın diye adresten siler. */
export function readLaunchHash(): string | null {
  const params = new URLSearchParams(location.hash.slice(1))
  const token = params.get('token')
  const pairingCode = params.get('pair')
  if (token || pairingCode) history.replaceState(null, '', location.pathname)
  if (token) setDeviceToken(token)
  return pairingCode
}
