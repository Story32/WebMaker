import { useNavigate } from 'react-router-dom'
import { api, type DealListItem, type DealStatus } from '../api'
import { Badge, Empty, Spinner, useAction, useLoad } from '../components/ui'
import { date, dealLabels, dealTone, kr } from '../format'

export default function Deals() {
  const nav = useNavigate()
  const { run } = useAction()
  const { data, loading, reload } = useLoad(() => api.get<DealListItem[]>('/api/deals'), [])
  const active = (data ?? []).filter(d => d.status === 'Active' || d.status === 'Accepted')
  const mrr = active.reduce((s, d) => s + d.monthlyPrice, 0)
  const setup = active.reduce((s, d) => s + d.setupPrice, 0)
  const open = (data ?? []).filter(d => d.status === 'Offered')

  const setStatus = (id: number, status: DealStatus) => run('d', () => api.put(`/api/deals/${id}`, { status }), dealLabels[status]).then(reload)

  return (
    <div className="stack">
      <div className="page-head"><div><h1>Aftaler</h1><p>Tilbud og betalende kunder.</p></div></div>
      <div className="grid g4">
        <div className="stat"><div className="l">Aktive kunder</div><div className="v">{active.length}</div></div>
        <div className="stat"><div className="l">MRR</div><div className="v">{kr(mrr)}</div><small>{kr(mrr * 12)} om året</small></div>
        <div className="stat"><div className="l">Opstart i alt</div><div className="v">{kr(setup)}</div></div>
        <div className="stat"><div className="l">Åbne tilbud</div><div className="v">{open.length}</div><small>{kr(open.reduce((s, d) => s + d.setupPrice, 0))} i opstart</small></div>
      </div>
      {loading && !data ? <Spinner /> : !data?.length ? <div className="card"><Empty>Ingen aftaler endnu.</Empty></div> : (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Kunde</th><th>Opstart</th><th>Pr. md.</th><th>Status</th><th>Oprettet</th><th>Accepteret</th><th></th></tr></thead>
            <tbody>
              {data.map(d => (
                <tr key={d.id} className="click" onClick={() => nav(`/businesses/${d.businessId}`)}>
                  <td className="name">{d.businessName}</td>
                  <td>{kr(d.setupPrice)}</td><td>{kr(d.monthlyPrice)}</td>
                  <td><Badge tone={dealTone[d.status]}>{dealLabels[d.status]}</Badge></td>
                  <td><small>{date(d.createdAt)}</small></td><td><small>{date(d.acceptedAt)}</small></td>
                  <td onClick={e => e.stopPropagation()}>
                    <select className="select" style={{ width: 150, height: 30 }} value={d.status} onChange={e => setStatus(d.id, e.target.value as DealStatus)}>
                      {(Object.keys(dealLabels) as DealStatus[]).map(s => <option key={s} value={s}>{dealLabels[s]}</option>)}
                    </select>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}
