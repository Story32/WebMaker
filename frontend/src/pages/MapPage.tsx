import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import L from 'leaflet'
import 'leaflet.markercluster'
import 'leaflet/dist/leaflet.css'
import 'leaflet.markercluster/dist/MarkerCluster.css'
import { api, qs, type Category, type ImportJob, type MapPoint, type MapResult, type WebsiteStatus } from '../api'
import { Badge, Spinner, useAction, useLoad } from '../components/ui'
import { pipelineLabels, pipelineOrder, pipelineTone, scoreTone, telHref, websiteLabels, websiteTone } from '../format'

const DENMARK: L.LatLngTuple = [56.1, 10.9]
/** Fra dette zoomniveau står navnene ved siden af prikkerne. */
const LABEL_ZOOM = 13

const websiteFilters: { value: string; label: string }[] = [
  { value: '', label: 'Alle' },
  { value: 'None,SocialOnly,BrokenWebsite', label: 'Uden brugbar hjemmeside' },
  ...(['None', 'SocialOnly', 'BrokenWebsite', 'PossibleWebsite', 'Unknown', 'HasWebsite'] as WebsiteStatus[]).map(s => ({ value: s, label: websiteLabels[s] })),
]

type Tone = 'lead' | 'unknown' | 'maybe' | 'has' | 'won' | 'muted'
const legend: { tone: Tone; label: string }[] = [
  { tone: 'lead', label: 'Ingen brugbar hjemmeside' },
  { tone: 'unknown', label: 'Ikke tjekket endnu' },
  { tone: 'maybe', label: 'Muligvis hjemmeside' },
  { tone: 'has', label: 'Har hjemmeside' },
  { tone: 'won', label: 'Din kunde' },
  { tone: 'muted', label: 'Ring ikke / nej tak' },
]

function toneOf(p: MapPoint): Tone {
  if (p.pipelineStatus === 'Won') return 'won'
  if (p.adProtected || p.pipelineStatus === 'DoNotContact' || p.pipelineStatus === 'Lost') return 'muted'
  switch (p.websiteStatus) {
    case 'None': case 'SocialOnly': case 'BrokenWebsite': return 'lead'
    case 'PossibleWebsite': return 'maybe'
    case 'HasWebsite': return 'has'
    default: return 'unknown'
  }
}

const esc = (s: string) => s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!))

function markerFor(p: MapPoint, onSelect: (p: MapPoint) => void) {
  const approx = p.precision === 'Postnummer' ? ' approx' : ''
  const icon = L.divIcon({
    className: `pin pin-${toneOf(p)}${approx}`,
    html: `<span class="pin-dot"></span><span class="pin-label">${esc(p.name)}</span>`,
    iconSize: [14, 14],
    iconAnchor: [7, 7],
  })
  const m = L.marker([p.lat, p.lon], { icon, title: p.name, riseOnHover: true })
  m.on('click', () => onSelect(p))
  return m
}

