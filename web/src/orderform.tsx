import { useEffect, useMemo, useRef, useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Alert, AutoComplete, Button, Checkbox, DatePicker, Input, Select, Tooltip } from 'antd'
import { DeleteOutlined, PlusOutlined } from '@ant-design/icons'
import dayjs from 'dayjs'
import { call, open } from './api'
import { Road, Veh } from './marks'
import type { Mark, Pt } from './map'
import { mocSvg } from './marks'
import { km, mins, Num, vnd } from './ui'
import { t as tx } from './i18n'

export interface StopDraft { key: number; address: string; lat?: number; lng?: number; name: string; phone: string; detail: string; note: string; cod?: number | null; ref: string }
export interface Draft { service: 'Now' | 'SameDay'; vehicleTypeId?: number; stops: StopDraft[]; extraIds: number[]; goods: string; weightKg?: number | null; note: string; payBy: string; voucher: string; at?: string; needPin: boolean }
let seq = 1
export const blankStop = (x: Partial<StopDraft> = {}): StopDraft => ({ key: seq++, address: '', name: '', phone: '', detail: '', note: '', ref: '', ...x })
export const blankDraft = (from: Partial<StopDraft> = {}): Draft => ({ service: 'Now', stops: [blankStop(from), blankStop()], extraIds: [], goods: '', note: '', payBy: 'SenderCash', voucher: '', needPin: false })
export const useCatalog = () => useQuery<any>({ queryKey: ['catalog'], queryFn: () => open('GET', '/catalog'), staleTime: 300_000 }).data

/** Ô địa chỉ: gõ để tìm, hoặc bấm lên bản đồ. */
export function AddressIn({ value, near, onPick, onType, placeholder, places, onFocus }: { value: string; near?: Pt; onPick: (p: { address: string } & Pt & Partial<StopDraft>) => void; onType: (s: string) => void; placeholder: string; places?: any[]; onFocus?: () => void }) {
  const [list, setList] = useState<any[]>([]), [busy, setBusy] = useState(false), timer = useRef<ReturnType<typeof setTimeout>>(undefined), turn = useRef(0)
  const find = (q: string) => {
    clearTimeout(timer.current); onType(q)
    if (q.trim().length < 3) { setList([]); return }
    timer.current = setTimeout(async () => { const me = ++turn.current; setBusy(true); try { const r = await open('GET', `/places?q=${encodeURIComponent(q)}${near ? `&lat=${near.lat}&lng=${near.lng}` : ''}`); if (me === turn.current) setList(r) } catch { /* vẫn chọn được trên bản đồ */ } setBusy(false) }, 450)
  }
  const saved = !value && places?.length ? places.map(p => ({ ...p, saved: true })) : list
  return <AutoComplete style={{ width: '100%' }} value={value} onFocus={onFocus} showSearch={{ onSearch: find, filterOption: false }} onSelect={(_, o: any) => { const p = o.p; onPick(p.saved ? { address: p.address, lat: p.lat, lng: p.lng, detail: p.detail, name: p.name, phone: p.phone } : { address: [p.name, p.address].filter(Boolean).join(', '), lat: p.lat, lng: p.lng }) }}
    options={saved.map((p, i) => ({ value: `${i}|${p.address}`, p, label: <div style={{ lineHeight: 1.3, padding: '3px 0' }}><b>{p.saved ? p.label : p.name || p.address}</b>{(p.saved || p.name) && <small style={{ display: 'block', whiteSpace: 'normal' }}>{p.address}</small>}</div> }))} notFoundContent={value.trim().length < 3 ? null : busy ? tx('Đang tìm…') : tx('Không thấy địa chỉ. Hãy bấm vào vị trí trên bản đồ.')}>
    <Input placeholder={placeholder} aria-label={placeholder} />
  </AutoComplete>
}

