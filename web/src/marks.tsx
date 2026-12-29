import { type ReactNode } from 'react'

/** Dấu hiệu nhận diện: mỗi điểm dừng là một cột cây số, chỏm màu theo trạng thái. */
export const mocSvg = (n: number | string, state = 'Pending') => `<svg class="moc ${state}" viewBox="0 0 28 36" width="28" height="36" aria-hidden="true"><path class="base" d="M1.5 33.5h25"/><path class="body" d="M4 33V13a10 10 0 0 1 20 0v20z"/><path class="cap" d="M4 14.5V13a10 10 0 0 1 20 0v1.5z"/><text x="14" y="28" text-anchor="middle">${n}</text></svg>`
export const Moc = ({ n, state }: { n: number | string; state?: string }) => <span className="mocbox" dangerouslySetInnerHTML={{ __html: mocSvg(n, state) }} />

const shapes: Record<string, string> = {
  moto: '<circle cx="7" cy="19" r="4"/><circle cx="25" cy="19" r="4"/><path d="M7 19l5-6h8l5 6M20 13l3-5h3M12 13H8"/><path class="fill" d="M3 4h8v8H3z"/>',
  trike: '<circle cx="8" cy="19" r="4"/><circle cx="26" cy="19" r="4"/><path class="fill" d="M2 7h15v8H2z"/><path d="M17 15h5l4 4M22 15V7h3"/>',
  van: '<circle cx="9" cy="20" r="3"/><circle cx="24" cy="20" r="3"/><path class="fill" d="M2 6h17v13h-7a3 3 0 0 0-6 0H2z"/><path d="M19 6h5l6 7v7h-3M12 20h9M19 13h11"/>',
  truck: '<circle cx="8" cy="20" r="3"/><circle cx="25" cy="20" r="3"/><path class="fill" d="M1 3h19v14H1z"/><path d="M20 8h5l5 5v7h-2M11 20h11M20 14h10"/>',
}
export const carSvg = (icon: string) => `<svg class="veh" viewBox="0 0 32 25" width="32" height="25" aria-hidden="true">${shapes[icon] ?? shapes.moto}</svg>`
export const Veh = ({ icon }: { icon: string }) => <span className="vehbox" dangerouslySetInnerHTML={{ __html: carSvg(icon) }} />

/** Đường kẻ vạch nối các cột cây số. */
export const Road = ({ items }: { items: { key: string | number; n: number | string; state?: string; body: ReactNode; on?: boolean; onClick?: () => void }[] }) =>
  <ol className="road">{items.map(x => <li key={x.key} className={`${x.state ?? ''} ${x.on ? 'on' : ''} ${x.onClick ? 'tap' : ''}`} onClick={x.onClick}><Moc n={x.n} state={x.state} /><div>{x.body}</div></li>)}</ol>
