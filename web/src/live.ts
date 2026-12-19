import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { useCallback, useEffect, useRef, useState } from 'react'
import { api, ApiError, errorText } from './api'
import { createStore } from './store'
import { deviceToken } from './session'

export type Topic = 'tables' | 'kitchen' | 'menu' | 'appearance' | 'devices' | 'printing'

export const isConnected = createStore(false)
const listeners = new Set<(topics: Topic[] | 'all') => void>()
const notify = (topics: Topic[] | 'all') => listeners.forEach((listener) => listener(topics))

const retryDelay = (attempt: number) => Math.min(1000 * 2 ** attempt, 10_000)

/** Cihaz eşleşmiş olduğu sürece canlı bağlantıyı açık tutar. */
export function startLive(): () => void {
  const hub = new HubConnectionBuilder()
    .withUrl('/hub', { accessTokenFactory: () => deviceToken.get() ?? '' })
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (context) => retryDelay(context.previousRetryCount) })
    .configureLogging(LogLevel.None)
    .build()
  let stopped = false
  let timer: ReturnType<typeof setTimeout> | undefined

  // Bağlantı yokken kaçan değişiklikler için her bağlanışta tüm veri tazelenir.
  const connected = () => {
    isConnected.set(true)
    notify('all')
  }
  const connect = async (attempt: number) => {
    try {
      await hub.start()
      if (stopped) await hub.stop()
      else connected()
    } catch {
      if (!stopped) timer = setTimeout(() => void connect(attempt + 1), retryDelay(attempt))
    }
  }

  hub.on('changed', (topics: Topic[]) => notify(topics))
  hub.onreconnecting(() => isConnected.set(false))
  hub.onreconnected(connected)
  hub.onclose(() => {
    isConnected.set(false)
    if (!stopped) void connect(0)
  })

  // Telefon cebe girip çıkınca tarayıcı bağlantıyı uyutmuş olabilir.
  const wake = () => {
    if (document.visibilityState === 'visible' && hub.state === HubConnectionState.Connected) notify('all')
  }
  document.addEventListener('visibilitychange', wake)
  void connect(0)

  return () => {
    stopped = true
    clearTimeout(timer)
    document.removeEventListener('visibilitychange', wake)
    isConnected.set(false)
    void hub.stop()
  }
}

export function useTopics(topics: Topic[], onChange: () => void) {
  const callback = useRef(onChange)
  useEffect(() => {
    callback.current = onChange
  })
  const key = topics.join()
  useEffect(() => {
    const listener = (changed: Topic[] | 'all') => {
      if (changed === 'all' || changed.some((topic) => key.split(',').includes(topic))) callback.current()
    }
    listeners.add(listener)
    return () => void listeners.delete(listener)
  }, [key])
}

export type Live<T> = { data: T | undefined; error: string | null; reload: () => Promise<void>; set: (data: T) => void }

/** Veriyi çeker ve ilgili konulardan biri değişince yeniler. */
export function useLive<T>(path: string, topics: Topic[]): Live<T> {
  const [state, setState] = useState<{ path: string; data?: T; error: string | null }>({ path, error: null })
  const latest = useRef(0)

  const reload = useCallback(async () => {
    const request = ++latest.current
    try {
      const data = await api.get<T>(path)
      // Geç gelen eski yanıt yenisinin üzerine yazmasın.
      if (request === latest.current) setState({ path, data, error: null })
    } catch (error) {
      if (request !== latest.current) return
      const gone = error instanceof ApiError && error.status === 404
      setState((old) => ({ path, data: old.path === path && !gone ? old.data : undefined, error: errorText(error) }))
    }
  }, [path])

  useEffect(() => {
    void reload()
    return () => void latest.current++
  }, [reload])
  useTopics(topics, () => void reload())

  const set = useCallback(
    (data: T) => {
      latest.current++
      setState({ path, data, error: null })
    },
    [path],
  )
  const isCurrent = state.path === path
  return { data: isCurrent ? state.data : undefined, error: isCurrent ? state.error : null, reload, set }
}
