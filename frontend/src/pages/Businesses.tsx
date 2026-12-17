import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, qs, type BusinessListItem, type Category, type Paged } from '../api'
import { Badge, Empty, Spinner, useAction, useLoad } from '../components/ui'
import { kr, mio, pipelineLabels, pipelineOrder, pipelineTone, scoreTone, telHref, websiteLabels, websiteTone } from '../format'
import type { WebsiteStatus } from '../api'

const websiteFilters: { value: string; label: string }[] = [
  { value: '', label: 'Alle' },
  { value: 'None,SocialOnly,BrokenWebsite', label: 'Uden brugbar hjemmeside' },
  ...(['None', 'SocialOnly', 'BrokenWebsite', 'PossibleWebsite', 'Unknown', 'HasWebsite'] as WebsiteStatus[]).map(s => ({ value: s, label: websiteLabels[s] })),
]

export default function Businesses() {
  const [params, setParams] = useSearchParams()
  const nav = useNavigate()
  const { run, busy } = useAction()
  const [showNew, setShowNew] = useState(false)

  const f = {
    q: params.get('q') ?? '',
    category: params.get('category') ?? '',
    websiteStatus: params.get('websiteStatus') ?? '',
    pipeline: params.get('pipeline') ?? '',
    postal: params.get('postal') ?? '',
    minScore: params.get('minScore') ?? '',
    hasPhone: params.get('hasPhone') === 'true',
    prospectsOnly: params.get('prospectsOnly') === 'true',
    followUpDue: params.get('followUpDue') === 'true',
    sort: params.get('sort') ?? 'score',
    page: Number(params.get('page') ?? 1),
  }
  const set = (patch: Record<string, string | boolean | number>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (v === '' || v === false) next.delete(k); else next.set(k, String(v))
    }
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }

  const cats = useLoad(() => api.get<Category[]>('/api/categories'), [])
  const list = useLoad(() => api.get<Paged<BusinessListItem>>('/api/businesses' + qs({ ...f, pageSize: 50 })), [params.toString()])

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
        <div className="filters">
          <label className="f"><span>Søg</span><input className="input" placeholder="Navn, by, CVR eller telefon" defaultValue={f.q} onKeyDown={e => { if (e.key === 'Enter') set({ q: (e.target as HTMLInputElement).value }) }} onBlur={e => e.target.value !== f.q && set({ q: e.target.value })} /></label>
          <label className="f"><span>Branche</span>
            <select className="select" value={f.category} onChange={e => set({ category: e.target.value })}>
              <option value="">Alle</option>
              {cats.data?.map(c => <option key={c.key} value={c.key}>{c.icon} {c.label}</option>)}
            </select>
          </label>
          <label className="f"><span>Hjemmeside</span>
            <select className="select" value={f.websiteStatus} onChange={e => set({ websiteStatus: e.target.value })}>
              {websiteFilters.map(w => <option key={w.value} value={w.value}>{w.label}</option>)}
            </select>
          </label>
          <label className="f"><span>Status</span>
            <select className="select" value={f.pipeline} onChange={e => set({ pipeline: e.target.value })}>
              <option value="">Alle</option>
              {pipelineOrder.map(s => <option key={s} value={s}>{pipelineLabels[s]}</option>)}
            </select>
          </label>
          <label className="f"><span>Postnr.</span><input className="input" placeholder="5000 eller 5000-5299" defaultValue={f.postal} onBlur={e => e.target.value !== f.postal && set({ postal: e.target.value })} onKeyDown={e => { if (e.key === 'Enter') set({ postal: (e.target as HTMLInputElement).value }) }} /></label>
          <label className="f"><span>Sortér</span>
            <select className="select" value={f.sort} onChange={e => set({ sort: e.target.value })}>
              <option value="score">Bedste leads</option>
              <option value="price">Højeste pris</option>
              <option value="followup">Opfølgning</option>
              <option value="contacted">Senest kontaktet</option>
              <option value="newest">Nyeste</option>
              <option value="name">Navn</option>
            </select>
          </label>
        </div>
        <div className="row" style={{ marginTop: 12, gap: 18 }}>
          <label className="check"><input type="checkbox" checked={f.prospectsOnly} onChange={e => set({ prospectsOnly: e.target.checked })} /> Kun relevante leads (ikke kontaktet, ikke reklamebeskyttet)</label>
          <label className="check"><input type="checkbox" checked={f.hasPhone} onChange={e => set({ hasPhone: e.target.checked })} /> Har telefonnummer</label>
          <label className="check"><input type="checkbox" checked={f.followUpDue} onChange={e => set({ followUpDue: e.target.checked })} /> Opfølgning i dag</label>
          <label className="check">Min. score <input className="input" style={{ width: 70, height: 30 }} type="number" min={0} max={100} defaultValue={f.minScore} onBlur={e => e.target.value !== f.minScore && set({ minScore: e.target.value })} /></label>
        </div>
      </div>

      {list.loading && !data ? <Spinner /> : !data || data.items.length === 0 ? (
        <div className="card"><Empty>Ingen virksomheder matcher. Hent data under <a href="/imports">Hent data</a>, eller ændr filtrene.</Empty></div>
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
                      <div className="name">{b.name} {b.adProtected && <Badge tone="red">Reklamebeskyttet</Badge>}</div>
                      <small>{b.industryText ?? b.category} · {[b.postalCode, b.city].filter(Boolean).join(' ')}</small>
                    </td>
                    <td><Badge tone={websiteTone[b.websiteStatus]}>{websiteLabels[b.websiteStatus]}</Badge></td>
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
