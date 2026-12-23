import { useEffect, useRef, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, qs, type BusinessListItem, type Category, type Facets, type ImportJob, type Paged } from '../api'
import { FilterChips, MultiFilter } from '../components/MultiFilter'
import { Badge, Empty, Spinner, useAction, useLoad } from '../components/ui'
import { kr, mio, pipelineLabels, pipelineOrder, pipelineTone, scoreTone, telHref, websiteFilterOptions, websiteHelp, websiteLabels, websiteTone } from '../format'

const websiteFilters = websiteFilterOptions

export default function Businesses() {
  const [params, setParams] = useSearchParams()
  const nav = useNavigate()
  const { run, busy } = useAction()
  const [showNew, setShowNew] = useState(false)

  const f = {
    q: params.get('q') ?? '',
    websiteStatus: params.get('websiteStatus') ?? '',
    pipeline: params.get('pipeline') ?? '',
    postal: params.get('postal') ?? '',
    minScore: params.get('minScore') ?? '',
    hasPhone: params.get('hasPhone') === 'true',
    prospectsOnly: params.get('prospectsOnly') === 'true',
    followUpDue: params.get('followUpDue') === 'true',
    excluded: params.get('excluded') ?? '',
    sort: params.get('sort') ?? 'score',
    page: Number(params.get('page') ?? 1),
  }
  const list_ = (k: string) => (params.get(k) ?? '').split(',').map(x => x.trim()).filter(Boolean)
  // "category" (ét valg) fra gamle links tælles med som tilvalg
  const sel = {
    regions: list_('regions'), excludeRegions: list_('excludeRegions'),
    cities: list_('cities'), excludeCities: list_('excludeCities'),
    categories: [...new Set([...list_('categories'), ...list_('category')])], excludeCategories: list_('excludeCategories'),
  }
  const setLists = (incKey: string, excKey: string) => (inc: string[], exc: string[]) =>
    set({ [incKey]: inc.join(','), [excKey]: exc.join(','), ...(incKey === 'categories' ? { category: '' } : {}) })
  const clearAll = () => set({ regions: '', excludeRegions: '', cities: '', excludeCities: '', categories: '', excludeCategories: '', category: '' })
  const set = (patch: Record<string, string | boolean | number>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (v === '' || v === false) next.delete(k); else next.set(k, String(v))
    }
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }

  const cats = useLoad(() => api.get<Category[]>('/api/categories'), [])
  const filterQs = qs({ ...f, ...Object.fromEntries(Object.entries(sel).map(([k, v]) => [k, v.join(',')])), pageSize: 50 })
  const list = useLoad(() => api.get<Paged<BusinessListItem>>('/api/businesses' + filterQs), [filterQs])
  const facetParams = new URLSearchParams(filterQs.slice(1)); facetParams.delete('page'); facetParams.delete('sort')
  const facetQs = facetParams.toString()
  const facets = useLoad(() => api.get<Facets>('/api/businesses/facets?' + facetQs), [facetQs])
  const catLabels = Object.fromEntries((facets.data?.categories ?? []).map(c => [c.value, c.label]))

  // --- Søg: anvend tekstfelterne og hent nye virksomheder fra kilderne for det valgte område ---
  const qRef = useRef<HTMLInputElement>(null)
  const postalRef = useRef<HTMLInputElement>(null)
  const minScoreRef = useRef<HTMLInputElement>(null)
  const [fetching, setFetching] = useState<Fetching | null>(null)
  const hasArea = sel.regions.length > 0 || sel.cities.length > 0
  const fetchRunning = !!fetching && (fetching.jobs.length < fetching.jobIds.length || fetching.jobs.some(j => j.status === 'Queued' || j.status === 'Running'))
  const backgroundRunning = !!fetching && fetching.background.some(j => j.status === 'Queued' || j.status === 'Running')

  async function search() {
    set({ q: qRef.current?.value ?? '', postal: postalRef.current?.value ?? '', minScore: minScoreRef.current?.value ?? '' })
    if (!hasArea) { list.reload(); return }
    const r = await run('search', () => api.post<{ jobIds: number[]; reusedJobIds: number[]; areas: string[] }>('/api/imports/search', {
      regions: sel.regions, cities: sel.cities, categories: sel.categories,
    }))
    if (r) setFetching({ jobIds: [...r.jobIds, ...r.reusedJobIds], areas: r.areas, jobs: [], background: [], startedAt: Date.now() })
  }

  // Følg de hentejobs, der blev startet (og baggrundsarbejdet bagefter), og opdatér listen løbende
  useEffect(() => {
    if (!fetching || (!fetchRunning && !backgroundRunning && fetching.jobs.length > 0)) return
    const t = setTimeout(async () => {
      const all = await api.get<ImportJob[]>('/api/imports').catch(() => null)
      if (!all) return
      setFetching(s => s && {
        ...s,
        jobs: all.filter(j => s.jobIds.includes(j.id)),
        background: all.filter(j => !s.jobIds.includes(j.id) && isBackgroundJob(j) && utc(j.createdAt) >= s.startedAt - 5000),
      })
      list.reload(); facets.reload()
    }, fetching.jobs.length === 0 ? 400 : fetchRunning ? 1500 : 4000)
    return () => clearTimeout(t)
  }, [fetching]) // eslint-disable-line react-hooks/exhaustive-deps

  async function quickSite(e: React.MouseEvent, b: BusinessListItem) {
    e.stopPropagation()
    const r = await run(`site-${b.id}`, () => api.post<{ id: number }>(`/api/businesses/${b.id}/sites`, {}))
    if (r) nav(`/businesses/${b.id}`)
  }

  const data = list.data
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1

  return (
    <div>
      <div className="page-head">
        <div>
          <h1>Find kunder</h1>
          <p>{data ? `${data.total.toLocaleString('da-DK')} virksomheder` : ' '} · sorteret efter hvor gode leads de er</p>
        </div>
        <div className="row">
          <button className="btn" onClick={() => { const p = new URLSearchParams(params); p.delete('page'); p.delete('sort'); nav(`/map${p.toString() ? '?' + p.toString() : ''}`) }}>🗺️ Vis på kort</button>
          <button className="btn" disabled={!!busy} onClick={() => run('check', () => api.post('/api/imports', { source: 'check', limit: 500 }), 'Hjemmesidetjek startet i baggrunden')}>🔍 Tjek ukendte hjemmesider</button>
          <button className="btn primary" onClick={() => setShowNew(s => !s)}>+ Tilføj virksomhed</button>
        </div>
      </div>

      {showNew && <NewBusiness onCreated={id => nav(`/businesses/${id}`)} categories={cats.data ?? []} />}

      <div className="card" style={{ marginBottom: 16 }}>
        <div className="filters f2">
          <label className="f"><span>Søg</span><input ref={qRef} className="input" placeholder="Navn, by, CVR eller telefon" defaultValue={f.q} onKeyDown={e => { if (e.key === 'Enter') search() }} /></label>
          <MultiFilter label="Region" options={facets.data?.regions ?? []} include={sel.regions} exclude={sel.excludeRegions} onChange={setLists('regions', 'excludeRegions')} />
          <MultiFilter label="By" searchable showRegion options={facets.data?.cities ?? []} include={sel.cities} exclude={sel.excludeCities} onChange={setLists('cities', 'excludeCities')} />
          <MultiFilter label="Branche" searchable options={facets.data?.categories ?? []} include={sel.categories} exclude={sel.excludeCategories} onChange={setLists('categories', 'excludeCategories')} />
          <label className="f"><span>Sortér</span>
            <select className="select" value={f.sort} onChange={e => set({ sort: e.target.value })}>
              <option value="score">Bedste leads</option>
              <option value="price">Højeste pris</option>
              <option value="region">Region → by</option>
              <option value="city">By (A–Å)</option>
              <option value="postal">Postnummer</option>
              <option value="category">Branche</option>
              <option value="followup">Opfølgning</option>
              <option value="contacted">Senest kontaktet</option>
              <option value="newest">Nyeste</option>
              <option value="name">Navn</option>
            </select>
          </label>
        </div>
        <div className="filters f3">
          <label className="f"><span>Hjemmeside</span>
            <select className="select" value={f.websiteStatus} onChange={e => set({ websiteStatus: e.target.value })}>
              {websiteFilters.map(w => <option key={w.value} value={w.value}>{w.label}</option>)}
            </select>
          </label>
          <label className="f"><span>Foreninger o.l.</span>
            <select className="select" value={f.excluded} onChange={e => set({ excluded: e.target.value })} title="Andelsboligforeninger, ejerforeninger, myndigheder m.fl. frasorteres som standard">
              <option value="">Skjul frasorterede</option>
              <option value="include">Vis også frasorterede</option>
              <option value="only">Kun frasorterede</option>
            </select>
          </label>
          <label className="f"><span>Status</span>
            <select className="select" value={f.pipeline} onChange={e => set({ pipeline: e.target.value })}>
              <option value="">Alle</option>
              {pipelineOrder.map(s => <option key={s} value={s}>{pipelineLabels[s]}</option>)}
            </select>
          </label>
          <label className="f"><span>Postnr.</span><input ref={postalRef} className="input" placeholder="5000 eller 5000-5299" defaultValue={f.postal} onKeyDown={e => { if (e.key === 'Enter') search() }} /></label>
          <label className="f"><span>Min. score</span><input ref={minScoreRef} className="input" type="number" min={0} max={100} defaultValue={f.minScore} onKeyDown={e => { if (e.key === 'Enter') search() }} /></label>
        </div>
        <div className="row" style={{ marginTop: 12, gap: 18 }}>
          <label className="check"><input type="checkbox" checked={f.prospectsOnly} onChange={e => set({ prospectsOnly: e.target.checked })} /> Kun relevante leads (ikke kontaktet, ikke reklamebeskyttet)</label>
          <label className="check"><input type="checkbox" checked={f.hasPhone} onChange={e => set({ hasPhone: e.target.checked })} /> Har telefonnummer</label>
          <label className="check"><input type="checkbox" checked={f.followUpDue} onChange={e => set({ followUpDue: e.target.checked })} /> Opfølgning i dag</label>
          <button className="btn primary lg search-btn" disabled={busy === 'search'} onClick={search}
            title={hasArea ? 'Viser dine virksomheder og henter nye fra OpenStreetMap (og CVR, hvis sat op) for det valgte område' : 'Vælg en region eller by for også at hente nye virksomheder'}>
            {busy === 'search' ? <Spinner /> : '🔍 Søg'}
          </button>
        </div>
        <FilterChips onClearAll={clearAll} groups={[
          { label: 'Region', include: sel.regions, exclude: sel.excludeRegions, onChange: setLists('regions', 'excludeRegions') },
          { label: 'By', include: sel.cities, exclude: sel.excludeCities, onChange: setLists('cities', 'excludeCities') },
          { label: 'Branche', include: sel.categories, exclude: sel.excludeCategories, labels: catLabels, onChange: setLists('categories', 'excludeCategories') },
        ]} />
      </div>

      {fetching && <FetchStatus fetching={fetching} running={fetchRunning} catLabels={catLabels} categories={sel.categories} onClose={() => setFetching(null)} />}

      {list.loading && !data ? <Spinner /> : !data || data.items.length === 0 ? (
        <div className="card"><Empty>{fetchRunning
          ? 'Henter virksomheder … de dukker op her, så snart de er fundet.'
          : hasArea
            ? <>Ingen virksomheder matcher endnu. Tryk <strong>🔍 Søg</strong> for at hente nye fra det valgte område.</>
            : <>Vælg en <strong>region</strong> eller <strong>by</strong> (og gerne en branche), og tryk <strong>🔍 Søg</strong>.</>}</Empty></div>
      ) : (
        <>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Score</th><th>Virksomhed</th><th>Hjemmeside</th><th>Telefon</th><th>Størrelse</th><th>Foreslået pris</th><th>Status</th><th></th></tr></thead>
              <tbody>
                {data.items.map(b => (
                  <tr key={b.id} className="click" onClick={() => nav(`/businesses/${b.id}`)}>
                    <td><span className={`score ${scoreTone(b.leadScore)}`}>{b.leadScore}</span></td>
                    <td>
                      <div className="name">{b.name} {b.adProtected && <Badge tone="red">Reklamebeskyttet</Badge>} {b.excludedReason && <span title={b.excludedReason}><Badge tone="gray">Frasorteret</Badge></span>}</div>
                      <small>{b.industryText ?? b.category} · {[b.postalCode, b.city].filter(Boolean).join(' ')}{b.region && ` · ${b.region}`}</small>
                    </td>
                    <td title={b.websiteCheckNote ?? websiteHelp[b.websiteStatus]}>
                      <Badge tone={websiteTone[b.websiteStatus]}>{websiteLabels[b.websiteStatus]}</Badge>
                      {b.websiteMatchScore != null && <><br /><small>score {b.websiteMatchScore}</small></>}
                    </td>
                    <td>{b.phone ? <a href={telHref(b.phone)} onClick={e => e.stopPropagation()}>{b.phone}</a> : <small>–</small>}</td>
                    <td><small>{b.employees != null ? `${b.employees} ansatte` : '–'}{b.grossProfit != null && <><br />BF {mio(b.grossProfit)}</>}</small></td>
                    <td>{kr(b.suggestedSetupPrice)}<br /><small>+ {kr(b.suggestedMonthlyPrice)}/md.</small></td>
                    <td><Badge tone={pipelineTone[b.pipelineStatus]}>{pipelineLabels[b.pipelineStatus]}</Badge></td>
                    <td>
                      {b.hasSite ? <Badge tone="blue">Side lavet</Badge> : (
                        <button className="btn sm" disabled={busy === `site-${b.id}` || b.adProtected} onClick={e => quickSite(e, b)}>
                          {busy === `site-${b.id}` ? <Spinner /> : '✨ Lav side'}
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="pager">
            <button className="btn sm" disabled={f.page <= 1} onClick={() => set({ page: f.page - 1 })}>← Forrige</button>
            <span>Side {f.page} af {pages}</span>
            <button className="btn sm" disabled={f.page >= pages} onClick={() => set({ page: f.page + 1 })}>Næste →</button>
          </div>
        </>
      )}
    </div>
  )
}

function NewBusiness({ onCreated, categories }: { onCreated: (id: number) => void; categories: Category[] }) {
  const { run, busy } = useAction()
  const [form, setForm] = useState({ name: '', category: '', phone: '', email: '', street: '', postalCode: '', city: '', cvr: '' })
  const upd = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value })
  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <h2>Tilføj virksomhed manuelt</h2>
      <form className="form-grid" onSubmit={async e => {
        e.preventDefault()
        const r = await run('new', () => api.post<{ id: number }>('/api/businesses', { ...form, category: form.category || undefined }), 'Oprettet')
        if (r) onCreated(r.id)
      }}>
        <label className="f"><span>Navn *</span><input className="input" required value={form.name} onChange={upd('name')} /></label>
        <label className="f"><span>Branche</span>
          <select className="select" value={form.category} onChange={upd('category')}>
            <option value="">Gæt ud fra navnet</option>
            {categories.map(c => <option key={c.key} value={c.key}>{c.icon} {c.label}</option>)}
          </select>
        </label>
        <label className="f"><span>Telefon</span><input className="input" value={form.phone} onChange={upd('phone')} /></label>
        <label className="f"><span>E-mail</span><input className="input" value={form.email} onChange={upd('email')} /></label>
        <label className="f"><span>Adresse</span><input className="input" value={form.street} onChange={upd('street')} /></label>
        <div className="row" style={{ gap: 8 }}>
          <label className="f" style={{ width: 110 }}><span>Postnr.</span><input className="input" value={form.postalCode} onChange={upd('postalCode')} /></label>
          <label className="f" style={{ flex: 1 }}><span>By</span><input className="input" value={form.city} onChange={upd('city')} /></label>
        </div>
        <label className="f"><span>CVR</span><input className="input" value={form.cvr} onChange={upd('cvr')} /></label>
        <div className="row" style={{ alignItems: 'end' }}><button className="btn primary" disabled={busy === 'new'}>Opret</button></div>
      </form>
    </div>
  )
}

const sourceLabels: Record<string, string> = { osm: 'OpenStreetMap', cvr: 'CVR', enrich: 'Hjemmesidetjek og adresser' }

/** Arbejde der kører efter søgningen: hjemmesidetjek/adresser, eller et nyt forsøg mod OpenStreetMap. */
function isBackgroundJob(j: ImportJob) {
  if (j.source === 'enrich') return true
  return j.source === 'osm' && /"background":true/.test(j.query)
}

/** Viser hvordan det går med at hente virksomheder efter et tryk på Søg. */
type Fetching = { jobIds: number[]; areas: string[]; jobs: ImportJob[]; background: ImportJob[]; startedAt: number }

/** Datoer fra databasen kommer uden tidszone, men er UTC. */
const utc = (s?: string | null) => (s ? new Date(/[zZ]|[+-]\d\d:\d\d$/.test(s) ? s : s + 'Z').getTime() : NaN)
const clock = (ms: number) => {
  const s = Math.max(0, Math.round(ms / 1000))
  return s >= 3600 ? `${Math.floor(s / 3600)}:${String(Math.floor(s / 60) % 60).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}` : `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}

/** "Region Sjælland · VVS" ud fra jobbets forespørgsel. */
function jobLabel(j: ImportJob, catLabels: Record<string, string>) {
  try {
    const q = JSON.parse(j.query)
    if (q.osm) {
      const areas: string[] = [q.osm.area, ...(q.osm.areas ?? [])].filter(Boolean).map((a: string) => a.replace(/^Region /, '').replace(/ Kommune$/, ''))
      const cats: string[] = [q.osm.category, ...(q.osm.categories ?? [])].filter(Boolean).map((c: string) => catLabels[c] ?? c)
      return `OpenStreetMap · ${areas.join(', ')} · ${cats.length ? cats.join(', ') : 'alle brancher'}`
    }
    if (q.cvr) return `CVR · ${catLabels[q.category] ?? 'virksomheder'}`
  } catch { /* ikke JSON */ }
  return sourceLabels[j.source] ?? j.source
}

function useNow(active: boolean) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    if (!active) return
    const t = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(t)
  }, [active])
  return now
}

function FetchStatus({ fetching, running, catLabels, categories, onClose }: {
  fetching: Fetching
  running: boolean
  catLabels: Record<string, string>
  categories: string[]
  onClose: () => void
}) {
  const { jobs, jobIds, areas } = fetching
  const done = jobs.filter(j => j.status === 'Done' || j.status === 'Failed').length
  const created = jobs.reduce((n, j) => n + j.created, 0)
  const failed = jobs.filter(j => j.status === 'Failed')
  const what = categories.length ? categories.map(c => catLabels[c] ?? c).join(', ') : 'virksomheder'
  const where = areas.join(', ')
  const sources = [...new Set(jobs.map(j => sourceLabels[j.source] ?? j.source))].join(' og ') || 'OpenStreetMap'

  const now = useNow(running)
  const elapsed = now - fetching.startedAt
  const ordered = [...jobs].sort((a, b) => a.id - b.id)
  // Varighed for færdige job: fra forrige job blev færdigt (eller søgningen startede) til dette blev færdigt
  let prevEnd = fetching.startedAt
  const durations = new Map<number, number>()
  for (const j of ordered) {
    const end = utc(j.finishedAt)
    if (!isNaN(end)) { durations.set(j.id, end - Math.max(prevEnd, utc(j.createdAt) || prevEnd)); prevEnd = end }
  }

  // Bjælken: færdige job + hvor langt det kørende job er nået
  const current = ordered.find(j => j.status === 'Running')?.progress
  const partial = current && current.total > 0 ? current.done / current.total : 0
  const percent = Math.round((100 * (done + partial)) / Math.max(1, jobIds.length))

  if (running) return (
    <div className="alert blue fetch-status" style={{ display: 'block' }}>
      <div className="row between">
        <span><Spinner /> Henter <strong>{what}</strong> i <strong>{where}</strong> fra {sources} · <strong>{done} af {jobIds.length}</strong> søgninger færdige</span>
        <span className="fetch-clock" title="Tid siden du trykkede Søg">⏱ {clock(elapsed)}<small> · højst ca. 0:25</small></span>
      </div>
      <div className="progress-bar"><div style={{ width: `${percent}%` }} /></div>
      <ul className="fetch-jobs">
        {ordered.map(j => {
          const p = j.progress
          return (
            <li key={j.id}>
              <span className="fetch-job-name">{jobLabel(j, catLabels)}</span>
              {j.status === 'Running' && <span>⏳ {p ? <>{p.phase}{p.total > 0 && ` ${p.done}/${p.total}`} <small>({clock(now - utc(p.startedAt))})</small></> : 'Kører'}</span>}
              {j.status === 'Queued' && <span className="muted">Venter</span>}
              {j.status === 'Done' && <span>✓ {j.created} nye{j.excluded > 0 && `, ${j.excluded} frasorteret`} <small className="muted">({clock(durations.get(j.id) ?? 0)})</small></span>}
              {j.status === 'Failed' && <span className="fetch-error">✗ {j.error ?? 'fejlede'}</span>}
            </li>
          )
        })}
      </ul>
      <small className="muted">Listen herunder viser allerede det, vi har i forvejen. Hjemmesidetjek og adresser klares bagefter i baggrunden.</small>
    </div>
  )
  const finishedIn = Math.max(0, ...jobs.map(j => utc(j.finishedAt) - fetching.startedAt).filter(n => !isNaN(n)))
  const bgActive = fetching.background.filter(j => j.status === 'Queued' || j.status === 'Running')
  const retrying = bgActive.some(j => j.source === 'osm')
  const enrich = bgActive.find(j => j.source === 'enrich')
  const bgCreated = fetching.background.filter(j => j.source === 'osm').reduce((n, j) => n + j.created, 0)
  return (
    <div className={`alert ${failed.length === jobs.length && jobs.length > 0 && !retrying ? 'red' : failed.length ? 'amber' : 'green'} fetch-status`} style={{ display: 'block' }}>
      <div className="row between">
        <span>
          {failed.length < jobs.length && <>✓ Færdig på {clock(finishedIn)}: <strong>{created.toLocaleString('da-DK')}</strong> nye {what.toLowerCase()} i {where}. </>}
          {failed.map(j => <span key={j.id} className="fetch-error">{sourceLabels[j.source] ?? j.source}: {j.error ?? 'fejlede'}</span>)}
          {failed.length > 0 && !retrying && bgCreated === 0 && <> Tryk 🔍 Søg igen om lidt.</>}
          {bgCreated > 0 && <> ✓ Hentet i baggrunden: <strong>{bgCreated.toLocaleString('da-DK')}</strong> nye.</>}
        </span>
        <button className="btn sm ghost" onClick={onClose} aria-label="Luk">×</button>
      </div>
      {(retrying || enrich) && (
        <small className="muted">
          <Spinner />{' '}
          {retrying && 'Prøver OpenStreetMap igen i baggrunden. '}
          {enrich && <>Tjekker hjemmesider og adresser i baggrunden{enrich.progress && enrich.progress.total > 0 && <> · {enrich.progress.phase.toLowerCase()} {enrich.progress.done}/{enrich.progress.total}</>}. </>}
          Listen opdateres af sig selv.
        </small>
      )}
    </div>
  )
}
