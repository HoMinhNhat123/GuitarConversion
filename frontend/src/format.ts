import type { ConversionJob, ConversionStatus, Difficulty } from './projectType'

export const difficultyInfo: Record<Difficulty, { label: string; description: string }> = {
  beginner: { label: 'Beginner', description: 'Melody and bass, open position, small stretches.' },
  intermediate: { label: 'Intermediate', description: 'Up to four-note chords, frets 0–12.' },
  advanced: { label: 'Advanced', description: 'Full harmony, wider stretches, frets up to 17.' }
}

export const statusLabel: Record<ConversionStatus, string> = {
  queued: 'Waiting to start',
  recognizing: 'Reading the sheet music',
  arranging: 'Arranging for guitar',
  completed: 'Done',
  failed: 'Failed'
}

export function describeTransposition(semitones: number): string {
  if (semitones === 0) return 'Original pitch'
  if (semitones % 12 === 0) {
    const octaves = Math.abs(semitones / 12)
    return `${octaves} octave${octaves > 1 ? 's' : ''} ${semitones < 0 ? 'lower' : 'higher'}`
  }
  return `${semitones > 0 ? 'Up' : 'Down'} ${Math.abs(semitones)} semitone${Math.abs(semitones) > 1 ? 's' : ''}`
}

export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

export function formatDate(value?: string | null): string {
  if (!value) return ''
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
}

export function summarizeSettings(job: ConversionJob): string {
  const parts = [difficultyInfo[job.settings.difficulty]?.label ?? job.settings.difficulty]
  if (job.settings.tuning !== 'standard') parts.push(job.settings.tuning)
  if (job.settings.capo > 0) parts.push(`capo ${job.settings.capo}`)
  return parts.join(' · ')
}

/** Safe download name derived from a sheet's file name. */
export function downloadName(sheetName: string, extension: string): string {
  const base = sheetName.replace(/\.[^.]+$/, '').replace(/[^\w\- ]+/g, '').trim() || 'arrangement'
  return `${base} (guitar).${extension}`
}
