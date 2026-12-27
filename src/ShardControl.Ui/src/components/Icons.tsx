// Simbolo Shard (ricostruito dal design system) e icone lineari, tratto 1,7 su griglia 24.

export function ShardSymbol({ size = 20, color = 'currentColor' }: { size?: number; color?: string }) {
  return (
    <svg width={size * 0.635} height={size} viewBox="100 14 292 460" fill={color} aria-hidden="true">
      <path d="M105 192 388 18 347 156 105 360Z" />
      <path d="M178 326 382 168 341 302 125 470Z" />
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
      <svg className="a" viewBox="100 14 292 460" fill="#45AAF2"><path d="M105 192 388 18 347 156 105 360Z" /></svg>
      <svg className="b" viewBox="100 14 292 460" fill="#0984E2"><path d="M178 326 382 168 341 302 125 470Z" /></svg>
    </span>
  )
}

export const NavIcons = {
  overview: <svg viewBox="0 0 24 24"><path d="M12 3 4 6v6c0 4.5 3.2 8.4 8 9.5 4.8-1.1 8-5 8-9.5V6z" /></svg>,
  scan: <svg viewBox="0 0 24 24"><circle cx="11" cy="11" r="6.5" /><path d="m16 16 4.5 4.5" /></svg>,
  area: <svg viewBox="0 0 24 24"><circle cx="12" cy="8" r="4" /><path d="M4 21c1-4 4.5-6 8-6s7 2 8 6" /></svg>,
  plans: <svg viewBox="0 0 24 24"><path d="M5 10 19 3l-2 7L5 18zM8 20l11-8-1 7-12 5z" strokeLinejoin="round" /></svg>,
}