/** Báo giá theo lộ trình đang nhập; giữ giá cũ trong lúc chờ giá mới. */
export function useQuote(d: Draft, mine: boolean) {
  const pts = d.stops.every(s => s.lat !== undefined) ? d.stops.map(s => ({ lat: s.lat, lng: s.lng })) : null
  const body = { stops: pts, service: d.service, extraIds: d.extraIds, voucher: d.voucher || null, at: d.at ?? null }
  return useQuery<any>({ queryKey: ['quote', mine, body], queryFn: () => mine ? call('POST', '/quote', body) : open('POST', '/quote', body), enabled: !!pts, placeholderData: pts ? keepPreviousData : undefined, staleTime: 120_000 })
}
export const draftMarks = (d: Draft, on: number, set: (f: (d: Draft) => Draft) => void): Mark[] => d.stops.flatMap((s, i) => s.lat === undefined ? [] : [{ id: 's' + s.key, lat: s.lat, lng: s.lng!, html: mocSvg(i, i === on ? 'next' : 'Pending'), anchor: 'bottom' as const, z: 5, title: s.address, onDrag: (p: Pt) => move(set, i, p) }])
const move = async (set: (f: (d: Draft) => Draft) => void, i: number, p: Pt) => {
  const put = (x: Partial<StopDraft>) => set(d => ({ ...d, stops: d.stops.map((s, j) => j === i ? { ...s, ...x } : s) }))
  put(p)
  try { const r = await open('GET', `/places/at?lat=${p.lat}&lng=${p.lng}`); const a = [r.name, r.address].filter(Boolean).join(', '); put({ address: a || tx('Vị trí {a}, {b}', { a: p.lat.toFixed(5), b: p.lng.toFixed(5) }) }) } catch { put({ address: tx('Vị trí {a}, {b}', { a: p.lat.toFixed(5), b: p.lng.toFixed(5) }) }) }
}
export const pickOnMap = move

const missing = (d: Draft) => {
  const i = d.stops.findIndex(s => s.lat === undefined)
  if (i >= 0) return i === 0 ? tx('Chọn địa chỉ lấy hàng') : tx('Chọn địa chỉ giao {a}', { a: d.stops.length > 2 ? `thứ ${i}` : '' }).trim()
  if (!d.vehicleTypeId) return tx('Chọn loại xe')
  const j = d.stops.findIndex(s => !s.name.trim() || s.phone.replace(/\D/g, '').length < 9)
  if (j >= 0) return j === 0 ? tx('Điền tên và số điện thoại người gửi') : tx('Điền tên và số điện thoại người nhận {a}', { a: d.stops.length > 2 ? `thứ ${j}` : '' }).trim()
  return d.goods.trim() ? null : tx('Điền loại hàng')
}
export const toOrder = (d: Draft, total: number) => ({ vehicleTypeId: d.vehicleTypeId, service: d.service, stops: d.stops.map(s => ({ lat: s.lat, lng: s.lng, address: s.address, name: s.name, phone: s.phone, detail: s.detail, note: s.note, cod: s.cod ?? 0, ref: s.ref })), goods: d.goods, weightKg: d.weightKg ?? 0, note: d.note, extraIds: d.extraIds, payBy: d.payBy, voucher: d.voucher || null, at: d.at ?? null, needPin: d.needPin, expectTotal: total })

