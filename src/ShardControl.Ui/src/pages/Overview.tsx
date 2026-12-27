import { useEffect, useState } from 'react'
import { api, openWindowsUri, type AppStatus, type CheckResult, type FixAllResult, type ScorePoint } from '../api'
import { CheckRow, ScoreMeter, scoreColor, useToast } from '../components/ui'
import { ShardSymbol } from '../components/Icons'

const failed = (c: CheckResult) => c.status === 'warning' || c.status === 'critical'

function headline(score: number) {
  if (score >= 80) return 'Il tuo PC è in ottima forma'
  if (score >= 60) return 'Il tuo PC è abbastanza protetto'
  return 'Il tuo PC ha bisogno di attenzione'
}

export default function Overview({ status, onChanged }: { status: AppStatus; onChanged: () => Promise<void> }) {
  const toast = useToast()
  const report = status.lastCheckup
  const [busy, setBusy] = useState(false)
  const [beforeAfter, setBeforeAfter] = useState<FixAllResult | null>(null)
  const [history, setHistory] = useState<ScorePoint[]>([])

  useEffect(() => { api.history(90).then(setHistory).catch(() => {}) }, [report?.createdAt])

  const openUri = (uri: string, label: string) => {
    if (!openWindowsUri(uri)) toast(label, 'Su Windows si apre la finestra delle impostazioni.')
  }

  async function runCheckup() {
    setBusy(true)
    try { await api.checkup(); await onChanged() }
    catch (e) { toast('Check-up non riuscito', (e as Error).message) }
    finally { setBusy(false) }
  }

  async function fix(check: CheckResult) {
    if (!check.fix) return
    setBusy(true)
    try {
      const result = await api.fix(check.fix.id)
      if (result.openUri) openUri(result.openUri, result.message)
      else toast('Fatto', result.message)
      await onChanged()
    } catch (e) { toast('Correzione non riuscita', (e as Error).message) }
    finally { setBusy(false) }
  }

  async function fixAll() {
    setBusy(true)
    try {
      const result = await api.fixAll()
      result.fixes.filter(f => f.openUri).slice(0, 1).forEach(f => openUri(f.openUri!, f.message))
      setBeforeAfter(result)
      await onChanged()
    } catch (e) { toast('Correzioni non riuscite', (e as Error).message) }
    finally { setBusy(false) }
  }

  if (!report) {
    return (
      <div className="page">
        <div className="hero"><div><div className="eyebrow">Shard Score</div><h3 style={{ marginTop: 8 }}>Primo check-up in corso…</h3>
          <p>Ci vogliono pochi secondi.</p><button className="btn" onClick={runCheckup} disabled={busy}>Avvia ora</button></div></div>
      </div>
    )
  }

  const toFix = report.checks.filter(failed)
  const canFixAll = toFix.some(c => c.fix)
  const date = new Date(report.createdAt)

  return (
    <div className="page">
      <div className="ph">
        <div><div className="eyebrow">Panoramica</div><h2>{report.machineName}</h2><div className="muted" style={{ fontSize: 12.5 }}>{report.osDescription}</div></div>
        {report.isSampleData && <span className="sample-note">Dati di prova: il servizio non gira su Windows</span>}
      </div>

      <div className="hero">
        {busy && <div className="sweep" />}
        <div className="score">
          <div className="eyebrow">Shard Score</div>
          <div className="num" style={{ color: scoreColor(report.score) }}>{report.score}<small>/100</small></div>
          <ScoreMeter score={report.score} />
        </div>
        <div>
          {status.tier !== 'base' && <div style={{ marginBottom: 10 }}><span className="tag">Protetto da Shard</span></div>}
          <h3>{headline(report.score)}</h3>
          <p>{toFix.length ? `${toFix.length} ${toFix.length === 1 ? 'punto da sistemare' : 'punti da sistemare'}. Quasi tutti si correggono con un clic.` : 'Tutto in ordine. Continua così.'}</p>
          <div className="acts">
            <button className="btn" onClick={runCheckup} disabled={busy}>↻ Nuovo check-up</button>
            {canFixAll && <button className="btn line" onClick={fixAll} disabled={busy}>Correggi tutto il possibile</button>}
          </div>
          <div className="meta">Ultimo check-up il {date.toLocaleDateString('it-IT')} alle {date.toLocaleTimeString('it-IT', { hour: '2-digit', minute: '2-digit' })} · {status.tier === 'base' ? 'i dati restano su questo PC' : 'inviato a Shard'}</div>
        </div>
      </div>

      <div className="list">
        {[...report.checks].sort((a, b) => order(a) - order(b)).map(c => <CheckRow key={c.id} check={c} busy={busy} onFix={fix} />)}
      </div>

      {history.length > 1 && <History points={history} />}

      {beforeAfter && (
        <div className="modal" onClick={() => setBeforeAfter(null)}>
          <div className="mbox cut" onClick={e => e.stopPropagation()}>
            <div className="eyebrow">Correzioni completate</div>
            <h3 style={{ marginTop: 6 }}>Il tuo PC è più protetto</h3>
            <div className="ba">
              <div><div className="sc" style={{ color: scoreColor(beforeAfter.scoreBefore) }}>{beforeAfter.scoreBefore}</div><small className="muted">prima</small></div>
              <div className="eyebrow">+{beforeAfter.scoreAfter - beforeAfter.scoreBefore}<br />punti</div>
              <div><div className="sc" style={{ color: scoreColor(beforeAfter.scoreAfter) }}>{beforeAfter.scoreAfter}</div><small className="muted">dopo</small></div>
            </div>
            <div className="list">
              {beforeAfter.fixes.map(f => (
                <div className="it" key={f.fixId}><span className={`st ${f.success ? 'bg-ok' : 'bg-crit'}`} /><div className="tx"><b>{f.message}</b>{f.openUri && <small>Si apre la finestra di Windows</small>}</div></div>
              ))}
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', marginTop: 18 }}><button className="btn" onClick={() => setBeforeAfter(null)}>Perfetto</button></div>
          </div>
        </div>
      )}

      <p className="muted" style={{ fontSize: 11.5, marginTop: 16, display: 'flex', alignItems: 'center', gap: 8 }}>
        <ShardSymbol size={12} /> Protezione Microsoft Defender gestita con Shard Control · versione {status.appVersion}
      </p>
    </div>
  )
}

