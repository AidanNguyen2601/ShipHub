import { useSyncExternalStore } from 'react'

/** Giao diện mỗi người tự chọn, lưu theo trình duyệt. */
export type MenuAt = 'left' | 'right' | 'top' | 'bottom'
export interface Prefs { menu: MenuAt; color: string; font: string; size: number; dark: boolean; mini: boolean; closed: string[] }
export const fonts = [
  { value: "'Overpass', sans-serif", label: 'Overpass' },
  { value: "system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif", label: 'Hệ thống' },
  { value: 'Arial, Helvetica, sans-serif', label: 'Arial' },
  { value: "Georgia, 'Times New Roman', serif", label: 'Georgia' },
]
export const colors = ['#C2185B', '#1F5FBF', '#0F7B6C', '#22744A', '#C2550F', '#6B3FA0', '#4A434E']
export const first: Prefs = { menu: 'left', color: colors[0], font: fonts[0].value, size: 15, dark: false, mini: false, closed: [] }

const name = 'ship.ui'
let now: Prefs = (() => { try { return { ...first, ...JSON.parse(localStorage.getItem(name) ?? '{}') } } catch { return first } })()
const subs = new Set<() => void>()
export function setPrefs(p: Partial<Prefs>) {
  now = { ...now, ...p }
  try { localStorage.setItem(name, JSON.stringify(now)) } catch { /* trình duyệt chặn lưu trữ */ }
  subs.forEach(f => f())
}
export const usePrefs = () => useSyncExternalStore(f => { subs.add(f); return () => subs.delete(f) }, () => now)

/** Đặt màu, phông, cỡ chữ và chế độ tối lên trang. */
export function paint(p: Prefs) {
  const b = document.body
  b.className = `admin${p.dark ? ' dark' : ''} menu-${p.menu}${p.mini ? ' mini' : ''}`
  b.style.setProperty('--hoa', p.color)
  b.style.setProperty('--font', p.font)
  b.style.setProperty('--size', `${p.size}px`)
}
