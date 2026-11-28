import { useNavigate } from 'react-router-dom'
import { api, qs, type BusinessListItem, type Paged, type PipelineStatus } from '../api'
import { Spinner, useLoad } from '../components/ui'
import { dateTime, kr, pipelineLabels, telHref } from '../format'

const columns: PipelineStatus[] = ['NoAnswer', 'CallBack', 'Interested', 'Offered', 'Won', 'Lost']

export default function Pipeline() {
  const nav = useNavigate()
  const { data, loading } = useLoad(async () => {
    const res = await Promise.all(columns.map(s => api.get<Paged<BusinessListItem>>('/api/businesses' + qs({ pipeline: s, sort: 'followup', pageSize: 100 }))))
    return Object.fromEntries(columns.map((c, i) => [c, res[i]])) as Record<PipelineStatus, Paged<BusinessListItem>>
  }, [])

  return (
    <div>
      <div className="page-head">
        <div><h1>Salgspipeline</h1><p>Alle du har talt med, sorteret efter næste opfølgning.</p></div>
      </div>
      {loading && !data ? <Spinner /> : (
        <div className="kanban">
          {columns.map(c => (
            <div key={c} className="col">
              <h3><span>{pipelineLabels[c]}</span><span>{data?.[c].total ?? 0}</span></h3>
              {data?.[c].items.map(b => {
                const due = b.nextFollowUp && new Date(b.nextFollowUp) < new Date(Date.now() + 86400000)
                return (
                  <div key={b.id} className="kcard" onClick={() => nav(`/businesses/${b.id}`)}>
                    <div className="n">{b.name}</div>
                    <small>{b.city}</small>
                    {b.nextFollowUp && <div><small style={{ color: due ? 'var(--red)' : undefined }}>⏰ {dateTime(b.nextFollowUp)}</small></div>}
                    <div className="row between" style={{ marginTop: 6 }}>
                      <small>{kr(b.suggestedSetupPrice)}</small>
                      {b.phone && <a href={telHref(b.phone)} onClick={e => e.stopPropagation()}>📞</a>}
                    </div>
                  </div>
                )
              })}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
