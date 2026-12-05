import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { measurementsApi } from "../api/measurements";
import type { LogMeasurementRequest } from "../types";

export function useMeasurements(days = 365) {
  return useQuery({ queryKey: ["measurements", days], queryFn: () => measurementsApi.list(days) });
}

export function useLogMeasurement() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: LogMeasurementRequest) => measurementsApi.log(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["measurements"] }),
  });
}

export function useDeleteMeasurement() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => measurementsApi.remove(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["measurements"] }),
  });
}
