import { CloudOff } from "lucide-react";
import { useOffline } from "../offline/connection";
import { usePendingCount, useStalled } from "../offline/outbox";
import { useOfflineSync } from "../offline/useOfflineSync";

/** Bağlantı yokken üstte durur: neyin saklandığını ve neyin beklediğini söyler. Bağlantı varken görünmez. */
export default function OfflineBanner() {
  useOfflineSync();
  const offline = useOffline();
  const pending = usePendingCount();

  const waiting = useStalled() && pending > 0;

  if (!offline && !waiting) return null;
  return (
    <div role="status" className="mb-4 flex items-start gap-3 rounded-[var(--radius-card)] border border-hair bg-panel p-3.5 shadow-card">
      <CloudOff size={18} className="mt-0.5 shrink-0 text-neutral-400" />
      <div className="min-w-0">
        <p className="text-sm font-bold">{offline ? "Bağlantı yok, antrenmana devam" : "Kayıtların sırada"}</p>
        <p className="text-xs leading-5 text-neutral-500">
          {pending > 0
            ? `${pending} değişiklik bu cihazda bekliyor, ${offline ? "bağlantı gelince" : "birazdan"} kendiliğinden gönderilir.`
            : "Setlerin bu cihaza kaydedilir. Diğer bölümler son görülen veriyi gösterir."}
        </p>
      </div>
    </div>
  );
}
