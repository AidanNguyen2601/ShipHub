import { createContext, useContext, useMemo, useState, type CSSProperties, type ReactNode } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { App, Button, Checkbox, DatePicker, Drawer, Empty, Form, Image, Input, InputNumber, Modal, Popconfirm, Result, Select, Space, Spin, Switch, Table, TimePicker, Upload, type InputNumberProps, type SelectProps, type TableProps } from 'antd'
import { CameraOutlined, DeleteOutlined, FileExcelOutlined, PaperClipOutlined, PlusOutlined } from '@ant-design/icons'
import dayjs, { type Dayjs } from 'dayjs'
import { call, download, photo, type Role } from './api'
import { locale, t, tm, tr } from './i18n'

export interface Region { id: number; code: string; name: string; lat: number; lng: number; radiusKm: number; surgePercent: number; surgeUntil?: string; surgeNote: string }
export interface Vehicle { id: number; code: string; name: string; icon: string; maxKg: number; lengthCm: number; widthCm: number; heightCm: number; maxStops: number; note: string; isActive: boolean }
export interface Session { user: { id: number; userName: string; fullName: string; role: Role; regionIds: number[] }; regions: Region[]; vehicles: Vehicle[]; today: string; supportLimit: number; perms: string[]; /** Có ít nhất một trong các quyền; máy chủ kiểm tra lại mọi lời gọi. */ can: (...keys: string[]) => boolean; logout: () => void; /** Không bị giới hạn khu vực: mới xem được sổ tiền, nhật ký và sửa danh mục dùng chung. */ allRegions: boolean }
export const SessionCtx = createContext<Session>(null!)
export const useSession = () => useContext(SessionCtx)

export function useGet<T = any>(path: string | null, every?: number) { return useQuery<T>({ queryKey: [path], queryFn: () => call<T>('GET', path!), enabled: path !== null, refetchInterval: every }) }
/** Gọi API ghi: báo kết quả và làm mới dữ liệu đang hiển thị. */
export function useSend() {
  const { message } = App.useApp(), qc = useQueryClient()
  const m = useMutation({ mutationFn: (a: { method: string; path: string; body?: unknown }) => call(a.method, a.path, a.body) })
  const send = async <T = any,>(method: string, path: string, body?: unknown, ok: string | null = 'Đã lưu.'): Promise<{ data: T } | null> => {
    try { const data = await m.mutateAsync({ method, path, body }); if (ok) message.success(tr(ok)); qc.invalidateQueries(); return { data } }
    catch (e) { message.error((e as Error).message, 6); return null }
  }
  return { send, busy: m.isPending }
}

