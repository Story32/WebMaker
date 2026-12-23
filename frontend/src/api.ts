export type WebsiteStatus = 'NotChecked' | 'WebsiteFound' | 'NoWebsiteFound' | 'SocialOnly' | 'Uncertain' | 'CheckFailed' | 'BrokenWebsite'
export type PipelineStatus = 'New' | 'NoAnswer' | 'CallBack' | 'Interested' | 'Offered' | 'Won' | 'Lost' | 'DoNotContact'
export type SiteStatus = 'Draft' | 'Live' | 'Paused'
export type DealStatus = 'Offered' | 'Accepted' | 'Active' | 'Cancelled'
export type ActivityType = 'Note' | 'Call' | 'Sms' | 'Email' | 'StatusChange' | 'SiteGenerated' | 'SiteViewed' | 'DealChange' | 'Enrichment'

export interface BusinessListItem {
  id: number; name: string; category: string; industryText?: string; city?: string; postalCode?: string; region?: string; phone?: string
  websiteStatus: WebsiteStatus; pipelineStatus: PipelineStatus; leadScore: number; suggestedSetupPrice?: number
  suggestedMonthlyPrice?: number; employees?: number; grossProfit?: number; adProtected: boolean; nextFollowUp?: string
  lastContactedAt?: string; hasSite: boolean; cvr?: string; websiteCheckNote?: string; websiteMatchScore?: number; excludedReason?: string
}
export interface FacetItem { value: string; label: string; count: number; region?: string | null }
export interface Facets { regions: FacetItem[]; cities: FacetItem[]; categories: FacetItem[] }
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }

export interface MapPoint {
  id: number; name: string; lat: number; lon: number; category: string; websiteStatus: WebsiteStatus; pipelineStatus: PipelineStatus
  leadScore: number; phone?: string; street?: string; postalCode?: string; city?: string; adProtected: boolean; hasSite: boolean
  /** "Kilde" | "Adresse" | "Vej" | "Postnummer" */
  precision?: string
}
/** pending = har adresse men er ikke slået op endnu; unplaceable = mangler adresse eller kunne ikke findes. */
export interface MapResult { points: MapPoint[]; total: number; located: number; pending: number; unplaceable: number; truncated: boolean }

export interface Business {
  id: number; name: string; cvr?: string; pNumber?: string; companyForm?: string; startDate?: string; isActive: boolean
  industryCode?: string; industryText?: string; category: string; street?: string; postalCode?: string; city?: string
  municipality?: string; region?: string; latitude?: number; longitude?: number; phone?: string; email?: string; website?: string
  facebookUrl?: string; instagramUrl?: string; openingHours?: string; adProtected: boolean; websiteStatus: WebsiteStatus
  websiteCheckNote?: string; websiteCheckedAt?: string; employees?: number; employeesInterval?: string; grossProfit?: number
  revenue?: number; netProfit?: number; equity?: number; financialYear?: number; financialsCheckedAt?: string; leadScore: number
  suggestedSetupPrice?: number; suggestedMonthlyPrice?: number; pipelineStatus: PipelineStatus; nextFollowUp?: string
  lastContactedAt?: string; contactPerson?: string; consentToEmail: boolean; source: string; createdAt: string; updatedAt: string
  geocodeNote?: string; websiteMatchScore?: number; excludedReason?: string; manualInclude: boolean
}

/** Dokumentation for ét hjemmesidetjek. */
export interface WebsiteEvidence {
  sources: string[]; webSearch: string; webSearchNote?: string
  domains: { domain: string; origin: string; dns: string; detail?: string }[]
  searches: { query: string; status: string; results: number; evaluated: number; cached: boolean; error?: string }[]
  candidates: { url: string; finalUrl?: string; origin: string; kind: string; http: string; redirects: string[]; parked?: string; score: number; verdict: string; signals: string[]; conflict?: string }[]
  cvr?: { accepted: boolean; cvr?: string; name?: string; industryCode?: string; industryText?: string; companyForm?: string; similarity: number; reason: string }
  socialProfiles: string[]; notes: string[]
}
export interface WebsiteCheckRun {
  id: number; checkedAt: string; status: WebsiteStatus; url?: string; matchScore?: number; reason: string; webSearch: string; durationMs: number
  evidence?: WebsiteEvidence
}
export interface PriceEstimate {
  setupLow: number; setupRecommended: number; setupHigh: number; monthly: number; leadScore: number; sizeLabel: string
  summary: string; factors: { label: string; effect: string }[]; scoreReasons: string[]; warnings: string[]
}
export interface OutreachTemplate { key: string; title: string; channel: string; text: string; note?: string }
export interface SiteRef { id: number; slug: string; status: SiteStatus; views: number; lastViewedAt?: string; createdAt: string; customDomain?: string; url: string }
export interface DealRef { id: number; setupPrice: number; monthlyPrice: number; status: DealStatus; createdAt: string; acceptedAt?: string; cancelledAt?: string; notes?: string; siteId?: number }
export interface FinancialRow { year: number; periodStart?: string; periodEnd?: string; revenue?: number; grossProfit?: number; netProfit?: number; equity?: number; employees?: number; sourceUrl?: string }
export interface ActivityRow { id: number; type: ActivityType; text: string; createdAt: string }
export interface BusinessDetail {
  business: Business; category: { key: string; label: string; icon: string }; estimate: PriceEstimate
  sites: SiteRef[]; deals: DealRef[]; financials: FinancialRow[]; activities: ActivityRow[]; outreach: OutreachTemplate[]
  websiteChecks: WebsiteCheckRun[]
}

