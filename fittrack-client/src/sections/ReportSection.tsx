import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Download, FileText, Share2 } from "lucide-react";
import { reportApi } from "../api/report";
import { Button, Segmented } from "../components/ui";
import { localDay } from "../utils/day";

const PERIODS = [
  { value: 7, label: "7 gün" },
  { value: 30, label: "30 gün" },
  { value: 90, label: "3 ay" },
  { value: 180, label: "6 ay" },
  { value: 365, label: "1 yıl" },
];

/* İki adım: önce hazırla, sonra indir ya da paylaş. Paylaşım menüsü yalnız doğrudan dokunuşla açılır;
   sunucu beklenirken o hak düşer. */
export default function ReportSection() {
  const [days, setDays] = useState(30);
  const report = useMutation({
    mutationFn: async (period: number) => {
      const blob = await reportApi.pdf(period);
      return new File([blob], `fittrack-rapor-${localDay()}-${period}gun.pdf`, { type: "application/pdf" });
    },
  });
  const file = report.data;
  const canShare = !!file && !!navigator.canShare?.({ files: [file] });

  const download = () => {
    if (!file) return;
    const url = URL.createObjectURL(file);
    const a = document.createElement("a");
    a.href = url;
    a.download = file.name;
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  };

  return (
    <div>
      <h2 className="pr-12 font-display text-2xl font-semibold">Sonuç raporu</h2>
      <p className="mt-2 text-sm leading-6 text-neutral-400">
        Kilo, ölçü, beslenme, antrenman, durum ve alışkanlık: dönemin ortalamaları ve grafikleri tek PDF'te.
      </p>

      <div className="mt-5 overflow-x-auto">
        <Segmented
          value={days}
          onChange={(v) => {
            setDays(v);
            report.reset();
          }}
          options={PERIODS}
        />
      </div>

      {file ? (
        <div className="mt-5 flex flex-wrap items-center gap-3">
          <Button onClick={download}>
            <Download size={16} className="mr-2 inline" />
            PDF indir
          </Button>
          {canShare && (
            <Button variant="soft" onClick={() => navigator.share({ files: [file] }).catch(() => {})}>
              <Share2 size={16} className="mr-2 inline" />
              Paylaş
            </Button>
          )}
          <span className="text-xs text-neutral-500">{Math.ceil(file.size / 1024)} KB · hazır</span>
        </div>
      ) : (
        <Button className="mt-5" onClick={() => report.mutate(days)} disabled={report.isPending}>
          <FileText size={16} className="mr-2 inline" />
          {report.isPending ? "Hazırlanıyor…" : "Raporu hazırla"}
        </Button>
      )}

      {report.isError && (
        <p role="alert" className="mt-3 text-sm text-danger">
          Rapor hazırlanamadı. İnternet bağlantını kontrol et; çok sık denediysen birkaç dakika bekle.
        </p>
      )}
    </div>
  );
}