export default function OrderForm({ d, set, on, setOn, mine, wallet, busy, submit, label, places }: { d: Draft; set: (f: (d: Draft) => Draft) => void; on: number; setOn: (i: number) => void; mine: boolean; wallet?: number; busy: boolean; submit: (total: number) => void; label: string; places?: any[] }) {
  const cat = useCatalog(), quote = useQuote(d, mine), [code, setCode] = useState(d.voucher), [tried, setTried] = useState(false)
  const put = (x: Partial<Draft>) => set(o => ({ ...o, ...x })), stop = (i: number, x: Partial<StopDraft>) => set(o => ({ ...o, stops: o.stops.map((s, j) => j === i ? { ...s, ...x } : s) }))
  const ways: any[] = quote.data?.list ?? [], pick = ways.find(w => w.vehicleTypeId === d.vehicleTypeId), car = (id: number) => cat?.vehicles.find((v: any) => v.id === id)
  const extras = useMemo(() => (cat?.extras ?? []).filter((e: any) => !e.vehicleTypeIds.length || e.vehicleTypeIds.includes(d.vehicleTypeId)), [cat, d.vehicleTypeId])
  useEffect(() => { if (ways.length && !pick) put({ vehicleTypeId: ways.find(w => !w.blocked)?.vehicleTypeId ?? ways[0].vehicleTypeId }) }, [quote.data])
  useEffect(() => { if (d.payBy === 'ReceiverCash' && d.stops.length > 2) put({ payBy: 'SenderCash' }) }, [d.stops.length])
  const why = missing(d), stops = d.stops, near = (stops.find(s => s.lat !== undefined) ?? cat?.regions[0]) as Pt | undefined, tooHeavy = d.weightKg && car(d.vehicleTypeId!)?.maxKg < d.weightKg
  return <><div className="of">
    <div className="switch" role="group" aria-label={tx('Dịch vụ')}>{([['Now', 'Giao ngay', tx('Tìm tài xế liền, đi thẳng')], ['SameDay', tx('Trong ngày'), tx('Gom chuyến lúc {a}, rẻ hơn', { a: cat?.batchAt?.join(', ') ?? '' })]] as const).map(([k, n, t]) => <button type="button" key={k} aria-pressed={d.service === k} onClick={() => put({ service: k, at: undefined })}><b>{n}</b><small>{t}</small></button>)}</div>
    <Road items={stops.map((s, i) => ({ key: s.key, n: i, state: on === i ? 'next' : s.lat !== undefined ? 'Pending' : '', body: <div className="stopbox" onFocus={() => setOn(i)}>
      <div className="line"><AddressIn value={s.address} near={near} places={places} placeholder={i === 0 ? tx('Lấy hàng ở đâu?') : stops.length > 2 ? tx('Giao tới điểm {i}', { i }) : tx('Giao tới đâu?')} onType={address => stop(i, { address, lat: undefined, lng: undefined })} onPick={p => stop(i, { ...p, name: p.name || s.name, phone: p.phone || s.phone, detail: p.detail ?? s.detail })} />{i > 0 && stops.length > 2 && <Tooltip title={tx('Bỏ điểm này')}><Button icon={<DeleteOutlined />} aria-label={tx('Bỏ điểm giao {i}', { i })} onClick={() => { put({ stops: stops.filter((_, j) => j !== i) }); setOn(0) }} /></Tooltip>}</div>
      {s.lat !== undefined && <><div className="two"><Input placeholder={i === 0 ? tx('Tên người gửi') : tx('Tên người nhận')} aria-label={i === 0 ? tx('Tên người gửi') : tx('Tên người nhận')} value={s.name} maxLength={100} status={tried && !s.name.trim() ? 'error' : ''} onChange={e => stop(i, { name: e.target.value })} /><Input placeholder={tx('Số điện thoại')} aria-label={tx('Số điện thoại')} inputMode="tel" value={s.phone} maxLength={20} status={tried && s.phone.replace(/\D/g, '').length < 9 ? 'error' : ''} onChange={e => stop(i, { phone: e.target.value })} /></div>
        <div className={i ? 'two' : ''}><Input placeholder={tx('Lầu, số căn, dặn thêm')} aria-label={tx('Lầu, số căn, dặn thêm')} value={s.detail} maxLength={200} onChange={e => stop(i, { detail: e.target.value })} />{i > 0 && <Num placeholder={tx('Thu hộ (nếu có)')} aria-label={tx('Tiền thu hộ')} suffix={tx('đ')} min={0} value={s.cod ?? null} onChange={cod => stop(i, { cod })} />}</div></>}
    </div> }))} />
    {stops.length < 21 && <div><Button icon={<PlusOutlined />} onClick={() => { put({ stops: [...stops, blankStop()] }); setOn(stops.length) }}>{tx('Thêm điểm giao')}</Button></div>}
    {quote.error && <Alert type="error" title={(quote.error as Error).message} />}
    {!ways.length && !quote.error && cat && <section><h3>{tx('Các loại xe')}</h3><div className="cars">{cat.vehicles.map((v: any) => { const t = cat.tariffs.find((x: any) => x.vehicleTypeId === v.id && x.service === d.service && x.regionId === cat.regions[0]?.id); return t && <button type="button" key={v.id} aria-pressed={d.vehicleTypeId === v.id} onClick={() => put({ vehicleTypeId: v.id })}><Veh icon={v.icon} /><span><b>{v.name}</b><small>{tx('Tới')}{' '}{v.maxKg.toLocaleString('vi-VN')}{' '}{tx('kg, thùng')}{' '}{v.lengthCm} x {v.widthCm} x {v.heightCm} cm</small></span><span className="num" style={{ textAlign: 'right' }}>{vnd(t.baseFee)}<small>{t.baseKm}{' '}{tx('km đầu')}</small></span></button> })}</div></section>}
    {ways.length > 0 && <section><h3>{tx('Chọn xe')}<span className="soft" style={{ fontWeight: 400 }}>: {km(quote.data.distanceM)}{tx(', khoảng')}{' '}{mins(Math.ceil(quote.data.durationS / 60))}{quote.data.estimated && tx(' (ước tính)')}</span></h3>
      <div className="cars" style={{ opacity: quote.isPlaceholderData ? .6 : 1 }}>{ways.map(w => { const v = car(w.vehicleTypeId); return v && <button type="button" key={w.vehicleTypeId} disabled={!!w.blocked} aria-pressed={d.vehicleTypeId === w.vehicleTypeId} onClick={() => set(o => ({ ...o, vehicleTypeId: w.vehicleTypeId, extraIds: o.extraIds.filter(e => { const x = cat.extras.find((y: any) => y.id === e); return !x?.vehicleTypeIds.length || x.vehicleTypeIds.includes(w.vehicleTypeId) }) }))}><Veh icon={v.icon} /><span><b>{v.name}</b><small>{w.blocked ?? tx('Tới {a} kg, thùng {lengthCm} x {widthCm} x {heightCm} cm', { a: v.maxKg.toLocaleString('vi-VN'), lengthCm: v.lengthCm, widthCm: v.widthCm, heightCm: v.heightCm })}</small></span><span className="num">{vnd(w.total)}</span></button> })}</div>
      {car(d.vehicleTypeId!)?.note && <small>{car(d.vehicleTypeId!).note}</small>}</section>}
    {pick && <>
      {extras.length > 0 && <section><h3>{tx('Dịch vụ thêm')}</h3><div className="checks">{extras.map((e: any) => <Checkbox key={e.id} checked={d.extraIds.includes(e.id)} onChange={x => put({ extraIds: x.target.checked ? [...d.extraIds, e.id] : d.extraIds.filter(i => i !== e.id) })}>{e.name}, {e.kind === 'Percent' ? tx('{amount}% cước đường', { amount: e.amount }) : vnd(e.amount)} <small>{e.description}</small></Checkbox>)}</div></section>}
      <section><h3>{tx('Hàng gửi')}</h3><div className="form2" style={{ gap: 8 }}><Input placeholder={tx('Loại hàng, ví dụ: quần áo')} aria-label={tx('Loại hàng')} value={d.goods} maxLength={200} status={tried && !d.goods.trim() ? 'error' : ''} onChange={e => put({ goods: e.target.value })} /><Num placeholder={tx('Cân nặng')} aria-label={tx('Cân nặng')} suffix="kg" min={0} value={d.weightKg ?? null} status={tooHeavy ? 'error' : ''} onChange={weightKg => put({ weightKg })} /><Input className="full" placeholder={tx('Dặn tài xế (nếu có)')} aria-label={tx('Dặn tài xế')} value={d.note} maxLength={500} onChange={e => put({ note: e.target.value })} /></div>{tooHeavy ? <small className="red">{tx('Nặng hơn tải trọng của xe đang chọn.')}</small> : null}</section>
      <section><h3>{tx('Thời gian và thanh toán')}</h3><div className="form2" style={{ gap: 8 }}>
        {d.service === 'Now' ? <DatePicker style={{ width: '100%' }} showTime={{ format: 'HH:mm', minuteStep: 5 }} format="HH:mm DD/MM" placeholder={tx('Lấy hàng ngay')} aria-label={tx('Giờ lấy hàng')} needConfirm={false} value={d.at ? dayjs(d.at) : null} minDate={dayjs()} maxDate={dayjs().add(7, 'day')} onChange={v => put({ at: v ? v.format('YYYY-MM-DDTHH:mm:00') + '+07:00' : undefined })} /> : <Input value={tx('Lấy trong đợt gom gần nhất ({a})', { a: cat?.batchAt?.join(', ') })} readOnly aria-label={tx('Giờ lấy hàng')} />}
        <Select aria-label={tx('Thanh toán')} value={d.payBy} onChange={payBy => put({ payBy })} options={[{ value: 'SenderCash', label: tx('Người gửi trả tiền mặt') }, { value: 'ReceiverCash', label: tx('Người nhận trả tiền mặt'), disabled: stops.length > 2 }, ...mine || wallet !== undefined ? [{ value: 'Wallet', label: tx('Trừ ví{a}', { a: wallet !== undefined ? ` (còn ${vnd(wallet)})` : '' }) }] : []]} />
        <Input.Search placeholder={tx('Mã giảm giá')} aria-label={tx('Mã giảm giá')} enterButton={tx('Dùng')} value={code} maxLength={30} onChange={e => { setCode(e.target.value.toUpperCase()); if (!e.target.value) put({ voucher: '' }) }} onSearch={v => put({ voucher: v.trim().toUpperCase() })} />
        <Checkbox checked={d.needPin} onChange={e => put({ needPin: e.target.checked })}>{tx('Người nhận đọc mã mới giao')}</Checkbox></div>
        {pick.voucherNote && <small className="red">{pick.voucherNote}</small>}</section>
      <Fare q={pick} /></>}
  </div>
  <div className="pay"><div>{pick ? <><small>{tx('Tổng cước')}</small><b>{vnd(pick.total)}</b></> : <small>{why}</small>}</div><Button type="primary" size="large" loading={busy} disabled={!pick || quote.isPlaceholderData || !!pick.blocked} onClick={() => { setTried(true); if (!why) submit(pick.total) }}>{label}</Button></div>{tried && why && pick && <p className="red" style={{ padding: '0 18px 10px', background: '#fff', margin: 0 }}>{why}.</p>}</>
}
export const Fare = ({ q }: { q: any }) => <table className="money"><tbody>
  <tr><td>{tx('Cước đường')}</td><td>{vnd(q.road)}</td></tr>{q.stops > 0 && <tr><td>{tx('Điểm giao thêm')}</td><td>{vnd(q.stops)}</td></tr>}{q.extras.map((e: any) => <tr key={e.extraId}><td>{e.name}</td><td>{vnd(e.amount)}</td></tr>)}{q.peak > 0 && <tr><td>{q.peakName}{tx(', tăng')}{' '}{q.peakPercent}%</td><td>{vnd(q.peak)}</td></tr>}{q.discount > 0 && <tr className="green"><td>{tx('Mã giảm giá')}</td><td>-{vnd(q.discount)}</td></tr>}<tr className="due"><td>{tx('Tổng cước')}</td><td>{vnd(q.total)}</td></tr></tbody></table>
