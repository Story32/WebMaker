import { useState } from 'react'
import { api } from '../api'

export default function Login({ onLogin }: { onLogin: () => void }) {
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: React.FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await api.post('/api/auth/login', { password })
      onLogin()
    } catch {
      setError('Forkert adgangskode')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="login">
      <form onSubmit={submit}>
        <h1>WebMaker</h1>
        <p className="muted" style={{ margin: 0 }}>Find virksomheder uden hjemmeside, byg siden og sælg den.</p>
        <label className="f"><span>Adgangskode</span>
          <input className="input" type="password" autoFocus value={password} onChange={e => setPassword(e.target.value)} />
        </label>
        {error && <div className="alert red">{error}</div>}
        <button className="btn primary lg" disabled={busy || !password}>Log ind</button>
      </form>
    </div>
  )
}
