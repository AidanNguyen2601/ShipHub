import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { AttributionControl, LngLatBounds, Map, Marker, NavigationControl, setWorkerUrl, type StyleSpecification } from 'maplibre-gl'
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url'
import 'maplibre-gl/dist/maplibre-gl.css'
import { open } from './api'
import { t as tx } from './i18n'

setWorkerUrl(workerUrl)
export interface Pt { lat: number; lng: number }
export interface Mark extends Pt { id: string; html: string; title?: string; z?: number; anchor?: 'bottom' | 'center'; onClick?: () => void; onDrag?: (p: Pt) => void }
export interface Line { id: string; points: Pt[]; color: string; width?: number; dash?: boolean }

export function decode(s: string): Pt[] {
  const out: Pt[] = []; let i = 0, la = 0, ln = 0
  const next = () => { let r = 0, shift = 0, b: number; do { b = s.charCodeAt(i++) - 63; r |= (b & 31) << shift; shift += 5 } while (b >= 32 && i < s.length); return r & 1 ? ~(r >> 1) : r >> 1 }
  while (i < s.length) { la += next(); ln += next(); out.push({ lat: la / 1e5, lng: ln / 1e5 }) }
  return out
}
const shape = (lines: Line[]) => ({ type: 'FeatureCollection' as const, features: lines.filter(l => l.points.length > 1).map(l => ({ type: 'Feature' as const, properties: { color: l.color, width: l.width ?? 5, dash: !!l.dash }, geometry: { type: 'LineString' as const, coordinates: l.points.map(p => [p.lng, p.lat]) } })) })

/** Bản đồ dùng chung. fit đổi thì khung nhìn ôm lại các điểm; còn lại giữ nguyên chỗ người dùng đang xem. */
export default function MapView({ marks, lines = [], center, fit, onClick, pad = 60, label = tx('Bản đồ') }: { marks: Mark[]; lines?: Line[]; center?: Pt; fit?: string; onClick?: (p: Pt) => void; pad?: number | { top: number; bottom: number; left: number; right: number }; label?: string }) {
  const box = useRef<HTMLDivElement>(null), map = useRef<Map>(null), held = useRef<Record<string, { m: Marker; html: string }>>({}), live = useRef({ marks, onClick })
  const [ready, setReady] = useState(false), [broken, setBroken] = useState(false)
  live.current = { marks, onClick }
  const base = useQuery({ queryKey: ['map-tiles'], queryFn: () => open('GET', '/map'), staleTime: 3_600_000 })
  useEffect(() => {
    if (!base.data || !box.current) return
    const t = base.data
    const style: StyleSpecification | string = t.style ?? { version: 8, sources: t.tiles ? { base: { type: 'raster', tiles: [t.tiles], tileSize: 256, maxzoom: 19, attribution: t.attribution } } : {}, layers: [{ id: 'bg', type: 'background', paint: { 'background-color': '#E3E6E2' } }, ...(t.tiles ? [{ id: 'base', type: 'raster' as const, source: 'base', paint: { 'raster-saturation': -0.55, 'raster-contrast': -0.05, 'raster-brightness-min': 0.06 } }] : [])] }
    let m: Map
    try { m = new Map({ container: box.current, style, center: [center?.lng ?? 106.7009, center?.lat ?? 10.7769], zoom: 12, attributionControl: false, dragRotate: false, pitchWithRotate: false }) } catch { setBroken(true); return }
    m.addControl(new NavigationControl({ showCompass: false }), 'bottom-right')
    m.addControl(new AttributionControl({ compact: true, customAttribution: t.style ? t.attribution : undefined }), 'bottom-left')
    m.touchZoomRotate.disableRotation()
    m.on('click', e => live.current.onClick?.({ lat: +e.lngLat.lat.toFixed(6), lng: +e.lngLat.lng.toFixed(6) }))
    const start = () => {
      if (m.getSource('ways')) return
      m.addSource('ways', { type: 'geojson', data: shape([]) })
      m.addLayer({ id: 'ways-under', type: 'line', source: 'ways', filter: ['!', ['get', 'dash']], layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': '#fff', 'line-width': ['+', ['get', 'width'], 4] } })
      m.addLayer({ id: 'ways', type: 'line', source: 'ways', filter: ['!', ['get', 'dash']], layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': ['get', 'color'], 'line-width': ['get', 'width'] } })
      m.addLayer({ id: 'ways-dash', type: 'line', source: 'ways', filter: ['get', 'dash'], paint: { 'line-color': ['get', 'color'], 'line-width': ['get', 'width'], 'line-dasharray': [2, 1.5] } })
      setReady(true)
    }
    m.on('style.load', start)
    map.current = m
    const watch = new ResizeObserver(() => m.resize()); watch.observe(box.current)
    return () => { watch.disconnect(); held.current = {}; map.current = null; setReady(false); m.remove() }
  }, [base.data])

  useEffect(() => {
    const m = map.current
    if (!m || !ready) return
    const now = held.current, seen = new Set<string>()
    for (const k of marks) {
      seen.add(k.id)
      const old = now[k.id]
      if (old) { old.m.setLngLat([k.lng, k.lat]); if (old.html !== k.html) { old.m.getElement().firstElementChild!.innerHTML = k.html; old.html = k.html }; old.m.getElement().style.zIndex = String(k.z ?? 1); continue }
      const el = document.createElement(k.onClick ? 'button' : 'div'), inside = document.createElement('span')
      el.className = 'pin'; inside.innerHTML = k.html; el.append(inside)
      if (k.title) { el.title = k.title; el.setAttribute('aria-label', k.title) }
      if (k.onClick) el.addEventListener('click', e => { e.stopPropagation(); live.current.marks.find(x => x.id === k.id)?.onClick?.() })
      el.style.zIndex = String(k.z ?? 1)
      const mk = new Marker({ element: el, anchor: k.anchor ?? 'center', draggable: !!k.onDrag }).setLngLat([k.lng, k.lat]).addTo(m)
      if (k.onDrag) mk.on('dragend', () => { const p = mk.getLngLat(); live.current.marks.find(x => x.id === k.id)?.onDrag?.({ lat: +p.lat.toFixed(6), lng: +p.lng.toFixed(6) }) })
      now[k.id] = { m: mk, html: k.html }
    }
    for (const id of Object.keys(now)) if (!seen.has(id)) { now[id].m.remove(); delete now[id] }
  }, [marks, ready])
  useEffect(() => { if (ready) (map.current?.getSource('ways') as any)?.setData(shape(lines)) }, [lines, ready])
  useEffect(() => {
    const m = map.current, all = [...marks, ...lines.flatMap(l => l.points)]
    if (!m || !ready || !all.length) return
    if (all.length === 1) { m.easeTo({ center: [all[0].lng, all[0].lat], zoom: Math.max(m.getZoom(), 14) }); return }
    const b = new LngLatBounds(); all.forEach(p => b.extend([p.lng, p.lat]))
    m.fitBounds(b, { padding: pad, maxZoom: 15.5, duration: 500 })
  }, [fit, ready])
  return <div className="map" role="region" aria-label={label}><div ref={box} />{(broken || base.error) && <p className="mapless">{tx('Không mở được bản đồ trên trình duyệt này. Các bước khác vẫn dùng được.')}</p>}</div>
}