// ---------- Tên gọi ----------
type M = Record<string, string>
export const roles: M = tm({ Admin: 'Quản trị', Owner: 'Chủ', Operations: 'Quản lý vận hành', Dispatcher: 'Điều phối', DriverCare: 'Quản lý tài xế', Accountant: 'Kế toán', Support: 'Chăm sóc khách' })
export const service: M = tm({ Now: 'Giao ngay', SameDay: 'Trong ngày' })
export const orderStatus: M = tm({ Waiting: 'Chờ tới giờ', Searching: 'Đang tìm tài xế', Assigned: 'Tài xế đang tới lấy', AtPickup: 'Đang lấy hàng', Delivering: 'Đang giao', Returning: 'Đang trả hàng', Completed: 'Hoàn tất', Cancelled: 'Đã hủy' })
export const stopStatus: M = tm({ Pending: 'Chưa tới', Arrived: 'Đã tới nơi', Done: 'Đã xong', Failed: 'Chưa giao được', Returned: 'Đã trả người gửi' })
export const payBy: M = tm({ SenderCash: 'Người gửi trả tiền mặt', ReceiverCash: 'Người nhận trả tiền mặt', Wallet: 'Trừ ví ShipHub' })
export const customerKind: M = tm({ Person: 'Cá nhân', Shop: 'Shop', Company: 'Doanh nghiệp' })
export const driverStatus: M = tm({ Pending: 'Chờ duyệt', NeedMore: 'Cần bổ sung', Active: 'Đang chạy', Suspended: 'Tạm khóa', Rejected: 'Từ chối' })
export const docName: M = tm({ portrait: 'Ảnh chân dung', citizen1: 'Căn cước mặt trước', citizen2: 'Căn cước mặt sau', license: 'Giấy phép lái xe', vehicle: 'Đăng ký xe', insurance: 'Bảo hiểm xe', plate: 'Ảnh xe và biển số' })
export const cashKind: M = tm({ TopUp: 'Nạp ví', Withdraw: 'Rút ví', CodPayout: 'Trả tiền thu hộ' })
export const cashStatus: M = tm({ Waiting: 'Chờ xử lý', Done: 'Đã xong', Refused: 'Từ chối' })
export const account: M = tm({ Driver: 'Ví tài xế', Wallet: 'Ví khách', Cod: 'Thu hộ của shop', Bank: 'Ngân hàng công ty', BankCod: 'Ngân hàng thu hộ', Commission: 'Doanh thu chiết khấu', TaxVat: 'Thuế GTGT giữ hộ', TaxPit: 'Thuế TNCN giữ hộ', Promo: 'Chi khuyến mãi', Adjust: 'Điều chỉnh, bồi hoàn' })
export const txnKind: M = tm({ Delivery: 'Cước', Cod: 'Thu hộ', TopUp: 'Nạp', Withdraw: 'Rút', CodPayout: 'Trả thu hộ', CancelFee: 'Phí hủy', Adjust: 'Điều chỉnh', Transfer: 'Chuyển quỹ', TaxPaid: 'Nộp thuế', Reverse: 'Đảo bút toán' })
export const ticketKind: M = tm({ Lost: 'Thất lạc', Damaged: 'Hư hỏng', Late: 'Giao trễ', Attitude: 'Thái độ', Money: 'Tiền cước, thu hộ', Other: 'Khác' })
export const ticketStatus: M = tm({ Open: 'Mới', Working: 'Đang xử lý', Closed: 'Đã đóng' })
export const feeStatus: M = tm({ Pending: 'Chờ duyệt', Approved: 'Đã duyệt', Rejected: 'Từ chối' })
export const answer: M = tm({ Accepted: 'Nhận', Declined: 'Từ chối', Expired: 'Không trả lời', Revoked: 'Thu hồi' })
export const matchBy: M = tm({ Invite: 'Mời tự động', Open: 'Tài xế tự chọn', Manual: 'Điều phối gán' })
export const by: M = tm({ Customer: 'Khách', Driver: 'Tài xế', Staff: 'Nhân viên', System: 'Hệ thống' })
export const sources: M = tm({ Web: 'Web', App: 'App', Api: 'Kết nối API', Staff: 'Tổng đài' })
export const options = (m: M, only?: string[]) => (only ?? Object.keys(m)).map(value => ({ value, label: m[value] }))

// ---------- Trạng thái ----------
const tone: Record<string, string> = { Searching: 'amber', Assigned: 'hoa', AtPickup: 'hoa', Delivering: 'hoa', Returning: 'red', Completed: 'green', Done: 'green', Active: 'green', Approved: 'green', Arrived: 'hoa', Failed: 'red', Pending: 'amber', NeedMore: 'amber', Suspended: 'red', Open: 'amber', Working: 'hoa', Accepted: 'green', Declined: 'red', Expired: 'mute' }
export const Tag = ({ v, m, c }: { v: string; m: M; c?: string }) => <span className={`tag ${c ?? tone[v] ?? 'mute'}`}>{m[v] ?? v}</span>

