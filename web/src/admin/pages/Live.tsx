import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { Button, InputNumber, Popover, Segmented } from 'antd'
import { CloseOutlined } from '@ant-design/icons'
import dayjs from 'dayjs'
import { decode, type Line, type Mark } from '../../map'
import { car } from '../../orderview'
import { mocSvg, Veh } from '../../marks'
import { ago, Ask, Load, orderStatus, service, Tag, useGet, useSend, useSession, vnd } from '../../ui'
import { RegionPick } from './Today'
import { t as tx } from '../../i18n'

const MapView = lazy(() => import('../../map'))
const age = (v: string, now: string) => { const s = Math.max(0, dayjs(now).diff(v, 'second')); return s < 60 ? tx('{s} giây', { s }) : s < 3600 ? tx('{a} phút', { a: Math.floor(s / 60) }) : ago(v) }

function Pick({ t, onDone }: { t: any; onDone: () => void }) {
  const q = useGet<any>(`/trips/${t.id}/candidates`, 10_000), { send, busy } = useSend()
  return <Load q={q}>{c => <><p className="soft">{tx('Ví tài xế cần có')}{' '}{vnd(c.need)}.</p>{c.list.map((d: any) => <div className="cand" key={d.id}><div><b>{d.fullName}</b> <span className="num">{d.km.toLocaleString('vi-VN')} km</span><small>{d.plate}, {d.rating.toLocaleString('vi-VN')} sao, <a href={`tel:${d.phone}`}>{d.phone}</a></small>{(d.busy || d.short_ || d.refused) && <small className="red">{[d.busy && tx('Đang chạy chuyến khác'), d.short_ && tx('Ví còn {a}', { a: vnd(d.free) }), d.refused && tx('Đã từ chối chuyến này')].filter(Boolean).join('. ')}</small>}</div><Button size="small" type="primary" disabled={d.busy || d.short_} loading={busy} onClick={async () => { if (await send('POST', `/trips/${t.id}/assign`, { driverId: d.id }, tx('Đã gán {fullName}.', { fullName: d.fullName }))) onDone() }}>{tx('Gán')}</Button></div>)}{!c.list.length && <p>{tx('Không có tài xế đúng loại xe đang bật máy trong 30 km.')}</p>}</>}</Load>
}
function Card({ t, now, onClose }: { t: any; now: string; onClose: () => void }) {
  const s = useSession(), { send, busy } = useSend(), crew = s.can('dispatch.assign')
  return <aside className="card"><h2><span>{service[t.service]}, {t.vehicle.toLowerCase()}</span><Button size="small" type="text" icon={<CloseOutlined />} aria-label={tx('Đóng')} onClick={onClose} /></h2>
    {t.orders.map((o: any) => <p key={o.id} style={{ margin: '0 0 6px' }}><Link to={`/don/${o.id}`}><b className="num">{o.code}</b></Link> <Tag v={o.status} m={orderStatus} /><br /><span className="soft">{o.customer}, {o.goods}{o.codTotal > 0 && tx(', thu hộ {a}', { a: vnd(o.codTotal) })}</span></p>)}
    {t.status === 'Searching' ? <><div className={`state ${t.alertAt ? 'bad' : ''}`}><b>{tx('Chờ')}{' '}{age(t.searchAt, now)}</b>{t.offer ? tx('Đang mời {fullName}', { fullName: t.offer.fullName }) : t.openAt ? tx('Đang mở cho tài xế tự chọn') : tx('Đang chọn người để mời')}{t.asked > 0 && tx(', đã mời {asked} lượt', { asked: t.asked })}</div>{crew && <><Pick t={t} onDone={onClose} /><div className="acts" style={{ marginTop: 10 }}><Button loading={busy} onClick={() => send('POST', `/trips/${t.id}/reopen`, undefined, tx('Đang mời lại từ đầu.'))}>{tx('Mời lại từ đầu')}</Button></div></>}</>
      : <><p style={{ marginTop: 10 }}><b>{t.driver}</b> {t.plate}<br /><span className="soft">{tx('Nhận lúc')}{' '}{dayjs(t.assignedAt).format('HH:mm')}</span></p>{crew && <Ask title={tx('Đổi tài xế của chuyến {code}?', { code: t.code })} text={tx('Chuyến quay lại trạng thái tìm người. Nếu hàng đang trên xe, hãy gọi hai tài xế để bàn giao rồi gán tay người mới.')} reason={tx('Lý do đổi')} ok={tx('Đổi tài xế')} danger onOk={r => send('POST', `/trips/${t.id}/leave`, { reason: r }, tx('Đã rút chuyến.'))}>{f => <Button danger onClick={f}>{tx('Đổi tài xế')}</Button>}</Ask>}</>}</aside>
}
/** Tăng giá tạm thời của một khu vực. */
function Surge({ id }: { id: number }) {
  const r = useGet<any[]>('/regions').data?.find(x => x.id === id), { send, busy } = useSend(), [p, setP] = useState<number | null>(20), [m, setM] = useState<number | null>(60), on = r && r.surgePercent > 0 && (!r.surgeUntil || dayjs(r.surgeUntil).isAfter(dayjs()))
  if (!r) return null
  return <Popover trigger="click" title={tx('Tăng giá tại {name}', { name: r.name })} content={<div style={{ display: 'grid', gap: 8, width: 230 }}><InputNumber addonBefore={tx('Tăng')} addonAfter="%" min={0} max={100} value={p} onChange={setP} /><InputNumber addonBefore="Trong" addonAfter={tx('phút')} min={5} max={1440} value={m} onChange={setM} /><Button type="primary" loading={busy} onClick={() => send('POST', `/regions/${id}/surge`, { percent: p ?? 0, minutes: m ?? 60, note: tx('Nhu cầu cao') })}>{tx('Áp dụng')}</Button>{on && <Button onClick={() => send('POST', `/regions/${id}/surge`, { percent: 0, minutes: 0 }, tx('Đã bỏ tăng giá.'))}>{tx('Bỏ tăng giá')}</Button>}</div>}><Button type={on ? 'primary' : 'default'}>{on ? tx('Đang tăng {surgePercent}%', { surgePercent: r.surgePercent }) : tx('Tăng giá')}</Button></Popover>
}
export default function Live() {
  const s = useSession(), [region, setRegion] = useState<number | undefined>(s.regions[0]?.id), [tab, setTab] = useState('wait'), [on, setOn] = useState<number | null>(null), q = useGet<any>(`/live${region ? `?region=${region}` : ''}`, 4000), d = q.data
  const trips: any[] = d?.trips ?? [], wait = trips.filter(t => t.status === 'Searching'), run = trips.filter(t => t.status === 'Active'), at = trips.find(t => t.id === on)
  useEffect(() => { if (on && d && !at) setOn(null) }, [d])
  const marks = useMemo<Mark[]>(() => !d ? [] : [
    ...d.drivers.map((x: any) => ({ id: 'd' + x.id, lat: x.lat, lng: x.lng, html: car(x.icon, { busy: !!x.tripId, on: !!at && at.driverId === x.id, heading: x.heading, off: dayjs(d.now).diff(x.seenAt, 'minute') > 3 }), title: `${x.fullName}, ${x.plate}${x.tripId ? tx(', đang chạy chuyến') : tx(', đang rảnh')}`, z: at?.driverId === x.id ? 9 : 2, onClick: x.tripId ? () => setOn(x.tripId) : undefined })),
    ...at ? at.stops.map((x: any, i: number) => ({ id: 's' + x.id, lat: x.lat, lng: x.lng, html: mocSvg(at.orders.length > 1 ? i : x.seq, x.status), anchor: 'bottom', z: 7, title: x.address })) : wait.map(t => ({ id: 't' + t.id, lat: t.stops[0].lat, lng: t.stops[0].lng, html: mocSvg(0, t.alertAt ? 'Failed' : 'next'), anchor: 'bottom', z: 6, title: tx('Chờ tài xế: {address}', { address: t.stops[0].address }), onClick: () => setOn(t.id) }))], [d, on])
  const lines = useMemo<Line[]>(() => at ? [{ id: 'w', points: decode(at.line), color: '#C2185B', width: 4 }] : [], [on, !!at])
  const list = tab === 'wait' ? wait : run
  return <div className="live"><section className="queue" aria-label={tx('Danh sách chuyến')}><div className="bar2"><RegionPick value={region} onChange={v => { setRegion(v); setOn(null) }} />{region && s.can('pricing.surge') && <Surge id={region} />}</div><div className="bar2" style={{ top: 56 }}><Segmented block style={{ flex: 1 }} value={tab} onChange={v => setTab(v as string)} options={[{ value: 'wait', label: tx('Chờ tài xế {length}', { length: wait.length }) }, { value: 'run', label: tx('Đang chạy {length}', { length: run.length }) }]} /></div>
    {list.map(t => <button type="button" key={t.id} className={`trip ${on === t.id ? 'on' : ''} ${t.alertAt && t.status === 'Searching' ? 'alert' : ''}`} onClick={() => setOn(on === t.id ? null : t.id)}><Veh icon={t.icon} /><span><span className="cut" style={{ display: 'block', fontWeight: 600 }}>{t.stops[0]?.address}</span><small className="cut">{tx('tới')}{' '}{t.stops.at(-1)?.address}</small><small>{t.orders.length > 1 ? tx('{length} đơn gom', { length: t.orders.length }) : t.orders[0]?.code}{t.driver ? `, ${t.driver}` : t.offer ? tx(', đang mời {fullName}', { fullName: t.offer.fullName }) : t.openAt ? tx(', mở tự chọn') : ''}</small></span><span className="age">{age(t.status === 'Searching' ? t.searchAt : t.assignedAt, d.now)}</span></button>)}
    {d && !list.length && <p className="soft" style={{ padding: 18 }}>{tab === 'wait' ? tx('Không có chuyến nào đang chờ tài xế.') : tx('Không có chuyến nào đang chạy.')}</p>}</section>
    <div className="stage2"><Suspense fallback={<div className="map" />}><MapView marks={marks} lines={lines} fit={d ? `${region}-${on}` : undefined} center={s.regions.find(r => r.id === region)} label={tx('Bản đồ tài xế và chuyến')} /></Suspense><div className="key"><span><i />{tx('Rảnh')}{' '}{d?.drivers.filter((x: any) => !x.tripId).length ?? 0}</span><span><i className="busy" />{tx('Đang chạy')}{' '}{d?.drivers.filter((x: any) => x.tripId).length ?? 0}</span></div>{at && <Card key={at.id} t={at} now={d.now} onClose={() => setOn(null)} />}</div></div>
}
