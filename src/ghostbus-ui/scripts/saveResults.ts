/**
 * Saves every answer that the build without a server needs, taken from a running copy of the recorded demo.
 *
 *   npm run results -- http://localhost:8080          saves them
 *   npm run results -- http://localhost:8080 --check  fails when the saved ones differ from what the code does now
 */
import { readFile, writeFile } from 'node:fs/promises';
import { isDeepStrictEqual } from 'node:util';
import { gunzipSync, gzipSync } from 'node:zlib';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { partAddress, partCount } from '../src/replay/replayParts.ts';
import type { Line, LiveSnapshot, ProblemRoutes, ReplayRun, ReplaySeries } from '../src/shared/types.ts';

const FILE = new URL('../../../data/demo/results.json.gz', import.meta.url);
const TOGETHER = 6;

const [server, option] = process.argv.slice(2);
if (!server) {
  throw new Error('Give the address of a running demo, for example http://localhost:8080.');
}

const results: Record<string, unknown> = {};

async function ask<T>(address: string): Promise<T> {
  const response = await fetch(new URL(address, server));
  if (!response.ok) {
    throw new Error(`${address} answered ${response.status}.`);
  }
  // Five decimals of a degree are about a metre, which is closer than a bus is wide.
  return JSON.parse(await response.text(), (_, value: unknown) =>
    typeof value === 'number' ? Number(value.toFixed(5)) : value,
  ) as T;
}

async function readCity(run: ReplayRun): Promise<LiveSnapshot> {
  const hub = new HubConnectionBuilder()
    .withUrl(new URL('/hubs/city', server).href)
    .configureLogging(LogLevel.Error)
    .build();
  await hub.start();
  const { city, bounds, mode } = await hub.invoke<LiveSnapshot>('GetSnapshot');
  await hub.stop();
  if (mode !== 'recorded') {
    throw new Error('This server shows live data. Only the recording can be saved.');
  }
  return { seq: 0, at: run.from, now: run.from, mode, city, bounds, buses: [], recent: {}, alerts: [], notice: null };
}

const [found] = await ask<ReplayRun[]>('/api/replay/runs');
if (!found) {
  throw new Error('The replay is not ready yet. Try again in a minute.');
}

// The server makes up a new ID each time, so the saved one is always the same.
const run = { ...found, id: 'recording' };
results['/api/city'] = await readCity(run);
results['/api/replay/runs'] = [run];
results[`/api/replay/${run.id}/alerts`] = await ask(`/api/replay/${found.id}/alerts`);

const lineIds = new Set<string>();
for (let index = 0; index < partCount(run); index++) {
  const part = await ask<ReplaySeries[]>(partAddress(found, index));
  results[partAddress(run, index)] = part;
  part.forEach(({ lineId }) => lineId !== null && lineIds.add(lineId));
}

const ghosts = results[`/api/replay/${run.id}/alerts`] as { ghost: { lineId: string } | null }[];
ghosts.forEach(({ ghost }) => ghost && lineIds.add(ghost.lineId));

const addresses = [...lineIds].map((id) => `/api/lines/${encodeURIComponent(id)}`);
for (let first = 0; first < addresses.length; first += TOGETHER) {
  await Promise.all(
    addresses.slice(first, first + TOGETHER).map(async (address) => {
      results[address] = await ask<Line>(address);
    }),
  );
}

const problems = await ask<ProblemRoutes>('/api/routes/problems');
results['/api/routes/problems'] = { ...problems, dates: [problems.date] };
for (const { routeId } of problems.routes) {
  const address = `/api/routes/${encodeURIComponent(routeId)}/days/${problems.date}`;
  results[address] = await ask(address);
}

if (option === '--check') {
  const saved = JSON.parse(gunzipSync(await readFile(FILE)).toString()) as Record<string, unknown>;
  const all = new Set([...Object.keys(saved), ...Object.keys(results)]);
  const changed = [...all].filter((address) => !isDeepStrictEqual(saved[address], results[address]));
  if (changed.length > 0) {
    console.error(
      `${changed.length} of ${all.size} saved answers are out of date:\n${changed.slice(0, 20).join('\n')}`,
    );
    process.exit(1);
  }
  console.log(`All ${all.size} saved answers match what the code does now.`);
} else {
  const sorted = Object.fromEntries(Object.entries(results).sort(([a], [b]) => (a < b ? -1 : 1)));
  await writeFile(FILE, gzipSync(JSON.stringify(sorted), { level: 9 }));
  console.log(`Saved ${Object.keys(sorted).length} answers.`);
}
