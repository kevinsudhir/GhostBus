import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import type { LiveSnapshot, LiveUpdate } from '../shared/types';
import type { LiveConnection } from './liveStore';

const LONGEST_WAIT_MS = 5_000;

export const waitBeforeRetry = (retries: number) => Math.min(LONGEST_WAIT_MS, 1_000 * 2 ** retries);

export function createHubConnection(address = '/hubs/city'): LiveConnection {
  const hub = new HubConnectionBuilder()
    .withUrl(address)
    .withAutomaticReconnect({
      // Never gives up, so a map left open recovers by itself.
      nextRetryDelayInMilliseconds: ({ previousRetryCount }) => waitBeforeRetry(previousRetryCount),
    })
    .configureLogging(LogLevel.Error)
    .build();

  const connection: LiveConnection = {
    update: () => {},
    reconnecting: () => {},
    reconnected: () => {},
    start: () => hub.start(),
    getSnapshot: () => hub.invoke<LiveSnapshot>('GetSnapshot'),
    stop: () => hub.stop(),
  };
  hub.on('update', (update: LiveUpdate) => connection.update(update));
  hub.onreconnecting(() => connection.reconnecting());
  hub.onreconnected(() => connection.reconnected());
  return connection;
}
