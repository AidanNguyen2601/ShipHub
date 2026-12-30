export type Role = 'Admin' | 'Owner' | 'Operations' | 'Dispatcher' | 'DriverCare' | 'Accountant' | 'Support'
import { t as say, tr } from './i18n'

const read = (k: string) => { try { return localStorage.getItem(k) } catch { return null } }
const write = (k: string, v: string | null) => { try { v === null ? localStorage.removeItem(k) : localStorage.setItem(k, v) } catch { /* trình duyệt chặn lưu trữ */ } }
export const store = { get: read, set: write }
/** Trang quản lý và trang khách dùng hai phiên tách nhau. Mọi lời gọi trong một trang đi theo phiên của trang đó. */
let side: 'staff' | 'customer' = 'customer'
export const setSide = (s: typeof side) => { side = s }
export const token = { get: () => read(`ship.${side}`), set: (t: string | null) => write(`ship.${side}`, t) }
let onExpired = () => {}
export const setOnExpired = (f: () => void) => { onExpired = f }

async function raw(method: string, path: string, body?: unknown, open = false) {
  const headers: Record<string, string> = {}, t = open ? null : token.get()
  if (t) headers.Authorization = `Bearer ${t}`
  const isForm = body instanceof FormData
  if (body !== undefined && !isForm) headers['Content-Type'] = 'application/json'
  let res: Response
  try { res = await fetch((open ? '/api/public' : side === 'customer' ? '/api/me' : '/api') + path, { method, headers, body: body === undefined ? undefined : isForm ? body : JSON.stringify(body) }) }
  catch { throw new Error(say('Không kết nối được máy chủ.')) }
  if (!res.ok) {
    if (res.status === 401 && t) onExpired()
    const msg = await res.json().then(j => j.message).catch(() => null)
    throw new Error(msg ? tr(msg) : say(res.status === 403 ? 'Bạn không có quyền xem nội dung này.' : res.status === 401 ? 'Phiên đăng nhập đã hết hạn.' : 'Có lỗi xảy ra, vui lòng thử lại.'))
  }
  return res
}
const parse = async (r: Response) => { const s = await r.text(); return s ? JSON.parse(s) : undefined }
export const call = async <T = any>(method: string, path: string, body?: unknown): Promise<T> => parse(await raw(method, path, body))
/** Gọi phần công khai, không kèm phiên. */
export const open = async <T = any>(method: string, path: string, body?: unknown): Promise<T> => parse(await raw(method, path, body, true))
export const photo = async (id: string) => URL.createObjectURL(await (await raw('GET', `/files/${id}`)).blob())
export async function download(id: string, name: string) { save(await (await raw('GET', `/files/${id}`)).blob(), name) }
export function save(blob: Blob, name: string) {
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob); a.download = name; a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 10_000)
}
