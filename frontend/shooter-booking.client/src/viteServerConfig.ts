export interface BookingViteEnvironment {
  PORT?: string;
  ASPNETCORE_URLS?: string;
}

export function getBookingViteServerSettings(environment: BookingViteEnvironment) {
  const port = environment.PORT ? Number(environment.PORT) : 5181;
  if (!Number.isInteger(port) || port < 1 || port > 65535)
    throw new Error(`PORT must be valid; received "${environment.PORT}".`);
  const targets = (environment.ASPNETCORE_URLS ?? "https://localhost:7225")
    .split(";")
    .map(value => {
      try { return new URL(value.trim().replace(/^(https?:\/\/)(\*|\+|0\.0\.0\.0)(?=:)/i, "$1localhost")); }
      catch { return null; }
    })
    .filter((value): value is URL => value !== null);
  const target = targets.find(value => value.protocol === "https:") ?? targets.find(value => value.protocol === "http:");
  if (!target) throw new Error("ASPNETCORE_URLS must contain an absolute HTTP or HTTPS listener.");
  return { port, apiTarget: target.origin };
}
