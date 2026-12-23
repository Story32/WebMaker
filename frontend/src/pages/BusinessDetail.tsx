import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, type Business, type BusinessDetail, type Category, type DealStatus, type PipelineStatus, type WebsiteStatus } from '../api'
import { Badge, Spinner, useAction, useLoad, useToast } from '../components/ui'
import {
  activityIcons, ago, copy, date, dateTime, dealLabels, dealTone, kr, mio, pipelineLabels, pipelineTone, scoreTone,
  siteLabels, siteTone, smsHref, telHref, websiteHelp, websiteLabels, websiteTone,
} from '../format'
import { WebsiteCheckPanel } from '../components/WebsiteCheckPanel'

type Tab = 'script' | 'check' | 'info' | 'economy' | 'history'

export default function BusinessDetailPage() {
  const { id } = useParams()
  const nav = useNavigate()
  const toast = useToast()
  const { run, busy } = useAction()
  const [tab, setTab] = useState<Tab>('script')
  const { data, loading, error, reload } = useLoad(() => api.get<BusinessDetail>(`/api/businesses/${id}`), [id])

  if (loading && !data) return <Spinner />
  if (error || !data) return <div className="alert red">{error ?? 'Ikke fundet'}</div>
  const b = data.business
  const est = data.estimate
  const site = data.sites[0]

  async function makeSite(useAi = false, forceNew = false) {
    const r = await run('site', () => api.post<{ id: number; url: string; created: boolean }>(`/api/businesses/${b.id}/sites`, { useAi, forceNew }))
    if (r) {
      await copy(r.url)
      toast(r.created ? 'Side lavet – link kopieret' : 'Link kopieret')
      reload()
    }
  }

  return (
    <div className="stack">
      <div className="page-head">
        <div>
          <div className="row">
            <span className={`score ${scoreTone(b.leadScore)}`} title="Lead-score">{b.leadScore}</span>
            <h1>{b.name}</h1>
            <Badge tone={pipelineTone[b.pipelineStatus]}>{pipelineLabels[b.pipelineStatus]}</Badge>
            <span title={websiteHelp[b.websiteStatus]}><Badge tone={websiteTone[b.websiteStatus]}>{websiteLabels[b.websiteStatus]}</Badge></span>
            {b.excludedReason && <Badge tone="gray">Frasorteret</Badge>}
          </div>
          <p>{data.category.icon} {b.industryText ?? data.category.label} · {[b.street, [b.postalCode, b.city].filter(Boolean).join(' ')].filter(Boolean).join(', ') || 'Ingen adresse'}{b.cvr && ` · CVR ${b.cvr}`}</p>
        </div>
        <div className="row">
          {b.phone ? <a className="btn call" href={telHref(b.phone)}>📞 {b.phone}</a> : <Badge tone="amber">Intet telefonnummer</Badge>}
          {site ? (
            <>
              <button className="btn lg" onClick={async () => { await copy(site.url); toast('Link kopieret') }}>🔗 Kopiér link</button>
              <a className="btn lg accent" href={smsHref(b.phone, data.outreach.find(o => o.key === 'sms')?.text ?? site.url)}>💬 Send link</a>
            </>
          ) : (
            <button className="btn lg primary" disabled={busy === 'site' || b.adProtected} onClick={() => makeSite(false)}>{busy === 'site' ? <Spinner /> : '✨ Lav hjemmeside'}</button>
          )}
        </div>
      </div>

      {est.warnings.filter(w => !w.startsWith('Frasorteret')).map(w => <div key={w} className={`alert ${w.startsWith('Reklamebeskyttet') ? 'red' : 'amber'}`}>⚠️ {w}</div>)}
      {b.excludedReason && (
        <div className="alert amber row between">
          <span>🚫 Frasorteret: <strong>{b.excludedReason}</strong> – vises ikke i lister og på kortet, og hjemmesiden tjekkes ikke.</span>
          <button className="btn sm" disabled={busy === 'include'} onClick={() => run('include', () => api.put(`/api/businesses/${b.id}`, { manualInclude: true }), 'Medtaget').then(reload)}>Medtag alligevel</button>
        </div>
      )}
      {b.manualInclude && (
        <div className="alert blue row between">
          <span>Medtaget manuelt trods frasorteringsreglerne.</span>
          <button className="btn sm" disabled={busy === 'include'} onClick={() => run('include', () => api.put(`/api/businesses/${b.id}`, { manualInclude: false }), 'Reglerne gælder igen').then(reload)}>Brug reglerne igen</button>
        </div>
      )}

      <div className="split">
        <div className="stack">
          <CallLog b={b} onDone={reload} />

          <div className="card">
            <div className="tabs">
              {([['script', 'Manuskript & beskeder'], ['check', '🔎 Hjemmesidetjek'], ['info', 'Oplysninger'], ['economy', 'Økonomi'], ['history', `Historik (${data.activities.length})`]] as [Tab, string][]).map(([k, l]) => (
                <button key={k} className={tab === k ? 'on' : ''} onClick={() => setTab(k)}>{l}</button>
              ))}
            </div>

            {tab === 'script' && (
              <div className="stack">
                {!site && <div className="alert blue">Lav siden først, så bliver linket sat ind i beskederne automatisk.</div>}
                {data.outreach.map(o => (
                  <div key={o.key}>
                    <div className="row between" style={{ marginBottom: 6 }}>
                      <h3 style={{ margin: 0 }}>{o.title}</h3>
                      <div className="row">
                        <button className="btn sm" onClick={async () => { await copy(o.text); toast('Kopieret') }}>Kopiér</button>
                        {o.channel === 'sms' && <a className="btn sm accent" href={smsHref(b.phone, o.text)} onClick={() => api.post(`/api/businesses/${b.id}/activities`, { type: 'Sms', text: o.title }).then(reload)}>Åbn i SMS</a>}
                        {o.channel === 'email' && b.email && (
                          b.consentToEmail
                            ? <a className="btn sm accent" href={`mailto:${b.email}?subject=${encodeURIComponent(o.text.split('\n')[0].replace('Emne: ', ''))}&body=${encodeURIComponent(o.text.split('\n').slice(2).join('\n'))}`}>Åbn i mail</a>
                            : <Badge tone="amber">Kræver samtykke</Badge>
                        )}
                      </div>
                    </div>
                    <pre className="script">{o.text}</pre>
                    {o.note && <small>ℹ️ {o.note}</small>}
                  </div>
                ))}
              </div>
            )}

            {tab === 'check' && (
              data.websiteChecks.length > 0
                ? <WebsiteCheckPanel run={data.websiteChecks[0]} older={data.websiteChecks.slice(1)} />
                : <div className="stack">
                    <small>Hjemmesiden er ikke tjekket med den nye metode endnu.{b.websiteCheckNote && <> Seneste note: {b.websiteCheckNote}</>}</small>
                    <div><button className="btn sm" disabled={busy === 'check'} onClick={() => run('check', () => api.post(`/api/businesses/${b.id}/check-website`), 'Tjekket').then(reload)}>{busy === 'check' ? <Spinner /> : '🔎 Tjek hjemmeside nu'}</button></div>
                  </div>
            )}

            {tab === 'info' && <InfoForm b={b} onSaved={reload} />}

            {tab === 'economy' && (
              <div className="stack">
                <div className="row between">
                  <small>{b.financialsCheckedAt ? `Sidst tjekket ${ago(b.financialsCheckedAt)}` : 'Regnskab ikke hentet endnu'}. Kun selskaber (ApS, A/S …) offentliggør regnskaber.</small>
                  <button className="btn sm" disabled={busy === 'fin'} onClick={() => run('fin', () => api.post(`/api/businesses/${b.id}/fetch-financials`), 'Regnskab tjekket').then(reload)}>{busy === 'fin' ? <Spinner /> : '📄 Hent seneste regnskab'}</button>
                </div>
                <dl className="kv">
                  <dt>Ansatte</dt><dd>{b.employees ?? '–'} {b.employeesInterval && <small>(interval {b.employeesInterval})</small>}</dd>
                  <dt>Virksomhedsform</dt><dd>{b.companyForm ?? '–'}</dd>
                  <dt>Startet</dt><dd>{date(b.startDate)}</dd>
                </dl>
                {data.financials.length === 0 ? <small>Ingen regnskabstal.</small> : (
                  <div className="table-wrap">
                    <table>
                      <thead><tr><th>År</th><th>Omsætning</th><th>Bruttofortjeneste</th><th>Resultat</th><th>Egenkapital</th><th>Ansatte</th><th></th></tr></thead>
                      <tbody>{data.financials.map(f => (
                        <tr key={f.year}>
                          <td>{f.year}</td><td>{mio(f.revenue)}</td><td><strong>{mio(f.grossProfit)}</strong></td>
                          <td style={{ color: (f.netProfit ?? 0) < 0 ? 'var(--red)' : undefined }}>{mio(f.netProfit)}</td>
                          <td>{mio(f.equity)}</td><td>{f.employees ?? '–'}</td>
                          <td>{f.sourceUrl && <a href={f.sourceUrl} target="_blank" rel="noreferrer">Kilde</a>}</td>
                        </tr>
                      ))}</tbody>
                    </table>
                  </div>
                )}
              </div>
            )}

            {tab === 'history' && (
              <ul className="timeline">
                {data.activities.map(a => (
                  <li key={a.id}><span>{activityIcons[a.type]}</span><span>{a.text}</span><span className="t">{dateTime(a.createdAt)}</span></li>
                ))}
                {data.activities.length === 0 && <small>Ingen historik endnu.</small>}
              </ul>
            )}
          </div>
        </div>

        <div className="stack">
          <div className="card">
            <h2>💰 Prisvurdering</h2>
            <div className="price-big">{kr(est.setupRecommended)}</div>
            <div className="muted">+ {kr(est.monthly)} pr. måned · interval {kr(est.setupLow)} – {kr(est.setupHigh)}</div>
            <div className="hr" />
            <small><strong>{est.sizeLabel}</strong></small>
            <ul style={{ margin: '6px 0 0', paddingLeft: 18 }}>
              {est.factors.map(f => <li key={f.label}><small>{f.label}: <strong>{f.effect}</strong></small></li>)}
            </ul>
            <details style={{ marginTop: 10 }}>
              <summary><small>Hvorfor score {est.leadScore}?</small></summary>
              <ul style={{ margin: '6px 0 0', paddingLeft: 18 }}>{est.scoreReasons.map(r => <li key={r}><small>{r}</small></li>)}</ul>
            </details>
          </div>

          <div className="card">
            <div className="row between"><h2 style={{ margin: 0 }}>🌐 Hjemmeside</h2>
              <button className="btn sm" disabled={busy === 'check'} onClick={() => run('check', () => api.post(`/api/businesses/${b.id}/check-website`), 'Tjekket').then(reload)}>{busy === 'check' ? <Spinner /> : 'Tjek igen'}</button>
            </div>
            <p style={{ margin: '10px 0 4px' }}>
              <span title={websiteHelp[b.websiteStatus]}><Badge tone={websiteTone[b.websiteStatus]}>{websiteLabels[b.websiteStatus]}</Badge></span>
              {b.websiteMatchScore != null && <> <Badge tone="gray">score {b.websiteMatchScore}</Badge></>} <small>{b.websiteCheckNote}</small>
            </p>
            {data.websiteChecks.length > 0 && <button className="linklike" onClick={() => setTab('check')}><small>Se hvordan det er afgjort →</small></button>}
            {b.website && <div><a href={b.website} target="_blank" rel="noreferrer">{b.website}</a></div>}
            {b.facebookUrl && <div><a href={b.facebookUrl} target="_blank" rel="noreferrer">Facebook</a></div>}
            {b.instagramUrl && <div><a href={b.instagramUrl} target="_blank" rel="noreferrer">Instagram</a></div>}
            <small>{b.websiteCheckedAt && `Tjekket ${ago(b.websiteCheckedAt)}`}</small>
          </div>

          <div className="card">
            <div className="row between"><h2 style={{ margin: 0 }}>✨ Vores side</h2>
              {site && <div className="row">
                <button className="btn sm" disabled={busy === 'site'} onClick={() => makeSite(false, true)}>Ny version</button>
              </div>}
            </div>
            {data.sites.length === 0 ? (
              <div style={{ marginTop: 10 }}>
                <p className="muted">Der er ikke lavet en side endnu.</p>
                <div className="row">
                  <button className="btn primary" disabled={busy === 'site' || b.adProtected} onClick={() => makeSite(false)}>Lav side nu</button>
                  <button className="btn" disabled={busy === 'site' || b.adProtected} onClick={() => makeSite(true)} title="Kræver Anthropic API-nøgle">Lav med AI-tekster</button>
                </div>
              </div>
            ) : data.sites.map(s => (
              <div key={s.id} style={{ marginTop: 10 }}>
                <div className="row between">
                  <a href={s.url} target="_blank" rel="noreferrer">/s/{s.slug}</a>
                  <Badge tone={siteTone[s.status]}>{siteLabels[s.status]}</Badge>
                </div>
                <small>{s.views} visninger{s.lastViewedAt && ` · senest ${ago(s.lastViewedAt)}`}</small>
                <div className="row" style={{ marginTop: 6 }}>
                  <Link className="btn sm" to={`/sites/${s.id}`}>Redigér</Link>
                  <a className="btn sm" href={s.url} target="_blank" rel="noreferrer">Åbn</a>
                  <button className="btn sm" onClick={async () => { await copy(s.url); toast('Kopieret') }}>Kopiér link</button>
                </div>
              </div>
            ))}
          </div>

          <Deals b={b} detail={data} onChange={reload} />

          <div className="row">
            <button className="btn sm" disabled={busy === 'enrich'} onClick={() => run('enrich', () => api.post<{ found: boolean }>(`/api/businesses/${b.id}/enrich`)).then(r => { if (r) toast(r.found ? 'Beriget fra CVR' : 'Ikke fundet i CVR', !r.found); reload() })}>🔎 Berig fra CVR</button>
            <button className="btn sm danger right" onClick={async () => { if (confirm('Slet virksomheden og alt tilknyttet?')) { await api.del(`/api/businesses/${b.id}`); nav('/businesses') } }}>Slet</button>
          </div>
        </div>
      </div>
    </div>
  )
}

