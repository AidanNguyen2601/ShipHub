import { lazy, Suspense, useEffect, useState, type ReactNode } from 'react'
import { NavLink, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { App as AntApp, Alert, Button, ConfigProvider, Drawer, Dropdown, Form, Input, Spin } from 'antd'
import viVN from 'antd/locale/vi_VN'
import enUS from 'antd/locale/en_US'
import { MenuOutlined, UserOutlined } from '@ant-design/icons'
import { call, open, setOnExpired, token, type Role } from '../api'
import { roles, SessionCtx, useGet, type Session } from '../ui'
import { lang, langs, setLang, t } from '../i18n'
import './admin.css'

const Today = lazy(() => import('./pages/Today')), Live = lazy(() => import('./pages/Live')), Orders = lazy(() => import('./pages/Orders')), NewOrder = lazy(() => import('./pages/NewOrder')), Batches = lazy(() => import('./pages/Batches')), Drivers = lazy(() => import('./pages/Drivers')), Customers = lazy(() => import('./pages/Customers')), Tickets = lazy(() => import('./pages/Tickets')), Money = lazy(() => import('./pages/Money')), Reports = lazy(() => import('./pages/Reports')), Setup = lazy(() => import('./pages/Setup')), Audit = lazy(() => import('./pages/Audit'))

/** perms: cần ít nhất một trong các quyền; để trống là mọi nhân viên. */
type Item = [path: string, name: string, perms: string[], page: ReactNode, more?: string[]]
const money = ['money.view']
const menu: [string, Item[]][] = [
  ['Điều hành', [['/', 'Hôm nay', [], <Today />], ['/ban-do', 'Bản đồ trực tiếp', ['dispatch.view'], <Live />], ['/don', 'Đơn hàng', ['orders.view'], <Orders />, ['/don/:id']], ['/dat-ho', 'Đặt hộ khách', ['orders.create'], <NewOrder />], ['/gom', 'Gom chuyến', ['batches.manage'], <Batches />]]],
  ['Con người', [['/tai-xe', 'Tài xế', ['drivers.view'], <Drivers />, ['/tai-xe/:id']], ['/khach', 'Khách hàng', ['customers.view'], <Customers />, ['/khach/:id']], ['/khieu-nai', 'Khiếu nại', ['tickets.view'], <Tickets />, ['/khieu-nai/:id']]]],
  ['Tiền', [['/tien', 'Đối soát', money, <Money />], ['/nap-rut', 'Nạp, rút', money, <Money />], ['/thu-ho', 'Tiền thu hộ', money, <Money />], ['/so', 'Sổ giao dịch', money, <Money />], ['/thue', 'Thuế tài xế', money, <Money />], ['/bang-ke', 'Bảng kê hóa đơn', money, <Money />]]],
  ['Quản lý', [['/bao-cao', 'Báo cáo', ['reports.view'], <Reports />], ['/bang-gia', 'Bảng giá', ['pricing.edit'], <Setup />], ['/khuyen-mai', 'Mã giảm giá', ['vouchers.edit'], <Setup />], ['/thiet-lap', 'Thiết lập', ['settings.edit', 'regions.edit', 'notify.view', 'money.tax', 'users.manage'], <Setup />], ['/nhat-ky', 'Nhật ký thao tác', ['audit.view'], <Audit />]]],
]
const home: Partial<Record<Role, string>> = { Dispatcher: '/ban-do', DriverCare: '/tai-xe', Accountant: '/nap-rut', Support: '/khieu-nai' }
/** Số liệu toàn công ty: máy chủ chặn tài khoản giới hạn khu vực, nên menu cũng ẩn. */
const companyWide = new Set(['/tien', '/nap-rut', '/thu-ho', '/so', '/thue', '/bang-ke', '/nhat-ky'])

function Login({ onIn }: { onIn: () => void }) {
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  return <div className="login"><Form layout="vertical" size="large" onFinish={async v => { setBusy(true); setError(''); try { token.set((await open('POST', '/login', v)).token); onIn() } catch (e) { setError((e as Error).message) } setBusy(false) }}>
    <h1>ShipHub</h1><p>{t('Dành cho nhân viên')}</p>{error && <Alert type="error" title={error} style={{ marginBottom: 16 }} />}
    <Form.Item name="userName" label={t('Tên đăng nhập')} rules={[{ required: true, message: t('Nhập tên đăng nhập') }]}><Input autoFocus autoComplete="username" /></Form.Item><Form.Item name="password" label={t('Mật khẩu')} rules={[{ required: true, message: t('Nhập mật khẩu') }]}><Input.Password autoComplete="current-password" /></Form.Item>
    <Button type="primary" htmlType="submit" block loading={busy}>{t('Đăng nhập')}</Button><p className="center"><a href="/">{t('Trang dành cho khách')}</a></p><p className="center lang">{langs.map(l => <Button key={l.value} type="link" size="small" disabled={l.value === lang} onClick={() => setLang(l.value)}>{l.label}</Button>)}</p></Form></div>
}
function Password({ forced, onDone, onCancel }: { forced?: boolean; onDone: () => void; onCancel: () => void }) {
  const { message } = AntApp.useApp(), [busy, setBusy] = useState(false)
  return <div className="login"><Form layout="vertical" size="large" onFinish={async v => { setBusy(true); try { token.set((await call('POST', '/auth/change-password', { current: v.current, new: v.next })).token); message.success(t('Đã đổi mật khẩu.')); onDone() } catch (e) { message.error((e as Error).message) } setBusy(false) }}>
    <h1>{t('Đổi mật khẩu')}</h1>{forced && <p>{t('Tài khoản mới cấp cần đổi mật khẩu trước khi dùng.')}</p>}
    <Form.Item name="current" label={t('Mật khẩu hiện tại')} rules={[{ required: true, message: t('Nhập mật khẩu hiện tại') }]}><Input.Password autoComplete="current-password" /></Form.Item><Form.Item name="next" label={t('Mật khẩu mới')} rules={[{ required: true, min: 8, message: t('Ít nhất 8 ký tự') }]}><Input.Password autoComplete="new-password" /></Form.Item>
    <Form.Item name="again" label={t('Nhập lại mật khẩu mới')} dependencies={['next']} rules={[f => ({ validator: (_, v) => v === f.getFieldValue('next') ? Promise.resolve() : Promise.reject(new Error(t('Hai lần nhập chưa giống nhau'))) })]}><Input.Password autoComplete="new-password" /></Form.Item>
    <Button type="primary" htmlType="submit" block loading={busy}>{t('Đổi mật khẩu')}</Button><Button type="link" block onClick={onCancel}>{t(forced ? 'Đăng xuất' : 'Quay lại')}</Button></Form></div>
}

function Shell({ s, onPassword }: { s: Session; onPassword: () => void }) {
  const nav = useNavigate(), at = useLocation(), [show, setShow] = useState(false)
  useEffect(() => { setShow(false); scrollTo(0, 0) }, [at.pathname])
  const may = (path: string, need: string[]) => (!need.length || s.can(...need)) && (s.allRegions || !companyWide.has(path))
  const groups = menu.map(([g, items]) => [g, items.filter(i => may(i[0], i[2]))] as const).filter(g => g[1].length), w = useGet<any>('/dashboard', 15_000).data
  const count: Record<string, [number, boolean?]> = w ? { '/ban-do': [w.alerts, true], '/gom': [w.today.batch], '/tai-xe': [w.pendingDrivers], '/khieu-nai': [w.tickets], '/nap-rut': [w.cash] } : {}
  const own = home[s.user.role], first = own && may(own, menu.flatMap(m => m[1]).find(i => i[0] === own)![2]) ? own : '/', wide = at.pathname === '/ban-do' || at.pathname === '/dat-ho'
  const links = <nav className="side" aria-label={t('Chính')}>{groups.map(([g, items]) => <div key={g}><h2>{t(g)}</h2>{items.map(([to, name]) => <NavLink key={to} to={to} end={to === '/'}>{t(name)}{count[to]?.[0] > 0 && <b className={count[to][1] ? 'bad' : ''}>{count[to][0]}</b>}</NavLink>)}</div>)}</nav>
  return <SessionCtx value={s}><div className="shell"><header><Button className="burger" icon={<MenuOutlined />} aria-label={t('Mở menu')} onClick={() => setShow(true)} /><a className="brand" href="/admin">ShipHub</a>
    <Input.Search className="find" placeholder={t('Mã đơn, điện thoại, tên, địa chỉ')} allowClear onSearch={v => v.trim() && nav(`/don?q=${encodeURIComponent(v.trim())}`)} />
    <Dropdown menu={{ items: [{ key: 'pw', label: t('Đổi mật khẩu'), onClick: onPassword }, { key: 'site', label: t('Trang dành cho khách'), onClick: () => window.open('/', '_blank') }, { key: 'lang', label: t('Ngôn ngữ'), children: langs.map(l => ({ key: 'lang-' + l.value, label: l.label, disabled: l.value === lang, onClick: () => setLang(l.value) })) }, { type: 'divider' }, { key: 'out', label: t('Đăng xuất'), onClick: s.logout }] }} trigger={['click']}><Button className="me" icon={<UserOutlined />}><span className="who">{s.user.fullName}<small>{roles[s.user.role]}</small></span></Button></Dropdown></header>
    <Drawer open={show} onClose={() => setShow(false)} placement="left" size={260} title="ShipHub">{links}</Drawer>
    <div className="body"><aside>{links}</aside><main className={wide ? 'full' : ''}><Suspense fallback={<div className="spin"><Spin /></div>}><Routes>
      {menu.flatMap(m => m[1]).flatMap(([path, , who, page, more]) => [path, ...more ?? []].map(p => <Route key={p} path={p} element={p === '/' && at.key === 'default' && first !== '/' || !may(path, who) ? <Navigate to={first} replace /> : page} />))}
      <Route path="*" element={<Navigate to={first} replace />} /></Routes></Suspense></main></div></div></SessionCtx>
}
function Gate() {
  const qc = useQueryClient(), { message } = AntApp.useApp(), [signed, setSigned] = useState(!!token.get()), [pw, setPw] = useState(false), me = useGet<any>(signed ? '/auth/me' : null)
  const out = () => { token.set(null); qc.clear(); setSigned(false); setPw(false) }
  useEffect(() => { document.title = t('ShipHub, điều hành'); document.body.className = 'admin'; setOnExpired(() => { if (token.get()) { message.info(t('Phiên đăng nhập đã hết hạn.')); out() } }) }, [])
  if (!signed) return <Login onIn={() => setSigned(true)} />
  if (me.error) return <div className="login"><div><p>{(me.error as Error).message}</p><Button onClick={() => me.refetch()}>{t('Tải lại')}</Button> <Button type="link" onClick={out}>{t('Đăng xuất')}</Button></div></div>
  if (!me.data) return <div className="spin"><Spin /></div>
  const { user, ...rest } = me.data
  if (user.mustChangePassword || pw) return <Password forced={user.mustChangePassword} onDone={() => { setPw(false); me.refetch() }} onCancel={() => user.mustChangePassword ? out() : setPw(false)} />
  return <Shell onPassword={() => setPw(true)} s={{ user, ...rest, can: (...k: string[]) => k.some(x => rest.perms.includes(x)), logout: out, allRegions: !user.regionIds?.length }} />
}
export default function Admin() {
  return <ConfigProvider locale={lang === 'en' ? enUS : viVN} theme={{ token: { colorPrimary: '#C2185B', colorLink: '#A8124C', colorSuccess: '#22744A', colorSuccessBg: '#DDEFE4', colorSuccessBorder: '#9CCBB0', colorWarningBg: '#FCF0CC', colorErrorBg: '#F8DACE', colorWarning: '#EBA900', colorError: '#B4380C', colorTextBase: '#2F2833', borderRadius: 3, fontFamily: "'Overpass', sans-serif", fontSize: 15, controlHeight: 36, colorBorder: '#ABA5B0', controlItemBgActive: '#F8DCE7' }, components: { Table: { headerBg: '#E1E4DF', headerColor: '#2F2833', cellPaddingBlockMD: 8, cellPaddingInlineMD: 11 }, Button: { fontWeight: 600 } } }}><AntApp><Gate /></AntApp></ConfigProvider>
}
