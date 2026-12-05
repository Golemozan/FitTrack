import api from "./axios";
import type { BodyMeasurement, LogMeasurementRequest } from "../types";

export const measurementsApi = {
  list: (days = 365) =>
    api.get<BodyMeasurement[]>("/measurements", { params: { days } }).then((r) => r.data),

  log: (body: LogMeasurementRequest) =>
    api.post<BodyMeasurement>("/measurements", body).then((r) => r.data),

  remove: (id: string) => api.delete(`/measurements/${id}`).then((r) => r.data),
};
