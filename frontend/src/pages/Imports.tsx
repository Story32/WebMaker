import { useEffect, useState } from 'react'
import { api, type Category, type ImportJob, type SettingsStatus } from '../api'
import { Badge, Empty, Spinner, useAction, useLoad } from '../components/ui'
import { ago } from '../format'

const REGIONS = ['Hovedstaden', 'Sjælland', 'Syddanmark', 'Midtjylland', 'Nordjylland']

export default function Imports() {
  const { run, busy } = useAction()
  const cats = useLoad(() => api.get<Category[]>('/api/categories'), [])
  const settings = useLoad(() => api.get<SettingsStatus>('/api/settings/status'), [])
  const jobs = useLoad(() => api.get<ImportJob[]>('/api/imports'), [])

  // Opdatér joblisten mens noget kører
  useEffect(() => {
    if (!jobs.data?.some(j => j.status === 'Queued' || j.status === 'Running')) return
    const t = setTimeout(jobs.reload, 3000)
    return () => clearTimeout(t)
  }, [jobs.data]) // eslint-disable-line react-hooks/exhaustive-deps

  const [osm, setOsm] = useState({ area: '', category: '', onlyWithoutWebsite: true })
  const [cvr, setCvr] = useState({ category: '', industryCodes: '', postalFrom: '', postalTo: '', municipality: '', regions: [] as string[], onlyWithoutWebsite: true, maxResults: '500', fetchFinancials: false })
  const [file, setFile] = useState<File | null>(null)

  const start = (body: unknown, msg: string) => run('job', () => api.post('/api/imports', body), msg).then(jobs.reload)

  return (
    <div className="stack">
      <div className="page-head"><div><h1>Hent data</h1><p>Find virksomheder uden hjemmeside. Alt kører i baggrunden – hjemmesider tjekkes automatisk bagefter.</p></div></div>

      <div className="grid g3">
        <div className="card">
          <h2>🗺 OpenStreetMap</h2>
          <p className="muted" style={{ marginTop: 0 }}>Gratis, ingen login. Stærk på butikker, frisører, restauranter, klinikker og håndværkere med adresse og åbningstider.</p>
          <div className="stack">
            <label className="f"><span>Område (som i OSM)</span><input className="input" value={osm.area} onChange={e => setOsm({ ...osm, area: e.target.value })} placeholder="Odense Kommune" /></label>
            <div className="row" style={{ gap: 6 }}>
              {REGIONS.map(r => <button key={r} type="button" className={`btn sm ${osm.area === `Region ${r}` ? 'primary' : ''}`} onClick={() => setOsm({ ...osm, area: `Region ${r}` })}>{r}</button>)}
            </div>
            <label className="f"><span>Branche</span>
              <select className="select" value={osm.category} onChange={e => setOsm({ ...osm, category: e.target.value })}>
                <option value="">Alle relevante</option>
                {cats.data?.filter(c => c.key !== 'generic').map(c => <option key={c.key} value={c.key}>{c.icon} {c.label}</option>)}
              </select>
            </label>
            <label className="check"><input type="checkbox" checked={osm.onlyWithoutWebsite} onChange={e => setOsm({ ...osm, onlyWithoutWebsite: e.target.checked })} /> Kun uden hjemmeside i OSM</label>
            <button className="btn primary" disabled={!osm.area.trim() || busy === 'job'} onClick={() => start({ source: 'osm', osm: { area: osm.area.trim(), category: osm.category || null, onlyWithoutWebsite: osm.onlyWithoutWebsite }, checkWebsites: true }, 'Import startet')}>Hent fra OSM</button>
            <small>Tip: brug kommunenavne som “Aarhus Kommune” eller bynavne som “Svendborg”. En hel region virker også, men tager længere tid – vælg gerne en branche.</small>
          </div>
        </div>

        <div className="card">
          <h2>🏢 CVR (Erhvervsstyrelsen)</h2>
          {!settings.data?.cvrSystemToSystem && <div className="alert amber" style={{ marginBottom: 10 }}>Kræver gratis “System-til-system”-adgang. Indsæt brugernavn/adgangskode i appsettings (WebMaker:Cvr).</div>}
          <div className="stack">
            <label className="f"><span>Branche</span>
              <select className="select" value={cvr.category} onChange={e => setCvr({ ...cvr, category: e.target.value })}>
                <option value="">Vælg …</option>
                {cats.data?.filter(c => c.key !== 'generic').map(c => <option key={c.key} value={c.key}>{c.icon} {c.label} ({c.cvrPrefixes.join(', ')})</option>)}
              </select>
            </label>
            <label className="f"><span>Eller branchekoder (komma)</span><input className="input" value={cvr.industryCodes} onChange={e => setCvr({ ...cvr, industryCodes: e.target.value })} placeholder="960210, 4321" /></label>
            <div className="row" style={{ gap: 8 }}>
              <label className="f" style={{ flex: 1 }}><span>Postnr. fra</span><input className="input" value={cvr.postalFrom} onChange={e => setCvr({ ...cvr, postalFrom: e.target.value })} placeholder="5000" /></label>
              <label className="f" style={{ flex: 1 }}><span>til</span><input className="input" value={cvr.postalTo} onChange={e => setCvr({ ...cvr, postalTo: e.target.value })} placeholder="5299" /></label>
            </div>
            <div className="f"><span style={{ fontSize: 12, fontWeight: 600, color: 'var(--muted)', textTransform: 'uppercase', letterSpacing: '.04em' }}>Regioner (valgfri)</span>
              <div className="row" style={{ gap: 6, marginTop: 4 }}>
                {REGIONS.map(r => {
                  const on = cvr.regions.includes(r)
                  return <button key={r} type="button" className={`btn sm ${on ? 'primary' : ''}`} onClick={() => setCvr({ ...cvr, regions: on ? cvr.regions.filter(x => x !== r) : [...cvr.regions, r] })}>{r}</button>
                })}
              </div>
            </div>
            <label className="f"><span>Kommuner (valgfri, komma)</span><input className="input" value={cvr.municipality} onChange={e => setCvr({ ...cvr, municipality: e.target.value })} placeholder="Odense, Svendborg" /></label>
            <label className="f"><span>Maks. antal</span><input className="input" type="number" value={cvr.maxResults} onChange={e => setCvr({ ...cvr, maxResults: e.target.value })} /></label>
            <label className="check"><input type="checkbox" checked={cvr.onlyWithoutWebsite} onChange={e => setCvr({ ...cvr, onlyWithoutWebsite: e.target.checked })} /> Kun uden hjemmeside i CVR</label>
            <label className="check"><input type="checkbox" checked={cvr.fetchFinancials} onChange={e => setCvr({ ...cvr, fetchFinancials: e.target.checked })} /> Hent også regnskaber (langsommere)</label>
            <button className="btn primary" disabled={!settings.data?.cvrSystemToSystem || busy === 'job' || (!cvr.category && !cvr.industryCodes)} onClick={() => start({
              source: 'cvr',
              cvr: {
                category: cvr.category || null,
                industryCodes: cvr.industryCodes.split(',').map(s => s.trim()).filter(Boolean),
                postalCodeFrom: cvr.postalFrom ? Number(cvr.postalFrom) : null,
                postalCodeTo: cvr.postalTo ? Number(cvr.postalTo) : (cvr.postalFrom ? Number(cvr.postalFrom) : null),
                municipality: cvr.municipality || null,
                regions: cvr.regions,
                onlyWithoutWebsite: cvr.onlyWithoutWebsite,
                excludeAdProtected: true,
                maxResults: Number(cvr.maxResults) || 500,
              },
              checkWebsites: true,
              fetchFinancials: cvr.fetchFinancials,
            }, 'CVR-import startet')}>Hent fra CVR</button>
            <small>Reklamebeskyttede virksomheder springes automatisk over.</small>
          </div>
        </div>

        <div className="card">
          <h2>📄 CSV-fil</h2>
          <p className="muted" style={{ marginTop: 0 }}>Fx eksport fra Overture Maps, Excel eller en liste du har købt. Kolonner: <code>navn</code>, <code>telefon</code>, <code>email</code>, <code>hjemmeside</code>, <code>adresse</code>, <code>postnr</code>, <code>by</code>, <code>branchekode</code>/<code>kategori</code>, <code>cvr</code>, <code>lat</code>, <code>lon</code>.</p>
          <div className="stack">
            <input type="file" accept=".csv,.txt,text/csv" onChange={e => setFile(e.target.files?.[0] ?? null)} />
            <button className="btn primary" disabled={!file || busy === 'csv'} onClick={() => {
              const fd = new FormData()
              fd.append('file', file!)
              run('csv', () => api.post<{ created: number; updated: number }>('/api/imports/csv', fd)).then(r => { if (r) alert(`${r.created} nye, ${r.updated} opdateret. Hjemmesider tjekkes nu i baggrunden.`); jobs.reload() })
            }}>{busy === 'csv' ? <Spinner /> : 'Importér CSV'}</button>
          </div>
          <div className="hr" />
          <h3>Vedligehold</h3>
          <div className="stack">
            <button className="btn" disabled={busy === 'job'} onClick={() => start({ source: 'check', limit: 1000 }, 'Tjekker hjemmesider')}>🔍 Tjek ukendte hjemmesider</button>
            <button className="btn" disabled={busy === 'job'} onClick={() => start({ source: 'financials', limit: 300 }, 'Henter regnskaber')}>📄 Hent manglende regnskaber</button>
          </div>
        </div>
      </div>

      <div className="card">
        <div className="row between"><h2 style={{ margin: 0 }}>Jobs</h2><button className="btn sm" onClick={jobs.reload}>↻ Opdatér</button></div>
        {!jobs.data?.length ? <Empty>Ingen jobs endnu.</Empty> : (
          <table style={{ marginTop: 10 }}>
            <thead><tr><th>Kilde</th><th>Status</th><th>Fundet</th><th>Nye</th><th>Opdateret</th><th>Uden hjemmeside</th><th>Startet</th><th></th></tr></thead>
            <tbody>
              {jobs.data.map(j => (
                <tr key={j.id}>
                  <td><strong>{({ osm: 'OpenStreetMap', cvr: 'CVR', csv: 'CSV', check: 'Hjemmesidetjek', financials: 'Regnskaber', geocode: 'Placering på kort', enrich: 'Hjemmesidetjek og adresser' } as Record<string, string>)[j.source] ?? j.source}</strong></td>
                  <td><Badge tone={j.status === 'Done' ? 'green' : j.status === 'Failed' ? 'red' : 'blue'}>{j.status === 'Running' ? <><Spinner /> Kører</> : j.status === 'Queued' ? 'I kø' : j.status === 'Done' ? 'Færdig' : 'Fejlet'}</Badge></td>
                  <td>{j.found}</td><td>{j.created}</td><td>{j.updated}</td><td>{j.withoutWebsite}{j.excluded > 0 && <><br /><small title="Foreninger o.l. – skjult i lister">{j.excluded} frasorteret</small></>}</td>
                  <td><small>{ago(j.createdAt)}</small></td>
                  <td><small style={{ color: 'var(--red)' }}>{j.error}</small></td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  )
}
