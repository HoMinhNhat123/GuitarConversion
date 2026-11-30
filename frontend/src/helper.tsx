/** An API call failed. `message` is the server's explanation when it sent one, ready to show to the user. */
export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

/**
 * Calls an API endpoint and returns its JSON body.
 * Error responses become an ApiError carrying the ProblemDetails `detail`, so callers can show it as-is.
 */
export const runBasicApi = async <T = unknown>(endpoint: string, method: string = 'GET', init: RequestInit = {}): Promise<T> => {
  let apiRes: Response
  try {
    apiRes = await fetch(endpoint, { ...init, method })
  } catch {
    throw new ApiError('Could not reach the server. Is the backend running?', 0)
  }

  if (!apiRes.ok) {
    const err = await apiRes.json().catch(() => ({}))
    throw new ApiError(err.detail || err.title || err.error || `Request failed (HTTP ${apiRes.status})`, apiRes.status)
  }

  if (apiRes.status === 204) {
    return undefined as T
  }

  return (await apiRes.json()) as T
}