export default function MapPage() {
  const [params, setParams] = useSearchParams()
  const nav = useNavigate()
  const { run, busy } = useAction()

  const f = {
    q: params.get('q') ?? '',
    category: params.get('category') ?? '',
    websiteStatus: params.get('websiteStatus') ?? '',
    pipeline: params.get('pipeline') ?? '',
    postal: params.get('postal') ?? '',
    hasPhone: params.get('hasPhone') === 'true',
    prospectsOnly: params.get('prospectsOnly') === 'true',
  }
  const filterKey = params.toString()
  const set = (patch: Record<string, string | boolean>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (v === '' || v === false) next.delete(k); else next.set(k, String(v))
    }
    next.delete('page')
    setParams(next, { replace: true })
  }

  const cats = useLoad(() => api.get<Category[]>('/api/categories'), [])
  const catByKey = useMemo(() => new Map((cats.data ?? []).map(c => [c.key, c])), [cats.data])
  const data = useLoad(() => api.get<MapResult>('/api/businesses/map' + qs(f)), [filterKey])
  const [selected, setSelected] = useState<MapPoint | null>(null)

  // Kører der en placeringssøgning? Så hentes kortet igen løbende, så nye prikker dukker op.
  const [geocoding, setGeocoding] = useState(false)
  useEffect(() => {
    let alive = true
    const check = () => api.get<ImportJob[]>('/api/imports')
      .then(jobs => { if (alive) setGeocoding(jobs.some(j => j.source === 'geocode' && (j.status === 'Queued' || j.status === 'Running'))) })
      .catch(() => {})
    check()
    const t = setInterval(check, 10_000)
    return () => { alive = false; clearInterval(t) }
  }, [])
  useEffect(() => {
    if (!geocoding) return
    const t = setInterval(() => data.reload(), 10_000)
    return () => clearInterval(t)
  }, [geocoding]) // eslint-disable-line react-hooks/exhaustive-deps

  // --- Leaflet ---
  const mapEl = useRef<HTMLDivElement>(null)
  const mapRef = useRef<L.Map | null>(null)
  const clusterRef = useRef<L.MarkerClusterGroup | null>(null)
  const fittedFor = useRef<string | null>(null)

  useEffect(() => {
    if (!mapEl.current || mapRef.current) return
    const map = L.map(mapEl.current, { zoomControl: true, preferCanvas: false }).setView(DENMARK, 7)
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>-bidragydere',
    }).addTo(map)
    const cluster = L.markerClusterGroup({
      maxClusterRadius: 45,
      disableClusteringAtZoom: 16,
      showCoverageOnHover: false,
      spiderfyOnMaxZoom: true,
      chunkedLoading: true,
      iconCreateFunction: c => {
        const n = c.getChildCount()
        const size = n < 10 ? 'sm' : n < 100 ? 'md' : 'lg'
        return L.divIcon({ html: `<span>${n}</span>`, className: `cluster cluster-${size}`, iconSize: L.point(36, 36) })
      },
    })
    map.addLayer(cluster)
    const syncLabels = () => mapEl.current?.classList.toggle('show-labels', map.getZoom() >= LABEL_ZOOM)
    map.on('zoomend', syncLabels)
    map.on('click', () => setSelected(null))
    syncLabels()
    mapRef.current = map
    clusterRef.current = cluster
    return () => { map.remove(); mapRef.current = null; clusterRef.current = null }
  }, [])

  useEffect(() => {
    const map = mapRef.current, cluster = clusterRef.current
    if (!map || !cluster || !data.data) return
    cluster.clearLayers()
    cluster.addLayers(data.data.points.map(p => markerFor(p, setSelected)))
    // Zoom kun ind på resultaterne, når filtrene ændres – ikke ved hver automatisk opdatering
    if (fittedFor.current !== filterKey && data.data.points.length > 0) {
      fittedFor.current = filterKey
      const bounds = L.latLngBounds(data.data.points.map(p => [p.lat, p.lon] as L.LatLngTuple))
      map.fitBounds(bounds, { padding: [40, 40], maxZoom: 15 })
    }
  }, [data.data, filterKey])

  // Opdatér det valgte kort, hvis data hentes igen
  useEffect(() => {
    if (selected && data.data) setSelected(data.data.points.find(p => p.id === selected.id) ?? null)
  }, [data.data]) // eslint-disable-line react-hooks/exhaustive-deps

  async function findPlacements() {
    const r = await run('geocode', () => api.post('/api/imports', { source: 'geocode', limit: 5000 }), 'Finder placeringer i baggrunden – prikkerne dukker op løbende')
    if (r !== undefined) setGeocoding(true)
  }

  async function quickSite(p: MapPoint) {
    const r = await run(`site-${p.id}`, () => api.post<{ id: number }>(`/api/businesses/${p.id}/sites`, {}))
    if (r) nav(`/businesses/${p.id}`)
  }

  const d = data.data
  const cat = selected ? catByKey.get(selected.category) : undefined

  return (
    <div className="map-page">
      <div className="page-head">
        <div>
          <h1>Kort</h1>
          <p>
            {d ? <>{d.located.toLocaleString('da-DK')} af {d.total.toLocaleString('da-DK')} virksomheder vist på kortet</> : ' '}
            {d?.truncated && <> · viser de {d.points.length.toLocaleString('da-DK')} bedste leads – filtrér for at se resten</>}
          </p>
        </div>
        <div className="row">
          <Link className="btn" to={`/businesses${params.toString() ? '?' + params.toString() : ''}`}>☰ Vis som liste</Link>
        </div>
      </div>

      <div className="card" style={{ marginBottom: 12 }}>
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
        </div>
        <div className="row" style={{ marginTop: 12, gap: 18 }}>
          <label className="check"><input type="checkbox" checked={f.prospectsOnly} onChange={e => set({ prospectsOnly: e.target.checked })} /> Kun relevante leads</label>
          <label className="check"><input type="checkbox" checked={f.hasPhone} onChange={e => set({ hasPhone: e.target.checked })} /> Har telefonnummer</label>
        </div>
      </div>

      {d && (d.pending > 0 || geocoding) && (
        <div className="alert blue map-alert">
          {geocoding
            ? <><Spinner /> Finder placeringer ud fra adresser … {d.pending.toLocaleString('da-DK')} tilbage (ca. 1 pr. sekund). Kortet opdateres af sig selv.</>
            : <>
                <span>{d.pending.toLocaleString('da-DK')} virksomheder har en adresse, men er ikke placeret på kortet endnu.</span>
                <button className="btn sm primary" disabled={busy === 'geocode'} onClick={findPlacements}>📍 Find placering</button>
              </>}
        </div>
      )}

      <div className="map-wrap">
        <div ref={mapEl} className="map" />
        {data.loading && !d && <div className="map-loading"><Spinner /></div>}
        {d && d.total === 0 && (
          <div className="map-empty card">Ingen virksomheder matcher. Hent data under <Link to="/imports">Hent data</Link>, eller ændr filtrene.</div>
        )}

        <div className="map-legend">
          {legend.map(l => <div key={l.tone}><span className={`pin pin-${l.tone} legend-dot`}><span className="pin-dot" /></span>{l.label}</div>)}
          <div><span className="pin pin-lead approx legend-dot"><span className="pin-dot" /></span>Ca. placering (postnr.)</div>
          {d && d.unplaceable > 0 && <small>{d.unplaceable} uden brugbar adresse vises ikke</small>}
        </div>

        {selected && (
          <div className="map-panel card">
            <button className="map-panel-close" onClick={() => setSelected(null)} aria-label="Luk">×</button>
            <div className="row" style={{ gap: 8, alignItems: 'center' }}>
              <span className={`score ${scoreTone(selected.leadScore)}`}>{selected.leadScore}</span>
              <h3 style={{ margin: 0 }}>{selected.name}</h3>
            </div>
            <p className="muted" style={{ margin: '6px 0 10px' }}>
              {cat ? `${cat.icon} ${cat.label}` : selected.category}
              {(selected.street || selected.city) && <><br />{[selected.street, [selected.postalCode, selected.city].filter(Boolean).join(' ')].filter(Boolean).join(', ')}</>}
              {selected.precision === 'Postnummer' && <><br /><small>📍 Placeret ca. – kun postnummeret blev fundet</small></>}
            </p>
            <div className="row" style={{ gap: 6, flexWrap: 'wrap', marginBottom: 10 }}>
              <Badge tone={websiteTone[selected.websiteStatus]}>{websiteLabels[selected.websiteStatus]}</Badge>
              <Badge tone={pipelineTone[selected.pipelineStatus]}>{pipelineLabels[selected.pipelineStatus]}</Badge>
              {selected.adProtected && <Badge tone="red">Reklamebeskyttet</Badge>}
              {selected.hasSite && <Badge tone="blue">Side lavet</Badge>}
            </div>
            {selected.phone && <p style={{ margin: '0 0 10px' }}>📞 <a href={telHref(selected.phone)}>{selected.phone}</a></p>}
            <div className="row" style={{ gap: 8 }}>
              <button className="btn primary sm" onClick={() => nav(`/businesses/${selected.id}`)}>Åbn kundekort</button>
              {!selected.hasSite && !selected.adProtected && (
                <button className="btn sm" disabled={busy === `site-${selected.id}`} onClick={() => quickSite(selected)}>
                  {busy === `site-${selected.id}` ? <Spinner /> : '✨ Lav side'}
                </button>
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  )
}