const outcomes: { label: string; status: PipelineStatus; followUpDays?: number; tone?: string }[] = [
  { label: '🔕 Intet svar', status: 'NoAnswer', followUpDays: 1 },
  { label: '⏰ Ring tilbage', status: 'CallBack', followUpDays: 2 },
  { label: '🙂 Interesseret', status: 'Interested', followUpDays: 2 },
  { label: '📨 Tilbud givet', status: 'Offered', followUpDays: 3 },
  { label: '🎉 Solgt', status: 'Won', tone: 'green' },
  { label: '👎 Nej tak', status: 'Lost' },
  { label: '⛔ Ring ikke igen', status: 'DoNotContact' },
]

function CallLog({ b, onDone }: { b: Business; onDone: () => void }) {
  const { run, busy } = useAction()
  const [note, setNote] = useState('')
  const [contact, setContact] = useState(b.contactPerson ?? '')
  const [followUp, setFollowUp] = useState('')

  async function log(o: (typeof outcomes)[number]) {
    let next: string | undefined
    if (followUp) next = new Date(followUp).toISOString()
    else if (o.followUpDays) {
      const d = new Date(); d.setDate(d.getDate() + o.followUpDays); d.setHours(10, 0, 0, 0)
      next = d.toISOString()
    }
    const clear = !o.followUpDays && !followUp
    await run('call', async () => {
      if (contact !== (b.contactPerson ?? '')) await api.put(`/api/businesses/${b.id}`, { contactPerson: contact })
      await api.post(`/api/businesses/${b.id}/activities`, { type: 'Call', text: note, pipelineStatus: o.status, nextFollowUp: next, clearFollowUp: clear })
    }, `Registreret: ${pipelineLabels[o.status]}`)
    setNote('')
    setFollowUp('')
    onDone()
  }

  return (
    <div className="card">
      <div className="row between">
        <h2 style={{ margin: 0 }}>📞 Log opkald</h2>
        <small>{b.lastContactedAt ? `Sidst kontaktet ${ago(b.lastContactedAt)}` : 'Ikke kontaktet endnu'}{b.nextFollowUp && ` · opfølgning ${dateTime(b.nextFollowUp)}`}</small>
      </div>
      <div className="form-grid" style={{ marginTop: 12 }}>
        <label className="f"><span>Kontaktperson</span><input className="input" value={contact} onChange={e => setContact(e.target.value)} placeholder="Fx Carl (ejer)" /></label>
        <label className="f"><span>Opfølgning (valgfri)</span><input className="input" type="datetime-local" value={followUp} onChange={e => setFollowUp(e.target.value)} /></label>
        <label className="f full"><span>Note</span><textarea className="textarea" rows={2} value={note} onChange={e => setNote(e.target.value)} placeholder="Hvad blev sagt? Ønsker til siden?" /></label>
      </div>
      <div className="outcomes" style={{ marginTop: 10 }}>
        {outcomes.map(o => (
          <button key={o.status} className={`btn ${o.tone ?? ''}`} disabled={busy === 'call'} onClick={() => log(o)}>{o.label}</button>
        ))}
      </div>
      <div className="row" style={{ marginTop: 8 }}>
        <button className="btn sm ghost" disabled={!note.trim() || busy === 'call'} onClick={() => run('call', () => api.post(`/api/businesses/${b.id}/activities`, { type: 'Note', text: note }), 'Note gemt').then(() => { setNote(''); onDone() })}>Gem kun note</button>
      </div>
    </div>
  )
}

