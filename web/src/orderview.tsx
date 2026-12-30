import { lazy, Suspense, useMemo, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Image } from 'antd'
import { decode, type Line, type Mark, type Pt } from './map'
import { carSvg, mocSvg, Road } from './marks'
import { mins, Photo, stopStatus, vnd, when } from './ui'
import { t } from './i18n'

const MapView = lazy(() => import('./map'))
export const car = (icon: string, o: { busy?: boolean; on?: boolean; off?: boolean; heading?: number } = {}) => `<span class="car ${o.busy ? 'busy' : ''} ${o.on ? 'on' : ''} ${o.off ? 'off' : ''}" style="--a:${Math.round(o.heading ?? 0)}deg"><i></i>${carSvg(icon)}</span>`
export const stateOf = (o: any, s: any) => s.id === o.nextStop && s.status === 'Pending' ? 'next' : s.status

/** Bản đồ của một đơn: đường đi, các cột, vị trí tài xế, vết đã chạy. */
export function OrderMap({ o, track }: { o: any; track?: Pt[] }) {
  const marks = useMemo<Mark[]>(() => [...o.stops.map((s: any) => ({ id: 's' + s.id, lat: s.lat, lng: s.lng, html: mocSvg(s.seq, stateOf(o, s)), anchor: 'bottom', z: 4, title: s.address })), ...o.driver?.lat ? [{ id: 'd', lat: o.driver.lat, lng: o.driver.lng, html: car(o.vehicle.icon, { busy: true, heading: o.driver.heading }), z: 9, title: o.driver.fullName }] : []], [o])
  const lines = useMemo<Line[]>(() => [{ id: 'plan', points: decode(o.line ?? ''), color: '#C2185B', width: 4, dash: o.estimated }, ...track?.length ? [{ id: 'real', points: track, color: '#2F2833', width: 4 }] : []], [o.line, track?.length])
  return <Suspense fallback={<div className="map" />}><MapView marks={marks} lines={lines} fit={String(o.id) + o.stops.length} label={t('Bản đồ đường giao')} /></Suspense>
}
export function OrderRoad({ o, photos = [], staff, shot }: { o: any; photos?: any[]; staff?: boolean; shot?: (id: string) => Promise<string> }) {
  const pics = (owner: string) => { const l = photos.filter(p => p.owner === owner); return l.length ? <div className="files">{l.map(p => shot ? <OpenPhoto key={p.id} id={p.id} get={shot} /> : <Photo key={p.id} id={p.id} name={p.name} />)}</div> : null }
  return <><Road items={o.stops.map((s: any) => ({ key: s.id, n: s.seq, state: stateOf(o, s), body: <>
    <b>{s.name}</b>{s.phone && <> {s.phone.includes('*') ? s.phone : <a href={`tel:${s.phone}`}>{s.phone}</a>}</>}<div>{s.address}{s.detail && `, ${s.detail}`}</div>
    <small>{s.status === 'Pending' ? s.id === o.nextStop && o.eta != null ? t('Tài xế tới sau khoảng {a}', { a: mins(o.eta) }) : s.seq === 0 ? t('Điểm lấy hàng') : t('Điểm giao') : s.seq === 0 && s.status === 'Done' ? t('Đã lấy hàng lúc {a}', { a: when(s.doneAt) }) : `${stopStatus[s.status]}${s.doneAt ? t(' lúc {a}', { a: when(s.doneAt) }) : s.arrivedAt ? t(' lúc {a}', { a: when(s.arrivedAt) }) : ''}${s.receiver ? t(', {receiver} nhận', { receiver: s.receiver }) : ''}`}{s.ref && t('. Mã shop {ref}', { ref: s.ref })}</small>
    {s.cod > 0 && <div>{t('Thu hộ')}{' '}<b className="num">{vnd(s.cod)}</b></div>}{s.failReason && <div className="red">{s.failReason}</div>}{s.pin && o.status !== 'Completed' && s.status !== 'Done' && <div>{t('Mã nhận hàng')}{' '}<b className="num">{s.pin}</b></div>}{staff && s.offM > 500 && <div className="red">{t('Bấm giao cách điểm')}{' '}{(s.offM / 1000).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} km</div>}{pics(`stop:${s.id}`)}</> }))} />{pics(`return:${o.id}`) && <><h3 style={{ marginTop: 14 }}>{t('Ảnh trả hàng')}</h3>{pics(`return:${o.id}`)}</>}{pics(`goods:${o.id}`) && <><h3 style={{ marginTop: 14 }}>{t('Ảnh hàng của người gửi')}</h3>{pics(`goods:${o.id}`)}</>}</>
}
function OpenPhoto({ id, get }: { id: string; get: (id: string) => Promise<string> }) { const x = useQuery({ queryKey: ['open-photo', id], queryFn: () => get(id), staleTime: Infinity }); return <span className="thumb">{x.data ? <Image src={x.data} alt={t('Ảnh giao hàng')} width={112} height={84} /> : <i />}</span> }

export const OrderMoney = ({ o, children }: { o: any; children?: ReactNode }) => { const f = o.fare; return f && <table className="money"><tbody>
  {o.status === 'Cancelled' ? <tr className="due"><td>{t('Phí hủy')}</td><td>{vnd(f.cancelFee)}</td></tr> : <>
    <tr><td>{t('Cước đường')}</td><td>{vnd(f.fareRoad)}</td></tr>{f.fareStops > 0 && <tr><td>{t('Điểm giao thêm')}</td><td>{vnd(f.fareStops)}</td></tr>}{f.extras.map((e: any) => <tr key={e.name}><td>{e.name}</td><td>{vnd(e.amount)}</td></tr>)}{f.farePeak > 0 && <tr><td>{t('Tăng theo giờ,')}{' '}{f.peakPercent}%</td><td>{vnd(f.farePeak)}</td></tr>}{f.returnFee > 0 && <tr><td>{t('Phí hoàn hàng')}</td><td>{vnd(f.returnFee)}</td></tr>}{f.tolls > 0 && <tr><td>{t('Cầu đường, phí chờ')}</td><td>{vnd(f.tolls)}</td></tr>}{f.discount > 0 && <tr className="green"><td>{t('Mã giảm giá')}</td><td>-{vnd(f.discount)}</td></tr>}<tr className="due"><td>{t('Tổng cước')}</td><td>{vnd(o.due)}</td></tr></>}{children}</tbody></table> }
export const Steps = ({ list, who }: { list: any[]; who?: boolean }) => <ol className="steps">{[...list].reverse().map(e => <li key={e.id}><span className="num soft">{when(e.at)}</span><span>{e.text}{who && <small>{e.who}</small>}</span></li>)}</ol>
export const trackUrl = (o: any, key?: string) => `${location.origin}/t/${o.code}?k=${key ?? o.secret}`
