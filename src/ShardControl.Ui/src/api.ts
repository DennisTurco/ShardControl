// Tipi e chiamate alle API locali del servizio Shard Control.
// I tipi rispecchiano ShardControl.Contracts (enum serializzati in camelCase).
// Il token locale lo aggiunge chi ospita l'interfaccia (app nella barra o proxy di Vite), mai il codice qui.

export type CheckStatus = 'ok' | 'warning' | 'critical' | 'info' | 'unavailable'
export type FixKind = 'service' | 'openUri'
export type Tier = 'base' | 'pro' | 'vip'
export type PlanSource = 'none' | 'assistanceContract' | 'subscription'
export type ScanType = 'quick' | 'full'

export interface FixOption { id: string; label: string; kind: FixKind; uri: string | null }
export interface CheckResult { id: string; title: string; status: CheckStatus; detail: string; penalty: number; fix: FixOption | null }
export interface CheckupReport { createdAt: string; machineName: string; osDescription: string; score: number; checks: CheckResult[]; isSampleData: boolean }
export interface ScorePoint { createdAt: string; score: number }
export interface FixResult { fixId: string; success: boolean; message: string; openUri: string | null }
export interface FixAllResult { scoreBefore: number; scoreAfter: number; fixes: FixResult[]; report: CheckupReport }
export interface ScanState { running: boolean; type: ScanType | null; startedAt: string | null; finishedAt: string | null; threatsFound: number | null; message: string | null }
export interface AppStatus {
  tier: Tier; planSource: PlanSource; customerName: string | null; planUntil: string | null
  lastCheckup: CheckupReport | null; scan: ScanState; cloudConfigured: boolean; lastSync: string | null; appVersion: string
}

// ── area cliente (stessi dati del portale di GestioPro: enum numerici come nel suo frontend) ──
export interface PortalUser { id: string; userRole: number; username: string; email: string; name: string; surname: string; isDisabled: boolean; emailNotificationsEnabled: boolean }
export interface AreaStatus { configured: boolean; user: PortalUser | null }
export interface PortalContract { title: string; number: string; endDate: string; status: 'Attivo' | 'In scadenza' | 'Scaduto' }
export interface PortalProduct { id: number; name: string; description: string | null; itemType: 1 | 2 }
export interface PortalTicket { id: number; summary: string; ticketStatus: 1 | 2 | 3 | 4; ticketUrgency?: number | null; creationDate?: string | null }
export interface PortalDashboard {
  name: string; surname: string; companyName: string | null; email: string; phone: string
  contract: PortalContract | null; suggestedProducts: PortalProduct[]; openedTickets: PortalTicket[]
  interventionInProgress: { id: number; startDate: string; operatorFullName: string } | null
}
export interface PortalIntervention { id: number; startDate: string; endDate: string | null; ticketId: number | null; description: string | null }
export interface PortalActiveService { name: string; detail: string }
export interface PortalProfileUpdate { username: string; email: string; name: string; surname: string; emailNotificationsEnabled: boolean }

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`/api${path}`, { ...init, headers: { 'Content-Type': 'application/json', ...(init?.headers ?? {}) } })
  const text = await res.text()
  const body = text ? JSON.parse(text) : null
  if (!res.ok) {
    // ProblemDetails (detail) oppure FixResult (message)
    throw new ApiError(res.status, body?.detail ?? body?.message ?? 'Il servizio Shard Control non risponde')
  }
  return body as T
}

export const api = {
  status: () => call<AppStatus>('/status'),
  checkup: () => call<CheckupReport>('/checkup', { method: 'POST' }),
  history: (days = 365) => call<ScorePoint[]>(`/history?days=${days}`),
  fix: (id: string) => call<FixResult>(`/fixes/${encodeURIComponent(id)}`, { method: 'POST' }),
  fixAll: () => call<FixAllResult>('/fixes/all', { method: 'POST' }),
  scan: () => call<ScanState>('/scan'),
  startScan: (type: ScanType) => call<ScanState>('/scan', { method: 'POST', body: JSON.stringify({ type }) }),
  activate: (code: string) => call<AppStatus>('/activation', { method: 'POST', body: JSON.stringify({ code }) }),
  deactivate: () => call<AppStatus>('/activation', { method: 'DELETE' }),
}

const json = (method: string, body?: unknown): RequestInit => ({ method, body: body === undefined ? undefined : JSON.stringify(body) })

export const area = {
  status: () => call<AreaStatus>('/area'),
  login: (username: string, password: string) => call<AreaStatus>('/area/login', json('POST', { username, password })),
  logout: () => call<AreaStatus>('/area/logout', json('POST')),
  dashboard: () => call<PortalDashboard>('/area/dashboard'),
  tickets: () => call<PortalTicket[]>('/area/tickets'),
  interventions: () => call<PortalIntervention[]>('/area/interventions'),
  services: () => call<PortalActiveService[]>('/area/services'),
  openTicket: (summary: string, description: string, ticketUrgency: number) =>
    call<PortalTicket>('/area/tickets', json('POST', { summary, description, ticketUrgency })),
  contractRequest: () => call<null>('/area/contract-request', json('POST')),
  updateProfile: (p: PortalProfileUpdate) => call<AreaStatus>('/area/profile', json('PUT', p)),
  changePassword: (oldPassword: string, newPassword: string) => call<null>('/area/password', json('PUT', { oldPassword, newPassword })),
}

/** Apre un indirizzo di Windows (es. ms-settings:windowsupdate) tramite l'app nella barra, se presente. */
export function openWindowsUri(uri: string): boolean {
  const webview = (window as unknown as { chrome?: { webview?: { postMessage: (m: unknown) => void } } }).chrome?.webview
  if (webview) {
    webview.postMessage({ type: 'open-uri', uri })
    return true
  }
  return false
}
