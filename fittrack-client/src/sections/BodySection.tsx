import { useEffect, useMemo, useState } from "react";
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { Pencil, Ruler, Trash2 } from "lucide-react";
import { apiError } from "../api/auth";
import { useProfile, useUpdateProfile } from "../hooks/useCoach";
import { useDeleteMeasurement, useLogMeasurement, useMeasurements } from "../hooks/useMeasurements";
import { useToast } from "../hooks/useToast";
import { useWeightStats } from "../hooks/useWeight";
import { Button, Card, EmptyState, IconButton, Input, ListSkeleton, SectionTitle, Skeleton, fieldCls } from "../components/ui";
import { SectionHeader } from "../components/SectionHeader";
import WeightSection from "./WeightSection";
import type { BodyMeasurement, MeasurementKey } from "../types";

/*
  Vücut takibi: boy · kilo · vücut ölçüleri tek sayfada.
  Üstte özet (BMI ve bel/boy oranı boy olmadan hesaplanamaz, o yüzden boy burada düzenlenir),
  ortada mevcut kilo bölümü, altta mezura ölçüleri.
*/

const METRICS: { key: MeasurementKey; label: string; unit: string }[] = [
  { key: "waistCm", label: "Bel", unit: "cm" },
  { key: "chestCm", label: "Göğüs", unit: "cm" },
  { key: "hipsCm", label: "Kalça", unit: "cm" },
  { key: "neckCm", label: "Boyun", unit: "cm" },
  { key: "armCm", label: "Kol", unit: "cm" },
  { key: "thighCm", label: "Bacak", unit: "cm" },
  { key: "calfCm", label: "Baldır", unit: "cm" },
  { key: "bodyFatPct", label: "Yağ oranı", unit: "%" },
];

const n1 = (v: number) => v.toLocaleString("tr-TR", { maximumFractionDigits: 1 });
const signed = (v: number) => `${v > 0 ? "+" : v < 0 ? "−" : ""}${n1(Math.abs(v))}`;
const todayStr = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};
const dayOf = (iso: string) => iso.slice(0, 10);

export default function BodySection() {
  return (
    <div className="space-y-10">
      <BodyOverview />
      <WeightSection />
      <MeasurementsSection />
    </div>
  );
}

/* ---------------- Özet: boy · kilo · BMI · bel/boy ---------------- */

function bmiLabel(bmi: number) {
  if (bmi < 18.5) return "Zayıf";
  if (bmi < 25) return "Normal";
  if (bmi < 30) return "Fazla kilolu";
  return "Obez";
}

