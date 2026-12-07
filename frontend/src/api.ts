// One place for every call to the ASP.NET Core API.
// Vite forwards /api/... to the server (see vite.config.ts), so we use relative URLs.

const TOKEN_KEY = 'drivemate.token';

// While a super admin "views as" someone, their own token waits here so they can switch back.
const SUPER_TOKEN_KEY = 'drivemate.superToken';

export const tokenStore = {
  get: () => localStorage.getItem(TOKEN_KEY),
  set: (token: string) => localStorage.setItem(TOKEN_KEY, token),
  clear: () => { localStorage.removeItem(TOKEN_KEY); localStorage.removeItem(SUPER_TOKEN_KEY); },
  getSuper: () => localStorage.getItem(SUPER_TOKEN_KEY),
  setSuper: (token: string) => localStorage.setItem(SUPER_TOKEN_KEY, token),
  clearSuper: () => localStorage.removeItem(SUPER_TOKEN_KEY),
};

/** An error with a readable message taken from the API's ProblemDetails body. */
export class ApiError extends Error {
  readonly status: number;
  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

interface ProblemDetails {
  title?: string;
  errors?: Record<string, string[]>;
}

function authHeaders(): Record<string, string> {
  const token = tokenStore.get();
  return token ? { Authorization: `Bearer ${token}` } : {}; // the JWT "ID card"
}

// ---- "The server is waking up" ----
// The free Render plan puts the API to sleep when idle; the first request then takes 30-60 s.
// We count requests that are still running after SLOW_MS so the app can show a friendly banner
// (components/ServerWakeBanner.tsx) instead of leaving people staring at "Loading…".
const SLOW_MS = 4000;
let slowCount = 0;
const slowListeners = new Set<() => void>();
const setSlow = (delta: number) => { slowCount += delta; slowListeners.forEach((l) => l()); };

export const slowRequests = {
  /** How many requests have been waiting longer than 4 seconds right now. */
  get: () => slowCount,
  subscribe: (listener: () => void) => { slowListeners.add(listener); return () => { slowListeners.delete(listener); }; },
};

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json', ...authHeaders() };
  // FormData (file uploads) sets its own Content-Type with a "boundary", so we leave it alone.
  const isForm = body instanceof FormData;
  if (body !== undefined && !isForm) headers['Content-Type'] = 'application/json';

  let slow = false;
  const timer = setTimeout(() => { slow = true; setSlow(+1); }, SLOW_MS);
  let res: Response;
  try {
    res = await fetch(`/api${path}`, {
      method,
      headers,
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    });
  } catch {
    // fetch only throws when there is no answer at all (offline, server down).
    throw new ApiError(0, "Can't reach DriveMate. Check your internet connection and try again.");
  } finally {
    clearTimeout(timer);
    if (slow) setSlow(-1);
  }
  await throwIfError(res);
  return (res.status === 204 ? undefined : await res.json()) as T;
}

async function throwIfError(res: Response): Promise<void> {
  // 502/503/504 come from the hosting gateway while the API is starting, not from our own code.
  if (res.status === 502 || res.status === 503 || res.status === 504) {
    throw new ApiError(res.status, 'DriveMate is starting up. Please try again in a few seconds.');
  }
  if (!res.ok) {
    // ASP.NET Core sends errors as ProblemDetails: { title, errors: { field: [messages] } }.
    const problem = (await res.json().catch(() => ({}))) as ProblemDetails;
    const fieldErrors = problem.errors ? Object.values(problem.errors).flat() : [];
    const message = fieldErrors.length > 0 ? fieldErrors.join(' ') : problem.title ?? `Request failed (${res.status})`;
    throw new ApiError(res.status, message);
  }
}

/** Builds "?a=1&b=2", skipping empty values. */
export function queryString(params: Record<string, string | number | string[] | undefined | null>): string {
  const q = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    // A list is sent as repeated keys (features=A&features=B), which ASP.NET binds to a List.
    if (Array.isArray(value)) value.forEach((v) => q.append(key, v));
    else if (value !== undefined && value !== null && value !== '') q.set(key, String(value));
  }
  const s = q.toString();
  return s ? `?${s}` : '';
}

export const api = {
  get: <T>(path: string) => request<T>('GET', path),
  post: <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {}),
  put: <T>(path: string, body: unknown) => request<T>('PUT', path, body),
  del: <T = void>(path: string) => request<T>('DELETE', path),

  /** Uploads one photo. Pass bookingId for trip photos. Returns the new file's id. */
  upload: (file: Blob, fileName: string, bookingId?: number) => {
    const form = new FormData();
    form.append('file', file, fileName);
    if (bookingId !== undefined) form.append('bookingId', String(bookingId));
    return request<{ id: string }>('POST', '/files', form);
  },

  /**
   * Private photos need the login token, but <img src> can't send headers.
   * So we download the image with fetch and turn it into a temporary "blob:" URL.
   */
  imageUrl: async (fileId: string) => {
    const res = await fetch(`/api/files/${fileId}`, { headers: authHeaders() });
    await throwIfError(res);
    return URL.createObjectURL(await res.blob());
  },
};
