import { useState } from 'react'
import { useParams, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { App, Button, Input, Rate, Result } from 'antd'
import { open } from '../api'
import { OrderMap, OrderMoney, OrderRoad } from '../orderview'
import { DriverBox, StatusLine } from './Orders'
import { vnd } from '../ui'

/** Trang theo dõi mở bằng liên kết, không cần tài khoản. */
export default function Track() {
  const { code } = useParams(), k = useSearchParams()[0].get('k') ?? '', { message } = App.useApp(), [stars, setStars] = useState(5), [say, setSay] = useState('')
  const q = useQuery<any>({ queryKey: ['track', code, k], queryFn: () => open('GET', `/track/${code}?k=${encodeURIComponent(k)}`), refetchInterval: 5000 })
  if (q.error) return <Result status="warning" title="Liên kết không đúng hoặc thiếu ký tự." subTitle="Hãy mở lại đúng liên kết trong tin nhắn của người gửi." />
  if (!q.data) return null
  const { order: o, photos, hotline } = q.data, one = o.fare === null
  const shot = async (id: string) => URL.createObjectURL(await (await fetch(`/api/public/track/${code}/files/${id}?k=${encodeURIComponent(k)}`)).blob())
  return <><header className="top"><a className="brand" href="/">ShipHub</a><span className="num">{o.code}</span></header><main className="desk"><div className="sheet"><div className="sheet-in"><h1>{one ? 'Đơn đang gửi tới bạn' : 'Theo dõi đơn'}</h1><StatusLine o={o} /><DriverBox d={o.driver} v={o.vehicle} />
    {one && o.stops.filter((s: any) => s.seq > 0 && s.status !== 'Done').map((s: any) => (s.cod > 0 || o.due > 0) && <div key={s.id} className="askfee"><span>Chuẩn bị tiền mặt</span><b className="num">{vnd(s.cod + (o.due ?? 0))}</b></div>)}
    <OrderRoad o={o} photos={photos} shot={shot} />{!one && <OrderMoney o={o} />}
    {o.status === 'Completed' && !o.stars && (!one || o.payBy === 'ReceiverCash') && <section><h3>Chuyến này thế nào?</h3><Rate value={stars} onChange={setStars} /><Input aria-label="Nhận xét" placeholder="Nhận xét (không bắt buộc)" value={say} onChange={e => setSay(e.target.value)} style={{ margin: '8px 0' }} /><Button type="primary" onClick={async () => { try { await open('POST', `/track/${code}/rate?k=${encodeURIComponent(k)}`, { stars, review: say }); message.success('Cảm ơn bạn đã đánh giá.'); q.refetch() } catch (e) { message.error((e as Error).message) } }}>Gửi đánh giá</Button></section>}
    <p className="soft">Cần hỗ trợ, gọi {hotline}.</p></div></div><div className="stage"><OrderMap o={o} /></div></main></>
}
