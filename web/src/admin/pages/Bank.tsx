import { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { Alert, AutoComplete, Button, Collapse, Form, Input, Popconfirm, Segmented, Select, Space } from 'antd'
import { CaretRightOutlined, CopyOutlined, DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import dayjs from 'dayjs'
import { call } from '../../api'
import { fold, Load, None, Page, Panel, useGet, usePeriod, useSend } from '../../ui'
import { RegionPick } from './Today'
import { charts, Chart, Info, name, Table, type Catalog, type Def, type Result } from '../report'
import { t, tr } from '../../i18n'

const root = '/danh-sach-bao-cao'
export const useCatalog = (on = true) => useGet<Catalog>(on ? '/reports/list' : null)

function List() {
  const q = useCatalog(), [find, setFind] = useState('')
  return <Load q={q}>{(c: Catalog) => {
    const all = [...c.standard, ...c.saved].filter(r => !find || fold(`${name(r)} ${r.standard ? tr(r.note) : r.note}`).includes(fold(find)))
    const groups = [...new Set(all.map(r => r.group))]
    return <Page title={t('Danh sách báo cáo')} extra={<><Input.Search allowClear placeholder={t('Tìm báo cáo')} value={find} onChange={e => setFind(e.target.value)} style={{ width: 220 }} />{c.canSql && <Link to={`${root}/moi`}><Button type="primary" icon={<PlusOutlined />}>{t('Báo cáo mới')}</Button></Link>}</>}>
      {c.problem && <Alert type="warning" showIcon title={tr(c.problem)} style={{ marginBottom: 16 }} />}
      <p className="soft">{t('Báo cáo chuẩn có sẵn trong hệ thống. Báo cáo tự tạo viết bằng SQL trên dữ liệu chỉ đọc, chỉ người xem được số liệu toàn công ty mới thấy.')}</p>
      {!groups.length && <None text={t('Không có báo cáo nào khớp.')} />}
      <div className="rgroups">{groups.map(g => <Panel key={g} title={tr(g)}><ul className="rlist">{all.filter(r => r.group === g).map(r => <li key={r.id}><Link to={`${root}/${r.id}`}>{name(r)}</Link>{!r.standard && <span className="tag mute">{t('Tự tạo')}</span>}<small>{r.standard ? tr(r.note) : r.note}</small></li>)}</ul></Panel>)}</div>
    </Page>
  }}</Load>
}

function View({ id }: { id: string }) {
  const p = usePeriod([dayjs().subtract(29, 'day'), dayjs()]), [region, setRegion] = useState<number>(), nav = useNavigate(), { send } = useSend(), cat = useCatalog().data
  const q = useGet<{ report: Def; result: Result }>(`/reports/run/${id}?${p.qs}${region ? `&region=${region}` : ''}`)
  const r = q.data?.report, canSql = cat?.canSql
  return <Page title={r ? name(r) : t('Báo cáo')} extra={<><RegionPick value={region} onChange={setRegion} />{p.picker}
    {canSql && r && <Link to={`${root}/moi?tu=${r.id}`}><Button icon={<CopyOutlined />}>{t('Sao chép')}</Button></Link>}
    {canSql && r && !r.standard && <><Link to={`${root}/${r.id}/sua`}><Button icon={<EditOutlined />}>{t('Sửa')}</Button></Link><Popconfirm title={t('Xóa báo cáo này?')} okText={t('Xóa')} cancelText={t('Quay lại')} onConfirm={async () => { if (await send('DELETE', `/reports/saved/${r.id}`, undefined, 'Đã xóa.')) nav(root) }}><Button danger icon={<DeleteOutlined />} aria-label={t('Xóa')} /></Popconfirm></>}</>}>
    <p><Link to={root}>{t('Danh sách báo cáo')}</Link>{r && ` · ${tr(r.group)}`}</p>
    <Load q={q}>{({ report, result }) => <>
      {report.note && <p className="soft">{report.standard ? tr(report.note) : report.note}</p>}
      {report.chart !== 'table' && <Panel title={charts[report.chart]}><Chart std={report.standard} res={result} view={report.chart} x={report.x} y={report.y} title={name(report)} /></Panel>}
      <Panel title={t('Số liệu')}><Info res={result} /><Table std={report.standard} res={result} file={name(report)} view={`report|${report.id}`} /></Panel>
    </>}</Load>
  </Page>
}

const sample = `-- @from, @to: khoảng ngày đã chọn (mốc giờ, @to không tính); @regions: khu vực đã chọn, rỗng là mọi khu vực.
SELECT created_day AS "Ngày", count(*) AS "Đơn", sum(gross) AS "Cước"
FROM orders
WHERE created_at >= @from AND created_at < @to
  AND (cardinality(@regions) = 0 OR region_id = ANY(@regions))
GROUP BY created_day
ORDER BY created_day`

function Editor({ id }: { id?: string }) {
  const [form] = Form.useForm(), [sp] = useSearchParams(), from = sp.get('tu'), nav = useNavigate(), { send, busy } = useSend(), cat = useCatalog().data
  const p = usePeriod([dayjs().subtract(29, 'day'), dayjs()]), [region, setRegion] = useState<number>()
  const [res, setRes] = useState<Result>(), [error, setError] = useState(''), [running, setRunning] = useState(false), schema = useGet<any[]>('/reports/schema')
  const base = id ?? from, src = useGet<{ report: Def }>(base ? `/reports/run/${base}?from=${dayjs().format('YYYY-MM-DD')}&to=${dayjs().format('YYYY-MM-DD')}` : null).data?.report
  useEffect(() => {
    if (!base) form.setFieldsValue({ sql: sample, chart: 'columns' })
    else if (src) form.setFieldsValue({ ...src, name: id ? src.name : `${name(src)} (${t('bản sao')})`, group: src.standard ? tr(src.group) : src.group, note: src.standard ? tr(src.note) : src.note })
  }, [src, base, id, form])
  const chart = Form.useWatch('chart', form), [x, y] = [Form.useWatch('x', form), Form.useWatch('y', form)]
  const run = async () => { setRunning(true); setError(''); try { setRes(await call<Result>('POST', '/reports/try', { sql: form.getFieldValue('sql'), from: p.from, to: p.to, region })) } catch (e) { setError((e as Error).message); setRes(undefined) } setRunning(false) }
  const groups = useMemo(() => [...new Set(cat?.saved.map(r => r.group) ?? [])].map(value => ({ value })), [cat])
  const cols = (res?.columns ?? []).map(c => ({ value: c.name, label: c.name }))
  return <Page title={id ? t('Sửa báo cáo') : t('Báo cáo mới')} extra={<><RegionPick value={region} onChange={setRegion} />{p.picker}</>}>
    <p><Link to={root}>{t('Danh sách báo cáo')}</Link></p>
    <div className="sqlbox">
      <Form form={form} layout="vertical" onFinish={async v => { const r = await send<{ id: string }>(id ? 'PUT' : 'POST', id ? `/reports/saved/${id}` : '/reports/saved', v); if (r) nav(`${root}/${r.data.id}`) }}>
        <div className="cols2"><Form.Item name="name" label={t('Tên báo cáo')} rules={[{ required: true, message: t('Nhập tên báo cáo') }]}><Input maxLength={120} /></Form.Item><Form.Item name="group" label={t('Nhóm')}><AutoComplete options={groups} placeholder={t('Báo cáo tự tạo')} /></Form.Item></div>
        <Form.Item name="note" label={t('Mô tả')}><Input.TextArea autoSize={{ minRows: 1, maxRows: 3 }} maxLength={1000} /></Form.Item>
        <Form.Item name="sql" label="SQL" rules={[{ required: true, message: t('Nhập câu SQL') }]} extra={t('Chỉ một câu SELECT hoặc WITH. Chạy bằng tài khoản chỉ đọc, tối đa 10 giây và 5.000 dòng. Ctrl + Enter để chạy thử.')}>
          <Input.TextArea className="code" spellCheck={false} autoSize={{ minRows: 10, maxRows: 28 }} onKeyDown={e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); run() } }} />
        </Form.Item>
        <div className="cols2"><Form.Item name="chart" label={t('Hiển thị')}><Segmented options={Object.entries(charts).map(([value, label]) => ({ value, label }))} /></Form.Item>
          {chart !== 'table' && <Space wrap><Form.Item name="x" label={t('Cột nhãn')}><Select allowClear style={{ width: 170 }} options={cols} placeholder={t('Cột đầu')} /></Form.Item><Form.Item name="y" label={t('Cột giá trị')}><Select allowClear style={{ width: 170 }} options={cols.filter((_, i) => res?.columns[i].type === 'number')} placeholder={t('Cột số đầu tiên')} /></Form.Item></Space>}</div>
        <Space><Button onClick={run} loading={running} icon={<CaretRightOutlined />}>{t('Chạy thử')}</Button><Button type="primary" htmlType="submit" loading={busy}>{t('Lưu')}</Button><Button onClick={() => nav(id ? `${root}/${id}` : root)}>{t('Hủy')}</Button></Space>
      </Form>
      <Panel title={t('Dữ liệu có thể dùng')} className="schema"><Load q={schema}>{(list: any[]) => <Collapse size="small" ghost items={list.map(v => ({ key: v.name, label: <><code>{v.name}</code> <small>{tr(v.note)}</small></>, children: <p className="cols-list">{v.columns.map((c: any) => <span key={c.name} title={c.type}><code>{c.name}</code></span>)}</p> }))} />}</Load></Panel>
    </div>
    {error && <Alert type="error" showIcon title={error} style={{ margin: '16px 0' }} />}
    {res && <>{chart && chart !== 'table' && <Panel title={charts[chart]}><Chart res={res} view={chart} x={x} y={y} title={form.getFieldValue('name') ?? ''} /></Panel>}<Panel title={t('Kết quả chạy thử')}><Info res={res} /><Table res={res} file={form.getFieldValue('name') || t('Báo cáo')} view="report|try" /></Panel></>}
  </Page>
}

export default function Bank() {
  const { id } = useParams(), edit = location.pathname.endsWith('/sua')
  return id === 'moi' ? <Editor /> : id && edit ? <Editor id={id} /> : id ? <View key={id} id={id} /> : <List />
}