// ---------- Định dạng ----------
export const d = (v?: string | null) => v ? dayjs(v).format('DD/MM/YYYY') : ''
export const dm = (v?: string | null) => v ? dayjs(v).format('DD/MM') : ''
export const dt = (v?: string | null) => v ? dayjs(v).format('HH:mm DD/MM') : ''
export const hm = (v?: string | null) => v ? dayjs(v).format('HH:mm') : ''
export const ago = (v: string) => { const m = Math.max(0, dayjs().diff(v, 'minute')); return m < 60 ? t('{n} phút', { n: m }) : m < 1440 ? t('{h} giờ {m} phút', { h: Math.floor(m / 60), m: m % 60 }) : t('{n} ngày', { n: Math.floor(m / 1440) }) }
export const q = (v?: number | null) => v == null ? '' : v.toLocaleString(locale, { maximumFractionDigits: 3 })
export const money = (v?: number | null) => v == null ? '' : (Math.round(v) || 0).toLocaleString(locale)
export const short = (v: number) => Math.abs(v) >= 1e9 ? (v / 1e9).toLocaleString(locale, { maximumFractionDigits: 2 }) + t(' tỷ') : Math.abs(v) >= 1e6 ? (v / 1e6).toLocaleString(locale, { maximumFractionDigits: 1 }) + t(' tr') : money(v)
export const pct = (v?: number | null) => v == null ? '' : v.toLocaleString(locale, { maximumFractionDigits: 1 }) + '%'
export const iso = (v: Dayjs) => v.format('YYYY-MM-DD')
export const fold = (s: string) => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd')
export const search = { filterOption: (s: string, o?: any) => fold(String(o?.label)).includes(fold(s)) }

// ---------- Khung ----------
export const Page = ({ title, extra, children }: { title: ReactNode; extra?: ReactNode; children: ReactNode }) => <><div className="head"><h1>{typeof title === 'string' ? tr(title) : title}</h1><Space wrap>{extra}</Space></div>{children}</>
export const Panel = ({ title, extra, children, className = '' }: { title?: ReactNode; extra?: ReactNode; children: ReactNode; className?: string }) => <section className={`panel ${className}`}>{title && <h2><span>{typeof title === 'string' ? tr(title) : title}</span>{extra}</h2>}{children}</section>
export function Load({ q: x, children }: { q: { error: unknown; data?: any; refetch: () => void }; children: (data: any) => ReactNode }) {
  if (x.data !== undefined) return <>{children(x.data)}</>
  if (x.error) return <Result status="warning" title={(x.error as Error).message} extra={<Button onClick={() => x.refetch()}>{t('Tải lại')}</Button>} />
  return <div className="spin"><Spin /></div>
}
export const None = ({ text }: { text: ReactNode }) => <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={typeof text === 'string' ? tr(text) : text} />
export const Facts = ({ list }: { list: [string, ReactNode][] }) => <dl className="facts">{list.filter(x => x[1] !== null && x[1] !== undefined && x[1] !== '').map(([k, v]) => <div key={k}><dt>{tr(k)}</dt><dd>{v}</dd></div>)}</dl>
/** Hỏi một câu trước khi làm, có ô ghi lý do khi cần. */
export function Ask({ title, text, reason, ok, danger, onOk, children, extra }: { title: string; text?: ReactNode; reason?: string; ok: string; danger?: boolean; onOk: (reason: string) => Promise<unknown>; children: (open: () => void) => ReactNode; extra?: ReactNode }) {
  const [open, set] = useState(false), [why, setWhy] = useState(''), [busy, setBusy] = useState(false)
  return <>{children(() => { setWhy(''); set(true) })}<Modal open={open} title={tr(title)} okText={tr(ok)} cancelText={t('Quay lại')} confirmLoading={busy} okButtonProps={{ danger, disabled: !!reason && !why.trim() }} onCancel={() => set(false)} onOk={async () => { setBusy(true); if (await onOk(why)) set(false); setBusy(false) }} destroyOnHidden>
    {text && <p>{text}</p>}{extra}{reason && <Input.TextArea autoFocus rows={2} maxLength={200} placeholder={tr(reason)} aria-label={tr(reason)} value={why} onChange={e => setWhy(e.target.value)} />}</Modal></>
}

