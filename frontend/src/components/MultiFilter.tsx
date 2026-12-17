import { useEffect, useMemo, useRef, useState } from 'react'
import type { FacetItem } from '../api'

interface Props {
  label: string
  options: FacetItem[]
  include: string[]
  exclude: string[]
  onChange: (include: string[], exclude: string[]) => void
  searchable?: boolean
  showRegion?: boolean
  /** Hvor mange muligheder der vises før man skal søge */
  limit?: number
}

/**
 * Filter hvor hver mulighed kan tilvælges (✓ vis kun) eller fravælges (✕ skjul).
 * Viser antal virksomheder pr. mulighed givet de øvrige filtre.
 */
export function MultiFilter({ label, options, include, exclude, onChange, searchable, showRegion, limit = 200 }: Props) {
  const [open, setOpen] = useState(false)
  const [search, setSearch] = useState('')
  const ref = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const onDoc = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false) }
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', onDoc)
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('mousedown', onDoc); document.removeEventListener('keydown', onKey) }
  }, [open])

  const visible = useMemo(() => {
    const s = search.trim().toLowerCase()
    const selected = new Set([...include, ...exclude])
    // Valgte øverst, så de altid kan ses
    const list = [...options].sort((a, b) => Number(selected.has(b.value)) - Number(selected.has(a.value)))
    const filtered = s ? list.filter(o => o.label.toLowerCase().includes(s) || (o.region ?? '').toLowerCase().includes(s)) : list
    // Valgte muligheder der ikke længere har resultater skal stadig kunne fjernes
    for (const v of [...include, ...exclude]) if (!filtered.some(o => o.value === v) && (!s || v.toLowerCase().includes(s))) filtered.unshift({ value: v, label: v, count: 0 })
    return filtered.slice(0, limit)
  }, [options, search, include, exclude, limit])

  const toggle = (value: string, mode: 'in' | 'out') => {
    const inc = include.filter(v => v !== value)
    const exc = exclude.filter(v => v !== value)
    if (mode === 'in' && !include.includes(value)) inc.push(value)
    if (mode === 'out' && !exclude.includes(value)) exc.push(value)
    onChange(inc, exc)
  }

  const summary = include.length === 0 && exclude.length === 0
    ? 'Alle'
    : [include.length && `${include.length} valgt`, exclude.length && `${exclude.length} fravalgt`].filter(Boolean).join(' · ')

  return (
    <div className="mf" ref={ref}>
      <label className="f"><span>{label}</span>
        <button type="button" className={`select mf-btn ${include.length || exclude.length ? 'active' : ''}`} onClick={() => setOpen(o => !o)}>
          {summary}
        </button>
      </label>
      {open && (
        <div className="mf-pop">
          {searchable && <input className="input" autoFocus placeholder="Søg …" value={search} onChange={e => setSearch(e.target.value)} />}
          <div className="mf-head"><small>✓ = vis kun · ✕ = skjul</small>
            {(include.length > 0 || exclude.length > 0) && <button type="button" className="btn ghost sm" onClick={() => onChange([], [])}>Ryd</button>}
          </div>
          <div className="mf-list">
            {visible.length === 0 && <small className="muted" style={{ padding: 8 }}>Ingen muligheder</small>}
            {visible.map(o => {
              const isIn = include.includes(o.value)
              const isOut = exclude.includes(o.value)
              return (
                <div key={o.value} className={`mf-row ${isIn ? 'in' : ''} ${isOut ? 'out' : ''}`}>
                  <span className="mf-label" onClick={() => toggle(o.value, isIn ? 'out' : isOut ? 'out' : 'in')}>
                    {o.label}{showRegion && o.region && <small> · {o.region}</small>}
                  </span>
                  <span className="mf-count">{o.count.toLocaleString('da-DK')}</span>
                  <button type="button" title="Vis kun" className={`mf-t ${isIn ? 'on-in' : ''}`} onClick={() => toggle(o.value, 'in')}>✓</button>
                  <button type="button" title="Skjul" className={`mf-t ${isOut ? 'on-out' : ''}`} onClick={() => toggle(o.value, 'out')}>✕</button>
                </div>
              )
            })}
          </div>
          {options.length > limit && !search && <small className="muted">Viser {limit} af {options.length} – søg for at finde flere</small>}
        </div>
      )}
    </div>
  )
}

/** Chips der viser aktive til-/fravalg, så man kan fjerne dem med ét klik. */
export function FilterChips({ groups, onClearAll }: { onClearAll: () => void; groups: { label: string; include: string[]; exclude: string[]; labels?: Record<string, string>; onChange: (i: string[], e: string[]) => void }[] }) {
  const chips = groups.flatMap(g => [
    ...g.include.map(v => ({ g, v, mode: 'in' as const })),
    ...g.exclude.map(v => ({ g, v, mode: 'out' as const })),
  ])
  if (chips.length === 0) return null
  return (
    <div className="chips">
      {chips.map(({ g, v, mode }) => (
        <span key={`${g.label}-${mode}-${v}`} className={`chip ${mode}`}>
          <small>{g.label}:</small> {mode === 'out' ? 'uden ' : ''}{g.labels?.[v] ?? v}
          <button type="button" onClick={() => g.onChange(g.include.filter(x => x !== v), g.exclude.filter(x => x !== v))}>×</button>
        </span>
      ))}
      <button type="button" className="btn ghost sm" onClick={onClearAll}>Ryd alle</button>
    </div>
  )
}
