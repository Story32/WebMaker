import { useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, type CommandResult } from '../api'
import { copy, smsHref, telHref, websiteLabels } from '../format'
import type { WebsiteStatus } from '../api'
import { Badge, Spinner, useToast } from './ui'

/**
 * "lav website til frisør carl" – finder virksomheden, bygger siden og giver dig linket med det samme,
 * så du kan sende det mens du har ejeren i røret.
 */
export function CommandBar() {
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<CommandResult | null>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const toast = useToast()
  const nav = useNavigate()

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        inputRef.current?.focus()
        inputRef.current?.select()
      }
      if (e.key === 'Escape') setResult(null)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  async function run(businessId?: number) {
    if (!text.trim() && !businessId) return
    setBusy(true)
    try {
      const r = await api.post<CommandResult>('/api/command', { text, businessId })
      setResult(r)
      if (r.ok && r.url) {
        await copy(r.url)
        toast('Link kopieret – klar til at sende')
      }
    } catch (e) {
      toast((e as Error).message, true)
    } finally {
      setBusy(false)
    }
  }

  const smsText = (r: CommandResult) =>
    `Hej! Her er udkastet til jeres nye hjemmeside: ${r.url}\nSkriv eller ring, hvis du vil have noget ændret.`

  return (
    <div>
      <form className="cmd" onSubmit={e => { e.preventDefault(); run() }}>
        <div className="field">
          <input
            ref={inputRef}
            value={text}
            onChange={e => setText(e.target.value)}
            placeholder='Lav website til frisør carl …   (fx "lav website til pizzeria roma i odense")'
            aria-label="Kommando"
          />
          <kbd>Ctrl K</kbd>
        </div>
        <button className="btn primary lg" disabled={busy || !text.trim()}>{busy ? <Spinner /> : 'Lav side'}</button>
      </form>

      {result && (
        <div className="cmd-result">
          <div className="row between">
            <strong>{result.message}</strong>
            <button className="btn ghost sm" onClick={() => setResult(null)}>Luk ✕</button>
          </div>

          {result.adProtected && (
            <div className="alert red" style={{ marginTop: 10 }}>
              Reklamebeskyttet i CVR – må ikke kontaktes med uopfordret markedsføring.
            </div>
          )}

          {result.ok && result.url && (
            <div className="link">
              <span className="url">{result.url}</span>
              <button className="btn sm" onClick={async () => { await copy(result.url!); toast('Kopieret') }}>Kopiér</button>
              <a className="btn sm" href={result.url} target="_blank" rel="noreferrer">Åbn</a>
              <a className="btn sm accent" href={smsHref(result.phone, smsText(result))}>💬 SMS</a>
              {result.phone && <a className="btn sm green" href={telHref(result.phone)}>📞 {result.phone}</a>}
              {result.siteId && <button className="btn sm" onClick={() => { nav(`/sites/${result.siteId}`); setResult(null) }}>Redigér side</button>}
              {result.businessId && <button className="btn sm" onClick={() => { nav(`/businesses/${result.businessId}`); setResult(null) }}>Kundekort</button>}
            </div>
          )}

          {result.candidates.length > 0 && (
            <div style={{ marginTop: 8 }}>
              {result.candidates.map(c => (
                <div key={c.id} className="cand" onClick={() => run(c.id)}>
                  <div>
                    <strong>{c.name}</strong> <span className="muted">{c.city}</span>
                    {c.phone && <span className="muted"> · {c.phone}</span>}
                  </div>
                  <div className="row">
                    <Badge>{websiteLabels[c.websiteStatus as WebsiteStatus] ?? c.websiteStatus}</Badge>
                    <button className="btn sm primary">Lav side</button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
