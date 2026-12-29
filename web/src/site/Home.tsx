import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { App, Select } from 'antd'
import { decode } from '../map'
import OrderForm, { blankDraft, draftMarks, pickOnMap, toOrder, useCatalog, useQuote, type Draft } from '../orderform'
import { Veh } from '../marks'
import { useGet, useSend, vnd } from '../ui'
import { useMe } from './Site'

const MapView = lazy(() => import('../map'))
const key = 'ship.draft'
/** Đơn đang nhập giữ trong phiên trình duyệt, để đăng nhập giữa chừng không mất. */
const kept = (): Draft | null => { try { const s = sessionStorage.getItem(key); return s ? JSON.parse(s) : null } catch { return null } }
const keep = (d: Draft | null) => { try { d ? sessionStorage.setItem(key, JSON.stringify(d)) : sessionStorage.removeItem(key) } catch { /* bỏ qua */ } }

function Prices() {
  const cat = useCatalog(), [region, setRegion] = useState<number>(), at = region ?? cat?.regions[0]?.id
  if (!cat) return null
  const rows = cat.tariffs.filter((t: any) => t.regionId === at).map((t: any) => ({ ...t, v: cat.vehicles.find((v: any) => v.id === t.vehicleTypeId) })).filter((t: any) => t.v).sort((a: any, b: any) => a.v.sortOrder - b.v.sortOrder || a.service.localeCompare(b.service))
  return <section className="wide"><div className="head"><h2>Bảng giá</h2><Select aria-label="Khu vực" value={at} onChange={setRegion} options={cat.regions.map((r: any) => ({ value: r.id, label: r.name }))} style={{ minWidth: 190 }} /></div>
    <div className="scroll"><table className="prices"><thead><tr><th>Xe</th><th>Dịch vụ</th><th>Mở cửa</th><th>Mỗi km tiếp theo</th><th>Mỗi điểm thêm</th></tr></thead><tbody>{rows.map((t: any, i: number) => <tr key={i}><td><Veh icon={t.v.icon} /> <b>{t.v.name}</b></td><td>{t.service === 'Now' ? 'Giao ngay' : 'Trong ngày'}</td><td className="num"><b>{vnd(t.baseFee)}</b><small> gồm {t.baseKm} km</small></td><td>{t.tiers.map((x: any, j: number) => <div key={j} className="num">{vnd(x.price)}<small>{x.to ? ` tới km ${x.to}` : t.tiers.length > 1 ? ' sau đó' : ''}</small></div>)}</td><td className="num">{vnd(t.stopFee)}</td></tr>)}</tbody></table></div>
    <p className="soft">Giá tăng theo giờ cao điểm, nếu có, hiện rõ trước khi đặt. Cầu đường và phí gửi xe tính theo thực tế, bạn duyệt mới thu. Hủy miễn phí trong {cat.cancelFreeMinutes} phút sau khi có tài xế, sau đó {vnd(cat.cancelFee)}.</p></section>
}

export default function Home() {
  const nav = useNavigate(), { me, signed } = useMe(), { message } = App.useApp(), { send, busy } = useSend(), cat = useCatalog()
  const [d, setRaw] = useState<Draft>(() => kept() ?? blankDraft()), [on, setOn] = useState(0), quote = useQuote(d, signed)
  const set = (f: (d: Draft) => Draft) => setRaw(o => { const n = f(o); keep(n); return n })
  const places = useGet<any[]>(signed ? '/places' : null).data
  // Đã đăng nhập thì điền sẵn người gửi.
  useEffect(() => { if (me && !d.stops[0].name && !d.stops[0].phone) set(o => ({ ...o, stops: o.stops.map((s, i) => i ? s : { ...s, name: me.profile.name, phone: me.profile.phone }) })) }, [me?.profile.id])
  const marks = useMemo(() => draftMarks(d, on, set), [d.stops, on]), way = d.stops.every(s => s.lat !== undefined) ? quote.data?.line : null
  const lines = useMemo(() => way ? [{ id: 'way', points: decode(way), color: '#C2185B', dash: quote.data?.estimated }] : [], [way])
  return <><main className="desk"><div className="sheet"><div className="sheet-in"><h1>Gửi gì, tới đâu?</h1>
    <OrderForm d={d} set={set} on={on} setOn={setOn} mine={signed} wallet={me ? Math.max(0, me.wallet + me.profile.creditLimit) : undefined} busy={busy} places={places} label={signed ? 'Đặt đơn' : 'Đăng nhập để đặt'} submit={async total => {
      if (!signed) { nav('/dang-nhap', { state: { next: '/' } }); return }
      const r = await send('POST', '/orders', toOrder(d, total), null)
      if (r) { keep(null); setRaw(blankDraft()); message.success(`Đã đặt đơn ${r.data.code}.`); nav(`/don/${r.data.id}`) }
    }} /></div></div>
    <div className="stage"><Suspense fallback={<div className="map" />}><MapView marks={marks} lines={lines} center={cat?.regions[0]} fit={d.stops.map(s => s.lat).join() + !!way} onClick={p => { pickOnMap(set, on, p); if (on === 0 && d.stops[1]?.lat === undefined) setOn(1) }} label="Chọn điểm trên bản đồ" /></Suspense><p className="tip">{d.stops[on]?.lat === undefined ? `Bấm lên bản đồ để chọn ${on === 0 ? 'điểm lấy hàng' : `điểm giao${d.stops.length > 2 ? ` thứ ${on}` : ''}`}` : 'Kéo cột mốc để chỉnh cho đúng cửa'}</p></div></main>
    <Prices />
    <section className="wide duo"><div><h2>Bán hàng mỗi ngày</h2><p>Dán danh sách đơn từ Excel, chọn giao trong ngày để gom tuyến, xem từng đồng thu hộ đang ở đâu. Phần mềm bán hàng nối thẳng bằng khóa kết nối.</p>{!signed && <Link to="/dang-ky">Tạo tài khoản shop</Link>}</div><div><h2>Có xe và muốn chạy</h2><p>Xe máy, ba gác, van hay xe tải đều được. App báo tiền thực nhận trước khi bạn bấm nhận đơn.</p><Link to="/tai-xe">Đăng ký tài xế</Link></div></section></>
}
