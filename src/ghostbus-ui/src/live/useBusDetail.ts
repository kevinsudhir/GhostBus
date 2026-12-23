import { useEffect, useState } from 'react';
import type { BusDetail } from '../shared/types';

type Loaded = { id: string; detail: BusDetail | null };

/** Loads a bus's next stops and trail, and again whenever it reports a new position. */
export function useBusDetail(id: string | null, reportedAt: number | undefined) {
  const [loaded, setLoaded] = useState<Loaded | null>(null);

  useEffect(() => {
    if (id === null || reportedAt === undefined) {
      return;
    }

    let isCurrent = true;
    fetch(`/api/buses/${encodeURIComponent(id)}`)
      .then((response) => (response.ok ? (response.json() as Promise<BusDetail>) : null))
      .catch(() => null)
      .then((detail) => {
        if (isCurrent) {
          // After a failed refresh, the last details are still useful.
          setLoaded((previous) => ({ id, detail: detail ?? (previous?.id === id ? previous.detail : null) }));
        }
      });
    return () => {
      isCurrent = false;
    };
  }, [id, reportedAt]);

  const current = loaded?.id === id ? loaded : null;
  return { detail: current?.detail ?? null, hasFailed: current !== null && current.detail === null };
}
