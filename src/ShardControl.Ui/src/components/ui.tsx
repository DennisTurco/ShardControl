import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react'
import type { CheckResult, CheckStatus } from '../api'

// ── colori dello Shard Score (80-100 verde, 60-79 giallo, sotto 60 rosso) ──
export const scoreColor = (s: number) => (s >= 80 ? 'var(--ok)' : s >= 60 ? 'var(--warn)' : 'var(--crit)')

const statusClass: Record<CheckStatus, string> = { ok: 'bg-ok', warning: 'bg-warn', critical: 'bg-crit', info: 'bg-off', unavailable: 'bg-off' }

export function ScoreMeter({ score }: { score: number }) {
  const lit = Math.round(score / 10)
  return (
    <div className="meter" aria-hidden="true">
      {Array.from({ length: 10 }, (_, i) => <i key={i} style={{ background: i < lit ? scoreColor(score) : undefined }} />)}
    </div>
  )
}

export function CheckRow({ check, busy, onFix }: { check: CheckResult; busy: boolean; onFix: (c: CheckResult) => void }) {
  const failed = check.status === 'warning' || check.status === 'critical'
  return (
    <div className="it">
      <span className={`st ${statusClass[check.status]}`} />
      <div className="tx"><b>{check.title}</b><small>{check.detail}</small></div>
      {failed && check.penalty > 0 && <span className="pts">−{check.penalty}</span>}
      {check.fix && (failed || check.fix.kind === 'openUri') && (
        <button className={`btn sm${failed ? '' : ' line'}`} disabled={busy} onClick={() => onFix(check)}>{check.fix.label}</button>
      )}
    </div>
  )
}

// ── notifiche brevi (in basso a destra, 4-5 secondi) ──
interface Toast { id: number; title: string; body?: string }
const ToastContext = createContext<(title: string, body?: string) => void>(() => {})

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toast, setToast] = useState<Toast | null>(null)
  const show = useCallback((title: string, body?: string) => setToast({ id: Date.now(), title, body }), [])
  useEffect(() => {
    if (!toast) return
    const t = setTimeout(() => setToast(null), 4500)
    return () => clearTimeout(t)
  }, [toast])
  return (
    <ToastContext.Provider value={show}>
      {children}
      {toast && <div className="toast" key={toast.id} role="status"><b>{toast.title}</b>{toast.body && <span className="muted">{toast.body}</span>}</div>}
    </ToastContext.Provider>
  )
}

export const useToast = () => useContext(ToastContext)
