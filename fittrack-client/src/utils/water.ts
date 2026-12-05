import type { Habit } from "../types";

/** Bardak boyu girilmemiş su alışkanlığı için varsayılan (su bardağı). Sunucuyla aynı. */
export const DEFAULT_GLASS_ML = 200;

/** Seçilebilir bardak boyları: su bardağı, büyük bardak, kupa/kutu, yarım litrelik şişe. */
export const GLASS_SIZES = [200, 250, 330, 500];

/** Bir birimin hacmi (ml); hacmi olmayan alışkanlık için null. */
export function glassMl(h: Pick<Habit, "icon" | "amountMl">): number | null {
  return h.amountMl ?? (h.icon === "water" ? DEFAULT_GLASS_ML : null);
}

/** 1600 → "1,6 L", 350 → "0,35 L". */
export function liters(ml: number): string {
  return `${(ml / 1000).toLocaleString("tr-TR", { maximumFractionDigits: 2 })} L`;
}
