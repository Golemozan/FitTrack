import { localDay } from "../utils/day";
import { getItem, keysWith, removeItem, setItem } from "./storage";

/* ────────────────────────────────────────────────────────────────
   Son başarılı GET cevapları. Sunucuya ulaşılamayınca uygulama bunlarla açılır.

   "Bugün" anlamı taşıyan cevap yalnız aynı gün kullanılır: dünün kalorisi bugünün diye görünmesin.
   Koç, hesap ve rapor uçları hiç saklanmaz; başarımlar da: eski kopya "yeni başarım" kutlamasını her açılışta tekrarlardı. Oturum değişince (çıkış, 401, hesap silme) hepsi silinir.
   ──────────────────────────────────────────────────────────────── */

const PREFIX = "fittrack:snap:";
const NEVER = /^\/(coach|account|achievements|report)\b/;
const TIMELESS = /^\/(auth\/me|workout\/(sessions|templates|exercise))/;

export const SESSION_URL = "/auth/me";
export const TODAY_URL = "/workout/session/today";

interface Entry { day: string; data: unknown }

export function snapshotKey(url: string, params?: unknown) {
  return params ? `${url}?${JSON.stringify(params)}` : url;
}

export function saveSnapshot(key: string, data: unknown) {
  if (NEVER.test(key)) return;
  const entry: Entry = { day: localDay(), data };
  if (!setItem(PREFIX + key, JSON.stringify(entry))) removeItem(PREFIX + key); // kota dolu: bellekte tutmaya değmez
}

/** Kayıt yoksa `undefined`; `null` geçerli bir cevaptır ("bugün antrenman yok"). */
export function readSnapshot<T>(key: string): T | undefined {
  const raw = getItem(PREFIX + key);
  if (!raw) return undefined;
  try {
    const entry = JSON.parse(raw) as Entry;
    return TIMELESS.test(key) || entry.day === localDay() ? (entry.data as T) : undefined;
  } catch {
    return undefined;
  }
}

export function clearSnapshots() {
  keysWith(PREFIX).forEach(removeItem);
}

/** Artık kullanılamayacak (başka güne ait) kayıtlar birikmesin. */
export function pruneSnapshots() {
  for (const k of keysWith(PREFIX)) if (readSnapshot(k.slice(PREFIX.length)) === undefined) removeItem(k);
}
