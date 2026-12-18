import { adminToken, deviceToken, setDeviceToken } from './session'

const ADMIN_REQUIRED = 440
const DEFAULT_TIMEOUT = 15_000

export class ApiError extends Error {
  /** 0: sunucuya ulaşılamadı veya yanıt gelmedi. */
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }

  /** İstek sunucuda işlenmiş olabilir de olmayabilir de; aynı kimlikle yeniden denenmeli. */
  get isUncertain() {
    return this.status === 0 || this.status >= 500
  }
}

export const errorText = (error: unknown) => (error instanceof Error ? error.message : 'Beklenmeyen bir hata oluştu.')

let clockOffset = 0
/** Telefonun saati yanlış olsa bile süreler doğru görünsün diye sunucu saatine göre düzeltilir. */
export const serverNow = () => Date.now() + clockOffset

type Options = { method?: string; body?: unknown; timeout?: number }

async function send(path: string, { method = 'GET', body, timeout = DEFAULT_TIMEOUT }: Options): Promise<Response> {
  const headers = new Headers()
  const token = deviceToken.get()
  if (token) headers.set('Authorization', `Bearer ${token}`)
  const admin = adminToken.get()
  if (admin && path.startsWith('/admin')) headers.set('X-Admin-Token', admin)
  const isForm = body instanceof FormData
  if (body !== undefined && !isForm) headers.set('Content-Type', 'application/json')

  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      method,
      headers,
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
      signal: AbortSignal.timeout(timeout),
    })
  } catch {
    throw new ApiError(0, 'Kasaya ulaşılamıyor. Wi-Fi bağlantısını ve kasa programının açık olduğunu kontrol edin.')
  }

  const date = Date.parse(response.headers.get('Date') ?? '')
  if (!Number.isNaN(date) && Math.abs(date - serverNow()) > 2000) clockOffset = date - Date.now()

  if (response.ok) return response
  if (response.status === 401 && deviceToken.get() === token) setDeviceToken(null)
  if (response.status === ADMIN_REQUIRED) adminToken.set(null)
  const problem: { error?: string } | null = await response.json().catch(() => null)
  throw new ApiError(response.status, problem?.error ?? 'İşlem tamamlanamadı. Tekrar deneyin.')
}

async function json<T>(path: string, options: Options): Promise<T> {
  const response = await send(path, options)
  const text = await response.text()
  return (text ? JSON.parse(text) : null) as T
}

export const api = {
  get: <T>(path: string) => json<T>(path, {}),
  post: <T = void>(path: string, body: unknown = {}, timeout?: number) => json<T>(path, { method: 'POST', body, timeout }),
  put: <T = void>(path: string, body: unknown, timeout?: number) => json<T>(path, { method: 'PUT', body, timeout }),
  delete: (path: string) => json<void>(path, { method: 'DELETE' }),
  blob: async (path: string) => (await send(path, { timeout: 300_000 })).blob(),
}

/** Dosyayı bilgisayarın İndirilenler klasörüne kaydeder. */
export function download(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob)
  Object.assign(document.createElement('a'), { href: url, download: name }).click()
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
}

export async function uploadImage(file: File): Promise<string> {
  const form = new FormData()
  form.append('file', file)
  return (await api.post<{ name: string }>('/admin/media', form, 60_000)).name
}

/** crypto.randomUUID yalnızca https'te çalışır; telefonlar yerel ağda http kullanır. */
export function newId(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = (bytes[6]! & 0x0f) | 0x40
  bytes[8] = (bytes[8]! & 0x3f) | 0x80
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}
