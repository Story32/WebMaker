import type { WebsiteCheckRun } from '../api'
import { Badge } from './ui'
import { ago, dateTime, webSearchLabels, websiteHelp, websiteLabels, websiteTone } from '../format'

const verdictTone = (v: string) =>
  v.startsWith('Verificeret') ? 'red' : v.startsWith('Muligt') || v.startsWith('Usikker') ? 'amber' : v.startsWith('Viderestiller') ? 'blue' : 'gray'

const dnsTone = (d: string) => (d === 'findes' ? 'blue' : d.includes('NXDOMAIN') || d.includes('ingen adresse') ? 'gray' : 'amber')

/** Dokumentation for et hjemmesidetjek: hvorfor fik virksomheden netop denne status? */
export function WebsiteCheckPanel({ run, older }: { run: WebsiteCheckRun; older: WebsiteCheckRun[] }) {
  const ev = run.evidence
  const searchTone = run.webSearch === 'Done' ? 'green' : run.webSearch === 'NotNeeded' ? 'gray' : run.webSearch === 'Failed' ? 'red' : 'amber'
  return (
    <div className="check-panel">
      <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
        <Badge tone={websiteTone[run.status]}>{websiteLabels[run.status]}</Badge>
        {run.matchScore != null && <Badge tone={run.matchScore >= 60 ? 'red' : run.matchScore >= 30 ? 'amber' : 'gray'}>Matchscore {run.matchScore}</Badge>}
        <small className="muted" title={dateTime(run.checkedAt)}>Tjekket {ago(run.checkedAt)} · {(run.durationMs / 1000).toLocaleString('da-DK', { maximumFractionDigits: 1 })} sek.</small>
      </div>
      <p className="check-reason">{run.reason}</p>
      <small className="muted">{websiteHelp[run.status]}</small>

      {ev && (
        <div className="check-grid">
          <div>
            <h4>Datakilder</h4>
            <ol className="check-list">{ev.sources.map(s => <li key={s}>{s}</li>)}</ol>
            <div style={{ marginTop: 6 }}>
              <small>Websøgning: </small><Badge tone={searchTone}>{webSearchLabels[run.webSearch] ?? run.webSearch}</Badge>
              {ev.webSearchNote && <div><small className="muted">{ev.webSearchNote}</small></div>}
            </div>
          </div>

          {ev.cvr && (
            <div>
              <h4>CVR</h4>
              <Badge tone={ev.cvr.accepted ? 'green' : 'gray'}>{ev.cvr.accepted ? 'Match' : 'Intet match'}</Badge>
              <div><small>{ev.cvr.reason}</small></div>
              {ev.cvr.accepted && <div><small>{ev.cvr.industryCode} {ev.cvr.industryText} · {ev.cvr.companyForm}</small></div>}
            </div>
          )}

          {ev.domains.length > 0 && (
            <div>
              <h4>Undersøgte domæner ({ev.domains.length})</h4>
              <ul className="check-list plain">
                {ev.domains.map((d, i) => (
                  <li key={d.domain + i}><code>{d.domain}</code> <Badge tone={dnsTone(d.dns)}>{d.dns}</Badge> <small className="muted">{d.origin}</small></li>
                ))}
              </ul>
            </div>
          )}

          {ev.searches.length > 0 && (
            <div>
              <h4>Websøgninger ({ev.searches.length})</h4>
              <ul className="check-list plain">
                {ev.searches.map((s, i) => (
                  <li key={s.query + i}>
                    <code>{s.query}</code>{' '}
                    <small className="muted">{s.status === 'OK' ? `${s.results} resultater, ${s.evaluated} vurderet${s.cached ? ' (cache)' : ''}` : `${s.status}${s.error ? ': ' + s.error : ''}`}</small>
                  </li>
                ))}
              </ul>
            </div>
          )}

          {ev.socialProfiles.length > 0 && (
            <div>
              <h4>Sociale profiler / platforme</h4>
              <ul className="check-list plain">{ev.socialProfiles.map(p => <li key={p}><a href={p} target="_blank" rel="noreferrer">{p}</a></li>)}</ul>
            </div>
          )}
        </div>
      )}

      {ev && ev.candidates.length > 0 && (
        <div style={{ marginTop: 12 }}>
          <h4>Vurderede sider ({ev.candidates.length})</h4>
          {ev.candidates.map((c, i) => (
            <details key={c.url + i} className="check-candidate" open={c.verdict.startsWith('Verificeret') || c.verdict.startsWith('Muligt')}>
              <summary>
                <Badge tone={verdictTone(c.verdict)}>{c.verdict}</Badge>{' '}
                <a href={c.finalUrl ?? c.url} target="_blank" rel="noreferrer" onClick={e => e.stopPropagation()}>{c.finalUrl ?? c.url}</a>{' '}
                {c.score > 0 && <small>score {c.score}</small>}
              </summary>
              <div className="check-candidate-body">
                <small className="muted">{c.origin} · {c.kind} · {c.http}</small>
                {c.redirects.length > 0 && <div><small>Viderestillinger: {[c.url, ...c.redirects].join(' → ')}</small></div>}
                {c.parked && <div><small>⚠️ {c.parked}</small></div>}
                {c.signals.length > 0 && <ul className="check-list plain">{c.signals.map(s => <li key={s}><small className={s.startsWith('-') ? 'neg' : 'pos'}>{s}</small></li>)}</ul>}
              </div>
            </details>
          ))}
        </div>
      )}

      {ev && ev.notes.length > 0 && <ul className="check-list plain" style={{ marginTop: 8 }}>{ev.notes.map(n => <li key={n}><small>ℹ️ {n}</small></li>)}</ul>}

      {older.length > 0 && (
        <details style={{ marginTop: 10 }}>
          <summary><small>Tidligere tjek ({older.length})</small></summary>
          <ul className="check-list plain">
            {older.map(o => <li key={o.id}><small>{dateTime(o.checkedAt)}: <strong>{websiteLabels[o.status]}</strong> – {o.reason}</small></li>)}
          </ul>
        </details>
      )}
    </div>
  )
}
