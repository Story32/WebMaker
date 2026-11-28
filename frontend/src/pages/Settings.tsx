import { api, type SettingsStatus } from '../api'
import { Badge, Spinner, useLoad } from '../components/ui'
import { kr } from '../format'

export default function Settings() {
  const { data, loading } = useLoad(() => api.get<SettingsStatus>('/api/settings/status'), [])
  if (loading || !data) return <Spinner />
  const ok = (b: boolean) => <Badge tone={b ? 'green' : 'amber'}>{b ? 'Sat op' : 'Mangler'}</Badge>
  return (
    <div className="stack">
      <div className="page-head"><div><h1>Indstillinger</h1><p>Sættes i <code>backend/WebMaker.Api/appsettings.json</code> (eller som miljøvariabler, fx <code>WebMaker__AdminPassword</code>).</p></div></div>
      <div className="grid g2">
        <div className="card">
          <h2>Integrationer</h2>
          <dl className="kv">
            <dt>CVR System-til-system</dt><dd>{ok(data.cvrSystemToSystem)} <small>WebMaker:Cvr:Username/Password – søg adgang på datacvr.virk.dk</small></dd>
            <dt>AI-tekster</dt><dd>{ok(data.ai)} <small>WebMaker:Ai:AnthropicApiKey · model {data.aiModel}</small></dd>
            <dt>OpenStreetMap</dt><dd>{ok(true)} <small>Ingen nøgle nødvendig</small></dd>
            <dt>cvrapi.dk</dt><dd>{ok(true)} <small>Bruges til enkeltopslag (begrænset antal pr. dag)</small></dd>
          </dl>
        </div>
        <div className="card">
          <h2>Dig som sælger</h2>
          <dl className="kv">
            <dt>Navn</dt><dd>{data.seller.name}</dd>
            <dt>Firma</dt><dd>{data.seller.company}</dd>
            <dt>Telefon</dt><dd>{data.seller.phone || '–'}</dd>
            <dt>E-mail</dt><dd>{data.seller.email || '–'}</dd>
            <dt>Offentlig adresse</dt><dd>{data.publicBaseUrl} <small>(bruges i links til kunder)</small></dd>
          </dl>
        </div>
        <div className="card">
          <h2>Priser</h2>
          <dl className="kv">
            <dt>Standard opstart</dt><dd>{kr(data.pricing.defaultSetupPrice)}</dd>
            <dt>Standard pr. md.</dt><dd>{kr(data.pricing.defaultMonthlyPrice)}</dd>
            <dt>Min. / maks. opstart</dt><dd>{kr(data.pricing.minSetupPrice)} / {kr(data.pricing.maxSetupPrice)}</dd>
          </dl>
        </div>
        <div className="card">
          <h2>Regler for kontakt</h2>
          <ul style={{ margin: 0, paddingLeft: 18 }}>
            <li>Uopfordrede e-mails og sms'er med markedsføring kræver forudgående samtykke – også til virksomheder (markedsføringslovens § 10). Ring først, og send linket når ejeren har sagt ja.</li>
            <li>Reklamebeskyttede virksomheder i CVR må ikke kontaktes med markedsføring. De markeres automatisk “Ring ikke”.</li>
            <li>Respektér et nej – brug “Ring ikke igen”, så de ikke dukker op igen.</li>
          </ul>
        </div>
      </div>
    </div>
  )
}
