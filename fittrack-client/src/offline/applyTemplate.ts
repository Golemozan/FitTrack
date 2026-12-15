import type { QueryClient } from "@tanstack/react-query";
import { templatesApi } from "../api/habits";
import { addExerciseOp, addSetOp, commitOp, createSessionOp, TODAY_KEY } from "../hooks/useWorkout";
import type { ExerciseHistoryItem, WorkoutSession, WorkoutTemplate } from "../types";
import { isOffline, isUnreachable } from "./connection";
import { flush, pendingCount } from "./outbox";
import { readSnapshot } from "./snapshots";

/** Sunucuya giden yüklemenin cevabı kayboldu: uygulanmış da olabilir, olmamış da. */
let uncertain = false;

/**
 * Kayıtlı antrenmanı bugüne yükler. Bağlantı varsa sunucu yapar; yoksa aynı kural cihazda işler:
 * bugünde olan hareket atlanır, ağırlıklar o hareketin son seansından gelir (cihazda kopyası varsa).
 */
export async function applyTemplate(qc: QueryClient, t: WorkoutTemplate): Promise<void> {
  await flush();
  if (!isOffline() && pendingCount() === 0) {
    try {
      await templatesApi.apply(t.id);
      uncertain = false;
    } catch (err) {
      uncertain = isUnreachable(err);
      throw err;
    }
    return;
  }
  // Cihazda da kurulursa, sunucu ilkini uyguladıysa her hareket iki kez görünürdü.
  if (uncertain) throw new Error("Yükleme yarıda kaldı; bağlantı gelince tekrar denenmeli.");

  let session = qc.getQueryData<WorkoutSession | null>(TODAY_KEY);
  if (!session) {
    commitOp(qc, createSessionOp(t.name));
    session = qc.getQueryData<WorkoutSession | null>(TODAY_KEY);
    if (!session) return;
  }
  const sessionId = session.id;
  const present = new Set(session.exercises.map((e) => e.name.toLowerCase()));

  for (const te of [...t.exercises].sort((a, b) => a.sortOrder - b.sortOrder)) {
    if (present.has(te.name.toLowerCase())) continue;
    const history = readSnapshot<ExerciseHistoryItem[]>(`/workout/exercise/${encodeURIComponent(te.name)}/history`) ?? [];
    const last = history.find((h) => h.sessionId !== sessionId && h.sets.length > 0)?.sets ?? [];
    const exercise = addExerciseOp({ workoutSessionId: sessionId, name: te.name, muscleGroup: te.muscleGroup });
    commitOp(qc, exercise);
    for (let n = 1; n <= te.setCount; n++) {
      const prior = last[Math.min(n, last.length) - 1];
      commitOp(qc, addSetOp({
        exerciseId: exercise.id, setNumber: n,
        weightKg: prior?.weightKg ?? 0, reps: prior?.reps ?? te.targetReps, isCompleted: false,
      }));
    }
  }
}
