import { useState } from 'react'
import { api, type AppStatus, type ScanType } from '../api'
import { ShardLoader } from '../components/Icons'
import { useToast } from '../components/ui'

const OPTIONS: { type: ScanType; title: string; text: string }[] = [
  { type: 'quick', title: 'Rapida', text: 'Pochi minuti. Cartelle e processi più a rischio.' },
  { type: 'full', title: 'Completa', text: 'Da 30 a 90 minuti. Tutti i file del PC.' },
]

export default function Scan({ status, onChanged }: { status: AppStatus; onChanged: () => Promise<void> }) {
  const toast = useToast()
  const [type, setType] = useState<ScanType>('quick')
  const scan = status.scan

  async function start() {
    try { await api.startScan(type); await onChanged() }
    catch (e) { toast('Scansione non avviata', (e as Error).message) }
  }

  const finished = !scan.running && scan.finishedAt

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Motore Microsoft Defender</div><h2>Scansione</h2></div></div>
      <div className="scanopts">
        {OPTIONS.map((o, i) => (
          <button key={o.type} className={`so${type === o.type ? ' on' : ''}`} onClick={() => setType(o.type)} disabled={scan.running}>
            <span className="eyebrow">0{i + 1}</span><b>{o.title}</b><small>{o.text}</small>
          </button>
        ))}
      </div>
      <button className="btn" onClick={start} disabled={scan.running}>{scan.running ? 'Scansione in corso…' : 'Avvia scansione'}</button>

      {scan.running && (
        <div className="box" style={{ marginTop: 16 }}>
          <div className="progress"><div className="sweep" /></div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, color: 'var(--muted)', fontSize: 13 }}>
            <ShardLoader /> Scansione {scan.type === 'full' ? 'completa' : 'rapida'} in corso: puoi continuare a usare il PC.
          </div>
        </div>
      )}

      {finished && (
        <div className="list">
          <div className="it">
            <span className={`st ${scan.threatsFound ? 'bg-crit' : 'bg-ok'}`} />
            <div className="tx">
              <b>{scan.message}</b>
              <small>Scansione {scan.type === 'full' ? 'completa' : 'rapida'} terminata il {new Date(scan.finishedAt!).toLocaleString('it-IT')}</small>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
