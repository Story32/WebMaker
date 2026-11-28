import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, type SettingsStatus, type SiteContent, type SiteDetail, type SiteStatus } from '../api'
import { Badge, Spinner, useAction, useLoad, useToast } from '../components/ui'
import { copy, dateTime, siteLabels, siteTone } from '../format'

export default function SiteEditor() {
  const { id } = useParams()
  const nav = useNavigate()
  const toast = useToast()
  const { run, busy } = useAction()
  const { data, loading, error, reload } = useLoad(() => api.get<SiteDetail>(`/api/sites/${id}`), [id])
  const settings = useLoad(() => api.get<SettingsStatus>('/api/settings/status'), [])
  const [c, setC] = useState<SiteContent | null>(null)
  const [dirty, setDirty] = useState(false)
  const [frameKey, setFrameKey] = useState(0)
  const [mobile, setMobile] = useState(false)
  const [instruction, setInstruction] = useState('')
  const [domain, setDomain] = useState('')

  useEffect(() => {
    if (data) { setC(data.content); setDomain(data.customDomain ?? ''); setDirty(false) }
  }, [data])

  if (loading && !data) return <Spinner />
  if (error || !data || !c) return <div className="alert red">{error ?? 'Ikke fundet'}</div>

  const upd = <K extends keyof SiteContent>(k: K, v: SiteContent[K]) => { setC({ ...c, [k]: v }); setDirty(true) }

  async function save() {
    await run('save', () => api.put(`/api/sites/${id}`, { content: c }), 'Gemt')
    setDirty(false)
    setFrameKey(k => k + 1)
  }
  async function setStatus(status: SiteStatus) {
    if (dirty) await save()
    await run('status', () => api.put(`/api/sites/${id}`, { status }), `Status: ${siteLabels[status]}`)
    reload()
    setFrameKey(k => k + 1)
  }
  async function regenerate(useAi: boolean) {
    if (dirty && !confirm('Du har ændringer der ikke er gemt. Fortsæt?')) return
    const r = await run('regen', () => api.post<{ content: SiteContent }>(`/api/sites/${id}/regenerate`, { useAi, instruction, keepEdits: true }), 'Tekster genereret')
    if (r) { setC(r.content); setDirty(false); setFrameKey(k => k + 1) }
  }

  return (
    <div>
      <div className="page-head">
        <div>
          <div className="row"><h1>{data.businessName}</h1><Badge tone={siteTone[data.status]}>{siteLabels[data.status]}</Badge>{dirty && <Badge tone="amber">Ikke gemt</Badge>}</div>
          <p><a href={data.url} target="_blank" rel="noreferrer">{data.url}</a> · {data.views} visninger · <Link to={`/businesses/${data.businessId}`}>kundekort</Link></p>
        </div>
        <div className="row">
          <button className="btn" onClick={async () => { await copy(data.url); toast('Link kopieret') }}>🔗 Kopiér link</button>
          {data.status !== 'Live' && <button className="btn green" onClick={() => setStatus('Live')}>Gør online</button>}
          {data.status === 'Live' && <button className="btn" onClick={() => setStatus('Paused')}>Sæt på pause</button>}
          {data.status === 'Paused' && <button className="btn" onClick={() => setStatus('Draft')}>Tilbage til udkast</button>}
          <button className="btn primary" disabled={!dirty || busy === 'save'} onClick={save}>{busy === 'save' ? <Spinner /> : 'Gem'}</button>
        </div>
      </div>

      <div className="editor">
        <div className="stack">
          <div className="card">
            <h2>Tekster</h2>
            <div className="stack">
              <label className="f"><span>Virksomhedsnavn</span><input className="input" value={c.businessName} onChange={e => upd('businessName', e.target.value)} /></label>
              <label className="f"><span>Overskrift</span><input className="input" value={c.heroTitle} onChange={e => upd('heroTitle', e.target.value)} /></label>
              <label className="f"><span>Undertekst</span><textarea className="textarea" rows={2} value={c.heroSubtitle} onChange={e => upd('heroSubtitle', e.target.value)} /></label>
              <label className="f"><span>Knaptekst</span><input className="input" value={c.ctaLabel} onChange={e => upd('ctaLabel', e.target.value)} /></label>
              <label className="f"><span>Om os – titel</span><input className="input" value={c.aboutTitle} onChange={e => upd('aboutTitle', e.target.value)} /></label>
              <label className="f"><span>Om os – tekst (tom linje = nyt afsnit)</span><textarea className="textarea" rows={6} value={c.about} onChange={e => upd('about', e.target.value)} /></label>
              <label className="f"><span>SEO-beskrivelse</span><textarea className="textarea" rows={2} value={c.seoDescription} onChange={e => upd('seoDescription', e.target.value)} /></label>
            </div>
          </div>

          <div className="card">
            <h2>Salgsargumenter</h2>
            <StringList items={c.usps} onChange={v => upd('usps', v)} placeholder="Fx Personlig service" />
          </div>

          <div className="card">
            <div className="row between"><h2 style={{ margin: 0 }}>Ydelser</h2><input className="input" style={{ width: 200 }} value={c.servicesTitle} onChange={e => upd('servicesTitle', e.target.value)} /></div>
            <small>Tjek priserne med kunden – skabelonens priser er kun eksempler.</small>
            <div className="list-edit" style={{ marginTop: 10 }}>
              {c.services.map((s, i) => (
                <div className="item" key={i}>
                  <input className="input" placeholder="Navn" value={s.name} onChange={e => upd('services', c.services.map((x, j) => j === i ? { ...x, name: e.target.value } : x))} />
                  <input className="input" placeholder="Beskrivelse" value={s.description ?? ''} onChange={e => upd('services', c.services.map((x, j) => j === i ? { ...x, description: e.target.value || undefined } : x))} />
                  <input className="input" placeholder="Pris" value={s.price ?? ''} onChange={e => upd('services', c.services.map((x, j) => j === i ? { ...x, price: e.target.value || undefined } : x))} />
                  <button className="btn ghost sm" onClick={() => upd('services', c.services.filter((_, j) => j !== i))}>✕</button>
                </div>
              ))}
              <button className="btn sm" onClick={() => upd('services', [...c.services, { name: '' }])}>+ Tilføj ydelse</button>
            </div>
          </div>

          <div className="card">
            <h2>Kontakt & åbningstider</h2>
            <div className="form-grid">
              <label className="f"><span>Telefon</span><input className="input" value={c.phone ?? ''} onChange={e => upd('phone', e.target.value || undefined)} /></label>
              <label className="f"><span>E-mail</span><input className="input" value={c.email ?? ''} onChange={e => upd('email', e.target.value || undefined)} /></label>
              <label className="f"><span>Adresse</span><input className="input" value={c.street ?? ''} onChange={e => upd('street', e.target.value || undefined)} /></label>
              <div className="row" style={{ gap: 8 }}>
                <label className="f" style={{ width: 90 }}><span>Postnr.</span><input className="input" value={c.postalCode ?? ''} onChange={e => upd('postalCode', e.target.value || undefined)} /></label>
                <label className="f" style={{ flex: 1 }}><span>By</span><input className="input" value={c.city ?? ''} onChange={e => upd('city', e.target.value || undefined)} /></label>
              </div>
              <label className="f"><span>Facebook</span><input className="input" value={c.facebookUrl ?? ''} onChange={e => upd('facebookUrl', e.target.value || undefined)} /></label>
              <label className="f"><span>Instagram</span><input className="input" value={c.instagramUrl ?? ''} onChange={e => upd('instagramUrl', e.target.value || undefined)} /></label>
            </div>
            <h3 style={{ marginTop: 14 }}>Åbningstider</h3>
            <StringList items={c.openingHours} onChange={v => upd('openingHours', v)} placeholder="Mandag–fredag: 09:00–17:30" />
            <label className="check" style={{ marginTop: 10 }}><input type="checkbox" checked={c.showContactForm} onChange={e => upd('showContactForm', e.target.checked)} /> Vis kontaktformular</label>
          </div>

          <div className="card">
            <h2>Udseende</h2>
            <div className="form-grid">
              <label className="f"><span>Layout</span>
                <select className="select" value={c.layout} onChange={e => upd('layout', e.target.value)}>
                  <option value="classic">Klassisk (mørk top)</option><option value="bold">Kraftig (håndværk)</option><option value="minimal">Lys & elegant</option>
                </select>
              </label>
              <label className="f"><span>Ikon</span><input className="input" value={c.icon} onChange={e => upd('icon', e.target.value)} /></label>
              <label className="f"><span>Hovedfarve</span><div className="row"><input type="color" className="swatch" value={c.primaryColor} onChange={e => upd('primaryColor', e.target.value)} /><input className="input" style={{ flex: 1 }} value={c.primaryColor} onChange={e => upd('primaryColor', e.target.value)} /></div></label>
              <label className="f"><span>Accentfarve</span><div className="row"><input type="color" className="swatch" value={c.accentColor} onChange={e => upd('accentColor', e.target.value)} /><input className="input" style={{ flex: 1 }} value={c.accentColor} onChange={e => upd('accentColor', e.target.value)} /></div></label>
              <label className="f full"><span>Topbillede (URL – fx fra kundens Facebook)</span><input className="input" value={c.heroImageUrl ?? ''} onChange={e => upd('heroImageUrl', e.target.value || undefined)} placeholder="https://…" /></label>
            </div>
            <h3 style={{ marginTop: 14 }}>Galleri (billed-URL'er)</h3>
            <StringList items={c.gallery} onChange={v => upd('gallery', v)} placeholder="https://…/billede.jpg" />
          </div>

          <div className="card">
            <h2>Generér tekster igen</h2>
            <label className="f"><span>Ønske (bruges af AI)</span><input className="input" value={instruction} onChange={e => setInstruction(e.target.value)} placeholder="Fx: fremhæv at de er specialister i krøllet hår" /></label>
            <div className="row" style={{ marginTop: 10 }}>
              <button className="btn" disabled={busy === 'regen'} onClick={() => regenerate(false)}>Skabelon-tekster</button>
              <button className="btn accent" disabled={busy === 'regen' || !settings.data?.ai} onClick={() => regenerate(true)} title={settings.data?.ai ? '' : 'Tilføj Anthropic API-nøgle i appsettings'}>{busy === 'regen' ? <Spinner /> : '✨ AI-tekster'}</button>
            </div>
            <small>Farver, billeder og åbningstider bevares.</small>
          </div>

          <div className="card">
            <h2>Eget domæne</h2>
            <p className="muted" style={{ marginTop: 0 }}>Når kunden har købt et domæne: peg A-record (eller CNAME for www) på din server, skriv domænet her og gør siden online.</p>
            <div className="row">
              <input className="input" style={{ flex: 1 }} value={domain} onChange={e => setDomain(e.target.value)} placeholder="frisorcarl.dk" />
              <button className="btn" onClick={() => run('domain', () => api.put(`/api/sites/${id}`, { customDomain: domain }), 'Domæne gemt').then(reload)}>Gem</button>
            </div>
          </div>

          {data.submissions.length > 0 && (
            <div className="card">
              <h2>Beskeder fra formularen</h2>
              {data.submissions.map(s => (
                <div key={s.id} style={{ padding: '8px 0', borderBottom: '1px solid var(--line)' }}>
                  <strong>{s.name}</strong> <small>{dateTime(s.createdAt)}</small>
                  <div><small>{[s.phone, s.email].filter(Boolean).join(' · ')}</small></div>
                  <div style={{ whiteSpace: 'pre-wrap' }}>{s.message}</div>
                </div>
              ))}
            </div>
          )}

          <button className="btn danger" onClick={async () => { if (confirm('Slet siden? Linket holder op med at virke.')) { await api.del(`/api/sites/${id}`); nav('/sites') } }}>Slet side</button>
        </div>

        <div className={`preview ${mobile ? 'mobile' : ''}`}>
          <div className="bar">
            <button className={`btn sm ${!mobile ? 'primary' : ''}`} onClick={() => setMobile(false)}>Computer</button>
            <button className={`btn sm ${mobile ? 'primary' : ''}`} onClick={() => setMobile(true)}>Mobil</button>
            <small className="right">{dirty ? 'Gem for at opdatere forhåndsvisningen' : 'Forhåndsvisning'}</small>
            <button className="btn sm" onClick={() => setFrameKey(k => k + 1)}>↻</button>
          </div>
          <iframe key={frameKey} src={data.previewUrl} title="Forhåndsvisning" />
        </div>
      </div>
    </div>
  )
}

function StringList({ items, onChange, placeholder }: { items: string[]; onChange: (v: string[]) => void; placeholder: string }) {
  return (
    <div className="list-edit">
      {items.map((s, i) => (
        <div className="item simple" key={i}>
          <input className="input" value={s} placeholder={placeholder} onChange={e => onChange(items.map((x, j) => j === i ? e.target.value : x))} />
          <button className="btn ghost sm" onClick={() => onChange(items.filter((_, j) => j !== i))}>✕</button>
        </div>
      ))}
      <button className="btn sm" onClick={() => onChange([...items, ''])}>+ Tilføj</button>
    </div>
  )
}
