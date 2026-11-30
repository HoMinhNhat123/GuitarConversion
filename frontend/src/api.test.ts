import { describe, expect, it } from 'vitest'
import { api } from './api'
import { mockFetch } from './test/mockFetch'

const sheet = { fileId: 'a.pdf', fileName: 'x', kind: 'pdf', size: 1 }

describe('api', () => {
  it.each([
    ['song.pdf', 'newPdf'],
    ['song.PDF', 'newPdf'],
    ['song.musicxml', 'newScore'],
    ['song.mxl', 'newScore']
  ])('uploads %s to %s', async (name, route) => {
    const { calls } = mockFetch([{ method: 'POST', path: new RegExp(`/${route}$`), body: { fileId: 'a.pdf', sheet } }])

    await api.uploadSheet('p1', new File(['data'], name))

    expect(calls[0].url).toBe(`/api/fileHandling/p1/${route}`)
    expect(calls[0].init?.body).toBeInstanceOf(FormData)
  })

  it('sends conversion settings as JSON', async () => {
    const { calls } = mockFetch([{ method: 'POST', path: '/api/conversions/p1', body: {} }])
    const settings = { tuning: 'drop-d', capo: 2, difficulty: 'beginner' as const, transpose: null, allowKeyChange: false }

    await api.startConversion('p1', 's1.musicxml', settings)

    expect(JSON.parse(String(calls[0].init?.body))).toEqual({ sheetId: 's1.musicxml', settings })
  })

  it('escapes ids in URLs', () => {
    expect(api.sheetUrl('p/1', '../x')).toBe('/api/fileHandling/p%2F1/..%2Fx')
  })
})
