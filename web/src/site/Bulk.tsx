import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Alert, App, Button, Input, Segmented, Select } from 'antd'
import { call, open } from '../api'
import { AddressIn, useCatalog } from '../orderform'
import { Grid, Num, useGet, vnd } from '../ui'
import { useMe } from './Site'

interface Row { id: number; name: string; phone: string; address: string; cod: number; ref: string; goods: string; lat?: number; lng?: number; found?: string; total?: number; note?: string; code?: string; orderId?: number }
const digits = (s = '') => Number(s.replace(/[^\d]/g, '')) || 0
/** Đọc bảng dán từ Excel: Tên, Điện thoại, Địa chỉ, Thu hộ, Mã đơn, Loại hàng. */
const parse = (text: string): Row[] => text.split(/\r?\n/).map(l => l.split(l.includes('\t') ? '\t' : ';').map(x => x.trim())).filter(c => c.length >= 3 && /\d{8,}/.test((c[1] ?? '').replace(/\D/g, ''))).slice(0, 200).map((c, id) => ({ id, name: c[0], phone: c[1], address: c[2], cod: digits(c[3]), ref: c[4] ?? '', goods: c[5] ?? '' }))

export default function Bulk() {
  const { me } = useMe(), cat = useCatalog(), { message } = App.useApp(), places = useGet<any[]>('/places').data
  const [from, setFrom] = useState<any>({ address: '' }), [text, setText] = useState(''), [rows, setRows] = useState<Row[]>([]), [busy, setBusy] = useState(''), [service, setService] = useState('SameDay'), [goods, setGoods] = useState('Hàng shop'), [pay, setPay] = useState('Wallet')
  const car = cat?.vehicles[0]?.id, ready = rows.filter(r => r.lat !== undefined && !r.code), sum = ready.reduce((a, r) => a + (r.total ?? 0), 0)
  const price = async (r: Row): Promise<Row> => { try { const q = await call('POST', '/quote', { stops: [{ lat: from.lat, lng: from.lng }, { lat: r.lat, lng: r.lng }], service, vehicleTypeId: car }); const x = q.list[0]; return { ...r, total: x.total, note: x.blocked ?? '' } } catch (e) { return { ...r, total: undefined, note: (e as Error).message } } }
  const locate = async () => {
    const list = parse(text); if (!list.length) { message.error('Chưa đọc được dòng nào. Mỗi dòng cần tên, điện thoại, địa chỉ.'); return }
    setRows(list)
    for (const [i, r] of list.entries()) { setBusy(`Đang tìm địa chỉ ${i + 1} trên ${list.length}`); try { const h = (await open('GET', `/places?q=${encodeURIComponent(r.address)}&lat=${from.lat}&lng=${from.lng}`))[0]; list[i] = h ? await price({ ...r, lat: h.lat, lng: h.lng, found: [h.name, h.address].filter(Boolean).join(', ') }) : { ...r, note: 'Không thấy địa chỉ, hãy tìm lại' } } catch (e) { list[i] = { ...r, note: (e as Error).message } } setRows([...list]) }
    setBusy('')
  }
  const send = async () => {
    setBusy('Đang tạo đơn')
    try {
      const res = await call('POST', '/orders/bulk', { orders: ready.map(r => ({ vehicleTypeId: car, service, goods: r.goods || goods, weightKg: 1, payBy: pay, stops: [{ lat: from.lat, lng: from.lng, address: from.address, detail: from.detail, name: from.name || me!.profile.name, phone: from.phone || me!.profile.phone }, { lat: r.lat, lng: r.lng, address: r.address, name: r.name, phone: r.phone, cod: r.cod, ref: r.ref }] })) })
      setRows(rs => rs.map(r => { const i = ready.findIndex(x => x.id === r.id); return i < 0 ? r : res[i].error ? { ...r, note: res[i].error } : { ...r, code: res[i].code, orderId: res[i].id, note: '' } }))
      const ok = res.filter((x: any) => !x.error).length; message[ok ? 'success' : 'error'](`Đã tạo ${ok} trên ${res.length} đơn.`)
    } catch (e) { message.error((e as Error).message) }
    setBusy('')
  }
  return <main className="wide"><h1>Nhập nhiều đơn</h1><div className="cols2"><section className="panel"><h2>1. Nơi lấy hàng và danh sách</h2><AddressIn value={from.address} places={places} placeholder="Lấy hàng ở đâu?" onType={address => setFrom({ ...from, address, lat: undefined })} onPick={p => setFrom({ ...from, ...p })} />
    <p className="soft" style={{ margin: '10px 0 6px' }}>Dán thẳng từ Excel theo thứ tự cột: Tên người nhận, Điện thoại, Địa chỉ, Thu hộ, Mã đơn, Loại hàng. Ba cột sau có thể để trống.</p>
    <Input.TextArea rows={7} aria-label="Danh sách đơn" value={text} onChange={e => setText(e.target.value)} placeholder={'Chị Hoa\t0909123456\t12 Lê Lợi, Bến Thành\t350000\tDH1001\tÁo khoác'} /></section>
    <section className="panel"><h2>2. Cách giao</h2><Segmented block value={service} onChange={v => { setService(v as string); setRows([]) }} options={[{ value: 'SameDay', label: 'Trong ngày' }, { value: 'Now', label: 'Giao ngay' }]} /><Select style={{ width: '100%', margin: '10px 0' }} aria-label="Thanh toán" value={pay} onChange={setPay} options={[{ value: 'Wallet', label: `Trừ ví (còn ${vnd(me?.wallet)})` }, { value: 'SenderCash', label: 'Trả tiền mặt khi tài xế tới lấy' }, { value: 'ReceiverCash', label: 'Người nhận trả cước' }]} /><Input aria-label="Loại hàng mặc định" value={goods} onChange={e => setGoods(e.target.value)} addonBefore="Loại hàng" /><Button type="primary" block style={{ marginTop: 12 }} disabled={from.lat === undefined || !text.trim()} loading={!!busy} onClick={locate}>{busy || 'Tìm địa chỉ và tính cước'}</Button></section></div>
    {rows.length > 0 && <section className="panel"><h2>3. Kiểm tra rồi đặt</h2><Alert type="info" title="Xem kỹ cột “Vị trí tìm được”. Địa chỉ sai thì tìm lại ngay trong ô." style={{ marginBottom: 12 }} /><Grid dataSource={rows} pagination={false} cols={[{ title: 'Người nhận', dataIndex: 'name', render: (v, r) => <>{v}<small style={{ display: 'block' }}>{r.phone}</small></> }, { title: 'Địa chỉ', dataIndex: 'address', width: 230 }, { title: 'Vị trí tìm được', key: 'f', width: 330, render: (_, r) => r.code ? r.found : <AddressIn value={r.found ?? ''} near={from} placeholder="Tìm vị trí" onType={found => setRows(rs => rs.map(x => x.id === r.id ? { ...x, found, lat: undefined, total: undefined } : x))} onPick={async p => { const n = await price({ ...r, lat: p.lat, lng: p.lng, found: p.address }); setRows(rs => rs.map(x => x.id === r.id ? n : x)) }} /> }, { title: 'Thu hộ', dataIndex: 'cod', money: true, render: (v, r) => r.code ? vnd(v) : <Num value={v} min={0} aria-label="Thu hộ" style={{ width: 120 }} onChange={cod => setRows(rs => rs.map(x => x.id === r.id ? { ...x, cod: cod ?? 0 } : x))} /> }, { title: 'Mã shop', dataIndex: 'ref' }, { title: 'Cước', dataIndex: 'total', money: true }, { title: '', key: 'x', render: (_, r) => r.code ? <Link to={`/don/${r.orderId}`}>{r.code}</Link> : <span className="red">{r.note}</span> }]} />
      <div className="acts" style={{ marginTop: 14, justifyContent: 'flex-end' }}><span>{ready.length} đơn, tổng cước <b className="num">{vnd(sum)}</b></span><Button type="primary" size="large" disabled={!ready.length || !!busy} onClick={send}>Đặt {ready.length} đơn</Button></div></section>}</main>
}
