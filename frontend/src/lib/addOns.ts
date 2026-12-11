import { useEffect, useState } from 'react';
import { api } from '../api';
import type { AddOnInfo } from '../types';

let cache: Promise<AddOnInfo[]> | null = null;

/** DriveMate's fixed list of paid extras (owners tick the ones their car has and set the price). Loaded once. */
export function useAddOnCatalog(): AddOnInfo[] {
  const [list, setList] = useState<AddOnInfo[]>([]);
  useEffect(() => {
    cache ??= api.get<AddOnInfo[]>('/vehicles/add-ons').catch(() => { cache = null; return []; });
    let alive = true;
    void cache.then((l) => { if (alive) setList(l); });
    return () => { alive = false; };
  }, []);
  return list;
}
