import { lazy, Suspense, useEffect, useLayoutEffect, useState, type ReactNode } from 'react'
import { NavLink, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { App as AntApp, Alert, Button, ColorPicker, ConfigProvider, Drawer, Dropdown, Form, Input, Menu, Segmented, Select, Spin, Switch, theme, Tooltip } from 'antd'
import viVN from 'antd/locale/vi_VN'
import enUS from 'antd/locale/en_US'
import { ApartmentOutlined, BarChartOutlined, BgColorsOutlined, BookOutlined, CarOutlined, EnvironmentOutlined, FileTextOutlined, FundOutlined, GiftOutlined, HistoryOutlined, HomeOutlined, MenuFoldOutlined, MenuOutlined, MenuUnfoldOutlined, MessageOutlined, MinusSquareOutlined, PercentageOutlined, PhoneOutlined, PlusSquareOutlined, ProfileOutlined, QuestionCircleOutlined, ReconciliationOutlined, RightOutlined, SettingOutlined, SwapOutlined, TagsOutlined, TeamOutlined, UserOutlined, WalletOutlined } from '@ant-design/icons'
import { call, open, setOnExpired, token, type Role } from '../api'
import { roles, SessionCtx, useGet, type Session } from '../ui'
import { lang, langs, setLang, t } from '../i18n'
import { colors, first as firstPrefs, fonts, paint, setPrefs, usePrefs, type MenuAt } from './prefs'
import './admin.css'

const Today = lazy(() => import('./pages/Today')), Live = lazy(() => import('./pages/Live')), Orders = lazy(() => import('./pages/Orders')), NewOrder = lazy(() => import('./pages/NewOrder')), Batches = lazy(() => import('./pages/Batches')), Drivers = lazy(() => import('./pages/Drivers')), Customers = lazy(() => import('./pages/Customers')), Tickets = lazy(() => import('./pages/Tickets')), Money = lazy(() => import('./pages/Money')), Reports = lazy(() => import('./pages/Reports')), Setup = lazy(() => import('./pages/Setup')), Audit = lazy(() => import('./pages/Audit')), Bank = lazy(() => import('./pages/Bank')), Guide = lazy(() => import('./pages/Guide'))

/** perms: cần ít nhất một trong các quyền; để trống là mọi nhân viên. */
type Item = [path: string, name: string, perms: string[], page: ReactNode, more?: string[]]
const money = ['money.view']
const menu: [string, Item[]][] = [
  ['Điều hành', [['/', 'Hôm nay', [], <Today />], ['/ban-do', 'Bản đồ trực tiếp', ['dispatch.view'], <Live />], ['/don', 'Đơn hàng', ['orders.view'], <Orders />, ['/don/:id']], ['/dat-ho', 'Đặt hộ khách', ['orders.create'], <NewOrder />], ['/gom', 'Gom chuyến', ['batches.manage'], <Batches />]]],
  ['Con người', [['/tai-xe', 'Tài xế', ['drivers.view'], <Drivers />, ['/tai-xe/:id']], ['/khach', 'Khách hàng', ['customers.view'], <Customers />, ['/khach/:id']], ['/khieu-nai', 'Khiếu nại', ['tickets.view'], <Tickets />, ['/khieu-nai/:id']]]],
  ['Tiền', [['/tien', 'Đối soát', money, <Money />], ['/nap-rut', 'Nạp, rút', money, <Money />], ['/thu-ho', 'Tiền thu hộ', money, <Money />], ['/so', 'Sổ giao dịch', money, <Money />], ['/thue', 'Thuế tài xế', money, <Money />], ['/bang-ke', 'Bảng kê hóa đơn', money, <Money />]]],
  ['Quản lý', [['/bao-cao', 'Phân tích', ['reports.view'], <Reports />], ['/danh-sach-bao-cao', 'Danh sách báo cáo', ['reports.view'], <Bank />, ['/danh-sach-bao-cao/:id', '/danh-sach-bao-cao/:id/sua']], ['/bang-gia', 'Bảng giá', ['pricing.edit'], <Setup />], ['/khuyen-mai', 'Mã giảm giá', ['vouchers.edit'], <Setup />], ['/thiet-lap', 'Thiết lập', ['settings.edit', 'regions.edit', 'notify.view', 'money.tax', 'users.manage'], <Setup />], ['/nhat-ky', 'Nhật ký thao tác', ['audit.view'], <Audit />]]],
  ['Trợ giúp', [['/huong-dan', 'Hướng dẫn', [], <Guide />]]],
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

const icons: Record<string, ReactNode> = { '/': <HomeOutlined />, '/ban-do': <EnvironmentOutlined />, '/don': <ProfileOutlined />, '/dat-ho': <PhoneOutlined />, '/gom': <ApartmentOutlined />, '/tai-xe': <CarOutlined />, '/khach': <TeamOutlined />, '/khieu-nai': <MessageOutlined />, '/tien': <ReconciliationOutlined />, '/nap-rut': <SwapOutlined />, '/thu-ho': <WalletOutlined />, '/so': <BookOutlined />, '/thue': <PercentageOutlined />, '/bang-ke': <FileTextOutlined />, '/bao-cao': <BarChartOutlined />, '/danh-sach-bao-cao': <FundOutlined />, '/huong-dan': <QuestionCircleOutlined />, '/bang-gia': <TagsOutlined />, '/khuyen-mai': <GiftOutlined />, '/thiet-lap': <SettingOutlined />, '/nhat-ky': <HistoryOutlined /> }
/** Phím tắt: Alt+M thu nhỏ hoặc mở rộng menu, Alt+[ gập mọi nhóm, Alt+] mở mọi nhóm. */
const keys = [['Alt + M', 'Thu nhỏ hoặc mở rộng menu'], ['Alt + [', 'Gập mọi nhóm menu'], ['Alt + ]', 'Mở mọi nhóm menu']]

/** Ô chỉnh giao diện: vị trí menu, màu, phông, cỡ chữ, chế độ tối. */
function Look({ open, onClose }: { open: boolean; onClose: () => void }) {
  const p = usePrefs(), side = p.menu === 'left' || p.menu === 'right'
  return <Drawer open={open} onClose={onClose} title={t('Giao diện')} size={360} footer={<Button onClick={() => setPrefs({ ...firstPrefs, closed: p.closed })}>{t('Về mặc định')}</Button>}>
    <div className="look">
      <label>{t('Vị trí menu')}<Segmented block value={p.menu} onChange={v => setPrefs({ menu: v as MenuAt })} options={[{ value: 'left', label: t('Trái') }, { value: 'right', label: t('Phải') }, { value: 'top', label: t('Trên') }, { value: 'bottom', label: t('Dưới') }]} /></label>
      <label className="row">{t('Menu thu nhỏ, chỉ hiện biểu tượng')}<Switch checked={p.mini && side} disabled={!side} onChange={mini => setPrefs({ mini })} /></label>
      <label className="row">{t('Chế độ tối')}<Switch checked={p.dark} onChange={dark => setPrefs({ dark })} /></label>
      <div>{t('Màu chủ đạo')}<div className="swatches">{colors.map(c => <button key={c} type="button" aria-label={c} aria-pressed={p.color === c} className={p.color === c ? 'on' : ''} style={{ background: c }} onClick={() => setPrefs({ color: c })} />)}<ColorPicker value={p.color} disabledAlpha onChangeComplete={c => setPrefs({ color: c.toHexString() })} /></div></div>
      <label>{t('Phông chữ')}<Select value={p.font} onChange={font => setPrefs({ font })} options={fonts.map(f => ({ value: f.value, label: <span style={{ fontFamily: f.value }}>{t(f.label)}</span> }))} /></label>
      <label>{t('Cỡ chữ')}<Segmented block value={p.size} onChange={v => setPrefs({ size: Number(v) })} options={[{ value: 14, label: t('Nhỏ') }, { value: 15, label: t('Vừa') }, { value: 16, label: t('Lớn') }, { value: 17, label: t('Rất lớn') }]} /></label>
      <div><b>{t('Phím tắt')}</b><dl className="keys">{keys.map(([k, v]) => <div key={k}><dt><kbd>{k}</kbd></dt><dd>{t(v)}</dd></div>)}</dl></div>
      <p className="soft">{t('Giao diện lưu trên trình duyệt này.')}</p>
    </div></Drawer>
}

function Shell({ s, onPassword }: { s: Session; onPassword: () => void }) {
  const nav = useNavigate(), at = useLocation(), [show, setShow] = useState(false), [look, setLook] = useState(false), p = usePrefs()
  useEffect(() => { setShow(false); scrollTo(0, 0) }, [at.pathname])
  const may = (path: string, need: string[]) => (!need.length || s.can(...need)) && (s.allRegions || !companyWide.has(path))
  const groups = menu.map(([g, items]) => [g, items.filter(i => may(i[0], i[2]))] as const).filter(g => g[1].length), w = useGet<any>('/dashboard', 15_000).data
  const count: Record<string, [number, boolean?]> = w ? { '/ban-do': [w.alerts, true], '/gom': [w.today.batch], '/tai-xe': [w.pendingDrivers], '/khieu-nai': [w.tickets], '/nap-rut': [w.cash] } : {}
  const own = home[s.user.role], first = own && may(own, menu.flatMap(m => m[1]).find(i => i[0] === own)![2]) ? own : '/', wide = at.pathname === '/ban-do' || at.pathname === '/dat-ho'
  const here = menu.flatMap(m => m[1]).find(i => i[0] === '/' ? at.pathname === '/' : at.pathname === i[0] || at.pathname.startsWith(i[0] + '/'))?.[0]
  const side = p.menu === 'left' || p.menu === 'right', mini = side && p.mini, closed = new Set(p.closed)
  const fold = (all: boolean) => setPrefs({ closed: all ? groups.map(g => g[0]) : [] })
  useEffect(() => {
    const on = (e: KeyboardEvent) => {
      if (!e.altKey || e.ctrlKey || e.metaKey) return
      if (e.code === 'KeyM') { e.preventDefault(); if (side) setPrefs({ mini: !p.mini }) }
      else if (e.code === 'BracketLeft') { e.preventDefault(); fold(true) }
      else if (e.code === 'BracketRight') { e.preventDefault(); fold(false) }
    }
    addEventListener('keydown', on); return () => removeEventListener('keydown', on)
  }, [p.mini, side, groups.length])
  const badge = (to: string) => count[to]?.[0] > 0 && <b className={count[to][1] ? 'bad' : ''}>{count[to][0]}</b>
  const link = (to: string, name: string, small: boolean) => <NavLink key={to} to={to} end={to === '/'} aria-label={small ? t(name) : undefined}>{small ? <Tooltip title={t(name)} placement={p.menu === 'right' ? 'left' : 'right'}><span className="ico">{icons[to]}{badge(to)}</span></Tooltip> : <><span className="ico">{icons[to]}</span><span className="txt">{t(name)}</span>{badge(to)}</>}</NavLink>
  const tools = <div className="tools">{!mini && <><Tooltip title={`${t('Gập mọi nhóm menu')} (Alt + [)`}><Button type="text" size="small" icon={<MinusSquareOutlined />} aria-label={t('Gập mọi nhóm menu')} onClick={() => fold(true)} /></Tooltip><Tooltip title={`${t('Mở mọi nhóm menu')} (Alt + ])`}><Button type="text" size="small" icon={<PlusSquareOutlined />} aria-label={t('Mở mọi nhóm menu')} onClick={() => fold(false)} /></Tooltip></>}
    <Tooltip title={`${t(mini ? 'Mở rộng menu' : 'Thu nhỏ menu')} (Alt + M)`}><Button type="text" size="small" icon={mini === (p.menu === 'left') ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />} aria-label={t(mini ? 'Mở rộng menu' : 'Thu nhỏ menu')} onClick={() => setPrefs({ mini: !p.mini })} /></Tooltip></div>
  // Nhóm đang chứa trang hiện tại luôn mở, để biết mình đang ở đâu.
  const links = (small: boolean) => <nav className="side" aria-label={t('Chính')}>{!small || side ? tools : null}{groups.map(([g, items]) => {
    const open = small || !closed.has(g) || items.some(i => i[0] === here)
    return <div key={g} className={open ? '' : 'shut'}>{small ? <hr /> : <h2><button type="button" aria-expanded={open} onClick={() => setPrefs({ closed: open ? [...closed, g] : [...closed].filter(x => x !== g) })}><RightOutlined className="caret" />{t(g)}</button></h2>}{open && items.map(([to, name]) => link(to, name, small))}</div>
  })}</nav>
  const bar = !side && <Menu className="topnav" mode="horizontal" selectedKeys={here ? [here] : []} items={groups.map(([g, items]) => ({ key: g, label: t(g), children: items.map(([to, name]) => ({ key: to, icon: icons[to], label: <NavLink to={to} end={to === '/'}>{t(name)}{badge(to)}</NavLink> })) }))} />
  return <SessionCtx value={s}><div className="shell"><header><Button className="burger" icon={<MenuOutlined />} aria-label={t('Mở menu')} onClick={() => setShow(true)} /><a className="brand" href="/admin">ShipHub</a>
    <Input.Search className="find" placeholder={t('Mã đơn, điện thoại, tên, địa chỉ')} allowClear onSearch={v => v.trim() && nav(`/don?q=${encodeURIComponent(v.trim())}`)} />
    <Dropdown menu={{ items: [{ key: 'look', label: t('Giao diện'), icon: <BgColorsOutlined />, onClick: () => setLook(true) }, { key: 'dark', label: t(p.dark ? 'Chế độ sáng' : 'Chế độ tối'), onClick: () => setPrefs({ dark: !p.dark }) }, { key: 'lang', label: t('Ngôn ngữ'), children: langs.map(l => ({ key: 'lang-' + l.value, label: l.label, disabled: l.value === lang, onClick: () => setLang(l.value) })) }, { type: 'divider' }, { key: 'pw', label: t('Đổi mật khẩu'), onClick: onPassword }, { key: 'site', label: t('Trang dành cho khách'), onClick: () => window.open('/', '_blank') }, { type: 'divider' }, { key: 'out', label: t('Đăng xuất'), onClick: s.logout }] }} trigger={['click']}><Button className="me" icon={<UserOutlined />}><span className="who">{s.user.fullName}<small>{roles[s.user.role]}</small></span></Button></Dropdown></header>
    <Drawer open={show} onClose={() => setShow(false)} placement="left" size={260} title="ShipHub">{links(false)}</Drawer>
    <Look open={look} onClose={() => setLook(false)} />
    {p.menu === 'top' && bar}
    <div className="body">{side && <aside>{links(mini)}</aside>}<main className={wide ? 'full' : ''}><Suspense fallback={<div className="spin"><Spin /></div>}><Routes>
      {menu.flatMap(m => m[1]).flatMap(([path, , who, page, more]) => [path, ...more ?? []].map(x => <Route key={x} path={x} element={x === '/' && at.key === 'default' && first !== '/' || !may(path, who) ? <Navigate to={first} replace /> : page} />))}
      <Route path="*" element={<Navigate to={first} replace />} /></Routes></Suspense></main></div>
    {p.menu === 'bottom' && bar}</div></SessionCtx>
}
function Gate() {
  const qc = useQueryClient(), { message } = AntApp.useApp(), [signed, setSigned] = useState(!!token.get()), [pw, setPw] = useState(false), me = useGet<any>(signed ? '/auth/me' : null)
  const out = () => { token.set(null); qc.clear(); setSigned(false); setPw(false) }
  useEffect(() => { document.title = t('ShipHub, điều hành'); setOnExpired(() => { if (token.get()) { message.info(t('Phiên đăng nhập đã hết hạn.')); out() } }) }, [])
  if (!signed) return <Login onIn={() => setSigned(true)} />
  if (me.error) return <div className="login"><div><p>{(me.error as Error).message}</p><Button onClick={() => me.refetch()}>{t('Tải lại')}</Button> <Button type="link" onClick={out}>{t('Đăng xuất')}</Button></div></div>
  if (!me.data) return <div className="spin"><Spin /></div>
  const { user, ...rest } = me.data
  if (user.mustChangePassword || pw) return <Password forced={user.mustChangePassword} onDone={() => { setPw(false); me.refetch() }} onCancel={() => user.mustChangePassword ? out() : setPw(false)} />
  return <Shell onPassword={() => setPw(true)} s={{ user, ...rest, can: (...k: string[]) => k.some(x => rest.perms.includes(x)), logout: out, allRegions: !user.regionIds?.length }} />
}
export default function Admin() {
  const p = usePrefs()
  useLayoutEffect(() => paint(p), [p])
  // Màu nền, chữ và viền của antd khớp với bảng màu sáng hoặc tối của trang.
  const light = { colorTextBase: '#2F2833', colorBorder: '#ABA5B0', colorSuccessBg: '#DDEFE4', colorSuccessBorder: '#9CCBB0', colorWarningBg: '#FCF0CC', colorErrorBg: '#F8DACE' }
  const dark = { colorBgBase: '#141117', colorBgContainer: '#1F1B23', colorBgElevated: '#29242E', colorBgLayout: '#141117', colorBorder: '#4A4350', colorTextBase: '#ECE7EF' }
  return <ConfigProvider locale={lang === 'en' ? enUS : viVN} theme={{ algorithm: p.dark ? theme.darkAlgorithm : theme.defaultAlgorithm, token: { colorPrimary: p.color, colorLink: p.color, colorSuccess: p.dark ? '#5FC08A' : '#22744A', colorWarning: '#EBA900', colorError: p.dark ? '#F08A63' : '#B4380C', borderRadius: 3, fontFamily: p.font, fontSize: p.size, controlHeight: 36, ...(p.dark ? dark : light) }, components: { Table: { headerBg: p.dark ? '#2A252F' : '#E1E4DF', headerColor: p.dark ? '#ECE7EF' : '#2F2833', cellPaddingBlockMD: 8, cellPaddingInlineMD: 11 }, Button: { fontWeight: 600 } } }}><AntApp><Gate /></AntApp></ConfigProvider>
}
