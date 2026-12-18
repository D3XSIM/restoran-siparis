import { createContext, useContext } from 'react'
import { formatAmount } from './format'
import type { Appearance, Role } from './types'

export type AppState = {
  appearance: Appearance
  role: Role
  deviceName: string
  /** Admin panelindeki canlı önizleme; null verilince kayıtlı görünüme dönülür. */
  setPreview: (draft: Appearance | null) => void
}

export const AppContext = createContext<AppState | null>(null)

export function useApp(): AppState {
  const state = useContext(AppContext)
  if (!state) throw new Error('useApp yalnızca uygulamanın içinde kullanılabilir.')
  return state
}

export function useMoney(): (kurus: number) => string {
  const { currency } = useApp().appearance
  return (kurus) => `${currency}${formatAmount(kurus)}`
}
