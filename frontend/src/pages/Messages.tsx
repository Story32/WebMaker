import { Link } from 'react-router-dom'
import { api, type Submission } from '../api'
import { Empty, Spinner, useLoad } from '../components/ui'
import { dateTime, telHref } from '../format'

export default function Messages() {
  const { data, loading, reload } = useLoad(() => api.get<Submission[]>('/api/submissions'), [])
  return (
    <div>
      <div className="page-head"><div><h1>Beskeder</h1><p>Henvendelser fra kontaktformularerne på dine sider. Send dem videre til kunden – eller brug dem som salgsargument.</p></div></div>
      {loading && !data ? <Spinner /> : !data?.length ? <div className="card"><Empty>Ingen beskeder endnu.</Empty></div> : (
        <div className="stack">
          {data.map(s => (
            <div key={s.id} className="card" style={{ opacity: s.handled ? 0.6 : 1 }}>
              <div className="row between">
                <div><strong>{s.name}</strong> → <Link to={`/businesses/${s.businessId}`}>{s.businessName}</Link> <small>{dateTime(s.createdAt)}</small></div>
                <button className="btn sm" onClick={() => api.put(`/api/submissions/${s.id}/handled`).then(reload)}>{s.handled ? 'Markér ulæst' : '✓ Håndteret'}</button>
              </div>
              <div className="row" style={{ margin: '6px 0' }}>
                {s.phone && <a href={telHref(s.phone)}>{s.phone}</a>}
                {s.email && <a href={`mailto:${s.email}`}>{s.email}</a>}
              </div>
              <div style={{ whiteSpace: 'pre-wrap' }}>{s.message}</div>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
