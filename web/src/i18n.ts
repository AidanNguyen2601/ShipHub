/**
 * Ngôn ngữ của trang quản trị. Khóa dịch là chính câu tiếng Việt: câu chưa dịch vẫn hiện tiếng Việt, không vỡ trang.
 * Câu có chỗ trống viết {tên}: t('Còn {n} người', { n: 3 }). Lời báo lỗi của máy chủ cũng tra cùng từ điển.
 * Trang khách luôn dùng tiếng Việt. Đổi ngôn ngữ thì tải lại trang, nên các bảng tên gọi khai báo sẵn cũng được dịch.
 */
export type Lang = 'vi' | 'en'
const staff = location.pathname === '/admin' || location.pathname.startsWith('/admin/')
const saved = (() => { try { return localStorage.getItem('ship.lang') } catch { return null } })()
export const lang: Lang = staff && saved === 'en' ? 'en' : 'vi'
/** Mã vùng cho định dạng số. */
export const locale = lang === 'en' ? 'en-US' : 'vi-VN'
export const langs: { value: Lang; label: string }[] = [{ value: 'vi', label: 'Tiếng Việt' }, { value: 'en', label: 'English' }]

export function setLang(l: Lang) {
  if (l === lang) return
  try { localStorage.setItem('ship.lang', l) } catch { /* trình duyệt chặn lưu trữ */ }
  location.reload()
}

let dict: Record<string, string> = {}
let patterns: { re: RegExp; names: string[]; to: string }[] = []
/** Câu đã là bản dịch: gặp lại thì giữ nguyên, không báo thiếu. */
let done = new Set<string>()
const esc = (s: string) => s.replace(/[.*+?^$()|[\]\\]/g, '\\$&')

/** Tải từ điển trước khi vẽ trang; tiếng Việt không cần tải gì. */
export const ready: Promise<void> = lang === 'vi' ? Promise.resolve() : import('./i18n/en').then(m => {
  dict = m.default
  done = new Set(Object.values(dict))
  // Mẫu dài hơn (ít chỗ trống hơn) thử trước: "Xóa {name} này?" trước "Xóa {name}".
  patterns = Object.entries(dict).filter(([k]) => k.includes('{')).sort(([a], [b]) => b.replace(/\{\w+\}/g, '').length - a.replace(/\{\w+\}/g, '').length).map(([k, to]) => {
    const names: string[] = []
    const re = new RegExp('^' + k.split(/(\{\w+\})/).map(p => /^\{\w+\}$/.test(p) ? (names.push(p.slice(1, -1)), '(.+?)') : esc(p)).join('') + '$', 's')
    return { re, names, to }
  })
})

const VI = /[àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ]/i
const missing = new Set<string>()
const fill = (s: string, args?: Record<string, unknown>) => args ? s.replace(/\{(\w+)\}/g, (m, k) => k in args ? String(args[k]) : m) : s

/** Dịch một câu viết sẵn trong mã. */
export function t(vi: string, args?: Record<string, unknown>): string {
  if (lang === 'vi') return fill(vi, args)
  const hit = dict[vi]
  if (hit === undefined && vi.trim() && !done.has(vi) && !missing.has(vi)) { missing.add(vi); if (import.meta.env.DEV) console.debug('[i18n] chưa dịch:', vi) }
  return fill(hit ?? vi, args)
}

/** Dịch câu đã ghép sẵn, như lời báo của máy chủ: tra nguyên câu, rồi tra theo mẫu có chỗ trống. */
export function tr(vi: string): string {
  if (lang === 'vi' || !vi) return vi
  if (dict[vi] !== undefined) return dict[vi]
  // Câu không có dấu tiếng Việt là bản dịch đã ghép xong hoặc mã, số: giữ nguyên.
  if (done.has(vi) || !VI.test(vi)) return vi
  for (const p of patterns) {
    const m = p.re.exec(vi)
    if (m) return fill(p.to, Object.fromEntries(p.names.map((n, i) => [n, tr(m[i + 1])])))
  }
  if (!missing.has(vi)) { missing.add(vi); if (import.meta.env.DEV) console.debug('[i18n] chưa dịch:', vi) }
  return vi
}

/** Tra đúng nguyên câu, không ghép mẫu, không ghi là thiếu: cho chữ trong dữ liệu, có thể là tên người. */
export const word = (vi: string): string => lang === 'vi' ? vi : dict[vi] ?? vi

/** Dịch cả bảng tên gọi: { Active: 'Đang chạy' }. */
export const tm = <T extends Record<string, string>>(m: T): T => lang === 'vi' ? m : Object.fromEntries(Object.entries(m).map(([k, v]) => [k, t(v)])) as T

/** Câu chưa có bản dịch đã gặp trong lần mở trang này; gõ shipMissing() trong console để lấy danh sách. */
if (staff) (globalThis as any).shipMissing = () => [...missing].sort()
