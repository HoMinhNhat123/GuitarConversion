import { describe, expect, it } from 'vitest'
import { describeTransposition, downloadName, formatSize } from './format'

describe('format helpers', () => {
  it.each([
    [0, 'Original pitch'],
    [-12, '1 octave lower'],
    [24, '2 octaves higher'],
    [2, 'Up 2 semitones'],
    [-1, 'Down 1 semitone']
  ])('describes a transposition of %i', (semitones, text) => {
    expect(describeTransposition(semitones)).toBe(text)
  })

  it('builds safe download names', () => {
    expect(downloadName('Ode to Joy.musicxml', 'txt')).toBe('Ode to Joy (guitar).txt')
    expect(downloadName('../../evil<script>.pdf', 'musicxml')).toBe('evilscript (guitar).musicxml')
    expect(downloadName('.pdf', 'txt')).toBe('arrangement (guitar).txt')
  })

  it('formats file sizes', () => {
    expect(formatSize(512)).toBe('512 B')
    expect(formatSize(64 * 1024)).toBe('64 KB')
    expect(formatSize(3.5 * 1024 * 1024)).toBe('3.5 MB')
  })
})
