import { useLayoutEffect, useState, useSyncExternalStore } from 'react';
import { Moon, Sun } from 'lucide-react';
import type { Profile } from './UserPanel';

type Tone = 'dark' | 'light';
const preference = 'craftos.appearance';
const media = '(prefers-color-scheme: dark)';

export function signedOutTheme(): Tone {
  try {
    return localStorage.getItem(preference) === 'dark' ? 'dark' : 'light';
  } catch {
    return 'light';
  }
}

function listen(update: () => void) {
  const scheme = window.matchMedia(media);
  scheme.addEventListener('change', update);
  return () => scheme.removeEventListener('change', update);
}

export function useAppearance(profile?: Profile, save?: (value: Tone) => void) {
  const [local, setLocal] = useState(signedOutTheme);
  const preferenceValue = profile?.theme ?? local;
  const prefersDark = useSyncExternalStore(listen, () => window.matchMedia(media).matches, () => false);
  const dark = preferenceValue === 'system' ? prefersDark : preferenceValue === 'dark';

  useLayoutEffect(() => {
    const root = document.documentElement;
    root.dataset.appearance = preferenceValue;
    if (profile) root.dataset.density = profile.density;
    else delete root.dataset.density;
  }, [preferenceValue, profile?.density]);

  function toggle() {
    const next = dark ? 'light' : 'dark';
    if (save && profile) save(next);
    else {
      setLocal(next);
      try { localStorage.setItem(preference, next); }
      catch { /* The switch still works while storage is unavailable. */ }
    }
  }
  return { dark, toggle };
}

export function AppearanceSwitch({ dark, toggle, busy = false }: ReturnType<typeof useAppearance> & { busy?: boolean }) {
  const Icon = dark ? Sun : Moon;
  return <button type="button" className="icon-action appearance" role="switch" aria-label="Dunkelmodus"
    aria-checked={dark} aria-disabled={busy || undefined} onClick={busy ? undefined : toggle}
    title={dark ? 'Zur hellen Ansicht' : 'Zur dunklen Ansicht'}>
    <Icon aria-hidden="true" size={20} />
  </button>;
}
