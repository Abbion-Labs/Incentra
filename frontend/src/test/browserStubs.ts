import { vi } from 'vitest';

/** jsdom nema `window.matchMedia`; komponente koje ga koriste dobijaju „ne poklapa se“, ili `matches`. */
export function stubMatchMedia(matches = false) {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches,
    media: query,
    onchange: null,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
    addListener: () => undefined,
    removeListener: () => undefined,
    dispatchEvent: () => false,
  }));
}
