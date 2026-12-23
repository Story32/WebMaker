import { Link, useNavigate } from 'react-router-dom'
import { api, type Dashboard as D } from '../api'
import { Badge, Empty, Spinner, useLoad } from '../components/ui'
import { activityIcons, ago, dateTime, kr, num, pipelineLabels, pipelineTone, telHref, websiteHelp, websiteLabels, websiteOrder } from '../format'

export default function Dashboard() {
  const { data, loading, error } = useLoad(() => api.get<D>('/api/dashboard'), [])
  const nav = useNavigate()
  if (loading && !data) return <Spinner />
  if (error || !data) return <div className="alert red">{error}</div>

  const pipe = Object.fromEntries(data.byPipeline.map(p => [p.status, p.count]))
  const web = Object.fromEntries(data.byWebsite.map(p => [p.status, p.count]))

  return (
    <div className="stack">
      <div className="page-head">
        <div>
          <h1>Overblik</h1>
          <p>Ring, vis siden, sælg. Alt der kræver handling i dag står her.</p>
        </div>
        <Link className="btn primary" to="/businesses?prospectsOnly=true&hasPhone=true">📞 Start ringerunde</Link>
      </div>

      <div className="grid g4">
        <div className="stat"><div className="l">Klar til at ringe</div><div className="v"><Link to="/businesses?prospectsOnly=true&hasPhone=true">{num(data.prospects)}</Link></div><small>ingen hjemmeside + telefon</small></div>
        <div className="stat"><div className="l">Månedlig indtægt (MRR)</div><div className="v">{kr(data.mrr)}</div><small>{data.customers} aktive kunder</small></div>
        <div className="stat"><div className="l">Opstart denne måned</div><div className="v">{kr(data.setupRevenueThisMonth)}</div><small>i alt {kr(data.setupRevenueTotal)}</small></div>
        <div className="stat"><div className="l">Opkald (7 dage)</div><div className="v">{num(data.callsThisWeek)}</div><small>{data.sites} sider lavet · {data.liveSites} online</small></div>
      </div>

      <div className="split">
        <div className="stack">
          <div className="card">
            <h2>👀 Kiggede på siden i dag</h2>
            {data.viewedToday.length === 0 ? <small>Ingen endnu. Når en ejer åbner sit link, dukker de op her – ring dem op mens de er varme.</small> : (
              <table><tbody>
                {data.viewedToday.map(v => (
                  <tr key={v.id} className="click" onClick={() => nav(`/businesses/${v.businessId}`)}>
                    <td className="name">{v.businessName}</td><td>{v.views} visninger</td><td className="muted">{ago(v.lastViewedAt)}</td>
                  </tr>
                ))}
              </tbody></table>
            )}
          </div>

          <div className="card">
            <h2>📅 Opfølgning i dag</h2>
            {data.followUps.length === 0 ? <small>Ingen planlagte opkald.</small> : (
              <table><tbody>
                {data.followUps.map(f => (
                  <tr key={f.id} className="click" onClick={() => nav(`/businesses/${f.id}`)}>
                    <td className="name">{f.name}<br /><small>{f.city}</small></td>
                    <td><Badge tone={pipelineTone[f.pipelineStatus]}>{pipelineLabels[f.pipelineStatus]}</Badge></td>
                    <td className="muted">{dateTime(f.nextFollowUp)}</td>
                    <td>{f.phone && <a className="btn sm green" href={telHref(f.phone)} onClick={e => e.stopPropagation()}>📞 {f.phone}</a>}</td>
                  </tr>
                ))}
              </tbody></table>
            )}
          </div>

          <div className="card">
            <h2>Seneste aktivitet</h2>
            {data.recent.length === 0 ? <Empty>Intet endnu – start med at hente data under “Hent data”.</Empty> : (
              <ul className="timeline">
                {data.recent.map(a => (
                  <li key={a.id}>
                    <span>{activityIcons[a.type]}</span>
                    <span><Link to={`/businesses/${a.businessId}`}><strong>{a.businessName}</strong></Link> – {a.text}</span>
                    <span className="t">{ago(a.createdAt)}</span>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>

        <div className="stack">
          <div className="card">
            <h2>Salgstragt</h2>
            {(['New', 'NoAnswer', 'CallBack', 'Interested', 'Offered', 'Won', 'Lost'] as const).map(s => (
              <div key={s} className="row between" style={{ padding: '5px 0' }}>
                <Link to={`/businesses?pipeline=${s}`}><Badge tone={pipelineTone[s]}>{pipelineLabels[s]}</Badge></Link>
                <strong>{num(pipe[s] ?? 0)}</strong>
              </div>
            ))}
          </div>
          <div className="card">
            <h2>Database ({num(data.total)} virksomheder)</h2>
            {websiteOrder.map(s => (
              <div key={s} className="row between" style={{ padding: '5px 0' }} title={websiteHelp[s]}>
                {s === 'NoWebsiteFound' || s === 'SocialOnly'
                  ? <Link to="/businesses">{websiteLabels[s]}</Link>
                  : <span className="muted">{websiteLabels[s]} <small>(vises ikke på Find kunder)</small></span>}
                <strong>{num(web[s] ?? 0)}</strong>
              </div>
            ))}
            {data.excluded > 0 && (
              <div className="row between" style={{ padding: '5px 0' }}>
                <Link to="/businesses?excluded=only">Frasorteret (foreninger o.l.)</Link>
                <strong>{num(data.excluded)}</strong>
              </div>
            )}
          </div>
          <div className="card">
            <h2>🔎 Hjemmesidetjek</h2>
            <div className="row between" style={{ padding: '5px 0' }}>
              <span>Websøgning (Brave)</span>
              {data.verification.webSearchConfigured
                ? <Badge tone="green">{num(data.verification.webSearchUsedThisMonth)} / {num(data.verification.webSearchMonthlyBudget)} denne måned</Badge>
                : <Badge tone="amber">Ikke sat op</Badge>}
            </div>
            <div className="row between" style={{ padding: '5px 0' }}>
              <span>CVR-opslag i dag</span>
              <strong>{num(data.verification.cvrLookupsToday)} / {num(data.verification.cvrDailyBudget)}</strong>
            </div>
            {!data.verification.webSearchConfigured && (
              <small className="muted">Uden websøgning kan systemet ikke udelukke en hjemmeside, så leads markeres som <em>Usikker</em> i stedet for <em>Ingen hjemmeside fundet</em>. Sæt miljøvariablen <code>BRAVE_SEARCH_API_KEY</code>.</small>
            )}
          </div>
          {data.unread > 0 && (
            <div className="alert blue"><Link to="/messages">✉️ {data.unread} ulæste beskeder fra kontaktformularer</Link></div>
          )}
        </div>
      </div>
    </div>
  )
}
