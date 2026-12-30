import { lazy, Suspense, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { App, Input } from 'antd'
import { call } from '../../api'
import { decode } from '../../map'
import OrderForm, { blankDraft, draftMarks, pickOnMap, toOrder, useQuote, type Draft } from '../../orderform'
import { useSend, useSession, vnd } from '../../ui'
import { t } from '../../i18n'

const MapView = lazy(() => import('../../map'))
/** Khách gọi tổng đài: nhân viên nhập số điện thoại rồi lập đơn thay. */
export default function NewOrder() {
  const s = useSession(), nav = useNavigate(), { message } = App.useApp(), { send, busy } = useSend(), [d, setRaw] = useState<Draft>(blankDraft), [on, setOn] = useState(0), [phone, setPhone] = useState(''), [name, setName] = useState(''), [who, setWho] = useState<any>(undefined), quote = useQuote(d, false)
  const set = (f: (d: Draft) => Draft) => setRaw(f), marks = useMemo(() => draftMarks(d, on, set), [d.stops, on]), way = d.stops.every(x => x.lat !== undefined) ? quote.data?.line : null
  const find = async () => { const p = phone.replace(/\D/g, ''); if (p.length < 9) return; try { const r = await call('GET', `/customers?q=${p}`), c = r.items.find((x: any) => x.phone === p) ?? null; setWho(c); const n = c?.name ?? name; if (c) setName(c.name); set(o => ({ ...o, stops: o.stops.map((x, i) => i ? x : { ...x, name: x.name || n, phone: x.phone || p }) })) } catch (e) { message.error((e as Error).message) } }
  return <div className="phone-order"><div className="left"><h1>{t('Đặt hộ khách')}</h1><div style={{ margin: '12px 0 16px' }}><div className="form2" style={{ gap: 8 }}><Input.Search placeholder={t('Điện thoại khách gọi tới')} aria-label={t('Điện thoại khách')} enterButton={t('Tìm')} value={phone} onChange={e => { setPhone(e.target.value); setWho(undefined) }} onSearch={find} onBlur={find} /><Input placeholder={t('Tên khách')} aria-label={t('Tên khách')} value={name} disabled={!!who} onChange={e => setName(e.target.value)} /></div>{who === null && <small>{t('Số mới. Tài khoản khách được mở khi đặt đơn.')}</small>}{who && <small>{who.orders}{' '}{t('đơn trong 30 ngày, ví')}{' '}{vnd(who.wallet)}</small>}</div>
    <OrderForm d={d} set={set} on={on} setOn={setOn} mine={false} wallet={who ? Math.max(0, who.wallet + who.creditLimit) : undefined} busy={busy} label={t('Đặt đơn')} submit={async total => { if (phone.replace(/\D/g, '').length < 9 || !name.trim() && !who) { message.error(t('Nhập điện thoại và tên khách.')); return } const r = await send('POST', '/orders', { customerId: who?.id ?? null, phone, name, order: toOrder(d, total) }, null); if (r) { message.success(t('Đã đặt đơn {code}.', { code: r.data.code })); nav(`/don/${r.data.id}`) } }} /></div>
    <div className="right2"><Suspense fallback={<div className="map" />}><MapView marks={marks} lines={way ? [{ id: 'w', points: decode(way), color: '#C2185B', dash: quote.data?.estimated }] : []} center={s.regions[0]} fit={d.stops.map(x => x.lat).join() + !!way} onClick={p => { pickOnMap(set, on, p); if (on === 0 && d.stops[1]?.lat === undefined) setOn(1) }} /></Suspense></div></div>
}
