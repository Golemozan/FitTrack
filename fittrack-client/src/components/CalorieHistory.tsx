import { useMemo } from "react";
import {
  Bar,
  CartesianGrid,
  ComposedChart,
  Line,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { useNutritionHistory } from "../hooks/useNutrition";
import { useGoals } from "../hooks/useGoals";
import { Card, EmptyState, Skeleton } from "./ui";
import type { DailyNutritionSummary } from "../types";

interface ChartPoint {
  date: string;
  fullDate: string;
  isoDate: string;
  calories: number;
  protein: number;
  carbs: number;
  fat: number;
  mealCount: number;
  ma7: number | null;
  aboveGoal: number;
  belowGoal: number;
}

/** 7-day simple moving average; null for first 6 points. */
function computeMA7(data: DailyNutritionSummary[]): (number | null)[] {
  return data.map((_, i) => {
    if (i < 6) return null;
    const slice = data.slice(i - 6, i + 1);
    return slice.reduce((s, d) => s + d.totalCalories, 0) / 7;
  });
}

interface Props {
  days: number;
  onSelectDay?: (date: string) => void;
  selectedDate?: string | null;
}

export default function CalorieHistory({ days, onSelectDay }: Props) {
  const history = useNutritionHistory(days);
  const goals = useGoals();

  const goal = goals.data?.calorieGoal ?? 0;

  const chartData: ChartPoint[] = useMemo(() => {
    if (!history.data) return [];
    const ma7 = computeMA7(history.data);
    return history.data.map((d, i) => {
      const above = d.totalCalories >= goal ? d.totalCalories : 0;
      const below = d.totalCalories < goal ? d.totalCalories : 0;
      const dateStr = d.date.toString().split("T")[0]; // YYYY-MM-DD
      return {
        date: new Date(d.date).toLocaleDateString("tr-TR", { day: "numeric", month: "short" }),
        fullDate: new Date(d.date).toLocaleDateString("tr-TR", { day: "numeric", month: "long", weekday: "short" }),
        isoDate: dateStr,
        calories: d.totalCalories,
        protein: d.totalProtein,
        carbs: d.totalCarbs,
        fat: d.totalFat,
        mealCount: d.mealCount,
        ma7: ma7[i],
        aboveGoal: above,
        belowGoal: below,
      };
    });
  }, [history.data, goal]);

  const grid = "var(--color-rule)";
  const axis = "var(--color-muted)";

  if (history.isLoading) return <Skeleton className="h-64 w-full" />;

  if (chartData.length === 0) {
    return (
      <Card>
        <EmptyState>Henüz yemek kaydı yok. Birkaç gün log yaptıktan sonra grafik burada belirecek.</EmptyState>
      </Card>
    );
  }

  return (
    <div className="h-72 w-full">
      <ResponsiveContainer width="100%" height="100%">
        <ComposedChart data={chartData} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
          <CartesianGrid strokeDasharray="3 3" stroke={grid} />
          {goal > 0 && (
            <ReferenceLine
              y={goal}
              stroke="var(--color-move)"
              strokeDasharray="6 3"
              strokeOpacity={0.6}
              label={{
                value: `hedef ${goal}`,
                position: "insideTopRight",
                fontSize: 10,
                fill: "var(--color-move)",
              }}
            />
          )}
          <XAxis
            dataKey="date"
            fontSize={11}
            stroke={axis}
            tickLine={false}
            interval={Math.max(0, Math.floor(chartData.length / 6))}
          />
          <YAxis
            fontSize={11}
            stroke={axis}
            tickLine={false}
            width={44}
          />
          <Tooltip
            content={<CustomTooltip goal={goal} />}
            cursor={{ fill: "var(--color-rule)", fillOpacity: 0.35 }}
            offset={14}
            position={{ y: 0 }}
            wrapperStyle={{ outline: "none", zIndex: 20 }}
          />
          {/* Dual-color bars: above goal = accent orange, below goal = green */}
          <Bar
            dataKey="aboveGoal"
            name="Hedef üstü"
            stackId="cal"
            fill="var(--color-danger)"
            radius={[3, 3, 0, 0]}
            maxBarSize={32}
            onClick={(data: any) => onSelectDay?.(data?.isoDate)}
            cursor="pointer"
            opacity={0.85}
          />
          <Bar
            dataKey="belowGoal"
            name="Hedef altı"
            stackId="cal"
            fill="var(--color-success)"
            radius={[3, 3, 0, 0]}
            maxBarSize={32}
            onClick={(data: any) => onSelectDay?.(data?.isoDate)}
            cursor="pointer"
            opacity={0.85}
          />
          {/* 7-day moving average line */}
          <Line
            type="monotone"
            dataKey="ma7"
            name="7 günlük ort."
            stroke="var(--color-protein)"
            strokeWidth={2}
            strokeDasharray="4 3"
            dot={false}
            connectNulls
          />
        </ComposedChart>
      </ResponsiveContainer>
    </div>
  );
}

const kcal = (n: number) => Math.round(n).toLocaleString("tr-TR");

/** Hover card: date + meal count, big kcal, goal delta chip, macro split bar and rows, 7-day average. */
function CustomTooltip({
  active,
  payload,
  goal,
}: {
  active?: boolean;
  payload?: any[];
  goal: number;
}) {
  if (!active || !payload?.length) return null;
  const d = payload[0]?.payload as ChartPoint | undefined;
  if (!d) return null;

  const diff = goal > 0 ? Math.round(d.calories - goal) : 0;
  // Share of calories by macro (4/4/9 kcal per g) for the split bar.
  const pK = d.protein * 4;
  const cK = d.carbs * 4;
  const fK = d.fat * 9;
  const total = pK + cK + fK;
  const macros = [
    { label: "Protein", g: d.protein, kcal: pK, bar: "bg-pro", text: "text-pro" },
    { label: "Karbonhidrat", g: d.carbs, kcal: cK, bar: "bg-carb", text: "text-carb" },
    { label: "Yağ", g: d.fat, kcal: fK, bar: "bg-fat", text: "text-fat" },
  ];

  return (
    <div className="w-56 rounded-2xl border border-hair/70 bg-panel p-3.5 text-neutral-100 shadow-[var(--shadow-overlay)]">
      <div className="flex items-center justify-between gap-2">
        <span className="text-xs font-semibold text-neutral-300">{d.fullDate}</span>
        <span className="rounded-full bg-card2 px-2 py-0.5 text-[11px] font-medium text-neutral-400">
          {d.mealCount} öğün
        </span>
      </div>

      <div className="mt-2.5 flex items-baseline gap-1.5">
        <span className="num text-[28px] leading-none text-neutral-100">{kcal(d.calories)}</span>
        <span className="text-xs text-neutral-500">kcal</span>
      </div>

      {goal > 0 && (
        <div
          className={`mt-2 inline-flex items-center rounded-full px-2.5 py-1 text-[11px] font-semibold ${
            diff > 0 ? "bg-danger/15 text-danger" : diff < 0 ? "bg-success/15 text-success" : "bg-card2 text-neutral-300"
          }`}
        >
          {diff === 0 ? "Hedefte" : `Hedefin ${kcal(Math.abs(diff))} kcal ${diff > 0 ? "üstünde" : "altında"}`}
        </div>
      )}

      {total > 0 && (
        <div className="mt-3.5 flex h-1.5 gap-0.5 overflow-hidden rounded-full" aria-hidden="true">
          {macros.map((m) => (
            <span key={m.label} className={`${m.bar} h-full rounded-full`} style={{ width: `${(m.kcal / total) * 100}%` }} />
          ))}
        </div>
      )}

      <ul className={`${total > 0 ? "mt-3" : "mt-3.5"} space-y-1.5`}>
        {macros.map((m) => (
          <li key={m.label} className="flex items-center gap-2 text-[13px]">
            <span className={`${m.bar} h-2 w-2 shrink-0 rounded-full`} aria-hidden="true" />
            <span className="flex-1 text-neutral-400">{m.label}</span>
            <span className={`num font-semibold ${m.text}`}>{Math.round(m.g)} g</span>
          </li>
        ))}
      </ul>

      {d.ma7 != null && (
        <div className="mt-3 flex items-center justify-between border-t border-hair/70 pt-2.5 text-[12px]">
          <span className="text-neutral-500">7 günlük ort.</span>
          <span className="num font-semibold text-neutral-200">{kcal(d.ma7)} kcal</span>
        </div>
      )}
    </div>
  );
}
