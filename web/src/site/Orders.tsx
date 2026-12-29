import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { App, Button, Input, Modal, Rate, Segmented, Select } from 'antd'
import { orderStatus, service, Tag, useGet, useList, useSend, vnd, when, Ask, Load, None, payBy, km, Attach, mins, ticketKind, options } from '../ui'
import { OrderMap, OrderMoney, OrderRoad, Steps, trackUrl } from '../orderview'
import { Veh } from '../marks'

const whys = ['Đặt nhầm địa chỉ', 'Không cần giao nữa', 'Chờ lâu quá', 'Muốn đổi loại xe']
export function StatusLine({ o }: { o: any }) {
  const text = o.status === 'Searching' ? `Đang tìm tài xế gần bạn, từ ${when(o.searchAt)}` : o.status === 'Waiting' ? o.service === 'SameDay' ? 'Đơn vào đợt gom gần nhất' : `Bắt đầu tìm tài xế trước ${when(o.scheduledAt)}` : o.status === 'Cancelled' ? o.cancelReason : o.status === 'Completed' ? `Xong lúc ${when(o.doneAt)}` : o.eta != null ? `Tới điểm kế tiếp sau khoảng ${mins(o.eta)}` : ''
  return <div className={`state ${o.status}`}><b>{orderStatus[o.status]}</b><span>{text}</span></div>
}
export const DriverBox = ({ d, v }: { d: any; v: any }) => d && <div className="driver"><Veh icon={v.icon} /><div><b>{d.fullName}</b><small>{d.vehicleName}, {Number(d.rating).toLocaleString('vi-VN')} sao{d.ratingCount > 0 && ` (${d.ratingCount})`}</small></div><div className="plate2">{d.plate}</div>{!d.phone.includes('*') && <Button href={`tel:${d.phone}`}>Gọi {d.phone}</Button>}</div>

