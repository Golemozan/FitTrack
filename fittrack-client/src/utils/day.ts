/**
 * Yerel gün, `YYYY-MM-DD`. `toISOString()` UTC verir: Türkiye'de gece 00:00–03:00 arası dünü,
 * yerel gece yarısını da önceki gün 21:00Z olarak gösterir — günlük kayıtlarda tarih kayardı.
 */
export function localDay(d: Date = new Date()): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}
