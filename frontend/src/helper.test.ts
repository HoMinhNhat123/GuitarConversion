import { describe, expect, it, vi } from 'vitest'
import { ApiError, runBasicApi } from './helper'
import { mockFetch } from './test/mockFetch'

describe('runBasicApi', () => {
  it('returns the JSON body', async () => {
    mockFetch([{ path: '/api/thing', body: { ok: true } }])

    await expect(runBasicApi('/api/thing')).resolves.toEqual({ ok: true })
  })

  it('surfaces the server explanation from ProblemDetails', async () => {
    mockFetch([{ method: 'POST', path: '/api/thing', status: 400, body: { title: 'Bad Request', detail: 'The file is empty.' } }])

    const error = (await runBasicApi('/api/thing', 'POST').catch((e: unknown) => e)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.message).toBe('The file is empty.')
    expect(error.status).toBe(400)
  })

  it('falls back to the status code when there is no explanation', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('oops', { status: 502 })))

    await expect(runBasicApi('/api/thing')).rejects.toThrow('Request failed (HTTP 502)')
  })

  it('explains network failures', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Promise.reject(new TypeError('Failed to fetch'))))

    await expect(runBasicApi('/api/thing')).rejects.toThrow('Could not reach the server')
  })

  it('handles 204 No Content', async () => {
    mockFetch([{ method: 'DELETE', path: '/api/thing', status: 204 }])

    await expect(runBasicApi('/api/thing', 'DELETE')).resolves.toBeUndefined()
  })
})
