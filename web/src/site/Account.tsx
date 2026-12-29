import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { App, Button, Form, Input, Popconfirm, Typography } from 'antd'
import { call, token } from '../api'
import { AddressIn } from '../orderform'
import { banks, Load, search, useGet, useSend } from '../ui'
import { Select } from 'antd'
import { useMe } from './Site'

function Places() {
  const q = useGet<any[]>('/places'), { send, busy } = useSend(), [v, setV] = useState<any>({ address: '' })
  return <section className="panel"><h2>Sổ địa chỉ</h2><Load q={q}>{l => <div className="list">{l.map((p: any) => <div key={p.id}><div><b>{p.label}</b><div>{p.address}{p.detail && `, ${p.detail}`}</div><small>{p.name} {p.phone}</small></div><Popconfirm title="Xóa địa chỉ này?" okText="Xóa" cancelText="Quay lại" onConfirm={() => send('DELETE', `/places/${p.id}`, undefined, 'Đã xóa.')}><Button size="small">Xóa</Button></Popconfirm></div>)}</div>}</Load>
    <div className="form2" style={{ gap: 8, marginTop: 12 }}><Input placeholder="Tên gợi nhớ, ví dụ: Kho Tân Bình" aria-label="Tên gợi nhớ" value={v.label ?? ''} onChange={e => setV({ ...v, label: e.target.value })} /><AddressIn value={v.address} placeholder="Địa chỉ" onType={address => setV({ ...v, address, lat: undefined })} onPick={p => setV({ ...v, ...p })} /><Input placeholder="Người liên hệ" aria-label="Người liên hệ" value={v.name ?? ''} onChange={e => setV({ ...v, name: e.target.value })} /><Input placeholder="Số điện thoại" aria-label="Số điện thoại" value={v.phone ?? ''} onChange={e => setV({ ...v, phone: e.target.value })} /></div><Button style={{ marginTop: 8 }} loading={busy} disabled={!v.label || v.lat === undefined} onClick={async () => { if (await send('POST', '/places', v, 'Đã thêm địa chỉ.')) setV({ address: '' }) }}>Thêm địa chỉ</Button></section>
}
function Connect({ p }: { p: any }) {
  const { send, busy } = useSend(), [key, setKey] = useState(''), [url, setUrl] = useState(p.webhookUrl), [secret, setSecret] = useState('')
  return <section className="panel"><h2>Nối phần mềm bán hàng</h2><p>Phần mềm gọi <code>POST /api/open/orders</code> kèm tiêu đề <code>X-Api-Key</code>. Khóa đang dùng: <b>{p.apiKeyHint || 'chưa tạo'}</b></p>{key && <p className="warn">Chép khóa này ngay, trang sẽ không hiện lại: <Typography.Text copyable code>{key}</Typography.Text></p>}
    <Popconfirm title={p.apiKeyHint ? 'Khóa cũ sẽ ngừng hoạt động. Tạo khóa mới?' : 'Tạo khóa kết nối?'} okText="Tạo khóa" cancelText="Quay lại" onConfirm={async () => { const r = await send('POST', '/api-key', undefined, null); if (r) setKey(r.data.key) }}><Button loading={busy}>{p.apiKeyHint ? 'Đổi khóa' : 'Tạo khóa'}</Button></Popconfirm>
    <h3 style={{ margin: '18px 0 6px' }}>Nhận tin khi đơn đổi trạng thái</h3><Input.Search aria-label="Địa chỉ nhận tin" placeholder="https://" value={url} onChange={e => setUrl(e.target.value)} enterButton="Lưu" onSearch={async v => { const r = await send('PUT', '/webhook', { url: v }); if (r) setSecret(r.data.secret ?? '') }} />{secret && <p className="warn" style={{ marginTop: 8 }}>Khóa kiểm chữ ký (HMAC-SHA256, tiêu đề X-ShipHub-Signature): <Typography.Text copyable code>{secret}</Typography.Text></p>}</section>
}
export default function Account() {
  const { me, out } = useMe(), { send, busy } = useSend(), { message } = App.useApp(), qc = useQueryClient(), [pw] = Form.useForm()
  if (!me) return null
  const p = me.profile, F = (n: string, l: string, x: any = {}) => <Form.Item name={n} label={l} {...x}><Input maxLength={200} /></Form.Item>
  return <main className="narrow"><div className="head"><h1>Tài khoản</h1><Button onClick={out}>Đăng xuất</Button></div>
    <section className="panel"><Form layout="vertical" className="form2" initialValues={{ ...p, bankBin: p.bankBin || undefined }} onFinish={v => send('PUT', '/profile', v)}>{F('name', 'Họ tên hoặc tên shop', { rules: [{ required: true, message: 'Nhập tên' }] })}<Form.Item label="Số điện thoại"><Input value={p.phone} disabled /></Form.Item>{F('email', 'Email nhận hóa đơn')}{F('address', 'Địa chỉ')}{F('invoiceName', 'Tên trên hóa đơn')}{F('taxCode', 'Mã số thuế')}
      <h3 className="full">Tài khoản nhận tiền thu hộ</h3><Form.Item name="bankBin" label="Ngân hàng"><Select showSearch={search} allowClear options={banks} /></Form.Item>{F('bankAccount', 'Số tài khoản')}{F('bankHolder', 'Chủ tài khoản', { className: 'full' })}<Button type="primary" htmlType="submit" loading={busy}>Lưu</Button></Form></section>
    <Places />{p.kind !== 'Person' && <Connect p={p} />}
    <section className="panel"><h2>Đổi mật khẩu</h2><Form form={pw} layout="vertical" className="form2" onFinish={async v => { try { token.set((await call('POST', '/change-password', { current: v.current, new: v.next })).token); message.success('Đã đổi mật khẩu.'); pw.resetFields(); qc.invalidateQueries() } catch (e) { message.error((e as Error).message) } }}><Form.Item name="current" label="Mật khẩu hiện tại" rules={[{ required: true, message: 'Nhập mật khẩu hiện tại' }]}><Input.Password autoComplete="current-password" /></Form.Item><Form.Item name="next" label="Mật khẩu mới" rules={[{ required: true, min: 8, message: 'Ít nhất 8 ký tự' }]}><Input.Password autoComplete="new-password" /></Form.Item><Button htmlType="submit">Đổi mật khẩu</Button></Form></section></main>
}
