import { useMemo } from "react";
import { useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { workoutApi } from "../api/workout";
import { isUnreachable } from "../offline/connection";
import { applyOp, applyPending, enqueue, type WorkoutOp } from "../offline/outbox";
import type {
  AddExerciseRequest,
  AddSetRequest,
  UpdateExerciseRequest,
  UpdateSetRequest,
  WorkoutSession,
} from "../types";

export const TODAY_KEY = ["workout", "today"] as const;

export function useTodaySession() {
  return useQuery({
    queryKey: TODAY_KEY,
    queryFn: async () => {
      let saved: WorkoutSession | null = null;
      try {
        saved = await workoutApi.today();
      } catch (err) {
        if (!isUnreachable(err)) throw err; // ulaşılamıyor ve bugüne ait kopya yok: sıfırdan başlanır
      }
      return applyPending(saved); // sunucunun henüz görmediği değişiklikler ekrandan silinmesin
    },
  });
}

export function useRecentSessions(limit = 10) {
  return useQuery({
    queryKey: ["workout", "sessions", limit],
    queryFn: () => workoutApi.sessions(limit),
  });
}

export function useExerciseCatalog() {
  return useQuery({
    queryKey: ["workout", "catalog"],
    queryFn: workoutApi.catalog,
    staleTime: Infinity,
  });
}

export function useExerciseHistory(name: string, enabled = true) {
  return useQuery({
    queryKey: ["workout", "history", name],
    queryFn: () => workoutApi.history(name),
    enabled: enabled && name.trim().length > 0,
    staleTime: 60_000,
  });
}

/** Değişikliği ekrana hemen, sunucuya kuyruktan yazar (bkz. offline/outbox). */
export function commitOp(qc: QueryClient, op: WorkoutOp) {
  qc.setQueryData<WorkoutSession | null>(TODAY_KEY, (cur) => applyOp(cur ?? null, op));
  enqueue(op);
}

/** `mutate` hemen biter ve başarısız olmaz; sunucunun reddettiği kayıt sonradan toast ile bildirilir. */
function useQueued<V>(toOp: (vars: V) => WorkoutOp) {
  const qc = useQueryClient();
  // toOp modül düzeyinde sabit bir fonksiyon; kimliği değişmez.
  return useMemo(() => ({ mutate: (vars: V) => commitOp(qc, toOp(vars)) }), [qc, toOp]);
}

const newId = () => crypto.randomUUID();

export const createSessionOp = (name: string): WorkoutOp & { t: "session.create" } =>
  ({ t: "session.create", id: newId(), name, loggedAt: new Date().toISOString() });
export const addExerciseOp = (body: AddExerciseRequest): WorkoutOp & { t: "exercise.add" } =>
  ({ t: "exercise.add", ...body, id: newId() });
export const addSetOp = (body: AddSetRequest): WorkoutOp => ({ t: "set.add", ...body, id: newId() });
/** Antrenmanı güne kaydet: tekrarı girilmiş bütün setler tek seferde tamamlanır. */
const completeSessionOp = (id: string): WorkoutOp => ({ t: "session.complete", id });
const updateExerciseOp = ({ id, body }: { id: string; body: UpdateExerciseRequest }): WorkoutOp => ({ t: "exercise.update", id, ...body });
const deleteExerciseOp = (id: string): WorkoutOp => ({ t: "exercise.delete", id });
const updateSetOp = ({ id, body }: { id: string; body: UpdateSetRequest }): WorkoutOp => ({ t: "set.update", id, ...body });
const deleteSetOp = (id: string): WorkoutOp => ({ t: "set.delete", id });

export const useCreateSession = () => useQueued(createSessionOp);
export const useCompleteSession = () => useQueued(completeSessionOp);
export const useAddExercise = () => useQueued(addExerciseOp);
export const useUpdateExercise = () => useQueued(updateExerciseOp);
export const useDeleteExercise = () => useQueued(deleteExerciseOp);
export const useAddSet = () => useQueued(addSetOp);
export const useUpdateSet = () => useQueued(updateSetOp);
export const useDeleteSet = () => useQueued(deleteSetOp);