// ---------- Bảng ----------
export type Col = { title: ReactNode; key?: string; dataIndex?: string; num?: boolean; money?: boolean; render?: (v: any, r: any) => ReactNode; text?: (r: any) => string | number | null; width?: number | string; className?: string; align?: 'right' | 'center'; fixed?: any; onCell?: any }
type GridProps = Omit<TableProps<any>, 'columns'> & { cols: (Col | false | null | undefined)[]; empty?: ReactNode; bar?: ReactNode; file?: string; whole?: () => Promise<any[]>; total?: boolean }
async function toExcel(name: string, cols: Col[], rows: any[]) {
  const { default: write } = await import('write-excel-file/browser')
  const list = cols.filter(c => typeof c.title === 'string' && c.title).map(c => ({ ...c, title: tr(c.title as string) }))
  const cell = (c: Col, r: any) => { const raw = c.text ? c.text(r) : c.dataIndex ? r[c.dataIndex] : null; if (raw == null || raw === '') return null; if (typeof raw === 'number') return { value: raw, type: Number, format: '#,##0.###' }; return { value: /^\d{4}-\d\d-\d\dT/.test(raw) ? dayjs(raw).format('HH:mm DD/MM/YYYY') : /^\d{4}-\d\d-\d\d$/.test(raw) ? d(raw) : String(raw), type: String } }
  await (write as any)([list.map(c => ({ value: c.title as string, fontWeight: 'bold', backgroundColor: '#F8DCE7' })), ...rows.map(r => list.map(c => cell(c, r)))], { columns: list.map(c => ({ width: c.num || c.money ? 16 : 24 })) }).toFile(`${name} ${dayjs().format('DD-MM-YYYY')}.xlsx`)
}
/** file: tên tệp khi xuất Excel; có thì hiện nút xuất. whole: lấy đủ mọi trang. total: cộng các cột số ở dòng cuối. */
export function Grid({ cols, empty, bar, file, whole, total, ...p }: GridProps) {
  const { message } = App.useApp(), [busy, setBusy] = useState(false)
  const list = (cols.filter(Boolean) as Col[]).map(c => typeof c.title === 'string' && c.title ? { ...c, title: tr(c.title) } : c), rows = (p.dataSource ?? []) as any[]
  return <>{(bar || file) && <div className="bar"><div>{bar}</div>{file && <Button icon={<FileExcelOutlined />} disabled={!rows.length} loading={busy} onClick={async () => { setBusy(true); try { await toExcel(file, list, whole ? await whole() : rows) } catch (e) { message.error((e as Error).message) } setBusy(false) }}>{t('Xuất Excel')}</Button>}</div>}
    <Table<any> rowKey="id" size="middle" scroll={{ x: 'max-content' }} pagination={rows.length > 50 && p.pagination === undefined ? { pageSize: 50, showSizeChanger: false } : p.pagination ?? false} locale={{ emptyText: <None text={empty ?? t('Chưa có dữ liệu')} /> }} {...(({ pagination, ...x }) => x)(p)}
      columns={list.map(({ num, money: m, text: _, ...c }, i) => ({ ...c, fixed: i > 0 && i === list.length - 1 && !c.title && c.key && innerWidth > 900 ? 'right' as const : undefined, key: c.key ?? c.dataIndex ?? i, align: num || m ? 'right' as const : c.align, className: `${c.className ?? ''} ${num || m ? 'num' : ''}`, render: c.render ?? (num ? q : m ? money : undefined) }))}
      summary={total && rows.length ? () => <Table.Summary.Row className="sum">{list.map((c, i) => <Table.Summary.Cell key={i} index={i} align={c.num || c.money ? 'right' : undefined}>{i === 0 ? t('Tổng') : (c.num || c.money) && c.dataIndex ? (c.money ? money : q)(rows.reduce((a, r) => a + (Number(r[c.dataIndex!]) || 0), 0)) : ''}</Table.Summary.Cell>)}</Table.Summary.Row> : undefined} /></>
}
/** Danh sách lấy từng trang từ máy chủ. Dùng: <Grid {...list.grid} />. */
export function useList(path: string, size = 50) {
  const [at, setAt] = useState({ path, page: 1 }), page = at.path === path ? at.page : 1
  const url = (p: number, n: number) => `${path}${path.includes('?') ? '&' : '?'}page=${p}&size=${n}`
  const r = useQuery<any>({ queryKey: [url(page, size)], queryFn: () => call('GET', url(page, size)), placeholderData: keepPreviousData })
  const total = r.data?.total ?? 0
  const whole = async () => { const all: any[] = []; for (let p = 1; p <= 100; p++) { const x = await call('GET', url(p, 100)); all.push(...x.items); if (all.length >= x.total) break } return all }
  return { data: r.data, error: r.error, grid: { loading: r.isLoading, dataSource: r.data?.items, whole, pagination: total > size ? { current: page, pageSize: size, total, showSizeChanger: false, showTotal: (n: number) => t('{n} dòng', { n: q(n) }), onChange: (p: number) => setAt({ path, page: p }) } : false as const } }
}

