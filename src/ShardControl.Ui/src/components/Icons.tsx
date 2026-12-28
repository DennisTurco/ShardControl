// Simbolo Shard (ricostruito dal design system) e icone lineari, tratto 1,7 su griglia 24.

export function ShardSymbol({ size = 20, color = 'currentColor' }: { size?: number; color?: string }) {
  return (
    <svg width={size * 0.942} height={size} viewBox="0 0 622 660" fill={color} aria-hidden="true">
      <path d="M622 0 498.5 210 270 323.5 500.5 263 548 240.5 460 475.5 0 660 123.5 449.5 368 328.5 137.5 389 73.5 419.5 161.5 184.5Z" />
    </svg>
  )
}

/** Icona del prodotto Shard Control (assets/icon/shardcontrol.svg, copiata in public/favicon.svg). */
export function AppIcon({ size = 34 }: { size?: number }) {
  return <img src="/favicon.svg" width={size} height={size} alt="" aria-hidden="true" />
}

export function ShardLoader() {
  return (
    <span className="loader" aria-label="Caricamento">
      <svg className="a" viewBox="0 0 622 660" fill="#45AAF2"><path d="M622 0 498.5 210 270 323.5 368 328.5 137.5 389 73.5 419.5 161.5 184.5Z" /></svg>
      <svg className="b" viewBox="0 0 622 660" fill="#0984E2"><path d="M0 660 123.5 449.5 368 328.5 270 323.5 500.5 263 548 240.5 460 475.5Z" /></svg>
    </span>
  )
}

export const NavIcons = {
  overview: <svg viewBox="0 0 24 24"><path d="M12 3 4 6v6c0 4.5 3.2 8.4 8 9.5 4.8-1.1 8-5 8-9.5V6z" /></svg>,
  stats: <svg viewBox="0 0 24 24"><path d="M4 20V10M10 20V4M16 20v-7M22 20H2" /></svg>,
  hardware: <svg viewBox="0 0 24 24"><rect x="6" y="6" width="12" height="12" /><path d="M9 2v4M15 2v4M9 18v4M15 18v4M2 9h4M2 15h4M18 9h4M18 15h4" /></svg>,
  health: <svg viewBox="0 0 24 24"><path d="M3 12h4l3-7 4 14 3-7h4" /></svg>,
  events: <svg viewBox="0 0 24 24"><path d="M12 7v5l3 2" /><circle cx="12" cy="12" r="8.5" /></svg>,
  scan: <svg viewBox="0 0 24 24"><circle cx="11" cy="11" r="6.5" /><path d="m16 16 4.5 4.5" /></svg>,
  area: <svg viewBox="0 0 24 24"><circle cx="12" cy="8" r="4" /><path d="M4 21c1-4 4.5-6 8-6s7 2 8 6" /></svg>,
  plans: <svg viewBox="0 0 24 24"><path d="M5 10 19 3l-2 7L5 18zM8 20l11-8-1 7-12 5z" strokeLinejoin="round" /></svg>,
}
