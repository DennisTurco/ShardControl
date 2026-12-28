import { useEffect, useState, type ReactNode } from 'react'
import { api, type HardwareInventory } from '../api'
import { ShardLoader } from '../components/Icons'

const gb = (b: number | null | undefined) => (b == null ? '—' : `${Math.round(b / 1e9)} GB`)
const gib = (b: number | null | undefined) => (b == null ? '—' : `${Math.round(b / 2 ** 30)} GB`)
const yesNo = (v: boolean | null) => (v == null ? '—' : v ? 'Sì' : 'No')
const healthText: Record<string, [string, string]> = { Healthy: ['Sano', 'ok'], Warning: ['Da controllare', 'warn'], Unhealthy: ['Guasto in arrivo', 'crit'] }

function age(biosDate: string | null) {
  if (!biosDate) return null
  const months = Math.floor((Date.now() - new Date(biosDate).getTime()) / (30.44 * 864e5))
  const y = Math.floor(months / 12), m = months % 12
  return [y ? `${y} ${y === 1 ? 'anno' : 'anni'}` : '', m ? `${m} ${m === 1 ? 'mese' : 'mesi'}` : ''].filter(Boolean).join(' e ') || 'meno di un mese'
}

/** La garanzia vale fino alla fine del giorno di scadenza. */
function warranty(until: string, provider: string | null) {
  const expired = new Date(`${until}T23:59:59`).getTime() < Date.now()
  const date = new Date(`${until}T00:00:00`).toLocaleDateString('it-IT', { day: '2-digit', month: '2-digit', year: 'numeric' })
  return { expired, text: `${expired ? 'Scaduta il' : 'Valida fino al'} ${date}${provider ? ` · ${provider}` : ''}` }
}

function Row({ label, children, cls }: { label: string; children: ReactNode; cls?: string }) {
  return <div className="r"><span>{label}</span><b className={cls}>{children}</b></div>
}

export default function Hardware() {
  const [hw, setHw] = useState<HardwareInventory | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { api.hardware().then(setHw).catch(e => setError((e as Error).message)) }, [])

  if (error) return <div className="page"><div className="error">{error}</div></div>
  if (!hw) return <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Lettura dell'hardware…</div>

  const used = hw.systemDriveTotalBytes != null && hw.systemDriveFreeBytes != null ? hw.systemDriveTotalBytes - hw.systemDriveFreeBytes : null
  const usedPct = used != null && hw.systemDriveTotalBytes ? Math.round((100 * used) / hw.systemDriveTotalBytes) : null
  const upgrade = hw.tpm2 && hw.secureBoot
  const estimatedAge = age(hw.biosDate)
  const cover = hw.warrantyUntil ? warranty(hw.warrantyUntil, hw.warrantyProvider) : null

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Inventario</div><h2>Il tuo PC</h2></div>
        <span className="muted" style={{ fontSize: 12 }}>{hw.isSampleData ? 'Dati di prova' : 'Letto da Windows · resta sul PC'}</span></div>
      <div className="hwgrid">
        <div className="hw"><h4>Sistema</h4>
          <Row label="Modello">{[hw.manufacturer, hw.model].filter(Boolean).join(' ') || '—'}</Row>
          <Row label={hw.serialFromMotherboard ? 'Numero di serie (scheda madre)' : 'Numero di serie'}><span className="mono">{hw.serialNumber ?? '—'}</span></Row>
          <Row label="Windows" cls={hw.windowsActivated === false ? 'warn' : undefined}>{hw.osDescription}{hw.windowsActivated == null ? '' : hw.windowsActivated ? ' · attivato' : ' · non attivato'}</Row>
          {estimatedAge && <Row label="Età stimata">{estimatedAge}</Row>}
          {cover && <Row label="Garanzia" cls={cover.expired ? 'warn' : undefined}>{cover.text}</Row>}
          <Row label="BIOS">{hw.biosVersion ?? '—'}{hw.biosDate ? ` (${new Date(hw.biosDate).getFullYear()})` : ''}</Row>
        </div>
        <div className="hw"><h4>Processore e memoria</h4>
          <Row label="CPU">{hw.cpu ?? '—'}{hw.cpuCores ? ` · ${hw.cpuCores} core` : ''}</Row>
          <Row label="RAM">{gib(hw.ramBytes)}{hw.ramDescription ? ` · ${hw.ramDescription}` : ''}</Row>
          {hw.ramSlotsTotal != null && <Row label="Slot RAM liberi" cls={hw.ramSlotsTotal - (hw.ramSlotsUsed ?? 0) === 0 ? undefined : 'ok'}>{hw.ramSlotsTotal - (hw.ramSlotsUsed ?? 0)} di {hw.ramSlotsTotal}</Row>}
          <Row label={hw.gpus.length > 1 ? 'Schede video' : 'Scheda video'}>{hw.gpus.join(', ') || '—'}</Row>
        </div>
        <div className="hw"><h4>Archiviazione</h4>
          {hw.disks.map(d => {
            const [text, cls] = healthText[d.health ?? ''] ?? ['—', '']
            return (
              <div key={d.name} style={{ marginBottom: 6 }}>
                <Row label={`${d.mediaType ? `${d.mediaType} ` : ''}${d.name}`} cls={cls}>{text}</Row>
                {d.wearPercent != null && <><Row label="Usura">{d.wearPercent}%</Row><div className="mtr"><i style={{ width: `${d.wearPercent}%`, background: d.wearPercent > 80 ? 'var(--crit)' : d.wearPercent > 50 ? 'var(--warn)' : 'var(--ok)' }} /></div></>}
                {d.powerOnHours != null && <Row label="Ore di accensione">{d.powerOnHours.toLocaleString('it-IT')} h</Row>}
              </div>
            )
          })}
          {used != null && <><Row label="Spazio usato (C:)">{gb(used)} su {gb(hw.systemDriveTotalBytes)}</Row><div className="mtr"><i style={{ width: `${usedPct}%`, background: (usedPct ?? 0) > 90 ? 'var(--crit)' : 'var(--primary-2)' }} /></div></>}
        </div>
        <div className="hw"><h4>Rete e software</h4>
          {hw.network.map(n => (
            <Row key={n.name} label={n.kind === 'wifi' ? 'Wi-Fi' : n.kind === 'ethernet' ? 'Ethernet' : 'Rete'}>
              {n.name}{n.connected && n.speedBitsPerSecond ? ` · ${n.speedBitsPerSecond >= 1e9 ? `${n.speedBitsPerSecond / 1e9} Gbps` : `${Math.round(n.speedBitsPerSecond / 1e6)} Mbps`}` : n.connected ? '' : ' · non collegato'}
            </Row>
          ))}
          {hw.installedPrograms != null && <Row label="Programmi installati">{hw.installedPrograms}</Row>}
          <Row label="TPM 2.0">{yesNo(hw.tpm2)}</Row>
          <Row label="Secure Boot">{yesNo(hw.secureBoot)}</Row>
          {hw.tpm2 != null && hw.secureBoot != null && <Row label="Pronto per Windows 11" cls={upgrade ? 'ok' : 'warn'}>{upgrade ? 'Sì' : 'No: chiedi a Shard'}</Row>}
        </div>
      </div>
    </div>
  )
}