// ---------- Ô nhập ----------
/** Dấu nhóm nghìn và dấu thập phân theo ngôn ngữ đang dùng. */
const [group, point] = locale === 'en-US' ? [',', '.'] : ['.', ',']
export const Num = (p: InputNumberProps<number>) => <InputNumber<number> controls={false} style={{ width: '100%' }} {...p} formatter={v => { if (v == null) return ''; const [a, b] = `${v}`.split('.'); return a.replace(/\B(?=(\d{3})+(?!\d))/g, group) + (b === undefined ? '' : point + b) }} parser={v => Number((v ?? '').replaceAll(group, '').replace(point, '.').replace(/[^\d.-]/g, ''))} />
export const DateIn = ({ value, onChange, allowClear = false, ...p }: { value?: string | null; onChange?: (v: string | null) => void; allowClear?: boolean; disabled?: boolean; id?: string; min?: string }) => <DatePicker format="DD/MM/YYYY" style={{ width: '100%', minWidth: 130 }} allowClear={allowClear} id={p.id} disabled={p.disabled} minDate={p.min ? dayjs(p.min) : undefined} value={value ? dayjs(value) : null} onChange={v => onChange?.(v ? iso(v) : null)} />
export const TimeIn = ({ value, onChange, id }: { value?: string; onChange?: (v: string) => void; id?: string }) => <TimePicker id={id} format="HH:mm" minuteStep={5} allowClear={false} needConfirm={false} style={{ width: '100%' }} value={value ? dayjs('2000-01-01T' + value) : null} onChange={v => v && onChange?.(v.format('HH:mm:ss'))} />
export const StampIn = ({ value, onChange, id }: { value?: string; onChange?: (v: string) => void; id?: string }) => <DatePicker id={id} showTime={{ format: 'HH:mm', minuteStep: 5 }} format="HH:mm DD/MM/YYYY" allowClear={false} needConfirm={false} style={{ width: '100%' }} value={value ? dayjs(value) : null} onChange={v => v && onChange?.(v.format('YYYY-MM-DDTHH:mm:00') + '+07:00')} />
export function Pick({ from, label = x => x.name, only, ...p }: SelectProps & { from: string; label?: (x: any) => string; only?: (x: any) => boolean }) {
  const list = useGet<any[]>(from).data ?? []
  return <Select placeholder={t('Chọn')} popupMatchSelectWidth={false} style={{ width: '100%' }} {...p} showSearch={search} options={list.filter(x => (x.isActive !== false && (!only || only(x))) || x.id === p.value).map(x => ({ value: x.id, label: label(x) }))} />
}
export function usePeriod(first: [Dayjs, Dayjs]) {
  const [r, set] = useState(first), now = dayjs()
  return { from: iso(r[0]), to: iso(r[1]), qs: `from=${iso(r[0])}&to=${iso(r[1])}`, picker: <DatePicker.RangePicker value={r} allowClear={false} format="DD/MM/YYYY" onChange={v => v && set(v as [Dayjs, Dayjs])} presets={[{ label: t('Hôm nay'), value: [now, now] }, { label: t('7 ngày qua'), value: [now.subtract(6, 'day'), now] }, { label: t('Tháng này'), value: [now.startOf('month'), now] }, { label: t('Tháng trước'), value: [now.subtract(1, 'month').startOf('month'), now.subtract(1, 'month').endOf('month')] }]} /> }
}

