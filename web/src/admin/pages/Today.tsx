import { useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Button, Drawer, Form, Input, Popconfirm, Segmented, Select, Space, Spin, Tooltip } from 'antd'
import { DeleteOutlined, EditOutlined, HolderOutlined, PlusOutlined, SettingOutlined } from '@ant-design/icons'
import dayjs from 'dayjs'
import { Columns, Load, Page, Panel, q as qty, short, useGet, useSend, useSession } from '../../ui'
import { charts, Chart, name, periods, range, Table, type Catalog, type Def, type Result } from '../report'
import { t, tm, tr } from '../../i18n'

export const RegionPick = ({ value, onChange }: { value?: number; onChange: (v?: number) => void }) => { const s = useSession(); return s.regions.length > 1 ? <Select aria-label={t('Khu vực')} allowClear placeholder={t('Mọi khu vực')} value={value} onChange={onChange} style={{ minWidth: 170 }} options={s.regions.map(r => ({ value: r.id, label: r.name }))} /> : null }

/** Một ô trên bảng điều khiển; W là số cột trên lưới 12 cột. */
type W = { id: string; kind: string; w: number; report?: string; view?: string; period?: string; title?: string }
const kinds: Record<string, string> = tm({ stats: 'Số liệu hôm nay', todo: 'Việc cần làm', days: 'Đơn đặt 14 ngày', hours: 'Đơn theo giờ hôm nay', report: 'Báo cáo' })
const widths = [{ value: 3, label: '¼' }, { value: 4, label: '⅓' }, { value: 6, label: '½' }, { value: 8, label: '⅔' }, { value: 12, label: t('Cả hàng') }]
const newId = () => Math.random().toString(36).slice(2, 9)

function Stats({ d }: { d: any }) {
  const n = d.today
  return <div className="stats"><Link to="/don?tab=searching">{t('Đang tìm tài xế')}<b className={n.searching > 5 ? 'red' : ''}>{n.searching}</b></Link><Link to="/don?tab=running">{t('Đang giao')}<b>{n.running}</b></Link><Link to="/don?tab=done">{t('Xong hôm nay')}<b>{n.done}</b></Link><Link to="/don?tab=cancelled">{t('Hủy hôm nay')}<b>{n.cancelled}</b></Link><div>{t('Tìm tài xế mất')}<b>{n.findSeconds == null ? '…' : n.findSeconds < 90 ? t('{n} giây', { n: n.findSeconds }) : t('{n} phút', { n: qty(n.findSeconds / 60 > 10 ? Math.round(n.findSeconds / 60) : +(n.findSeconds / 60).toFixed(1)) })}</b></div><Link to="/tai-xe?tab=online">{t('Tài xế bật máy')}<b>{d.online}<small> / {t('{n} bận', { n: d.busy })}</small></b></Link>{d.money && <><div>{t('Cước đơn xong')}<b>{short(d.money.gross)}</b></div><div>{t('Chiết khấu')}<b>{short(d.money.commission)}</b></div></>}</div>
}
function Todo({ d, edit }: { d: any; edit: boolean }) {
  const s = useSession(), todo: [string, string, number, boolean?][] = [['/ban-do', t('Chuyến chờ quá lâu, cần gán tay'), d.alerts, true], ['/don?tab=running', t('Đơn có phí phát sinh chờ duyệt'), d.tolls], ['/khieu-nai', t('Khiếu nại chưa đóng'), d.tickets], ['/tai-xe?tab=pending', t('Hồ sơ tài xế chờ duyệt'), d.pendingDrivers], ['/nap-rut', t('Lệnh nạp, rút chờ kế toán'), d.cash], ['/gom', t('Đơn trong ngày chờ gom'), d.today.batch]]
  const need = todo.filter(x => x[2] > 0 && (x[0] !== '/nap-rut' || s.can('money.cash')) && (x[0] !== '/gom' || s.can('batches.manage')) && (x[0] !== '/ban-do' || s.can('dispatch.view')) && (x[0] !== '/khieu-nai' || s.can('tickets.view')))
  // Không còn việc tồn thì ô tự ẩn, chỉ hiện khi đang sắp xếp bảng.
  return need.length ? <div className="todo">{need.map(([to, label, n, bad]) => <Link key={to + label} to={to} className={bad ? 'bad' : ''}><span>{label}</span><span className="num">{n}</span></Link>)}</div> : edit ? <p className="soft">{t('Không có việc tồn. Ô này tự ẩn khi không có việc.')}</p> : null
}
const Days = ({ d }: { d: any }) => <Panel title={t('Đơn đặt 14 ngày')}><Columns label={t('Đơn mỗi ngày')} format={v => String(v)} data={d.days.map((x: any) => ({ key: x.date, value: x.orders, name: dayjs(x.date).format('DD/MM') }))} /></Panel>
const Hours = ({ d }: { d: any }) => <Panel title={t('Theo giờ hôm nay')}><Columns label={t('Đơn mỗi giờ')} format={v => String(v)} data={d.hours.filter((h: any) => h.hour >= 6).map((h: any) => ({ key: String(h.hour), value: h.orders, name: h.hour % 3 === 0 ? t('{h} giờ', { h: h.hour }) : '' }))} /></Panel>

