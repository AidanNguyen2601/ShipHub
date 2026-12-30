import { Alert } from 'antd'
import dayjs from 'dayjs'
import { Bars, Columns, Grid, None, d, dm, dt, q, short, type Col } from '../ui'
import { t, tm, tr, word } from '../i18n'

/** Kết quả chạy báo cáo từ máy chủ: cột kèm kiểu (number, date, time, bool, text), các dòng là mảng giá trị. */
export type Result = { columns: { name: string; type: string }[]; rows: any[][]; cut: boolean; ms: number }
export type Def = { id: string; group: string; name: string; note: string; chart: string; x: string; y: string; sql?: string | null; standard: boolean }
export type Catalog = { standard: Def[]; saved: Def[]; canSql: boolean; canSaved: boolean; problem?: string | null }

export const charts: Record<string, string> = tm({ table: 'Bảng', columns: 'Biểu đồ cột', bars: 'Thanh ngang', number: 'Con số' })
export const periods: Record<string, string> = tm({ today: 'Hôm nay', '7d': '7 ngày qua', '30d': '30 ngày qua', month: 'Tháng này', lastmonth: 'Tháng trước' })
/** Khoảng ngày của ô trên bảng điều khiển, tính tới hôm nay. */
export function range(p?: string): [string, string] {
  const n = dayjs(), f = (x: dayjs.Dayjs) => x.format('YYYY-MM-DD')
  switch (p) {
    case 'today': return [f(n), f(n)]
    case '7d': return [f(n.subtract(6, 'day')), f(n)]
    case 'month': return [f(n.startOf('month')), f(n)]
    case 'lastmonth': { const l = n.subtract(1, 'month'); return [f(l.startOf('month')), f(l.endOf('month'))] }
    default: return [f(n.subtract(29, 'day')), f(n)]
  }
}
/** Tên báo cáo chuẩn và tên cột viết trong SQL có bản dịch; báo cáo tự tạo giữ nguyên chữ người viết. */
export const name = (r: Def) => r.standard ? tr(r.name) : r.name

/** Báo cáo chuẩn trả chữ tiếng Việt cố định (trạng thái, loại), nên dịch được; chữ của báo cáo tự tạo giữ nguyên. */
const show = (v: any, type: string, std?: boolean) => v == null ? '' : type === 'number' ? q(Number(v)) : type === 'date' ? d(v) : type === 'time' ? dt(v) : type === 'bool' ? (v ? t('Có') : t('Không')) : std ? word(String(v)) : String(v)
const label = (v: any, type: string, std?: boolean) => v == null ? '' : type === 'date' ? dm(v) : type === 'time' ? dt(v) : std ? word(String(v)) : String(v)
/** Cột nhãn và cột giá trị: theo tên đã đặt, không có thì cột đầu và cột số đầu tiên sau nó. */
export function axes(res: Result, x?: string, y?: string) {
  const at = (n?: string) => n ? res.columns.findIndex(c => c.name === n) : -1
  const xi = Math.max(0, at(x)), yy = at(y)
  const yi = yy >= 0 && res.columns[yy].type === 'number' ? yy : res.columns.findIndex((c, i) => i !== xi && c.type === 'number')
  return { xi, yi }
}

export function Chart({ res, view, x, y, title, std }: { res: Result; view: string; x?: string; y?: string; title: string; std?: boolean }) {
  const { xi, yi } = axes(res, x, y)
  if (!res.rows.length) return <None text={t('Không có dữ liệu trong khoảng ngày này.')} />
  if (yi < 0) return <Alert type="info" title={t('Báo cáo không có cột số để vẽ biểu đồ.')} />
  const cx = res.columns[xi], cy = res.columns[yi], value = (r: any[]) => Number(r[yi]) || 0
  if (view === 'number') {
    const total = res.rows.length === 1 ? value(res.rows[0]) : res.rows.reduce((a, r) => a + value(r), 0)
    return <div className="big"><b>{short(total)}</b><span>{tr(cy.name)}</span></div>
  }
  if (view === 'bars') {
    const top = res.rows.slice(0, 20)
    return <>{res.rows.length > top.length && <p className="soft">{t('{n} dòng đầu', { n: top.length })}</p>}<Bars format={short} data={top.map(r => ({ name: label(r[xi], cx.type, std) || '…', value: value(r) }))} /></>
  }
  // Biểu đồ cột cần mỗi nhãn một cột: gộp các dòng trùng nhãn, ví dụ cùng ngày khác loại.
  const sum = new Map<string, number>()
  for (const r of res.rows) { const k = String(r[xi] ?? ''); sum.set(k, (sum.get(k) ?? 0) + value(r)) }
  return <Columns label={`${title}: ${tr(cy.name)}`} data={[...sum].map(([k, v]) => ({ key: k, value: v, name: label(k, cx.type, std) }))} />
}

/** Bảng kết quả, có xuất Excel và chỉnh cột như các bảng khác; cách xem lưu riêng từng báo cáo. */
export function Table({ res, file, view, small, std }: { res: Result; file: string; view: string; small?: boolean; std?: boolean }) {
  const cols: Col[] = res.columns.map((c, i) => ({ title: tr(c.name), key: `c${i}`, dataIndex: `c${i}`, num: c.type === 'number', render: c.type === 'number' ? undefined : (v: any) => show(v, c.type, std), text: c.type === 'number' ? undefined : (r: any) => show(r[`c${i}`], c.type, std) }))
  const rows = res.rows.map((r, n) => Object.fromEntries([['id', n], ...r.map((v, i) => [`c${i}`, v])]))
  // Không cộng dòng tổng: nhiều cột là bình quân hoặc tỷ lệ, cộng lại sẽ sai.
  return <Grid view={view} file={file} size={small ? 'small' : undefined} pagination={small ? { pageSize: 6, size: 'small' } : undefined} dataSource={rows} cols={cols} empty={t('Không có dữ liệu trong khoảng ngày này.')} />
}

export const Info = ({ res }: { res: Result }) => <p className="soft">{t('{n} dòng, chạy trong {ms} ms.', { n: q(res.rows.length), ms: q(res.ms) })}{res.cut && <b className="red"> {t('Chỉ hiện 5.000 dòng đầu, hãy thu hẹp điều kiện.')}</b>}</p>