export interface SiteServiceItem { name: string; description?: string; price?: string }
export interface SiteContent {
  businessName: string; icon: string; layout: string; primaryColor: string; accentColor: string; heroTitle: string
  heroSubtitle: string; heroImageUrl?: string; ctaLabel: string; aboutTitle: string; about: string; usps: string[]
  servicesTitle: string; services: SiteServiceItem[]; gallery: string[]; phone?: string; email?: string; street?: string
  postalCode?: string; city?: string; latitude?: number; longitude?: number; openingHours: string[]; facebookUrl?: string
  instagramUrl?: string; cvr?: string; showContactForm: boolean; seoDescription: string
}
export interface Submission { id: number; name: string; email?: string; phone?: string; message: string; handled: boolean; createdAt: string; siteId?: number; siteSlug?: string; businessId?: number; businessName?: string }
export interface SiteDetail {
  id: number; slug: string; status: SiteStatus; views: number; lastViewedAt?: string; createdAt: string; updatedAt: string
  publishedAt?: string; customDomain?: string; template: string; businessId: number; businessName: string; url: string
  previewUrl: string; content: SiteContent; submissions: Submission[]
}
export interface SiteListItem {
  id: number; slug: string; status: SiteStatus; views: number; lastViewedAt?: string; createdAt: string; updatedAt: string
  customDomain?: string; businessId: number; businessName: string; businessCity?: string; pipelineStatus: PipelineStatus
  url: string; unreadMessages: number
}
export interface DealListItem extends DealRef { businessId: number; businessName: string }
export interface ImportJob { id: number; source: string; query: string; status: string; found: number; created: number; updated: number; withoutWebsite: number; excluded: number; error?: string; createdAt: string; finishedAt?: string
  /** Kun for kørende job: hvad det laver lige nu. */
  progress?: { phase: string; done: number; total: number; startedAt: string } | null }
export interface Category { key: string; label: string; icon: string; cvrPrefixes: string[]; primaryColor: string; accentColor: string }
export interface Dashboard {
  total: number; excluded: number; prospects: number
  verification: { webSearchConfigured: boolean; webSearchUsedThisMonth: number; webSearchMonthlyBudget: number; cvrLookupsToday: number; cvrDailyBudget: number }
  byWebsite: { status: WebsiteStatus; count: number }[]; byPipeline: { status: PipelineStatus; count: number }[]
  followUps: { id: number; name: string; phone?: string; city?: string; nextFollowUp: string; pipelineStatus: PipelineStatus }[]
  sites: number; liveSites: number; viewedToday: { id: number; slug: string; businessId: number; businessName: string; lastViewedAt: string; views: number }[]
  callsThisWeek: number; recent: { id: number; type: ActivityType; text: string; createdAt: string; businessId: number; businessName: string }[]
  unread: number; mrr: number; customers: number; setupRevenueThisMonth: number; setupRevenueTotal: number
}
export interface CommandCandidate { id: number; name: string; city?: string; phone?: string; category: string; websiteStatus: string; score: number }
export interface CommandResult {
  ok: boolean; message: string; businessId?: number; businessName?: string; phone?: string; siteId?: number; url?: string
  siteCreated: boolean; businessCreated: boolean; adProtected: boolean; candidates: CommandCandidate[]
}
export interface SettingsStatus {
  publicBaseUrl: string; seller: { name: string; company: string; phone: string; email: string }
  cvrSystemToSystem: boolean; ai: boolean; aiModel: string
  pricing: { defaultSetupPrice: number; defaultMonthlyPrice: number; minSetupPrice: number; maxSetupPrice: number }
}

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message) }
}

let onUnauthorized: (() => void) | null = null
export const setUnauthorizedHandler = (fn: () => void) => { onUnauthorized = fn }

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const init: RequestInit = { method, credentials: 'same-origin', headers: {} }
  if (body instanceof FormData) init.body = body
  else if (body !== undefined) {
    init.body = JSON.stringify(body)
    ;(init.headers as Record<string, string>)['Content-Type'] = 'application/json'
  }
  const res = await fetch(url, init)
  if (res.status === 401 && !url.startsWith('/api/auth')) {
    onUnauthorized?.()
    throw new ApiError(401, 'Ikke logget ind')
  }
  if (!res.ok) {
    let msg = `Fejl ${res.status}`
    try {
      const j = await res.json()
      msg = j.error ?? j.detail ?? j.title ?? msg
    } catch { /* ignore */ }
    throw new ApiError(res.status, msg)
  }
  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(url: string) => request<T>('GET', url),
  post: <T>(url: string, body?: unknown) => request<T>('POST', url, body ?? {}),
  put: <T>(url: string, body?: unknown) => request<T>('PUT', url, body ?? {}),
  del: <T>(url: string) => request<T>('DELETE', url),
}

export function qs(params: Record<string, string | number | boolean | undefined | null>) {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '' && v !== false) p.set(k, String(v))
  const s = p.toString()
  return s ? `?${s}` : ''
}
