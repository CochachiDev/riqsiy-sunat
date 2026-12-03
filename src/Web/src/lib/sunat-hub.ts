import { HubConnectionBuilder, LogLevel, type HubConnection } from "@microsoft/signalr";
import { getAccessToken } from "./api-client";
import type { SunatJobProgressEvent } from "./types";

const API_BASE = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5100";

export function createSunatProgressConnection(
  onProgress: (evt: SunatJobProgressEvent) => void
): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl(`${API_BASE}/hubs/sunat`, {
      accessTokenFactory: () => getAccessToken() ?? "",
    })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  connection.on("JobProgress", (evt: SunatJobProgressEvent) => {
    onProgress(evt);
  });

  return connection;
}