// ---------- Danh mục thêm, sửa ----------
export type FieldDef = { name: string; label: string; kind?: 'text' | 'area' | 'num' | 'money' | 'switch' | 'date' | 'time' | 'stamp' | 'select' | 'tags' | 'pick' | 'custom'; options?: { value: any; label: string }[]; from?: string; pickLabel?: (x: any) => string; only?: (x: any) => boolean; multiple?: boolean; required?: boolean; half?: boolean; hint?: ReactNode; first?: any; render?: (form: any) => ReactNode; suffix?: string }
export const FieldItem = ({ f, form }: { f: FieldDef; form?: any }) => {
  if (f.kind === 'custom') return <div className="full">{f.render!(form)}</div>
  const c = f.kind === 'area' ? <Input.TextArea autoSize={{ minRows: 2, maxRows: 6 }} /> : f.kind === 'num' || f.kind === 'money' ? <Num suffix={f.kind === 'money' ? 'đ' : f.suffix} /> : f.kind === 'switch' ? <Switch /> : f.kind === 'date' ? <DateIn allowClear={!f.required} /> : f.kind === 'time' ? <TimeIn /> : f.kind === 'stamp' ? <StampIn /> : f.kind === 'select' ? <Select options={f.options} showSearch={search} mode={f.multiple ? 'multiple' : undefined} /> : f.kind === 'tags' ? <Select mode="tags" options={f.options} tokenSeparators={[',']} /> : f.kind === 'pick' ? <Pick from={f.from!} label={f.pickLabel} only={f.only} allowClear={!f.required} mode={f.multiple ? 'multiple' : undefined} /> : <Input />
  return <Form.Item className={f.half ? '' : 'full'} name={f.name} label={tr(f.label)} valuePropName={f.kind === 'switch' ? 'checked' : 'value'} extra={typeof f.hint === 'string' ? tr(f.hint) : f.hint} rules={f.required ? [{ required: true, message: t('Nhập {x}', { x: tr(f.label).toLowerCase() }) }] : undefined}>{c}</Form.Item>
}
export function EditForm({ open, title, value, fields, onClose, onSave, wide }: { open: boolean; title: string; value: any; fields: FieldDef[]; onClose: () => void; onSave: (v: any) => Promise<unknown>; wide?: boolean }) {
  const [form] = Form.useForm(), [busy, setBusy] = useState(false)
  const start = useMemo(() => ({ ...Object.fromEntries(fields.filter(f => f.first !== undefined).map(f => [f.name, f.first])), ...value }), [value, open])
  return <Drawer open={open} title={tr(title)} size={wide ? 760 : 520} onClose={onClose} destroyOnHidden footer={<Space><Button type="primary" loading={busy} onClick={() => form.submit()}>{t('Lưu')}</Button><Button onClick={onClose}>{t('Đóng')}</Button></Space>}>
    <Form form={form} layout="vertical" className="form2" initialValues={start} onFinish={async v => { setBusy(true); if (await onSave({ ...value, ...form.getFieldsValue(true), ...v })) onClose(); setBusy(false) }}>{fields.map(f => <FieldItem key={f.name} f={f} form={form} />)}</Form></Drawer>
}
/** Trang danh mục: bảng, nút thêm, ngăn sửa. */
export function Catalog({ path, name, cols, fields, can = true, wide, blank = {}, remove, filter, bar, extra, map = v => v }: { path: string; name: string; cols: (Col | false)[]; fields: FieldDef[]; can?: boolean; wide?: boolean; blank?: any; remove?: boolean; filter?: (x: any) => boolean; bar?: ReactNode; extra?: (x: any) => ReactNode; map?: (v: any) => any }) {
  const list = useGet<any[]>(path), { send } = useSend(), [edit, setEdit] = useState<any>(null), base = path.split('?')[0]
  return <><Grid loading={list.isLoading} dataSource={filter ? list.data?.filter(filter) : list.data} bar={<Space wrap>{can && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEdit({ ...blank, isActive: true })}>{t('Thêm {name}', { name: tr(name) })}</Button>}{bar}</Space>}
    cols={[...cols, { title: '', key: 'x', align: 'right', render: (_, x) => <Space>{extra?.(x)}{can && <Button size="small" onClick={() => setEdit(x)}>{t('Sửa')}</Button>}{can && remove && <Popconfirm title={t('Xóa {name} này?', { name: tr(name) })} okText={t('Xóa')} cancelText={t('Quay lại')} onConfirm={() => send('DELETE', `${base}/${x.id}`, undefined, 'Đã xóa.')}><Button size="small" danger icon={<DeleteOutlined />} aria-label={t('Xóa')} /></Popconfirm>}</Space> }]} />
    <EditForm open={!!edit} wide={wide} title={t(edit?.id ? 'Sửa {name}' : 'Thêm {name}', { name: tr(name) })} value={edit} fields={fields} onClose={() => setEdit(null)} onSave={v => send(edit.id ? 'PUT' : 'POST', edit.id ? `${base}/${edit.id}` : base, map(v))} /></>
}
export const active: Col = { title: 'Đang dùng', dataIndex: 'isActive', render: v => v ? t('Có') : <span className="mute">{t('Đã tắt')}</span>, text: r => r.isActive ? t('Có') : t('Không') }