function BodyOverview() {
  const profile = useProfile();
  const update = useUpdateProfile();
  const stats = useWeightStats();
  const measurements = useMeasurements(3650);
  const toast = useToast();
  const [editing, setEditing] = useState(false);
  const [height, setHeight] = useState("");

  const heightCm = profile.data?.heightCm ?? null;
  const weight = stats.data?.currentWeight ?? null;
  const bmi = heightCm && weight != null ? weight / (heightCm / 100) ** 2 : null;
  const lastWaist = [...(measurements.data ?? [])].reverse().find((m) => m.waistCm != null)?.waistCm ?? null;
  const whtr = heightCm && lastWaist != null ? lastWaist / heightCm : null;

  const save = (e: React.FormEvent) => {
    e.preventDefault();
    const h = Number(height);
    if (!height || !(h > 0)) return;
    update.mutate(
      { heightCm: h, targetWeightKg: profile.data?.targetWeightKg ?? null },
      {
        onSuccess: () => {
          toast.success("Boy kaydedildi");
          setEditing(false);
        },
        onError: (err) => toast.error(apiError(err, "Boy kaydedilemedi")),
      }
    );
  };

  const loading = profile.isPending || stats.isPending;

  return (
    <section aria-label="Vücut özeti">
      <SectionHeader icon={Ruler} title="Vücut" />
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {/* Boy — düzenlenebilir tek kutu */}
        <Card className="flex min-w-0 flex-col gap-1">
          <div className="flex items-start justify-between gap-2">
            <span className="text-xs font-medium text-neutral-400">Boy</span>
            {!editing && (
              <IconButton
                icon={Pencil}
                size={14}
                className="-mr-2 -mt-2"
                aria-label="Boyu düzenle"
                onClick={() => {
                  setHeight(heightCm != null ? String(heightCm) : "");
                  setEditing(true);
                }}
              />
            )}
          </div>
          {loading ? (
            <Skeleton className="h-8 w-16" />
          ) : editing ? (
            <form onSubmit={save} className="flex items-center gap-2">
              <input
                type="number"
                inputMode="decimal"
                step="0.5"
                min={50}
                max={260}
                autoFocus
                value={height}
                onChange={(e) => setHeight(e.target.value)}
                aria-label="Boy (cm)"
                className={`${fieldCls} !min-h-10 !w-24 !px-2.5 text-center tabular-nums`}
              />
              <Button type="submit" className="!min-h-10 !px-3" disabled={update.isPending}>Kaydet</Button>
            </form>
          ) : heightCm == null ? (
            <button type="button" onClick={() => setEditing(true)} className="min-h-9 text-left text-sm font-semibold text-accentfg hover:underline">
              Boyunu gir
            </button>
          ) : (
            <span className="num text-2xl text-neutral-100">
              {n1(heightCm)}<span className="ml-1 text-sm text-neutral-400">cm</span>
            </span>
          )}
        </Card>

        <OverviewTile label="Kilo" loading={loading} value={weight == null ? null : n1(weight)} unit="kg" sub={weight == null ? "Henüz kilo yok" : undefined} />
        <OverviewTile
          label="BMI"
          loading={loading}
          value={bmi == null ? null : bmi.toFixed(1)}
          sub={bmi == null ? (heightCm == null ? "Boy gerekli" : "Kilo gerekli") : bmiLabel(bmi)}
        />
        <OverviewTile
          label="Bel / boy"
          loading={loading || measurements.isPending}
          value={whtr == null ? null : whtr.toFixed(2)}
          sub={whtr == null ? (heightCm == null ? "Boy gerekli" : "Bel ölçüsü gerekli") : whtr < 0.5 ? "Sağlıklı aralık (<0,50)" : "0,50 üstü: risk artar"}
        />
      </div>
    </section>
  );
}

function OverviewTile({ label, value, unit, sub, loading }: { label: string; value: string | null; unit?: string; sub?: string; loading: boolean }) {
  return (
    <Card className="flex min-w-0 flex-col gap-1">
      <span className="text-xs font-medium text-neutral-400">{label}</span>
      {loading ? (
        <Skeleton className="h-8 w-16" />
      ) : (
        <span className="num text-2xl text-neutral-100">
          {value ?? "—"}
          {value != null && unit && <span className="ml-1 text-sm text-neutral-400">{unit}</span>}
        </span>
      )}
      {sub && <span className="truncate text-xs text-neutral-400">{sub}</span>}
    </Card>
  );
}

/* ---------------- Mezura ölçüleri ---------------- */

type FormState = Record<MeasurementKey, string>;
const emptyForm = (): FormState =>
  Object.fromEntries(METRICS.map((m) => [m.key, ""])) as FormState;

