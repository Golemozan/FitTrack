import { useEffect, useRef } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { authApi } from "../api/auth";
import { useToast } from "../hooks/useToast";
import { isOffline, subscribeConnection } from "./connection";
import { flush, onSync, pendingCount } from "./outbox";
import { pruneSnapshots } from "./snapshots";

const RETRY_MS = 15_000;

/** Giriş yapılmışken bir kez kurulur: bekleyenleri gönderir, bağlantı dönünce ekrandaki veriyi tazeler. */
export function useOfflineSync() {
  const qc = useQueryClient();
  // Toast nesnesi her bildirimde yenilenir; kurulum ona bağlı olsaydı her toast yeniden kurardı.
  const toast = useToast();
  const toastRef = useRef(toast);
  useEffect(() => { toastRef.current = toast; });

  useEffect(() => {
    const offSync = onSync({
      drained: () => {
        void qc.invalidateQueries({ queryKey: ["workout"] });
        void qc.invalidateQueries({ queryKey: ["achievements"] });
      },
      rejected: (message) => toastRef.current.error(message),
    });
    pruneSnapshots();
    void navigator.storage?.persist?.().catch(() => false); // tarayıcı yer açarken bekleyen setleri silmesin
    void flush();

    const offConnection = subscribeConnection(() => {
      // Kapalıyken eski kopyalar gösterildi; refetchOnMount kapalı olduğundan ekranda olmayanlar da istenir.
      if (!isOffline()) void flush().then(() => qc.invalidateQueries({ refetchType: "all" }));
    });
    const retry = () => {
      if (navigator.onLine === false || document.hidden) return;
      if (pendingCount() > 0) void flush();
      else if (isOffline()) void authApi.me().catch(() => undefined); // cevap gelirse durum kendiliğinden düzelir
    };
    const timer = window.setInterval(retry, RETRY_MS);
    window.addEventListener("online", retry);
    document.addEventListener("visibilitychange", retry);
    return () => {
      offSync();
      offConnection();
      window.clearInterval(timer);
      window.removeEventListener("online", retry);
      document.removeEventListener("visibilitychange", retry);
    };
  }, [qc]);
}
