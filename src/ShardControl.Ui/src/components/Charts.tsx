import type { ReactNode } from 'react'

// Grafici SVG leggeri (stessi della demo): linea con area, previsione tratteggiata e punti; barre con valori.

const FONT = 'Space Grotesk, system-ui, sans-serif'
const MESI = ['Gen', 'Feb', 'Mar', 'Apr', 'Mag', 'Giu', 'Lug', 'Ago', 'Set', 'Ott', 'Nov', 'Dic']

/** "2026-03" → "Mar" (o "M" se corto). */
export const monthLabel = (m: string, short = false) => {
  const name = MESI[Number(m.slice(5, 7)) - 1] ?? m
  return short ? name[0] : name
}

interface LineProps {
  values: (number | null)[]
  labels?: string[]
  min: number
  max: number
  color?: string
  unit?: string
  projection?: number[]
  height?: number
  id: string
}

export function LineChart({ values, labels, min, max, color = '#45aaf2', unit = '', projection, height = 200, id }: LineProps) {
  const W = 640, H = 200, px = 34, py = 22
  const n = values.length + (projection?.length ?? 0)
  const x = (i: number) => px + (i * (W - 2 * px)) / Math.max(1, n - 1)
  const y = (v: number) => H - py - ((v - min) / (max - min || 1)) * (H - 2 * py)
  const pts = values.map((v, i) => [i, v] as const).filter((p): p is readonly [number, number] => p[1] !== null)
  const path = (a: readonly (readonly [number, number])[]) => a.map(([i, v], k) => `${k ? 'L' : 'M'}${x(i).toFixed(1)},${y(v).toFixed(1)}`).join(' ')
  const last = pts[pts.length - 1]
  return (
    <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" style={{ width: '100%', height }} role="img">
      <defs><linearGradient id={`g_${id}`} x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor={color} stopOpacity=".32" /><stop offset="1" stopColor={color} stopOpacity="0" /></linearGradient></defs>
      {[0, 0.5, 1].map(f => {
        const v = Math.round(min + (max - min) * f)
        return <g key={f}><line x1={px} x2={W - px} y1={y(v)} y2={y(v)} stroke="#222" strokeDasharray="3 5" /><text x={px - 6} y={y(v) + 4} fontSize="10" textAnchor="end" fill="#686868" fontFamily={FONT}>{v}{unit}</text></g>
      })}
      {pts.length > 1 && <>
        <path d={`${path(pts)} L${x(pts[pts.length - 1][0])},${H - py} L${x(pts[0][0])},${H - py}Z`} fill={`url(#g_${id})`} />
        <path d={path(pts)} fill="none" stroke={color} strokeWidth="2.5" />
      </>}
      {projection && last && <path d={path([last, ...projection.map((v, k) => [values.length + k, v] as const)])} fill="none" stroke={color} strokeWidth="2" strokeDasharray="5 5" opacity=".7" />}
      {last && <circle cx={x(last[0])} cy={y(last[1])} r="4.5" fill={color} />}
      {labels?.map((l, i) => l && <text key={i} x={x(i)} y={H - 4} fontSize="10" textAnchor="middle" fill="#a8a8a8" fontFamily={FONT}>{l}</text>)}
    </svg>
  )
}

export function BarChart({ values, labels, color = '#45aaf2', highlight = -1, height = 180, decimals = 0 }: { values: (number | null)[]; labels: string[]; color?: string; highlight?: number; height?: number; decimals?: number }) {
  const W = 640, H = 180, px = 20, py = 22
  const mx = Math.max(...values.map(v => v ?? 0), 1)
  const bw = ((W - 2 * px) / values.length) * 0.56
  return (
    <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" style={{ width: '100%', height }} role="img">
      {values.map((v, i) => {
        const cx = px + ((i + 0.5) * (W - 2 * px)) / values.length
        const bh = ((v ?? 0) / mx) * (H - 2 * py - 14)
        return (
          <g key={i}>
            <rect x={cx - bw / 2} y={H - py - bh} width={bw} height={Math.max(bh, 2)} fill={v ? color : '#222'} opacity={highlight < 0 || i >= highlight ? 1 : 0.55} />
            {v ? <text x={cx} y={H - py - bh - 5} fontSize="11" textAnchor="middle" fill="#f2f2f2" fontFamily={FONT} fontWeight="700">{v.toFixed(decimals).replace('.', ',')}</text> : null}
            <text x={cx} y={H - 5} fontSize="10" textAnchor="middle" fill="#a8a8a8" fontFamily={FONT}>{labels[i]}</text>
          </g>
        )
      })}
    </svg>
  )
}

/** Riquadro bloccato per la versione Base: velo con l'invito a Shard Control Pro. */
export function ProLock({ locked, text, onUnlock, children }: { locked: boolean; text: string; onUnlock: () => void; children: ReactNode }) {
  if (!locked) return <>{children}</>
  return (
    <div style={{ position: 'relative' }}>
      {children}
      <div className="veil"><span className="tag">Pro</span><b style={{ fontFamily: 'var(--font-display)', fontSize: 15 }}>{text}</b><button className="btn sm" onClick={onUnlock}>Scopri Shard Control Pro</button></div>
    </div>
  )
}
