import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { Button, Checkbox, Popconfirm } from 'antd'
import { mocSvg } from '../../marks'
import type { Line, Mark } from '../../map'
import { Load, None, Page, Panel, useGet, useSend, useSession, vnd } from '../../ui'
import { RegionPick } from './Today'

const MapView = lazy(() => import('../../map')), colors = ['#C2185B', '#1F5F8B', '#22744A', '#A05A00', '#5B3A8C', '#2F2833', '#8C6D00', '#0E7C7B']
export default function Batches() {
  const s = useSession(), [region, setRegion] = useState<number>(s.regions[0]?.id), q = useGet<any>(region ? `/batches?region=${region}` : null), { send, busy } = useSend(), [off, setOff] = useState<Set<number>>(new Set()), [on, setOn] = useState<number | null>(null)
  useEffect(() => { setOff(new Set()); setOn(null) }, [q.data])
  const plans: any[] = q.data?.plans ?? [], orders: any[] = q.data?.orders ?? [], byStop = useMemo(() => Object.fromEntries(orders.flatMap(o => o.stops.map((x: any) => [x.id, { ...x, order: o }]))), [q.data])
  const shown = plans.map((p, i) => ({ p, i })).filter(x => on === null ? !off.has(x.i) : x.i === on)
  const marks = useMemo<Mark[]>(() => shown.flatMap(({ p, i }) => p.stopIds.map((id: number, n: number) => ({ id: `${i}-${id}`, lat: byStop[id].lat, lng: byStop[id].lng, html: mocSvg(on === null ? byStop[id].seq ? '' : 0 : n, byStop[id].seq ? 'Pending' : 'next'), anchor: 'bottom', title: byStop[id].address, onClick: () => setOn(i) }))), [q.data, on, off])
  const lines = useMemo<Line[]>(() => shown.map(({ p, i }) => ({ id: String(i), color: colors[i % colors.length], width: 4, points: p.stopIds.map((id: number) => byStop[id]) })), [q.data, on, off])
  const chosen = plans.filter((_, i) => !off.has(i)), km = chosen.reduce((a, p) => a + p.km, 0), alone = chosen.reduce((a, p) => a + p.aloneKm, 0)
  return <Page title="Gom chuyến trong ngày" extra={<><RegionPick value={region} onChange={v => v && setRegion(v)} /><Popconfirm title={`Tạo ${chosen.length} chuyến và bắt đầu tìm tài xế?`} okText="Tạo chuyến" cancelText="Quay lại" onConfirm={() => send('POST', '/batches', { regionId: region, plans: chosen }, `Đã tạo ${chosen.length} chuyến, đang mời tài xế.`)}><Button type="primary" loading={busy} disabled={!chosen.length}>Tạo {chosen.length} chuyến</Button></Popconfirm></>}>
    <Load q={q}>{d => <><p className="soft">Tự gom lúc {d.at.join(' và ')}. Có thể gom sớm hơn tại đây.{chosen.length > 0 && ` ${chosen.reduce((a, p) => a + p.orderIds.length, 0)} đơn chạy riêng mất ${alone.toLocaleString('vi-VN', { maximumFractionDigits: 1 })} km, gom lại còn ${km.toLocaleString('vi-VN', { maximumFractionDigits: 1 })} km.`}</p>
      {!plans.length ? <None text="Chưa có đơn trong ngày nào chờ gom." /> : <div className="cols2"><Panel><div style={{ height: 540, margin: '-16px -18px' }}><Suspense><MapView marks={marks} lines={lines} fit={`${region}-${on}-${plans.length}`} label="Bản đồ các chuyến gom" /></Suspense></div></Panel>
        <div>{plans.map((p, i) => <Panel key={i} className={on === i ? 'picked' : ''} title={<><Checkbox checked={!off.has(i)} onChange={e => { const n = new Set(off); e.target.checked ? n.delete(i) : n.add(i); setOff(n) }} aria-label={`Chọn chuyến ${i + 1}`} /> <span style={{ borderBottom: `4px solid ${colors[i % colors.length]}` }}>Chuyến {i + 1}</span></>} extra={<button className="link" onClick={() => setOn(on === i ? null : i)}>{on === i ? 'Xem tất cả' : 'Xem riêng'}</button>}><p className="soft">{p.orderIds.length} đơn, {p.km.toLocaleString('vi-VN')} km, {p.weightKg} kg, {s.vehicles.find(v => v.id === p.vehicleTypeId)?.name.toLowerCase()}</p>
          <table className="table"><tbody>{p.orderIds.map((id: number) => { const o = orders.find(x => x.id === id); return <tr key={id}><td><Link to={`/don/${id}`} className="num">{o.code}</Link></td><td>{o.customer}<small style={{ display: 'block' }}>tới {o.stops.at(-1).address}</small></td><td className="num">{o.codTotal > 0 && vnd(o.codTotal)}</td></tr> })}</tbody></table></Panel>)}</div></div>}</>}</Load></Page>
}