function MeasurementsSection() {
  const list = useMeasurements(3650);
  const log = useLogMeasurement();
  const toast = useToast();

  const rows = useMemo(() => list.data ?? [], [list.data]);
  const [metric, setMetric] = useState<MeasurementKey>("waistCm");
  const [form, setForm] = useState<FormState>(emptyForm);
  const [notes, setNotes] = useState("");
  const [date, setDate] = useState(todayStr);

  // Seçili güne kayıt varsa formu onunla doldur — aynı güne giriş üzerine yazar, kullanıcı bunu görsün.
  const rowForDate = rows.find((r) => dayOf(r.loggedAt) === date) ?? null;
  // Arka plan yenilemesi aynı veriyi getirince yazılan değerler silinmesin: içerik değişince sıfırla.
  const rowKey = rowForDate ? JSON.stringify(rowForDate) : "";
  useEffect(() => {
    const row = rowForDate;
    if (row) {
      setForm(Object.fromEntries(METRICS.map((m) => [m.key, row[m.key] != null ? String(row[m.key]) : ""])) as FormState);
      setNotes(row.notes ?? "");
    } else {
      setForm(emptyForm());
      setNotes("");
    }
  }, [date, rowKey]);

  const existingForDate = rowForDate != null;
  const filled = METRICS.some((m) => form[m.key].trim() !== "");

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!filled) return;
    const body = Object.fromEntries(
      METRICS.map((m) => [m.key, form[m.key].trim() === "" ? null : Number(form[m.key].replace(",", "."))])
    );
    log.mutate(
      { ...body, notes: notes.trim() || null, loggedAt: date },
      {
        onSuccess: () => toast.success(existingForDate ? "Ölçü güncellendi" : "Ölçü kaydedildi"),
        onError: (err) => toast.error(apiError(err, "Ölçü kaydedilemedi")),
      }
    );
  };

  // Her ölçünün son değeri ve ilk kayda göre farkı.
  const summary = useMemo(
    () =>
      METRICS.map((m) => {
        const vals = rows.filter((r) => r[m.key] != null);
        const first = vals[0]?.[m.key] ?? null;
        const last = vals[vals.length - 1]?.[m.key] ?? null;
        return { ...m, last, change: first != null && last != null && vals.length > 1 ? last - first : null, count: vals.length };
      }),
    [rows]
  );

  const active = METRICS.find((m) => m.key === metric)!;
  const chartData = rows
    .filter((r) => r[metric] != null)
    .map((r) => ({
      date: new Date(r.loggedAt).toLocaleDateString("tr-TR", { day: "numeric", month: "short" }),
      value: r[metric] as number,
    }));

  const grid = "var(--color-rule)";
  const axis = "var(--color-muted)";

  return (
    <section aria-label="Vücut ölçüleri">
      <SectionHeader icon={Ruler} title="Ölçüler" />

      {list.isError ? (
        <Card>
          <EmptyState icon={Ruler} tone="error" title="Ölçüler yüklenemedi">
            {apiError(list.error)}
          </EmptyState>
        </Card>
      ) : (
        <>
          {/* Son değerler — aynı zamanda grafiğin ölçü seçicisi */}
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            {summary.map((s) => {
              const selected = s.key === metric;
              return (
                <button
                  key={s.key}
                  type="button"
                  onClick={() => setMetric(s.key)}
                  aria-pressed={selected}
                  className={`flex min-h-[5.5rem] min-w-0 flex-col justify-between rounded-[var(--radius-card)] border bg-panel p-3.5 text-left shadow-card transition-colors focus-visible:outline focus-visible:outline-2 focus-visible:outline-accentfg ${
                    selected ? "border-accentfg" : "border-hair hover:border-neutral-500"
                  }`}
                >
                  <span className="text-xs font-medium text-neutral-400">{s.label}</span>
                  {list.isPending ? (
                    <Skeleton className="h-7 w-14" />
                  ) : (
                    <span className="num text-xl text-neutral-100">
                      {s.last == null ? "—" : n1(s.last)}
                      {s.last != null && <span className="ml-1 text-xs text-neutral-400">{s.unit}</span>}
                    </span>
                  )}
                  <span className="text-[11px] text-neutral-500">
                    {s.change == null ? (s.count === 1 ? "1 kayıt" : s.count === 0 ? "Kayıt yok" : "Değişim yok") : `${signed(s.change)} ${s.unit === "%" ? "puan" : s.unit} başlangıçtan`}
                  </span>
                </button>
              );
            })}
          </div>

          <div className="mt-4 grid grid-cols-1 gap-4 lg:grid-cols-5">
            {/* Grafik */}
            <Card className="lg:col-span-3">
              <SectionTitle>{active.label} ({active.unit})</SectionTitle>
              {list.isPending ? (
                <Skeleton className="h-56 w-full" />
              ) : chartData.length < 2 ? (
                <EmptyState icon={Ruler} title={chartData.length === 0 ? `${active.label} için kayıt yok` : "Grafik için bir ölçü daha gerekli"}>
                  Haftada bir aynı koşulda (sabah, aç karnına) ölç; çizgi ikinci kayıttan sonra çıkar.
                </EmptyState>
              ) : (
                <div className="h-56 w-full">
                  <ResponsiveContainer width="100%" height="100%">
                    <LineChart data={chartData} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                      <CartesianGrid strokeDasharray="3 3" stroke={grid} />
                      <XAxis dataKey="date" fontSize={11} stroke={axis} tickLine={false} interval={Math.max(0, Math.floor(chartData.length / 5))} />
                      <YAxis domain={["dataMin - 1", "dataMax + 1"]} fontSize={11} stroke={axis} tickLine={false} width={40} allowDecimals />
                      <Tooltip
                        formatter={(v) => [`${n1(Number(v))} ${active.unit}`, active.label]}
                        contentStyle={{
                          background: "var(--color-surface-raised)",
                          color: "var(--color-ink)",
                          border: "1px solid var(--color-border-strong)",
                          borderRadius: "var(--radius-input)",
                          fontSize: 12,
                        }}
                      />
                      <Line type="monotone" dataKey="value" stroke="var(--color-flow)" strokeWidth={2.5} dot={{ r: 3, fill: "var(--color-flow)" }} activeDot={{ r: 5 }} />
                    </LineChart>
                  </ResponsiveContainer>
                </div>
              )}
            </Card>

            {/* Giriş formu */}
            <Card className="lg:col-span-2">
              <SectionTitle>{existingForDate ? "Ölçüyü düzenle" : "Ölçü gir"}</SectionTitle>
              <form onSubmit={submit} className="space-y-3">
                <div className="grid grid-cols-2 gap-2.5">
                  {METRICS.map((m) => (
                    <Input
                      key={m.key}
                      label={`${m.label} (${m.unit})`}
                      type="number"
                      inputMode="decimal"
                      step="0.1"
                      min={0}
                      value={form[m.key]}
                      onChange={(e) => setForm((f) => ({ ...f, [m.key]: e.target.value }))}
                    />
                  ))}
                </div>
                <Input label="Not" value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="İsteğe bağlı" maxLength={500} />
                <Input label="Tarih" type="date" value={date} max={todayStr()} onChange={(e) => setDate(e.target.value || todayStr())} />
                {existingForDate && <p className="text-[11px] text-neutral-500">Bu güne ait kayıt var; kaydedince üzerine yazılır.</p>}
                <Button type="submit" className="w-full" disabled={!filled || log.isPending}>
                  {existingForDate ? "Güncelle" : "Kaydet"}
                </Button>
              </form>
            </Card>
          </div>

          {/* Geçmiş */}
          <Card className="mt-4">
            <SectionTitle>Geçmiş</SectionTitle>
            {list.isPending ? (
              <ListSkeleton rows={3} />
            ) : rows.length === 0 ? (
              <EmptyState icon={Ruler} title="Henüz ölçü yok">
                Mezurayla belini, göğsünü, kolunu ölç ve yukarıdan gir. Kilo aynı kalırken bel incelirse bunu burada görürsün.
              </EmptyState>
            ) : (
              <ul className="divide-y divide-hair">
                {[...rows].reverse().map((r) => (
                  <MeasurementRow key={r.id} row={r} onEdit={() => {
                    setDate(dayOf(r.loggedAt));
                    window.requestAnimationFrame(() => document.querySelector<HTMLElement>("[aria-label='Vücut ölçüleri'] form input")?.focus());
                  }} />
                ))}
              </ul>
            )}
          </Card>
        </>
      )}
    </section>
  );
}

