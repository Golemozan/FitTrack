import axios from "axios";
import { useSyncExternalStore } from "react";
import { workoutApi } from "../api/workout";
import type { Session } from "../api/auth";
import type { ExerciseSet, WorkoutSession } from "../types";
import { localDay } from "../utils/day";
import { isUnreachable } from "./connection";
import { readSnapshot, clearSnapshots, saveSnapshot, SESSION_URL, TODAY_URL } from "./snapshots";
import { getItem, removeItem, setItem } from "./storage";

/* ────────────────────────────────────────────────────────────────
   Antrenman kuyruğu. Her değişiklik önce cihaza yazılır, sonra sırayla sunucuya gider.

   İnternet varken de aynı yol: "çevrimdışı mod" diye ayrı bir dal yok, dolayısıyla yalnız salonda
   ortaya çıkan bir hata da yok. Kimlikleri cihaz üretir; cevabı kaybolan istek tekrar gönderilince
   sunucu ikinci satır açmaz.
   ──────────────────────────────────────────────────────────────── */

export type WorkoutOp =
  | { t: "session.create"; id: string; name: string; loggedAt: string }
  | { t: "session.complete"; id: string }
  | { t: "exercise.add"; id: string; workoutSessionId: string; name: string; muscleGroup: string }
  | { t: "exercise.update"; id: string; name: string; muscleGroup: string }
  | { t: "exercise.delete"; id: string }
  | { t: "set.add"; id: string; exerciseId: string; setNumber: number; weightKg: number; reps: number; isCompleted: boolean }
  | { t: "set.update"; id: string; weightKg: number; reps: number; isCompleted: boolean }
  | { t: "set.delete"; id: string };

type Queued = { key: string; op: WorkoutOp; failures?: number };

/** 500 tekrar tekrar geliyorsa o kayıt sunucuyu patlatıyor demektir; arkasındakileri sonsuza dek tutmasın. */
const MAX_SERVER_ERRORS = 10;

/* ---- değişikliği bugünün seansına uygula (tekrar uygulamak zararsız) ---- */

const mapSets = (s: WorkoutSession, f: (x: ExerciseSet) => ExerciseSet): WorkoutSession => ({
  ...s,
  exercises: s.exercises.map((e) => ({ ...e, sets: e.sets.map(f) })),
});

export function applyOp(cur: WorkoutSession | null, op: WorkoutOp): WorkoutSession | null {
  if (op.t === "session.create") {
    if (localDay(new Date(op.loggedAt)) !== localDay()) return cur; // dünden kalan, bugünün ekranına girmez
    if (cur && (cur.id === op.id || cur.exercises.length > 0)) return cur;
    return { id: op.id, name: op.name, loggedAt: op.loggedAt, exercises: [] };
  }
  if (!cur) return cur;
  switch (op.t) {
    case "session.complete":
      return cur.id === op.id ? mapSets(cur, (s) => (s.reps > 0 ? { ...s, isCompleted: true } : s)) : cur;
    case "exercise.add":
      if (cur.id !== op.workoutSessionId || cur.exercises.some((e) => e.id === op.id)) return cur;
      return {
        ...cur,
        exercises: [...cur.exercises, { id: op.id, workoutSessionId: cur.id, name: op.name, muscleGroup: op.muscleGroup, sets: [] }],
      };
    case "exercise.update":
      return { ...cur, exercises: cur.exercises.map((e) => (e.id === op.id ? { ...e, name: op.name, muscleGroup: op.muscleGroup } : e)) };
    case "exercise.delete":
      return { ...cur, exercises: cur.exercises.filter((e) => e.id !== op.id) };
    case "set.add": {
      const { t: _t, ...set } = op;
      return {
        ...cur,
        exercises: cur.exercises.map((e) =>
          e.id === op.exerciseId && !e.sets.some((s) => s.id === op.id) ? { ...e, sets: [...e.sets, set] } : e,
        ),
      };
    }
    case "set.update":
      return mapSets(cur, (s) => (s.id === op.id ? { ...s, weightKg: op.weightKg, reps: op.reps, isCompleted: op.isCompleted } : s));
    case "set.delete":
      return { ...cur, exercises: cur.exercises.map((e) => ({ ...e, sets: e.sets.filter((s) => s.id !== op.id) })) };
  }
}

function send(op: WorkoutOp): Promise<unknown> {
  switch (op.t) {
    case "session.create": return workoutApi.createSession({ id: op.id, name: op.name, loggedAt: op.loggedAt });
    case "session.complete": return workoutApi.completeSession(op.id);
    case "exercise.add": return workoutApi.addExercise({ id: op.id, workoutSessionId: op.workoutSessionId, name: op.name, muscleGroup: op.muscleGroup });
    case "exercise.update": return workoutApi.updateExercise(op.id, { name: op.name, muscleGroup: op.muscleGroup });
    case "exercise.delete": return workoutApi.deleteExercise(op.id);
    case "set.add": return workoutApi.addSet({ id: op.id, exerciseId: op.exerciseId, setNumber: op.setNumber, weightKg: op.weightKg, reps: op.reps, isCompleted: op.isCompleted });
    case "set.update": return workoutApi.updateSet(op.id, { weightKg: op.weightKg, reps: op.reps, isCompleted: op.isCompleted });
    case "set.delete": return workoutApi.deleteSet(op.id);
  }
}