function InfoForm({ b, onSaved }: { b: Business; onSaved: () => void }) {
  const { run, busy } = useAction()
  const cats = useLoad(() => api.get<Category[]>('/api/categories'), [])
  const [f, setF] = useState(() => ({
    name: b.name, category: b.category, cvr: b.cvr ?? '', phone: b.phone ?? '', email: b.email ?? '', street: b.street ?? '',
    postalCode: b.postalCode ?? '', city: b.city ?? '', website: b.website ?? '', facebookUrl: b.facebookUrl ?? '',
    instagramUrl: b.instagramUrl ?? '', openingHours: b.openingHours ?? '', contactPerson: b.contactPerson ?? '',
    consentToEmail: b.consentToEmail, adProtected: b.adProtected, employees: b.employees?.toString() ?? '',
    websiteStatus: b.websiteStatus,
  }))
  useEffect(() => { setF(x => ({ ...x, contactPerson: b.contactPerson ?? '' })) }, [b.contactPerson])
  const up = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) =>
    setF({ ...f, [k]: e.target.type === 'checkbox' ? (e.target as HTMLInputElement).checked : e.target.value })

  async function save(e: React.FormEvent) {
    e.preventDefault()
    const body: Record<string, unknown> = { ...f, employees: f.employees ? Number(f.employees) : undefined }
    if (f.website === (b.website ?? '')) delete body.website
    if (f.websiteStatus === b.websiteStatus) delete body.websiteStatus
    await run('save', () => api.put(`/api/businesses/${b.id}`, body), 'Gemt')
    onSaved()
  }

  return (
    <form className="form-grid" onSubmit={save}>
      <label className="f"><span>Navn</span><input className="input" value={f.name} onChange={up('name')} /></label>
      <label className="f"><span>Branche</span>
        <select className="select" value={f.category} onChange={up('category')}>
          {cats.data?.map(c => <option key={c.key} value={c.key}>{c.icon} {c.label}</option>)}
        </select>
      </label>
      <label className="f"><span>Telefon</span><input className="input" value={f.phone} onChange={up('phone')} /></label>
      <label className="f"><span>E-mail</span><input className="input" value={f.email} onChange={up('email')} /></label>
      <label className="f"><span>Adresse</span><input className="input" value={f.street} onChange={up('street')} /></label>
      <div className="row" style={{ gap: 8 }}>
        <label className="f" style={{ width: 100 }}><span>Postnr.</span><input className="input" value={f.postalCode} onChange={up('postalCode')} /></label>
        <label className="f" style={{ flex: 1 }}><span>By</span><input className="input" value={f.city} onChange={up('city')} /></label>
      </div>
      <label className="f"><span>CVR</span><input className="input" value={f.cvr} onChange={up('cvr')} /></label>
      <label className="f"><span>Ansatte</span><input className="input" type="number" value={f.employees} onChange={up('employees')} /></label>
      <label className="f"><span>Hjemmeside</span><input className="input" value={f.website} onChange={up('website')} /></label>
      <label className="f"><span>Hjemmesidestatus</span>
        <select className="select" value={f.websiteStatus} onChange={up('websiteStatus')}>
          {(Object.keys(websiteLabels) as WebsiteStatus[]).map(s => <option key={s} value={s}>{websiteLabels[s]}</option>)}
        </select>
      </label>
      <label className="f"><span>Facebook</span><input className="input" value={f.facebookUrl} onChange={up('facebookUrl')} /></label>
      <label className="f"><span>Instagram</span><input className="input" value={f.instagramUrl} onChange={up('instagramUrl')} /></label>
      <label className="f full"><span>Åbningstider (OSM-format, fx "Mo-Fr 09:00-17:30; Sa 09:00-13:00")</span><input className="input" value={f.openingHours} onChange={up('openingHours')} /></label>
      <label className="f"><span>Kontaktperson</span><input className="input" value={f.contactPerson} onChange={up('contactPerson')} /></label>
      <div className="row" style={{ gap: 16, alignItems: 'end' }}>
        <label className="check"><input type="checkbox" checked={f.consentToEmail} onChange={up('consentToEmail')} /> Samtykke til e-mail</label>
        <label className="check"><input type="checkbox" checked={f.adProtected} onChange={up('adProtected')} /> Reklamebeskyttet</label>
      </div>
      <div className="full row between">
        <small>Kilde: {b.source} · oprettet {date(b.createdAt)}</small>
        <button className="btn primary" disabled={busy === 'save'}>Gem</button>
      </div>
    </form>
  )
}

