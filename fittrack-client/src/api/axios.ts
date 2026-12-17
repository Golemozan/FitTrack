import axios, { type AxiosResponse } from "axios";
import { isUnreachable, markReachable } from "../offline/connection";
import { readSnapshot, saveSnapshot, snapshotKey } from "../offline/snapshots";

/** Oturum düştüğünde (401) yayınlanır — SessionGate bunu dinleyip giriş ekranına döner. */
export const UNAUTHORIZED_EVENT = "fittrack:unauthorized";

// Arayüz ve API aynı origin'den çalışır: üretimde tek servis, yerelde Vite proxy'si
// (bkz. vite.config.ts). Böylece oturum çerezi SameSite=Strict kalabilir ve CORS gerekmez.
export const api = axios.create({
  baseURL: import.meta.env.VITE_API_URL ?? "/api",
  headers: {
    "Content-Type": "application/json",
    // CSRF kalkanı: sunucu durum değiştiren her isteğin bu başlığı taşımasını ister.
    "X-Requested-With": "FitTrack",
  },
  withCredentials: true,
  timeout: 8000,
});

// 204 No Content → `null`. ASP.NET Core'da `Ok(null)` gövdesiz 204 döner; axios bunu
// `data: ""` yapar. Boş string null olmadığı için `current?.exercises` gibi optional
// chain'ler tökezlemez, `"".exercises` undefined olur ve bir sonraki erişim patlar.
// Sözleşme `T | null` diyorsa runtime da null vermeli — tek yerden normalize ediyoruz.
api.interceptors.response.use((response) => {
  if (response.status === 204 || response.data === "") response.data = null;
  return response;
});

// Elde kopya varken zayıf çekimde 8 sn beklenmez: kopya gösterilir, bağlantı düzelince ekran tazelenir.
api.interceptors.request.use((config) => {
  if (config.method === "get" && readSnapshot(snapshotKey(config.url ?? "", config.params)) !== undefined) config.timeout = 4000;
  return config;
});

// Her başarılı GET'in son cevabı cihazda kalır; sunucuya ulaşılamazsa onunla devam edilir.
api.interceptors.response.use(
  (response) => {
    markReachable(true);
    const { method, url = "", params } = response.config;
    if (method === "get") saveSnapshot(snapshotKey(url, params), response.data);
    return response;
  },
  (error) => {
    if (!axios.isAxiosError(error) || axios.isCancel(error)) return Promise.reject(error);
    if (!isUnreachable(error)) {
      markReachable(true);
      return Promise.reject(error);
    }
    const { method, url = "", params } = error.config ?? {};
    // Koç cevabı ve PDF raporu uzun sürebilir; onların zaman aşımı "bağlantı yok" demek değil.
    if (!url.startsWith("/coach") && !url.startsWith("/report")) markReachable(false);
    const data = method === "get" ? readSnapshot(snapshotKey(url, params)) : undefined;
    if (data === undefined) return Promise.reject(error);
    return { data, status: 200, statusText: "cihazdaki kopya", headers: {}, config: error.config! } satisfies AxiosResponse;
  }
);

// Oturum düştüyse (süre doldu, parola başka cihazda değişti, hesap silindi) giriş ekranına dön.
// Giriş/kayıt/me uçlarının 401'i "oturum yok" demek, olay değil — onları kendi çağıranı ele alır.
api.interceptors.response.use(
  (response) => response,
  (error) => {
    const url = axios.isAxiosError(error) ? (error.config?.url ?? "") : "";
    if (axios.isAxiosError(error) && error.response?.status === 401 && !url.startsWith("/auth/")) {
      window.dispatchEvent(new Event(UNAUTHORIZED_EVENT));
    }
    return Promise.reject(error);
  }
);

export default api;