function Report({ w, region }: { w: W; region?: number }) {
  const [from, to] = range(w.period), q = useGet<{ report: Def; result: Result }>(`/reports/run/${w.report}?from=${from}&to=${to}${region ? `&region=${region}` : ''}`, 60_000)
  const r = q.data?.report, view = w.view ?? r?.chart ?? 'table', title = w.title || (r ? name(r) : t('Báo cáo'))
  return <Panel title={title} extra={<Space size={12}><small>{periods[w.period ?? '30d']}</small><Link to={`/danh-sach-bao-cao/${w.report}`}>{t('Mở')}</Link></Space>}>
    <Load q={q}>{({ report, result }) => view === 'table' ? <Table small std={report.standard} res={result} file={title} view={`report|${report.id}|ô`} /> : <Chart std={report.standard} res={result} view={view} x={report.x} y={report.y} title={title} />}</Load>
  </Panel>
}

/** Thêm hoặc sửa một ô: chọn loại, báo cáo, cách hiển thị, khoảng ngày, độ rộng. */
function Setup({ value, cat, onOk, onClose }: { value?: W; cat?: Catalog; onOk: (w: W) => void; onClose: () => void }) {
  const [form] = Form.useForm<W>(), kind = Form.useWatch('kind', form), s = useSession()
  const list = [...cat?.standard ?? [], ...cat?.saved ?? []], groups = [...new Set(list.map(r => r.group))]
  const builtins = Object.entries(kinds).filter(([k]) => k !== 'report' || s.can('reports.view'))
  return <Drawer open={!!value} title={value?.kind ? t('Sửa ô') : t('Thêm ô')} onClose={onClose} destroyOnHidden extra={<Button type="primary" onClick={() => form.submit()}>{t('Xong')}</Button>}>
    <Form form={form} layout="vertical" initialValues={value?.kind ? value : { kind: s.can('reports.view') ? 'report' : 'stats', w: 6, period: '30d' }} onFinish={v => onOk({ ...value, ...v, id: value?.id || newId() } as W)}>
      <Form.Item name="kind" label={t('Loại ô')}><Select options={builtins.map(([value, label]) => ({ value, label }))} /></Form.Item>
      {kind === 'report' && <>
        <Form.Item name="report" label={t('Báo cáo')} rules={[{ required: true, message: t('Chọn báo cáo') }]}><Select showSearch={{ optionFilterProp: 'label' }} options={groups.map(g => ({ label: tr(g), options: list.filter(r => r.group === g).map(r => ({ value: r.id, label: name(r) })) }))} /></Form.Item>
        <Form.Item name="view" label={t('Hiển thị')} extra={t('Để trống là theo cách đã đặt của báo cáo.')}><Select allowClear options={Object.entries(charts).map(([value, label]) => ({ value, label }))} /></Form.Item>
        <Form.Item name="period" label={t('Khoảng ngày')}><Select options={Object.entries(periods).map(([value, label]) => ({ value, label }))} /></Form.Item>
        <Form.Item name="title" label={t('Tiêu đề')}><Input maxLength={100} placeholder={t('Theo tên báo cáo')} /></Form.Item>
      </>}
      <Form.Item name="w" label={t('Độ rộng')}><Segmented options={widths} /></Form.Item>
    </Form>
  </Drawer>
}

