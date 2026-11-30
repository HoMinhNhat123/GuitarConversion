export interface ProjectType {
  projectId: string //uuid v4
  name: string
  createdAt?: string | null
}

export type SheetKind = 'pdf' | 'musicXml'

export interface Sheet {
  fileId: string
  fileName: string
  kind: SheetKind
  size: number
  uploadedAt?: string | null
}

export type ConversionStatus = 'queued' | 'recognizing' | 'arranging' | 'completed' | 'failed'

export type Difficulty = 'beginner' | 'intermediate' | 'advanced'

export interface ConversionSettings {
  tuning: string
  capo: number
  difficulty: Difficulty
  transpose: number | null
  allowKeyChange: boolean
}

export interface ScoreWarning {
  code: string
  message: string
  measure?: number | null
}

export interface ArrangementStats {
  sourceNotes: number
  arrangedNotes: number
  melodyNotes: number
  melodyNotesKept: number
  notesDropped: number
  notesMerged: number
  notesOctaveShifted: number
  notesShortened: number
  highestFret: number
  widestSpan: number
  melodyRetainedPercent: number
}

export interface ConversionReport {
  title: string
  tuning: string
  capo: number
  difficulty: Difficulty
  transposition: number
  measures: number
  stats: ArrangementStats
  warnings: ScoreWarning[]
  playabilityIssues: { tick: number; measureIndex: number; message: string }[]
}

export interface ConversionJob {
  conversionId: string
  projectId: string
  sheetId: string
  sheetName: string
  settings: ConversionSettings
  status: ConversionStatus
  error?: string | null
  createdAt: string
  updatedAt: string
  report?: ConversionReport | null
  isFinished: boolean
}

export interface Capabilities {
  omrAvailable: boolean
  omrUnavailableReason?: string | null
  maxUploadMegabytes: number
  tunings: { id: string; name: string }[]
  difficulties: Difficulty[]
  maxCapo: number
}
