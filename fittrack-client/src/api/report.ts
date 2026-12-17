import api from "./axios";

export const reportApi = {
  // Uzun dönemde sunucu onlarca sayfa dizer; genel 8 sn'lik zaman aşımı yetmez.
  pdf: (days: number) =>
    api.get<Blob>("/report/pdf", { params: { days }, responseType: "blob", timeout: 90_000 }).then((r) => r.data),
};
