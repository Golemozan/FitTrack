/** localStorage, ama asla fırlatmaz: gizli sekmede ya da kota dolunca bellekteki kopya bu oturumu kurtarır. */
const memory = new Map<string, string>();

export function getItem(key: string): string | null {
  try {
    const v = localStorage.getItem(key);
    if (v != null) return v;
  } catch {
    /* depolama kapalı */
  }
  return memory.get(key) ?? null;
}

/** Diske yazılabildiyse true. */
export function setItem(key: string, value: string): boolean {
  try {
    localStorage.setItem(key, value);
    memory.delete(key);
    return true;
  } catch {
    memory.set(key, value);
    // Eski değer diskte kalırsa okuma onu yeni sanır.
    try { localStorage.removeItem(key); } catch { /* depolama kapalı */ }
    return false;
  }
}

export function removeItem(key: string) {
  memory.delete(key);
  try { localStorage.removeItem(key); } catch { /* depolama kapalı */ }
}

export function keysWith(prefix: string): string[] {
  const keys = new Set([...memory.keys()].filter((k) => k.startsWith(prefix)));
  try {
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i);
      if (k?.startsWith(prefix)) keys.add(k);
    }
  } catch {
    /* depolama kapalı */
  }
  return [...keys];
}
