import { lazy, Suspense, useEffect, useState } from 'react'
import { NavLink, Route, Routes, useNavigate } from 'react-router-dom'
import { api, setUnauthorizedHandler } from './api'
import { CommandBar } from './components/CommandBar'
import { Spinner } from './components/ui'
import Dashboard from './pages/Dashboard'
import Businesses from './pages/Businesses'
// Kortet (Leaflet) hentes først, når siden åbnes, så resten af appen loader hurtigt
const MapPage = lazy(() => import('./pages/MapPage'))
import BusinessDetailPage from './pages/BusinessDetail'
import Pipeline from './pages/Pipeline'
import Sites from './pages/Sites'
import SiteEditor from './pages/SiteEditor'
import Deals from './pages/Deals'
import Imports from './pages/Imports'
import Messages from './pages/Messages'
import Settings from './pages/Settings'
import Login from './pages/Login'

export default function App() {
  const [auth, setAuth] = useState<'checking' | 'in' | 'out'>('checking')
  const [unread, setUnread] = useState(0)
  const nav = useNavigate()

  useEffect(() => {
    setUnauthorizedHandler(() => setAuth('out'))
    api.get('/api/auth/me').then(() => setAuth('in')).catch(() => setAuth('out'))
  }, [])

  useEffect(() => {
    if (auth !== 'in') return
    const load = () => api.get<{ unread: number }>('/api/dashboard').then(d => setUnread(d.unread)).catch(() => {})
    load()
    const t = setInterval(load, 60_000)
    return () => clearInterval(t)
  }, [auth])

  if (auth === 'checking') return <div className="login"><Spinner /></div>
  if (auth === 'out') return <Login onLogin={() => { setAuth('in'); nav('/') }} />

  return (
    <div className="app">
      <aside className="sidebar">
        <div className="logo"><span>W</span>WebMaker</div>
        <NavLink to="/" end>📊 Overblik</NavLink>
        <NavLink to="/businesses">🔎 Find kunder</NavLink>
        <NavLink to="/map">🗺️ Kort</NavLink>
        <NavLink to="/pipeline">📞 Salgspipeline</NavLink>
        <NavLink to="/sites">🌐 Hjemmesider</NavLink>
        <NavLink to="/deals">💰 Aftaler</NavLink>
        <NavLink to="/messages">✉️ Beskeder {unread > 0 && <span className="count">{unread}</span>}</NavLink>
        <NavLink to="/imports">⬇️ Hent data</NavLink>
        <div className="bottom">
          <NavLink to="/settings">⚙️ Indstillinger</NavLink>
          <a href="#" onClick={async e => { e.preventDefault(); await api.post('/api/auth/logout'); setAuth('out') }}>↩ Log ud</a>
        </div>
      </aside>
      <div className="main">
        <div className="topbar"><CommandBar /></div>
        <div className="content">
          <Routes>
            <Route path="/" element={<Dashboard />} />
            <Route path="/businesses" element={<Businesses />} />
            <Route path="/businesses/:id" element={<BusinessDetailPage />} />
            <Route path="/map" element={<Suspense fallback={<Spinner />}><MapPage /></Suspense>} />
            <Route path="/pipeline" element={<Pipeline />} />
            <Route path="/sites" element={<Sites />} />
            <Route path="/sites/:id" element={<SiteEditor />} />
            <Route path="/deals" element={<Deals />} />
            <Route path="/messages" element={<Messages />} />
            <Route path="/imports" element={<Imports />} />
            <Route path="/settings" element={<Settings />} />
            <Route path="*" element={<div className="empty">Siden findes ikke</div>} />
          </Routes>
        </div>
      </div>
    </div>
  )
}
