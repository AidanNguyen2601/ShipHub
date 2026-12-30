import { useState } from 'react'
import { Input, Segmented, Select, Space, Spin } from 'antd'
import dayjs from 'dayjs'
import { Grid, Page, useGet, useList, usePeriod } from '../../ui'
import { t, tm, tr } from '../../i18n'

/** Tên bảng dữ liệu; bảng chưa có ở đây thì giữ tên gốc. */
const tables: Record<string, string> = tm({
  User: 'Tài khoản', PermGroup: 'Nhóm quyền', ReportDef: 'Báo cáo động', Setting: 'Cài đặt', TaxRate: 'Thuế', Region: 'Khu vực', VehicleType: 'Loại xe', Tariff: 'Bảng giá', Extra: 'Dịch vụ thêm', PeakRule: 'Giờ cao điểm', Voucher: 'Mã giảm giá',
  Customer: 'Khách hàng', Place: 'Địa chỉ', Driver: 'Tài xế', Order: 'Đơn hàng', Stop: 'Điểm giao', OrderExtra: 'Dịch vụ của đơn', TollFee: 'Phí phát sinh', OrderEvent: 'Diễn biến đơn', Trip: 'Chuyến', Offer: 'Lời mời tài xế',
  Account: 'Tài khoản tiền', Txn: 'Giao dịch', Entry: 'Bút toán', CashRequest: 'Lệnh nạp, rút', Ticket: 'Khiếu nại', TicketNote: 'Trao đổi khiếu nại', StoredFile: 'Ảnh',
})
const kinds = [{ value: '', label: t('Tất cả') }, { value: 'work', label: t('Thao tác') }, { value: 'changed', label: t('Có đổi dữ liệu') }, { value: 'login', label: t('Đăng nhập') }]
const at = (v: string) => dayjs(v).format('HH:mm:ss DD/MM/YYYY')
const shown = (v: string | null) => v === null ? <span className="mute">{t('trống')}</span> : v === '' ? <span className="mute">{t('rỗng')}</span> : v

/** Giá trị trước và sau của từng trường; "*" là cả dòng được thêm hoặc xóa. */
function Changes({ id }: { id: number }) {
  const q = useGet<any>(`/audit/${id}`)
  if (!q.data) return <Spin size="small" />
  const rows: any[] = q.data.changes
  if (!rows.length) return <span className="mute">{t('Không có thay đổi dữ liệu.')}</span>
  return <table className="table audit-diff"><thead><tr><th>{t('Dữ liệu')}</th><th>{t('Mã')}</th><th>{t('Trường')}</th><th>{t('Trước')}</th><th>{t('Sau')}</th></tr></thead><tbody>
    {rows.map((c, i) => <tr key={i}><td>{tables[c.table] ?? c.table}</td><td className="num">{c.key}</td>
      {c.field === '*' ? <td colSpan={3}>{c.from === null ? <><b>{t('Thêm mới')}</b> {c.to}</> : <><b>{t('Xóa')}</b> {c.from}</>}</td>
        : <><td>{c.field}</td><td className="was">{shown(c.from)}</td><td className="now">{shown(c.to)}</td></>}</tr>)}
  </tbody>{q.data.edits >= 300 && <caption className="mute">{t('Chỉ giữ 300 thay đổi đầu tiên của thao tác này.')}</caption>}</table>
}

export default function Audit() {
  const p = usePeriod([dayjs().subtract(6, 'day'), dayjs()]), [kind, setKind] = useState(''), [user, setUser] = useState<number>(), [action, setAction] = useState<string>(), [text, setText] = useState('')
  const people = useGet<any[]>('/audit/people'), actions = useGet<string[]>('/audit/actions')
  const qs = new URLSearchParams({ from: p.from, to: p.to, kind, q: text, ...(user ? { user: String(user) } : {}), ...(action ? { action } : {}) })
  const list = useList(`/audit?${qs}`)
  return <Page title="Nhật ký thao tác">
    <p className="soft">{t('Ghi mọi lần đăng nhập, kể cả sai, và mọi thao tác thay đổi dữ liệu của nhân viên, kèm giá trị trước và sau. Bấm vào một dòng để xem chi tiết.')}</p>
    <Grid {...list.grid} file="Nhat ky thao tac" bar={<Space wrap>{p.picker}<Segmented value={kind} onChange={v => setKind(String(v))} options={kinds} />
      <Select aria-label={t('Người làm')} allowClear showSearch optionFilterProp="label" placeholder={t('Mọi người')} value={user} onChange={setUser} options={(people.data ?? []).map(u => ({ value: u.id, label: `${u.fullName} (${u.userName})` }))} style={{ minWidth: 200 }} />
      <Select aria-label={t('Việc')} allowClear showSearch placeholder={t('Mọi việc')} value={action} onChange={setAction} options={(actions.data ?? []).map(a => ({ value: a, label: tr(a) }))} style={{ minWidth: 200 }} />
      <Input.Search placeholder={t('Nội dung, tên, địa chỉ IP')} allowClear onSearch={setText} style={{ width: 240 }} /></Space>}
      expandable={{ expandedRowRender: r => <Changes id={r.id} />, rowExpandable: r => r.edits > 0 }}
      cols={[{ title: 'Lúc', dataIndex: 'at', render: at }, { title: 'Người', dataIndex: 'user', render: (v, r) => r.userId ? v : <span className="mute">{v || t('Hệ thống')}</span> }, { title: 'Việc', dataIndex: 'action', render: v => v.startsWith('Đăng nhập ') ? <span className="red">{tr(v)}</span> : tr(v), text: r => tr(r.action) },
        { title: 'Nội dung', dataIndex: 'detail' }, { title: 'Đổi', dataIndex: 'edits', num: true, render: v => v || '' }, { title: 'IP', dataIndex: 'ip', className: 'mute' }]} /></Page>
}