function MeasurementRow({ row, onEdit }: { row: BodyMeasurement; onEdit: () => void }) {
  const del = useDeleteMeasurement();
  const toast = useToast();
  const parts = METRICS.filter((m) => row[m.key] != null);

  return (
    <li className="flex items-center gap-3 py-2.5">
      <div className="min-w-0 flex-1">
        <div className="text-sm font-semibold text-neutral-200">
          {new Date(row.loggedAt).toLocaleDateString("tr-TR", { day: "numeric", month: "long", year: "numeric" })}
        </div>
        <div className="mt-0.5 flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-neutral-400">
          {parts.map((m) => (
            <span key={m.key}>
              {m.label} <span className="num text-neutral-200">{n1(row[m.key] as number)}</span>
              {m.unit === "%" ? "%" : ""}
            </span>
          ))}
          {row.notes && <span className="truncate text-neutral-500">· {row.notes}</span>}
        </div>
      </div>
      <IconButton icon={Pencil} aria-label="Düzenle" onClick={onEdit} />
      <IconButton
        icon={Trash2}
        tone="danger"
        aria-label="Sil"
        disabled={del.isPending}
        onClick={() => {
          if (!window.confirm("Bu günün ölçüsü silinsin mi?")) return;
          del.mutate(row.id, {
            onSuccess: () => toast.success("Ölçü silindi"),
            onError: (err) => toast.error(apiError(err, "Silinemedi")),
          });
        }}
      />
    </li>
  );
}
