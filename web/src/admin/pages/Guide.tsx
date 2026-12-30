import { useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Input } from 'antd'
import { fold, None, Page, Panel, useSession } from '../../ui'
import { demo, scenarios, screens, tips, type L } from '../guide'
import { lang, t } from '../../i18n'

const say = (x: L) => x[lang === 'en' ? 1 : 0]
/** Tên trang như trên menu, để mục "Từng màn hình" khớp chữ người dùng thấy. */
const names: Record<string, string> = {
  '/': 'Hôm nay', '/ban-do': 'Bản đồ trực tiếp', '/don': 'Đơn hàng', '/dat-ho': 'Đặt hộ khách', '/gom': 'Gom chuyến', '/tai-xe': 'Tài xế', '/khach': 'Khách hàng', '/khieu-nai': 'Khiếu nại',
  '/tien': 'Đối soát', '/nap-rut': 'Nạp, rút', '/thu-ho': 'Tiền thu hộ', '/so': 'Sổ giao dịch', '/thue': 'Thuế tài xế', '/bang-ke': 'Bảng kê hóa đơn', '/bao-cao': 'Phân tích', '/danh-sach-bao-cao': 'Danh sách báo cáo',
  '/bang-gia': 'Bảng giá', '/khuyen-mai': 'Mã giảm giá', '/thiet-lap': 'Thiết lập', '/nhat-ky': 'Nhật ký thao tác',
}

export default function Guide() {
  const s = useSession(), [find, setFind] = useState(''), may = (perm: string[]) => !perm.length || s.can(...perm)
  const hit = (...x: string[]) => !find || fold(x.join(' ')).includes(fold(find))
  const list = scenarios.filter(c => hit(say(c.title), say(c.who), say(c.goal), ...c.steps.map(x => say(x.text))))
  const To = ({ id, children, className }: { id: string; children: ReactNode; className?: string }) => <a href={'#' + id} className={className} onClick={e => { e.preventDefault(); document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'start' }) }}>{children}</a>
  return <Page title={t('Hướng dẫn')} extra={<Input.Search allowClear placeholder={t('Tìm trong hướng dẫn')} value={find} onChange={e => setFind(e.target.value)} style={{ width: 260 }} />}>
    <div className="guide">
      <nav className="toc" aria-label={t('Mục lục')}>
        <b>{t('Mục lục')}</b>
        <To id="g-start">{t('Bắt đầu')}</To>
        {s.demo && <To id="g-demo">{t('Tài khoản mẫu')}</To>}
        <b>{t('Kịch bản nghiệp vụ')}</b>
        {list.map(c => <To key={c.id} id={'g-' + c.id} className={may(c.perm) ? '' : 'mute'}>{say(c.title)}</To>)}
        <To id="g-screens"><b>{t('Từng màn hình')}</b></To>
        <To id="g-tips"><b>{t('Câu hỏi thường gặp')}</b></To>
      </nav>
      <div>
        <Panel title={t('Bắt đầu')} className="g-sec"><div id="g-start" />
          <p>{t('Menu bên trái chia theo nhóm việc. Bạn chỉ thấy những trang mình có quyền. Ô tìm kiếm trên cùng tìm đơn, tài xế, khách theo mã, điện thoại, tên hoặc địa chỉ.')}</p>
          <p>{t('Trang Hôm nay là bảng điều khiển: số liệu trong ngày, việc cần làm và các báo cáo bạn chọn. Dòng màu đỏ là việc cần xử lý ngay.')}</p>
          <p>{t('Mỗi kịch bản dưới đây là một việc trọn vẹn, từng bước, kèm liên kết tới đúng trang. Kịch bản bạn chưa có quyền làm được đánh dấu để biết cần nhờ ai.')}</p>
        </Panel>
        {s.demo && <Panel title={t('Tài khoản mẫu')} className="g-sec"><div id="g-demo" />
          <p className="soft">{t('Máy chủ này có dữ liệu mẫu. Mọi tài khoản mẫu dùng mật khẩu DEMO_PASSWORD trong tệp .env. Đăng nhập bằng từng vai trò để thấy mỗi người nhìn hệ thống khác nhau thế nào.')}</p>
          <table className="accounts"><tbody>{demo.map(([user, role]) => <tr key={user}><td><code>{user}</code></td><td>{say(role)}</td></tr>)}</tbody></table>
        </Panel>}
        <h2 className="g-h">{t('Kịch bản nghiệp vụ')}</h2>
        {!list.length && <None text={t('Không có kịch bản nào khớp.')} />}
        {list.map(c => <Panel key={c.id} title={say(c.title)} className="g-sec" extra={may(c.perm) ? undefined : <span className="tag mute">{t('Bạn chưa có quyền làm việc này')}</span>}>
          <div id={'g-' + c.id} />
          <p className="soft">{t('Ai làm')}: {say(c.who)}. {say(c.goal)}</p>
          <ol className="howto">{c.steps.map((x, i) => <li key={i}>{say(x.text)}{x.to && <> <Link to={x.to}>{t('Mở trang')} →</Link></>}</li>)}</ol>
          {c.note && <p className="note">{say(c.note)}</p>}
        </Panel>)}
        <Panel title={t('Từng màn hình')} className="g-sec"><div id="g-screens" />
          <dl className="facts">{screens.filter(x => hit(names[x.path], say(x.text))).map(x => <div key={x.path}><dt>{may(x.perm) ? <Link to={x.path}>{t(names[x.path])}</Link> : <span className="mute">{t(names[x.path])}</span>}</dt><dd>{say(x.text)}</dd></div>)}</dl>
        </Panel>
        <Panel title={t('Câu hỏi thường gặp')} className="g-sec"><div id="g-tips" />
          <dl className="faq">{tips.filter(([q, a]) => hit(say(q), say(a))).map(([q, a], i) => <div key={i}><dt>{say(q)}</dt><dd>{say(a)}</dd></div>)}</dl>
        </Panel>
      </div>
    </div>
  </Page>
}
