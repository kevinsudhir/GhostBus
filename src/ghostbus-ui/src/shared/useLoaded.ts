import { useEffect, useState } from 'react';
import { getData } from './getData';

export type Loaded<T> = { state: 'loading' } | { state: 'failed' } | { state: 'ready'; value: T };

/** Loads JSON from an address, or waits while it is null. */
export function useLoaded<T>(address: string | null): Loaded<T> {
  const [result, setResult] = useState<{ address: string; loaded: Loaded<T> } | null>(null);

  useEffect(() => {
    if (address === null) {
      return;
    }

    let isCurrent = true;
    const show = (loaded: Loaded<T>) => isCurrent && setResult({ address, loaded });
    getData(address)
      .then(async (response) =>
        show(response.ok ? { state: 'ready', value: (await response.json()) as T } : { state: 'failed' }),
      )
      .catch(() => show({ state: 'failed' }));
    return () => {
      isCurrent = false;
    };
  }, [address]);

  return result !== null && result.address === address ? result.loaded : { state: 'loading' };
}