/** Ảnh cần phiên đăng nhập mới tải được; bấm để xem to. */
export function Photo({ id, name, onRemove }: { id: string; name: string; onRemove?: () => void }) {
  const x = useQuery({ queryKey: ['photo', id], queryFn: () => photo(id), staleTime: Infinity })
  return <span className="thumb">{x.data ? <Image src={x.data} alt={name} width={112} height={84} /> : <i />}{onRemove && <Popconfirm title={t('Xóa ảnh này?')} okText={t('Xóa')} cancelText={t('Quay lại')} onConfirm={onRemove}><Button size="small" danger icon={<DeleteOutlined />} aria-label={t('Xóa {name}', { name })} /></Popconfirm>}</span>
}
/** Ảnh của một đối tượng: goods:1, ticket:2, doc-license:3. */
export function Attach({ owner, canAdd = true, label = t('Thêm ảnh') }: { owner: string; canAdd?: boolean; label?: string }) {
  const { message } = App.useApp(), list = useGet<any[]>(`/files?owner=${owner}`), { send } = useSend(), [busy, setBusy] = useState(false)
  if (!canAdd && !list.data?.length) return null
  return <div className="files">{list.data?.map(f => f.contentType.startsWith('image/') ? <Photo key={f.id} id={f.id} name={f.name} onRemove={canAdd ? () => send('DELETE', `/files/${f.id}`, undefined, 'Đã xóa.') : undefined} /> : <Button key={f.id} icon={<PaperClipOutlined />} onClick={() => download(f.id, f.name).catch(e => message.error(e.message))}>{f.name}</Button>)}
    {canAdd && <Upload showUploadList={false} accept="image/jpeg,image/png,image/webp" multiple customRequest={async ({ file }) => { setBusy(true); try { const b = new FormData(); b.append('file', file as File); await call('POST', `/files?owner=${owner}`, b); await list.refetch() } catch (e) { message.error((e as Error).message) } setBusy(false) }}><Button icon={<CameraOutlined />} loading={busy}>{tr(label)}</Button></Upload>}</div>
}

