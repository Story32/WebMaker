import type { ActivityType, DealStatus, PipelineStatus, SiteStatus, WebsiteStatus } from './api'

export const websiteLabels: Record<WebsiteStatus, string> = {
  NotChecked: 'Ikke tjekket',
  NoWebsiteFound: 'Ingen hjemmeside fundet',
  SocialOnly: 'Kun sociale medier/platforme',
  BrokenWebsite: 'Hjemmeside virker ikke',
  Uncertain: 'Usikker – tjek selv',
  CheckFailed: 'Tjek fejlede',
  WebsiteFound: 'Har hjemmeside',
}
export const websiteTone: Record<WebsiteStatus, string> = {
  NotChecked: 'gray', NoWebsiteFound: 'green', SocialOnly: 'green', BrokenWebsite: 'green', Uncertain: 'amber', CheckFailed: 'gray', WebsiteFound: 'red',
}
/** Forklaring af hver status (vises som tooltip og i dokumentationen). */
export const websiteHelp: Record<WebsiteStatus, string> = {
  NotChecked: 'Hjemmesidetjekket er ikke kørt endnu.',
  NoWebsiteFound: 'Kendt hjemmeside, e-mail-domæne, gættede domæner og websøgning er gennemgået uden fund.',
  SocialOnly: 'Kun profiler på sociale medier eller platforme (booking, portal) – ingen egen hjemmeside fundet.',
  BrokenWebsite: 'Virksomhedens kendte hjemmeside er parkeret, svarer ikke eller domænet findes ikke.',
  Uncertain: 'Et muligt website uden entydigt match – eller websøgning er ikke udført. Tjek selv før du ringer.',
  CheckFailed: 'Netværks-, DNS- eller søgefejl forhindrede en konklusion. Kør tjekket igen.',
  WebsiteFound: 'En hjemmeside er verificeret som virksomhedens (fx CVR, telefon, adresse eller placering passer).',
}
/** Rækkefølge i filtre og oversigter: de bedste leads først. */
export const websiteOrder: WebsiteStatus[] = ['NoWebsiteFound', 'SocialOnly', 'BrokenWebsite', 'Uncertain', 'CheckFailed', 'NotChecked', 'WebsiteFound']
/** Verificerede leads: ingen brugbar hjemmeside. */
export const LEAD_STATUSES = 'NoWebsiteFound,SocialOnly,BrokenWebsite'
export const websiteFilterOptions: { value: string; label: string }[] = [
  { value: '', label: 'Alle' },
  { value: LEAD_STATUSES, label: 'Uden brugbar hjemmeside (verificeret)' },
  ...websiteOrder.map(s => ({ value: s, label: websiteLabels[s] })),
]
export const webSearchLabels: Record<string, string> = {
  Done: 'Udført', NotConfigured: 'Ikke udført – BRAVE_SEARCH_API_KEY mangler', BudgetExhausted: 'Ikke udført – søgebudget brugt',
  Failed: 'Fejlede', NotNeeded: 'Ikke nødvendig (fundet uden søgning)',
}

export const pipelineLabels: Record<PipelineStatus, string> = {
  New: 'Ny',
  NoAnswer: 'Intet svar',
  CallBack: 'Ring tilbage',
  Interested: 'Interesseret',
  Offered: 'Tilbud givet',
  Won: 'Kunde',
  Lost: 'Nej tak',
  DoNotContact: 'Ring ikke',
}
export const pipelineTone: Record<PipelineStatus, string> = {
  New: 'gray', NoAnswer: 'amber', CallBack: 'blue', Interested: 'purple', Offered: 'blue', Won: 'green', Lost: 'red', DoNotContact: 'red',
}
export const pipelineOrder: PipelineStatus[] = ['New', 'NoAnswer', 'CallBack', 'Interested', 'Offered', 'Won', 'Lost', 'DoNotContact']

export const siteLabels: Record<SiteStatus, string> = { Draft: 'Udkast', Live: 'Online', Paused: 'Pause' }
export const siteTone: Record<SiteStatus, string> = { Draft: 'amber', Live: 'green', Paused: 'gray' }

export const dealLabels: Record<DealStatus, string> = { Offered: 'Tilbud', Accepted: 'Accepteret', Active: 'Aktiv kunde', Cancelled: 'Opsagt' }
export const dealTone: Record<DealStatus, string> = { Offered: 'blue', Accepted: 'purple', Active: 'green', Cancelled: 'red' }

export const activityIcons: Record<ActivityType, string> = {
  Note: '📝', Call: '📞', Sms: '💬', Email: '✉️', StatusChange: '🔀', SiteGenerated: '✨', SiteViewed: '👀', DealChange: '💰', Enrichment: '🔎',
}

const nf = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
export const kr = (v?: number | null) => (v === undefined || v === null ? '–' : `${nf.format(v)} kr.`)
export const num = (v?: number | null) => (v === undefined || v === null ? '–' : nf.format(v))
export const mio = (v?: number | null) => {
  if (v === undefined || v === null) return '–'
  if (Math.abs(v) >= 1_000_000) return `${(v / 1_000_000).toLocaleString('da-DK', { maximumFractionDigits: 1 })} mio.`
  if (Math.abs(v) >= 1_000) return `${nf.format(Math.round(v / 1000))} t.kr.`
  return `${nf.format(v)} kr.`
}

export function date(s?: string | null) {
  if (!s) return '–'
  return new Date(s).toLocaleDateString('da-DK', { day: 'numeric', month: 'short', year: 'numeric' })
}
export function dateTime(s?: string | null) {
  if (!s) return '–'
  return new Date(s).toLocaleString('da-DK', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })
}
export function ago(s?: string | null) {
  if (!s) return '–'
  const diff = (Date.now() - new Date(s).getTime()) / 1000
  if (diff < 60) return 'lige nu'
  if (diff < 3600) return `${Math.floor(diff / 60)} min. siden`
  if (diff < 86400) return `${Math.floor(diff / 3600)} t. siden`
  if (diff < 86400 * 7) return `${Math.floor(diff / 86400)} d. siden`
  return date(s)
}

export function telHref(phone?: string) {
  if (!phone) return undefined
  const d = phone.replace(/\D/g, '')
  return `tel:+45${d.slice(-8)}`
}
export function smsHref(phone: string | undefined, body: string) {
  const d = phone ? '+45' + phone.replace(/\D/g, '').slice(-8) : ''
  // iOS bruger "&body=", Android "?body=" – "?&body=" virker begge steder
  return `sms:${d}?&body=${encodeURIComponent(body)}`
}

export function scoreTone(score: number) {
  if (score >= 75) return 'green'
  if (score >= 50) return 'amber'
  return 'gray'
}

export async function copy(text: string) {
  try {
    await navigator.clipboard.writeText(text)
    return true
  } catch {
    const ta = document.createElement('textarea')
    ta.value = text
    document.body.appendChild(ta)
    ta.select()
    const ok = document.execCommand('copy')
    ta.remove()
    return ok
  }
}