function Deals({ b, detail, onChange }: { b: Business; detail: BusinessDetail; onChange: () => void }) {
  const { run, busy } = useAction()
  const [setup, setSetup] = useState(String(b.suggestedSetupPrice ?? detail.estimate.setupRecommended))
  const [monthly, setMonthly] = useState(String(b.suggestedMonthlyPrice ?? detail.estimate.monthly))
  const siteId = detail.sites[0]?.id

  const create = (status: DealStatus) => run('deal', () => api.post(`/api/businesses/${b.id}/deals`, { setupPrice: Number(setup), monthlyPrice: Number(monthly), siteId, status }), status === 'Offered' ? 'Tilbud registreret' : 'Aftale registreret').then(onChange)
  const setStatus = (id: number, status: DealStatus) => run('deal', () => api.put(`/api/deals/${id}`, { status }), dealLabels[status]).then(onChange)

  return (
    <div className="card">
      <h2>🤝 Tilbud & aftale</h2>
      {detail.deals.map(d => (
        <div key={d.id} style={{ padding: '8px 0', borderBottom: '1px solid var(--line)' }}>
          <div className="row between">
            <strong>{kr(d.setupPrice)} + {kr(d.monthlyPrice)}/md.</strong>
            <Badge tone={dealTone[d.status]}>{dealLabels[d.status]}</Badge>
          </div>
          <small>Oprettet {date(d.createdAt)}{d.acceptedAt && ` · accepteret ${date(d.acceptedAt)}`}</small>
          <div className="row" style={{ marginTop: 6 }}>
            {d.status === 'Offered' && <button className="btn sm green" onClick={() => setStatus(d.id, 'Active')}>Kunden sagde ja → gør siden online</button>}
            {d.status === 'Accepted' && <button className="btn sm green" onClick={() => setStatus(d.id, 'Active')}>Betalt → aktiv</button>}
            {(d.status === 'Active' || d.status === 'Accepted') && <button className="btn sm danger" onClick={() => confirm('Markér som opsagt?') && setStatus(d.id, 'Cancelled')}>Opsagt</button>}
            {d.status === 'Offered' && <button className="btn sm" onClick={() => setStatus(d.id, 'Cancelled')}>Afvist</button>}
          </div>
        </div>
      ))}
      <div className="row" style={{ marginTop: 10, alignItems: 'end' }}>
        <label className="f" style={{ flex: 1 }}><span>Opstart</span><input className="input" type="number" value={setup} onChange={e => setSetup(e.target.value)} /></label>
        <label className="f" style={{ flex: 1 }}><span>Pr. md.</span><input className="input" type="number" value={monthly} onChange={e => setMonthly(e.target.value)} /></label>
      </div>
      <div className="row" style={{ marginTop: 8 }}>
        <button className="btn" disabled={busy === 'deal'} onClick={() => create('Offered')}>Registrér tilbud</button>
        <button className="btn green" disabled={busy === 'deal'} onClick={() => create('Active')}>Solgt!</button>
      </div>
    </div>
  )
}
