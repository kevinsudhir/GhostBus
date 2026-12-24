import { useEffect, useState } from 'react';

type Loaded<T> = { address: string; value: T | null };

/**
 * Loads JSON from an address, and again whenever `version` changes. While that happens the last value stays,
 * because it is still useful. Nothing is loaded while the address is null or the version is undefined.
 */
export function useRefreshed<T>(address: string | null, version: number | undefined) {
  const [loaded, setLoaded] = useState<Loaded<T> | null>(null);

  useEffect(() => {
    if (address === null || version === undefined) {
      return;
    }

    let isCurrent = true;
    fetch(address)
      .then((response) => (response.ok ? (response.json() as Promise<T>) : null))
      .catch(() => null)
      .then((value) => {
        if (isCurrent) {
          setLoaded((last) => ({ address, value: value ?? (last?.address === address ? last.value : null) }));
        }
      });
    return () => {
      isCurrent = false;
    };
  }, [address, version]);

  const current = loaded?.address === address ? loaded : null;
  return { value: current?.value ?? null, hasFailed: current !== null && current.value === null };
}
