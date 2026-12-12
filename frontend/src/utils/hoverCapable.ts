/** Da li uređaj ima miša; na dodir nema prelaska mišem, pa se sadržaj otvara drugačije. */
export function isHoverCapable(): boolean {
  if (typeof window === 'undefined') return true;
  return window.matchMedia('(hover: hover) and (pointer: fine)').matches;
}