function One({ id }: { id: string }) {
  const q = useGet<any>(`/orders/${id}`, 4000), { send, busy } = useSend(), { message } = App.useApp(), nav = useNavigate(), [stars, setStars] = useState(5), [say, setSay] = useState(''), [help, setHelp] = useState(false), [kind, setKind] = useState('Late'), [text, setText] = useState('')
  const copy = (u: string) => navigator.clipboard?.writeText(u).then(() => message.success('Đã chép liên kết.'), () => message.info(u))
  return <Load q={q}>{({ order: o, photos, events }) => { const open = !['Completed', 'Cancelled'].includes(o.status); return <main className="desk"><div className="sheet"><div className="sheet-in"><div><Link to="/don">Tất cả đơn</Link></div><h1 className="num">{o.code}</h1><StatusLine o={o} /><DriverBox d={o.driver} v={o.vehicle} />
    {o.tollFees.filter((f: any) => f.status === 'Pending').map((f: any) => <div key={f.id} className="askfee"><span>Tài xế khai <b>{f.name} {vnd(f.amount)}</b></span><span><Button size="small" type="primary" loading={busy} onClick={() => send('POST', `/orders/${o.id}/tolls/${f.id}?yes=true`, undefined, 'Đã đồng ý.')}>Đồng ý trả</Button> <Button size="small" onClick={() => send('POST', `/orders/${o.id}/tolls/${f.id}?yes=false`, undefined, 'Đã từ chối.')}>Từ chối</Button></span></div>)}
    {o.status === 'Completed' && !o.stars && <section><h3>Chuyến này thế nào?</h3><Rate value={stars} onChange={setStars} /><Input placeholder="Nhận xét (không bắt buộc)" value={say} maxLength={300} onChange={e => setSay(e.target.value)} style={{ margin: '8px 0' }} /><Button type="primary" loading={busy} onClick={() => send('POST', `/orders/${o.id}/rate`, { stars, review: say }, 'Cảm ơn bạn đã đánh giá.')}>Gửi đánh giá</Button></section>}
    {o.stars && <p>Bạn đã cho {o.stars} sao. {o.review}</p>}
    <OrderRoad o={o} photos={photos} />
    <section><h3>{o.goods}</h3><p className="soft">{service[o.service]}, {o.vehicle.name}, {km(o.distanceM)}{o.estimated && ' (ước tính)'}. {payBy[o.payBy]}.{o.note && ` Dặn: ${o.note}`}</p>{open && !['Delivering', 'Returning'].includes(o.status) && <Attach owner={`goods:${o.id}`} label="Thêm ảnh hàng" />}<OrderMoney o={o} /></section>
    {open && <section><h3>Gửi người nhận liên kết theo dõi</h3>{o.stops.filter((s: any) => s.seq).map((s: any) => <div className="share" key={s.id}><span>{s.name}</span><Button size="small" onClick={() => copy(trackUrl(o, s.key))}>Chép liên kết</Button></div>)}</section>}
    <section className="acts">{open && !['Delivering', 'Returning'].includes(o.status) && <Ask title="Hủy đơn này?" text={o.cancelCost > 0 ? <>Tài xế đã tới hoặc đang trên đường. Phí hủy <b>{vnd(o.cancelCost)}</b> trừ vào ví.</> : 'Hủy lúc này không mất phí.'} reason="Lý do hủy" ok="Hủy đơn" danger extra={<div className="chips">{whys.map(w => <Button key={w} size="small" onClick={() => send('POST', `/orders/${o.id}/cancel`, { reason: w }, 'Đã hủy đơn.')}>{w}</Button>)}</div>} onOk={r => send('POST', `/orders/${o.id}/cancel`, { reason: r }, 'Đã hủy đơn.')}>{f => <Button danger onClick={f}>Hủy đơn</Button>}</Ask>}<Button onClick={() => setHelp(true)}>Báo vấn đề</Button></section>
    <details><summary>Diễn biến</summary><Steps list={events} /></details></div></div><div className="stage"><OrderMap o={o} /></div>
    <Modal open={help} title={`Báo vấn đề đơn ${o.code}`} okText="Gửi" cancelText="Quay lại" confirmLoading={busy} okButtonProps={{ disabled: !text.trim() }} onCancel={() => setHelp(false)} onOk={async () => { const r = await send('POST', '/tickets', { kind, text, orderId: o.id }, null); if (r) { setHelp(false); nav(`/ho-tro?id=${r.data.id}`) } }}><Select style={{ width: '100%', marginBottom: 8 }} aria-label="Loại vấn đề" value={kind} onChange={setKind} options={options(ticketKind)} /><Input.TextArea rows={4} maxLength={1500} aria-label="Nội dung" placeholder="Chuyện gì đã xảy ra?" value={text} onChange={e => setText(e.target.value)} /></Modal></main> }}</Load>
}
export default function Orders() {
  const { id } = useParams(), nav = useNavigate(), [tab, setTab] = useState('open'), [q, setQ] = useState('')
  const list = useList(id ? '/orders?tab=open' : `/orders?tab=${tab}&q=${encodeURIComponent(q)}`, 30)
  if (id) return <One id={id} key={id} />
  return <main className="narrow"><div className="head"><h1>Đơn hàng</h1><Button type="primary" onClick={() => nav('/')}>Đặt đơn mới</Button></div>
    <div className="bar"><Segmented value={tab} onChange={v => setTab(v as string)} options={[{ value: 'open', label: 'Đang giao' }, { value: 'done', label: 'Hoàn tất' }, { value: 'cancelled', label: 'Đã hủy' }, { value: 'all', label: 'Tất cả' }]} /><Input.Search placeholder="Mã đơn, mã shop, tên, số điện thoại" allowClear onSearch={setQ} style={{ maxWidth: 330 }} /></div>
    {list.data && <div className="list">{list.data.items.map((o: any) => <Link key={o.id} to={`/don/${o.id}`}><Veh icon={o.icon} /><div><b className="num">{o.code}</b> <Tag v={o.status} m={orderStatus} /><div className="cut">{o.to}{o.drops > 1 && ` và ${o.drops - 1} điểm khác`}</div><small>{when(o.createdAt)}, {service[o.service].toLowerCase()}, {o.goods}</small></div><div className="num right"><b>{vnd(o.due)}</b>{o.codTotal > 0 && <small>Thu hộ {vnd(o.codTotal)}</small>}</div></Link>)}{!list.data.items.length && <None text={tab === 'open' ? 'Không có đơn nào đang giao.' : 'Không có đơn nào.'} />}</div>}
    {list.data?.total > 30 && <Pager list={list} />}</main>
}
const Pager = ({ list }: { list: any }) => { const p = list.grid.pagination; return p && <div className="acts center">{p.current > 1 && <Button onClick={() => p.onChange(p.current - 1)}>Trang trước</Button>} <span>Trang {p.current}</span> {p.current * p.pageSize < p.total && <Button onClick={() => p.onChange(p.current + 1)}>Trang sau</Button>}</div> }
