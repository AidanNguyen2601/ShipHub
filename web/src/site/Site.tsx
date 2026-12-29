import { createContext, lazy, Suspense, useContext, useEffect, useState } from 'react'
import { Link, NavLink, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { Alert, App as AntApp, Button, ConfigProvider, Form, Input, Radio, Select, Spin } from 'antd'
import viVN from 'antd/locale/vi_VN'
import { open, setOnExpired, token } from '../api'
import { useCatalog } from '../orderform'
import { useGet, vnd } from '../ui'
import Home from './Home'
import './site.css'

const Orders = lazy(() => import('./Orders')), Wallet = lazy(() => import('./Wallet')), Account = lazy(() => import('./Account')), Bulk = lazy(() => import('./Bulk')), Help = lazy(() => import('./Help')), Notices = lazy(() => import('./Notices')), Track = lazy(() => import('./Track'))
interface Who { profile: any; wallet: number; cod: number; open: number; unread: number }
export const Me = createContext<{ me: Who | null; signed: boolean; enter: (t: string) => void; out: () => void }>(null!)
export const useMe = () => useContext(Me)
export const theme = { token: { colorPrimary: '#C2185B', colorLink: '#C2185B', colorSuccess: '#22744A', colorWarning: '#EBA900', colorError: '#B4380C', colorTextBase: '#2F2833', borderRadius: 3, fontFamily: "'Overpass', sans-serif", fontSize: 15.5, controlHeight: 40, colorBorder: '#A8A1AD' }, components: { Button: { fontWeight: 600, paddingBlock: 6 }, Table: { headerBg: '#E3E6E1', headerColor: '#2F2833' } } }

function SignIn({ make }: { make?: boolean }) {
  const { enter } = useMe(), nav = useNavigate(), at = useLocation(), [busy, setBusy] = useState(false), [error, setError] = useState('')
  const next = (at.state as any)?.next ?? '/don'
  return <div className="login"><Form layout="vertical" initialValues={{ kind: 'Person' }} onFinish={async v => { setBusy(true); setError(''); try { enter((await open('POST', make ? '/signup' : '/login', make ? v : { userName: v.phone, password: v.password, as: 'customer' })).token); nav(next, { replace: true }) } catch (e) { setError((e as Error).message) } setBusy(false) }}>
    <h1>{make ? 'Tạo tài khoản' : 'Đăng nhập'}</h1><p>{next === '/' ? 'Đơn bạn vừa nhập vẫn được giữ.' : 'Để đặt đơn, xem ví và tiền thu hộ.'}</p>{error && <Alert type="error" title={error} style={{ marginBottom: 16 }} />}
    {make && <><Form.Item name="kind"><Radio.Group options={[{ value: 'Person', label: 'Cá nhân' }, { value: 'Shop', label: 'Shop bán hàng' }]} /></Form.Item><Form.Item name="name" label="Họ tên hoặc tên shop" rules={[{ required: true, message: 'Nhập tên' }]}><Input maxLength={100} autoComplete="name" /></Form.Item></>}
    <Form.Item name="phone" label="Số điện thoại" rules={[{ required: true, message: 'Nhập số điện thoại' }]}><Input inputMode="tel" autoComplete="tel" /></Form.Item>
    <Form.Item name="password" label="Mật khẩu" rules={[{ required: true, min: make ? 8 : 1, message: make ? 'Ít nhất 8 ký tự' : 'Nhập mật khẩu' }]}><Input.Password autoComplete={make ? 'new-password' : 'current-password'} /></Form.Item>
    <Button type="primary" htmlType="submit" block loading={busy}>{make ? 'Tạo tài khoản' : 'Đăng nhập'}</Button>
    <p className="center">{make ? <Link to="/dang-nhap" state={at.state}>Đã có tài khoản</Link> : <Link to="/dang-ky" state={at.state}>Tạo tài khoản mới</Link>}</p></Form></div>
}
function DriverJoin() {
  const cat = useCatalog(), [done, setDone] = useState(false), [busy, setBusy] = useState(false), { message } = AntApp.useApp()
  return <main className="narrow"><h1>Chạy xe cùng ShipHub</h1>{done ? <section className="panel"><h2>Đã nhận đăng ký</h2><p>Mở app ShipHub, chọn “Tôi là tài xế”, đăng nhập bằng số điện thoại và mật khẩu vừa tạo. Chụp căn cước, giấy phép lái xe, đăng ký xe và bảo hiểm ngay trong app để được duyệt.</p></section> : <>
    <p>Bạn thấy rõ tiền thực nhận trước khi bấm nhận đơn. Hồ sơ gồm căn cước, giấy phép lái xe, đăng ký xe và bảo hiểm còn hạn.</p>
    <section className="panel"><Form layout="vertical" className="form2" onFinish={async v => { setBusy(true); try { await open('POST', '/driver-signup', v); setDone(true) } catch (e) { message.error((e as Error).message) } setBusy(false) }}>
      <Form.Item name="fullName" label="Họ và tên" rules={[{ required: true, message: 'Nhập họ tên' }]}><Input maxLength={100} /></Form.Item><Form.Item name="phone" label="Số điện thoại" rules={[{ required: true, message: 'Nhập số điện thoại' }]}><Input inputMode="tel" /></Form.Item>
      <Form.Item name="regionId" label="Khu vực chạy" rules={[{ required: true, message: 'Chọn khu vực' }]}><Select options={cat?.regions.map((r: any) => ({ value: r.id, label: r.name }))} /></Form.Item><Form.Item name="vehicleTypeId" label="Loại xe" rules={[{ required: true, message: 'Chọn loại xe' }]}><Select options={cat?.vehicles.map((r: any) => ({ value: r.id, label: r.name }))} /></Form.Item>
      <Form.Item name="plate" label="Biển số" rules={[{ required: true, message: 'Nhập biển số' }]}><Input maxLength={15} /></Form.Item><Form.Item name="vehicleName" label="Hiệu xe"><Input maxLength={100} /></Form.Item>
      <Form.Item className="full" name="password" label="Mật khẩu đăng nhập app" rules={[{ required: true, min: 8, message: 'Ít nhất 8 ký tự' }]}><Input.Password autoComplete="new-password" /></Form.Item>
      <Button type="primary" htmlType="submit" loading={busy}>Gửi đăng ký</Button></Form></section></>}</main>
}

function Frame() {
  const [signed, setSigned] = useState(!!token.get()), qc = useQueryClient(), at = useLocation(), cat = useCatalog(), info = useGet<Who>(signed ? '/profile' : null, 20_000)
  const out = () => { token.set(null); setSigned(false); qc.clear() }
  useEffect(() => { setOnExpired(out); document.title = 'ShipHub, gọi xe giao hàng' }, [])
  useEffect(() => { scrollTo(0, 0) }, [at.pathname])
  const me = signed ? info.data ?? null : null, need = (x: React.ReactNode) => signed ? x : <Navigate to="/dang-nhap" replace state={{ next: at.pathname }} />
  if (at.pathname.startsWith('/t/')) return <Suspense><Routes><Route path="/t/:code" element={<Track />} /></Routes></Suspense>
  return <Me value={{ me, signed, enter: t => { token.set(t); qc.clear(); setSigned(true) }, out }}><header className="top"><Link className="brand" to="/">ShipHub</Link><nav aria-label="Chính">
    <NavLink to="/" end>Đặt đơn</NavLink>{signed && <><NavLink to="/don">Đơn hàng{me && me.open > 0 && <b>{me.open}</b>}</NavLink><NavLink to="/thong-bao">Thông báo{me && me.unread > 0 && <b>{me.unread}</b>}</NavLink>{me?.profile.kind !== 'Person' && <NavLink to="/nhap">Nhập nhiều đơn</NavLink>}<NavLink to="/vi">Ví{me && <span className="num"> {vnd(me.wallet)}</span>}</NavLink><NavLink to="/ho-tro">Hỗ trợ</NavLink><NavLink to="/tai-khoan">{me?.profile.name ?? 'Tài khoản'}</NavLink></>}
    {!signed && <><NavLink to="/tai-xe">Chạy xe cùng ShipHub</NavLink><NavLink to="/dang-nhap">Đăng nhập</NavLink></>}</nav></header>
    <Suspense fallback={<div className="spin"><Spin /></div>}><Routes>
      <Route path="/" element={<Home />} /><Route path="/dang-nhap" element={<SignIn />} /><Route path="/dang-ky" element={<SignIn make key="new" />} /><Route path="/tai-xe" element={<DriverJoin />} />
      <Route path="/don" element={need(<Orders />)} /><Route path="/don/:id" element={need(<Orders />)} /><Route path="/vi" element={need(<Wallet />)} /><Route path="/nhap" element={need(<Bulk />)} /><Route path="/ho-tro" element={need(<Help />)} /><Route path="/thong-bao" element={need(<Notices />)} /><Route path="/tai-khoan" element={need(<Account />)} />
      <Route path="*" element={<Navigate to="/" replace />} /></Routes></Suspense>
    <footer className="foot"><span>{cat?.company ?? 'ShipHub'}</span><span>Tổng đài {cat?.hotline}</span><Link to="/tai-xe">Đăng ký tài xế</Link></footer></Me>
}
export default function Site() { return <ConfigProvider locale={viVN} theme={theme}><AntApp><Frame /></AntApp></ConfigProvider> }
