import { accountApiService } from "./apiTransport";
import frontendEndpoints from "./endpoints-frontend";

async function csrf(): Promise<Record<string,string>> {
  const response = await accountApiService.get(frontendEndpoints.PUBLIC_ACCOUNT_CSRF, undefined, "", false, "no-store") as { token?: string };
  if (!response?.token) throw new Error("Unable to acquire account CSRF token");
  return { "X-CSRF-TOKEN": response.token };
}

export const travelService = {
  dashboard: () => accountApiService.get(`${frontendEndpoints.TRAVEL}/dashboard`),
  ranges: (query = "") => accountApiService.get(`${frontendEndpoints.TRAVEL}/ranges?query=${encodeURIComponent(query)}`),
  range: (id: string) => accountApiService.get(`${frontendEndpoints.TRAVEL}/ranges/${id}`),
  places: (type?: string, rangeId?: string, query = "") =>
    accountApiService.get(`${frontendEndpoints.TRAVEL}/places?type=${type ?? ""}&rangeId=${encodeURIComponent(rangeId ?? "")}&query=${encodeURIComponent(query)}`),
  place: (id: string) => accountApiService.get(`${frontendEndpoints.TRAVEL}/places/${id}`),
  matches: (rangeId?: string, query = "") =>
    accountApiService.get(`${frontendEndpoints.TRAVEL}/matches?rangeId=${encodeURIComponent(rangeId ?? "")}&query=${encodeURIComponent(query)}`),
  board: (id: string) => accountApiService.get(`${frontendEndpoints.TRAVEL}/matches/${id}/board`),
  async createRange(request: unknown) {
    return accountApiService.post(`${frontendEndpoints.TRAVEL}/ranges`, request, "", await csrf());
  },
  async createPlace(request: unknown) {
    return accountApiService.post(`${frontendEndpoints.TRAVEL}/places`, request, "", await csrf());
  },
  async createMatch(request: unknown) {
    return accountApiService.post(`${frontendEndpoints.TRAVEL}/matches`, request, "", await csrf());
  },
  async upsertIntention(matchId: string, request: unknown) {
    return accountApiService.put(`${frontendEndpoints.TRAVEL}/matches/${matchId}/intentions/mine`, request, "", await csrf());
  },
  async deleteIntention(matchId: string) {
    return accountApiService.Delete(`${frontendEndpoints.TRAVEL}/matches/${matchId}/intentions/mine`);
  },
};