/* ---- kuyruk: kullanıcı başına ayrı, tek doğru kopya depodaki (iki sekme birbirini ezmesin) ---- */

const queueKey = () => `fittrack:outbox:${readSnapshot<Session | null>(SESSION_URL)?.id ?? "anon"}`;

function read(key = queueKey()): Queued[] {
  try {
    return JSON.parse(getItem(key) ?? "[]") as Queued[];
  } catch {
    return [];
  }
}

const listeners = new Set<() => void>();

function write(queue: Queued[], key = queueKey()) {
  if (queue.length === 0) removeItem(key);
  else if (!setItem(key, JSON.stringify(queue))) {
    freeSpace(); // yer açmanın bedeli önbellek; kullanıcının seti değil
    setItem(key, JSON.stringify(queue));
  }
  listeners.forEach((l) => l());
}

/** Önbelleği boşaltır ama oturumu bırakır: kuyruğun adı ondan geliyor. */
function freeSpace() {
  const session = readSnapshot(SESSION_URL);
  clearSnapshots();
  if (session !== undefined) saveSnapshot(SESSION_URL, session);
}

export const pendingCount = () => read().length;
export const clearOutbox = () => write([]);
export const applyPending = (s: WorkoutSession | null) => read().reduce((cur, q) => applyOp(cur, q.op), s);

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => void listeners.delete(listener);
}
export const usePendingCount = () => useSyncExternalStore(subscribe, pendingCount);

export function enqueue(op: WorkoutOp) {
  const queue = read();
  const tail = queue.at(-1);
  // Aynı setin art arda düzeltmeleri tek istek. Yeni anahtar şart: eskisi yoldaysa o biter, bu ayrıca gider.
  if (op.t === "set.update" && tail?.op.t === "set.update" && tail.op.id === op.id) queue.pop();
  queue.push({ key: crypto.randomUUID(), op });
  write(queue);
  void flush();
}

/* ---- gönderim ---- */

/** Sunucu ayakta ama kaydı şu an almıyor (5xx, hız sınırı). Bağlantı hatasından ayrı tutulur. */
let stalled = false;
function setStalled(value: boolean) {
  if (stalled === value) return;
  stalled = value;
  listeners.forEach((l) => l());
}
export const useStalled = () => useSyncExternalStore(subscribe, () => stalled);

type SyncEvents = { drained: () => void; rejected: (message: string) => void };
let events: SyncEvents | null = null;
export function onSync(e: SyncEvents) {
  events = e;
  return () => { if (events === e) events = null; };
}

let running: Promise<void> | null = null;
let again = false;

/** Kuyruğu boşaltmayı dener. Asla fırlatmaz; gönderilemeyen yerinde kalır, sonra yine denenir. */
export function flush(): Promise<void> {
  if (running) {
    again = true; // tam biterken eklenen kayıt 15 sn'lik yoklamayı beklemesin
    return running;
  }
  running = (navigator.locks ? navigator.locks.request("fittrack-outbox", drain).then(() => undefined) : drain())
    .catch(() => undefined)
    .finally(() => {
      running = null;
      if (again) {
        again = false;
        void flush();
      }
    });
  return running;
}

async function drain() {
  const key = queueKey(); // gönderim sürerken kullanıcı değişirse onun kuyruğuna dokunma
  let touched = false;
  let rejected: string | null = null;

  for (let head = read(key)[0]; head && key === queueKey(); head = read(key)[0]) {
    const { key: id, op } = head;
    const drop = () => write(read(key).filter((q) => q.key !== id), key);
    try {
      await send(op);
    } catch (err) {
      const status = axios.isAxiosError(err) ? err.response?.status : undefined;
      if (isUnreachable(err) || status === 401) break;
      if (status === 429) { setStalled(true); break; }
      if (status === undefined || status >= 500) {
        const failures = (head.failures ?? 0) + 1;
        if (failures < MAX_SERVER_ERRORS) {
          write(read(key).map((q) => (q.key === id ? { ...q, failures } : q)), key);
          setStalled(true);
          break;
        }
      }
      // Sunucu bu kaydı kabul etmiyor (sınır aşıldı, başka cihazda silindi). Silinmişi silmek hata sayılmaz.
      if (!(status === 404 && op.t.endsWith(".delete"))) {
        const msg = axios.isAxiosError(err) ? (err.response?.data as { error?: unknown } | undefined)?.error : undefined;
        rejected ??= typeof msg === "string" ? msg : "Bir antrenman kaydı sunucuya yazılamadı.";
      }
      drop();
      touched = true;
      continue;
    }
    // Sunucuda artık var: çevrimdışı açılışta okunacak kopya da bilsin.
    saveSnapshot(TODAY_URL, applyOp(readSnapshot<WorkoutSession | null>(TODAY_URL) ?? null, op));
    drop();
    setStalled(false);
    touched = true;
  }

  if (rejected) events?.rejected(rejected);
  if (touched && read(key).length === 0) events?.drained();
}