// ---------- Biểu đồ nhỏ ----------
/** Cột theo ngày; một chuỗi số, nhãn ở cột đang trỏ và cột cao nhất. */
export function Columns({ data, format = short, label, height = 150 }: { data: { key: string; value: number; name: string; soft?: boolean }[]; format?: (n: number) => string; label: string; height?: number }) {
  const [on, set] = useState<number | null>(null), max = Math.max(1, ...data.map(x => x.value)), top = data.findIndex(x => x.value === max), at = on ?? top
  return <figure className="cols" role="img" aria-label={`${label}: ${data.map(x => `${x.name} ${format(x.value)}`).join(', ')}`} style={{ '--h': `${height}px` } as CSSProperties} onMouseLeave={() => set(null)}>{data.map((x, i) => <div key={x.key} onMouseEnter={() => set(i)} className={i === at ? 'on' : ''}>{i === at && <b>{format(x.value)}</b>}<i className={x.soft ? 'soft' : ''} style={{ height: `calc((100% - 22px) * ${Math.max(0, x.value) / max})` }} />{(data.length <= 16 || i % Math.ceil(data.length / 12) === 0) && <span>{x.name}</span>}</div>)}</figure>
}
export const Bars = ({ data, format = money }: { data: { name: ReactNode; value: number }[]; format?: (n: number) => string }) => { const max = Math.max(1, ...data.map(x => x.value)); return <div className="hbars">{data.map((x, i) => <div key={i}><span>{x.name}</span><i><b style={{ width: `${Math.max(0, x.value) / max * 100}%` }} /></i><span className="num">{format(x.value)}</span></div>)}</div> }
export const Toggle = ({ value, onChange, children }: { value: boolean; onChange: (v: boolean) => void; children: ReactNode }) => <Checkbox checked={value} onChange={e => onChange(e.target.checked)}>{children}</Checkbox>

/** Phút thành giờ phút: 95 → 1 giờ 35. */
export const mins = (v?: number | null) => v == null ? '' : v < 60 ? t('{n} phút', { n: Math.round(v) }) : Math.round(v % 60) ? t('{h} giờ {m}', { h: Math.floor(v / 60), m: Math.round(v % 60) }) : t('{h} giờ', { h: Math.floor(v / 60) })
export const km = (m: number) => `${(m / 1000).toLocaleString(locale, { maximumFractionDigits: 1 })} km`
export const vnd = (v?: number | null) => v == null ? '' : `${money(v)} đ`
/** Mốc giờ: trong hôm nay chỉ ghi giờ. */
export const when = (v?: string | null) => !v ? '' : dayjs(v).isSame(dayjs(), 'day') ? dayjs(v).format('HH:mm') : dayjs(v).format('HH:mm DD/MM')

/** Mã BIN các ngân hàng thường gặp, dùng cho VietQR. */
export const banks = [['970436', 'Vietcombank'], ['970415', 'VietinBank'], ['970418', 'BIDV'], ['970405', 'Agribank'], ['970407', 'Techcombank'], ['970422', 'MB Bank'], ['970416', 'ACB'], ['970432', 'VPBank'], ['970423', 'TPBank'], ['970403', 'Sacombank'], ['970437', 'HDBank'], ['970441', 'VIB'], ['970443', 'SHB'], ['970448', 'OCB'], ['970426', 'MSB'], ['970431', 'Eximbank'], ['970440', 'SeABank'], ['970449', 'LPBank']].map(([value, label]) => ({ value, label }))
