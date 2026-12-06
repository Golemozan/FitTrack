import { useMemo, useState } from "react";
import { Area, AreaChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { ChevronRight, Plus, Scale } from "lucide-react";
import { useProfile } from "../hooks/useCoach";
import { useWeightHistory, useWeightStats } from "../hooks/useWeight";
import { useSheets } from "../shell/AppShell";
import { EmptyState, Segmented, Skeleton } from "./ui";

/* Ana sayfa kartı: kilo grafiği. Büyük sayı = son tartı, çip = seçili aralıktaki değişim.
   Hedef kilo girildiyse grafikte kesikli çizgi. Karta dokunmak Vücut sayfasını açar. */

const RANGES = [
  { value: 30, label: "30 gün" },
  { value: 90, label: "90 gün" },
];

const kg = (n: number, digits = 1) => n.toLocaleString("tr-TR", { minimumFractionDigits: digits, maximumFractionDigits: digits });

interface Point {
  label: string;
  full: string;
  kg: number;
}

export default function WeightCard() {
  const { open } = useSheets();
  const [days, setDays] = useState(30);
  const history = useWeightHistory(days);
  const stats = useWeightStats();
  const target = useProfile().data?.targetWeightKg ?? null;

  const data: Point[] = useMemo(
    () =>
      (history.data ?? []).map((p) => {
        const d = new Date(p.loggedAt);
        return {
          label: d.toLocaleDateString("tr-TR", { day: "numeric", month: "short" }),
          full: d.toLocaleDateString("tr-TR", { day: "numeric", month: "long", weekday: "short" }),
          kg: p.weightKg,
        };
      }),
    [history.data],
  );

  const current = stats.data?.currentWeight ?? data[data.length - 1]?.kg ?? null;
  const change = data.length >= 2 ? data[data.length - 1].kg - data[0].kg : null;

  // Y ekseni: veri + hedef çizgisi görünsün, düz bir çizgi de olsa nefes alsın.
  const domain = useMemo<[number, number]>(() => {
    const vals = data.map((d) => d.kg);
    if (target != null) vals.push(target);
    if (vals.length === 0) return [0, 1];
    const lo = Math.min(...vals);
    const hi = Math.max(...vals);
    const pad = Math.max((hi - lo) * 0.25, 0.6);
    return [Math.floor((lo - pad) * 2) / 2, Math.ceil((hi + pad) * 2) / 2];
  }, [data, target]);

  return (
    <section className="rounded-[var(--radius-panel)] border border-hair bg-panel p-5 shadow-card sm:p-6" aria-label="Kilo takibi">
      <div className="flex items-center justify-between gap-3">
        <h2 className="text-[17px] font-bold">Kilo</h2>
        <button
          type="button"
          onClick={() => open("weight")}
          className="flex min-h-10 items-center gap-1 rounded-full px-3 text-sm font-semibold text-neutral-400 transition-colors hover:bg-card2 hover:text-neutral-100"
        >
          Ayrıntılar <ChevronRight size={16} />
        </button>
      </div>

      {history.isPending || stats.isPending ? (
        <div className="mt-4 space-y-3"><Skeleton className="h-10 w-40" /><Skeleton className="h-36 w-full" /></div>
      ) : history.isError ? (
        <EmptyState tone="error" title="Kilo yüklenemedi">Bağlantını kontrol edip sayfayı yenile.</EmptyState>
      ) : data.length === 0 ? (
        <div className="mt-4 rounded-[var(--radius-card)] border border-dashed border-hair p-5 text-center">
          <Scale size={22} className="mx-auto text-neutral-500" />
          <p className="mt-2 text-sm font-semibold">Henüz tartı kaydı yok</p>
          <p className="mt-1 text-sm text-neutral-400">İlk kilonu gir, grafik burada çizilsin.</p>
          <button
            type="button"
            onClick={() => open("weight")}
            className="mt-3 inline-flex min-h-11 items-center gap-1.5 rounded-full bg-accent px-5 text-sm font-semibold text-accentink"
          >
            <Plus size={16} /> Kilo gir
          </button>
        </div>
      ) : (
        <>
          <div className="mt-3 flex flex-wrap items-end justify-between gap-x-4 gap-y-2">
            <div className="flex items-baseline gap-1.5">
              <span className="num text-[40px] leading-none">{current != null ? kg(current) : "—"}</span>
              <span className="text-base font-semibold text-neutral-500">kg</span>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              {change != null && (
                <span className="rounded-full bg-card2 px-3 py-1.5 text-xs font-semibold text-neutral-300">
                  {change === 0 ? "Değişim yok" : `${change > 0 ? "+" : "−"}${kg(Math.abs(change))} kg`}
                  <span className="font-normal text-neutral-500"> · {days} gün</span>
                </span>
              )}
              {target != null && current != null && (
                <span className="rounded-full bg-card2 px-3 py-1.5 text-xs font-semibold text-neutral-300">
                  Hedef {kg(target)} kg
                  <span className="font-normal text-neutral-500"> · {current === target ? "tamam" : `${kg(Math.abs(current - target))} kg ${current > target ? "kaldı" : "geride"}`}</span>
                </span>
              )}
            </div>
          </div>

          <div className="mt-4 h-40 w-full">
            {data.length === 1 ? (
              <div className="flex h-full items-center justify-center rounded-[var(--radius-card)] bg-card2 px-4 text-center text-sm text-neutral-400">
                Çizgi için bir tartı daha lazım. Bir sonrakini girince grafik belirir.
              </div>
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart data={data} margin={{ top: 6, right: 6, left: 6, bottom: 0 }}>
                  <defs>
                    <linearGradient id="weightFill" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="0%" stopColor="var(--color-flow)" stopOpacity={0.35} />
                      <stop offset="100%" stopColor="var(--color-flow)" stopOpacity={0} />
                    </linearGradient>
                  </defs>
                  <XAxis dataKey="label" fontSize={11} stroke="var(--color-muted)" tickLine={false} axisLine={false} interval="preserveStartEnd" minTickGap={32} />
                  <YAxis hide domain={domain} />
                  {target != null && (
                    <ReferenceLine y={target} stroke="var(--color-muted)" strokeDasharray="4 4" strokeOpacity={0.7} />
                  )}
                  <Tooltip
                    content={<WeightTooltip />}
                    cursor={{ stroke: "var(--color-muted)", strokeOpacity: 0.5 }}
                    offset={12}
                    wrapperStyle={{ outline: "none", zIndex: 20 }}
                  />
                  <Area
                    type="monotone"
                    dataKey="kg"
                    stroke="var(--color-flow)"
                    strokeWidth={2.5}
                    fill="url(#weightFill)"
                    dot={data.length <= 31 ? { r: 2.5, fill: "var(--color-flow)", strokeWidth: 0 } : false}
                    activeDot={{ r: 5, strokeWidth: 0 }}
                  />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </div>

          <div className="mt-3 flex justify-center">
            <Segmented<number> size="sm" value={days} onChange={setDays} options={RANGES} />
          </div>
        </>
      )}
    </section>
  );
}

function WeightTooltip({ active, payload }: { active?: boolean; payload?: Array<{ payload: Point }> }) {
  const p = active ? payload?.[0]?.payload : undefined;
  if (!p) return null;
  return (
    <div className="rounded-2xl border border-hair/70 bg-panel px-3.5 py-2.5 shadow-[var(--shadow-overlay)]">
      <div className="text-xs font-semibold text-neutral-400">{p.full}</div>
      <div className="mt-1 flex items-baseline gap-1">
        <span className="num text-xl text-neutral-100">{kg(p.kg)}</span>
        <span className="text-xs text-neutral-500">kg</span>
      </div>
    </div>
  );
}
