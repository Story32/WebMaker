import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, qs, type SiteListItem } from '../api'
import { Badge, Empty, Spinner, useLoad, useToast } from '../components/ui'
import { ago, copy, date, pipelineLabels, pipelineTone, siteLabels, siteTone } from '../format'

export default function Sites() {
  const [status, setStatus] = useState('')
  const nav = useNavigate()
  const toast = useToast()
  const { data, loading } = useLoad(() => api.get<SiteListItem[]>('/api/sites' + qs({ status })), [status])

  return (
    <div>
      <div className="page-head">
        <div><h1>Hjemmesider</h1><p>Udkast du har lavet og sider der er online hos kunder.</p></div>
        <select className="select" style={{ width: 180 }} value={status} onChange={e => setStatus(e.target.value)}>
          <option value="">Alle</option><option value="Draft">Udkast</option><option value="Live">Online</option><option value="Paused">Pause</option>
        </select>
      </div>
      {loading && !data ? <Spinner /> : !data?.length ? <div className="card"><Empty>Ingen sider endnu. Skriv “lav website til …” i feltet øverst.</Empty></div> : (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Virksomhed</th><th>Adresse</th><th>Status</th><th>Kunde</th><th>Visninger</th><th>Opdateret</th><th></th></tr></thead>
            <tbody>
              {data.map(s => (
                <tr key={s.id} className="click" onClick={() => nav(`/sites/${s.id}`)}>
                  <td><div className="name">{s.businessName}</div><small>{s.businessCity}</small></td>
                  <td><a href={s.url} target="_blank" rel="noreferrer" onClick={e => e.stopPropagation()}>{s.customDomain ?? `/s/${s.slug}`}</a></td>
                  <td><Badge tone={siteTone[s.status]}>{siteLabels[s.status]}</Badge> {s.unreadMessages > 0 && <Badge tone="blue">✉️ {s.unreadMessages}</Badge>}</td>
                  <td><Badge tone={pipelineTone[s.pipelineStatus]}>{pipelineLabels[s.pipelineStatus]}</Badge></td>
                  <td>{s.views}{s.lastViewedAt && <><br /><small>{ago(s.lastViewedAt)}</small></>}</td>
                  <td><small>{date(s.updatedAt)}</small></td>
                  <td><button className="btn sm" onClick={async e => { e.stopPropagation(); await copy(s.url); toast('Link kopieret') }}>Kopiér link</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}