export default function Today() {
  const s = useSession(), [region, setRegion] = useState<number>(), { send, busy } = useSend()
  const dash = useGet<any>(`/dashboard${region ? `?region=${region}` : ''}`, 15_000), board = useGet<{ widgets: W[]; mine: boolean; canDefault: boolean }>('/board')
  const cat = useGet<Catalog>(s.can('reports.view') ? '/reports/list' : null).data
  const [edit, setEdit] = useState<W[] | null>(null), [setup, setSetup] = useState<W>(), [drag, setDrag] = useState<number | null>(null)
  const list = edit ?? board.data?.widgets ?? [], all = [...cat?.standard ?? [], ...cat?.saved ?? []], known = new Set(all.map(r => r.id))
  // Ô báo cáo người này không xem được thì bỏ qua, không báo lỗi.
  const shown = list.filter(w => w.kind !== 'report' || s.can('reports.view') && (!cat || known.has(w.report!)))
  const put = (i: number, w?: W) => setEdit(l => { const x = [...l!]; if (w) x[i] = w; else x.splice(i, 1); return x })
  const move = (from: number, to: number) => setEdit(l => { const x = [...l!], [w] = x.splice(from, 1); x.splice(to, 0, w); return x })
  const save = async (path: string, body?: unknown, method = 'PUT') => { if (await send(method, path, body)) setEdit(null) }
  const body = (w: W): ReactNode => {
    if (w.kind === 'report') return <Report w={w} region={region} />
    const d = dash.data
    if (!d) return dash.error ? <Load q={dash}>{() => null}</Load> : <div className="spin"><Spin /></div>
    return w.kind === 'stats' ? <Stats d={d} /> : w.kind === 'todo' ? <Todo d={d} edit={!!edit} /> : w.kind === 'days' ? <Days d={d} /> : <Hours d={d} />
  }
  const tools = edit ? <>
    <Button icon={<PlusOutlined />} onClick={() => setSetup({ id: '', kind: '', w: 6 })}>{t('Thêm ô')}</Button>
    {board.data?.mine && <Popconfirm title={t('Bỏ cách sắp của bạn và dùng bảng mặc định?')} okText={t('Về mặc định')} cancelText={t('Quay lại')} onConfirm={() => save('/board', undefined, 'DELETE')}><Button>{t('Về mặc định')}</Button></Popconfirm>}
    {board.data?.canDefault && <Popconfirm title={t('Mọi người chưa tự sắp bảng sẽ thấy bảng này.')} okText={t('Đặt mặc định')} cancelText={t('Quay lại')} onConfirm={() => save('/board/default', { widgets: edit })}><Button>{t('Đặt làm mặc định cho mọi người')}</Button></Popconfirm>}
    <Button onClick={() => setEdit(null)}>{t('Hủy')}</Button><Button type="primary" loading={busy} onClick={() => save('/board', { widgets: edit })}>{t('Lưu')}</Button>
  </> : <Button icon={<EditOutlined />} onClick={() => setEdit(board.data?.widgets ?? [])} disabled={!board.data}>{t('Sắp xếp bảng')}</Button>
  return <Page title={t('Hôm nay, {d}', { d: dayjs().format('DD/MM') })} extra={<Space wrap><RegionPick value={region} onChange={setRegion} />{tools}</Space>}>
    {edit && <p className="soft">{t('Kéo biểu tượng ⠿ để đổi chỗ, chọn độ rộng, bấm bánh răng để đổi nội dung ô. Bấm Lưu khi xong.')}</p>}
    <Load q={board}>{() => <div className={`board${edit ? ' editing' : ''}`}>{shown.map(w => {
      const i = list.indexOf(w), inner = body(w)
      if (!edit && inner === null) return null
      return <div key={w.id} className={`cell${drag === i ? ' drag' : ''}`} style={{ '--w': w.w } as any}
        onDragOver={edit ? e => { e.preventDefault(); if (drag !== null && drag !== i) { move(drag, i); setDrag(i) } } : undefined} onDrop={() => setDrag(null)}>
        {edit && <div className="cellbar"><span className="grip2" draggable onDragStart={e => { setDrag(i); e.dataTransfer.effectAllowed = 'move' }} onDragEnd={() => setDrag(null)} aria-label={t('Kéo để đổi chỗ')}><HolderOutlined /></span>
          <b>{w.kind === 'report' ? w.title || (all.find(r => r.id === w.report) ? name(all.find(r => r.id === w.report)!) : kinds.report) : kinds[w.kind]}</b>
          <Segmented size="small" value={w.w} options={widths} onChange={v => put(i, { ...w, w: v as number })} />
          <Tooltip title={t('Đổi nội dung ô')}><Button size="small" type="text" icon={<SettingOutlined />} onClick={() => setSetup(w)} aria-label={t('Đổi nội dung ô')} /></Tooltip>
          <Tooltip title={t('Bỏ ô')}><Button size="small" type="text" danger icon={<DeleteOutlined />} onClick={() => put(i)} aria-label={t('Bỏ ô')} /></Tooltip></div>}
        {inner}
      </div>
    })}{edit && !shown.length && <p className="soft">{t('Bảng đang trống. Bấm Thêm ô để bắt đầu.')}</p>}</div>}</Load>
    <Setup value={setup} cat={cat} onClose={() => setSetup(undefined)} onOk={w => { setEdit(l => { const x = [...l ?? []], i = x.findIndex(a => a.id === w.id); if (i >= 0) x[i] = w; else x.push(w); return x }); setSetup(undefined) }} />
  </Page>
}
