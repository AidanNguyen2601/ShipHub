import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Button, Switch } from 'antd'
import { Load, None, useGet, useSend, when } from '../ui'
import { useMe } from './Site'

const to = (n: any) => n.kind === 'Order' && n.orderId ? `/don/${n.orderId}` : n.kind === 'Ticket' && n.ticketId ? `/ho-tro?id=${n.ticketId}` : n.kind === 'Money' ? '/vi' : '/thong-bao'
export default function Notices() {
  const [page, setPage] = useState(1), q = useGet<any>(`/notices?page=${page}`, 20_000), { send, busy } = useSend(), { me } = useMe()
  return <main className="narrow"><Load q={q}>{r => <><div className="head"><h1>Thông báo</h1>{r.unread > 0 && <Button loading={busy} onClick={() => send('POST', '/notices/read', {}, null)}>Đánh dấu đã đọc hết</Button>}</div>
    <div className="list mail">{r.list.items.map((n: any) => <Link key={n.id} to={to(n)} className={n.read ? '' : 'new'} onClick={() => { if (!n.read) send('POST', '/notices/read', { id: n.id }, null) }}><div><b>{n.title}</b><div>{n.body}</div></div><small className="nowrap">{when(n.at)}</small></Link>)}{!r.list.items.length && <None text="Chưa có thông báo. Tin về đơn, ví và khiếu nại sẽ nằm ở đây." />}</div>
    {r.list.total > 30 && <div className="acts center"><Button disabled={page <= 1} onClick={() => setPage(page - 1)}>Mới hơn</Button><Button disabled={page * 30 >= r.list.total} onClick={() => setPage(page + 1)}>Cũ hơn</Button></div>}</>}</Load>
    {me && <section className="panel"><label className="quiet"><Switch checked={me.profile.quietPush} loading={busy} onChange={v => send('PUT', '/quiet', { quiet: v })} /><span><b>App chỉ báo việc cần tôi xử lý</b><br />Tài xế tới lấy hàng, giao không được, duyệt phí, tiền về. Tin khác vẫn nằm ở trang này.</span></label></section>}</main>
}