// prima i problemi critici, poi gli avvisi, poi il resto
function order(c: CheckResult) {
  return { critical: 0, warning: 1, ok: 2, info: 3, unavailable: 4 }[c.status]
}

function History({ points }: { points: ScorePoint[] }) {
  const W = 640, H = 150, px = 30, py = 16
  const x = (i: number) => px + (i * (W - 2 * px)) / Math.max(1, points.length - 1)
  const y = (v: number) => H - py - (v / 100) * (H - 2 * py)
  const d = points.map((p, i) => `${i ? 'L' : 'M'}${x(i).toFixed(1)},${y(p.score).toFixed(1)}`).join(' ')
  return (
    <div className="box history">
      <div className="eyebrow">Shard Score · ultimi 90 giorni</div>
      <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none">
        <defs><linearGradient id="hg" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#45aaf2" stopOpacity=".3" /><stop offset="1" stopColor="#45aaf2" stopOpacity="0" /></linearGradient></defs>
        {[60, 80].map(v => <line key={v} x1={px} x2={W - px} y1={y(v)} y2={y(v)} stroke="#222" strokeDasharray="3 5" />)}
        <path d={`${d} L${x(points.length - 1)},${H - py} L${x(0)},${H - py}Z`} fill="url(#hg)" />
        <path d={d} fill="none" stroke="#45aaf2" strokeWidth="2.5" />
      </svg>
    </div>
  )
}
