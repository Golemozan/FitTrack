import axios from "axios";
import { useSyncExternalStore } from "react";

/* Bağlantı durumu. navigator.onLine tek başına yetmez: spor salonunda telefon "bağlı" der, istek gitmez.
   O yüzden son isteğin gerçekten cevap alıp almadığına da bakılır. */

let unreachable = false;
let last = false;
const listeners = new Set<() => void>();

const deviceOffline = () => typeof navigator !== "undefined" && navigator.onLine === false;

export const isOffline = () => deviceOffline() || unreachable;

function emit() {
  if (isOffline() === last) return;
  last = isOffline();
  listeners.forEach((l) => l());
}
last = isOffline();

export function markReachable(ok: boolean) {
  unreachable = !ok;
  emit();
}

window.addEventListener("online", emit);
window.addEventListener("offline", emit);

export function subscribeConnection(listener: () => void) {
  listeners.add(listener);
  return () => void listeners.delete(listener);
}

export const useOffline = () => useSyncExternalStore(subscribeConnection, isOffline);

/** Cevap hiç gelmedi ya da uygulamanın önündeki kapı "arkada kimse yok" dedi (deploy anı). */
export function isUnreachable(error: unknown): boolean {
  if (!axios.isAxiosError(error) || axios.isCancel(error)) return false;
  return !error.response || [502, 503, 504].includes(error.response.status);
}
