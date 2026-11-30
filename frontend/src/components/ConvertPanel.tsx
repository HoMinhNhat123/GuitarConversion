import { useState, type FormEvent } from 'react'
import type { Capabilities, ConversionSettings, Difficulty, Sheet } from '../projectType'
import { difficultyInfo } from '../format'

interface ConvertPanelProps {
  sheet: Sheet | null
  capabilities: Capabilities | null
  busy: boolean
  onConvert: (settings: ConversionSettings) => void
}

type PitchMode = 'auto' | 'any-key' | 'fixed'

const defaultSettings: ConversionSettings = {
  tuning: 'standard',
  capo: 0,
  difficulty: 'intermediate',
  transpose: null,
  allowKeyChange: false
}

export function ConvertPanel({ sheet, capabilities, busy, onConvert }: ConvertPanelProps) {
  const [difficulty, setDifficulty] = useState<Difficulty>(defaultSettings.difficulty)
  const [tuning, setTuning] = useState(defaultSettings.tuning)
  const [capo, setCapo] = useState(0)
  const [pitchMode, setPitchMode] = useState<PitchMode>('auto')
  const [transpose, setTranspose] = useState(0)

  const tunings = capabilities?.tunings ?? [{ id: 'standard', name: 'Standard (E A D G B E)' }]
  const maxCapo = capabilities?.maxCapo ?? 9
  const pdfBlocked = sheet?.kind === 'pdf' && capabilities !== null && !capabilities.omrAvailable
  const disabled = !sheet || busy || pdfBlocked

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (disabled) return
    onConvert({
      difficulty,
      tuning,
      capo,
      transpose: pitchMode === 'fixed' ? transpose : null,
      allowKeyChange: pitchMode === 'any-key'
    })
  }

  return (
    <form className="panel convertPanel" onSubmit={submit} aria-label="Conversion settings">
      <h2>Convert to guitar</h2>

      <fieldset className="difficulty">
        <legend>Difficulty</legend>
        {(Object.keys(difficultyInfo) as Difficulty[]).map((level) => (
          <label key={level} className={level === difficulty ? 'choice selected' : 'choice'}>
            <input type="radio" name="difficulty" value={level} checked={level === difficulty} onChange={() => setDifficulty(level)} />
            <span className="choiceLabel">{difficultyInfo[level].label}</span>
            <span className="choiceHint">{difficultyInfo[level].description}</span>
          </label>
        ))}
      </fieldset>

      <div className="fieldRow">
        <label>
          Tuning
          <select value={tuning} onChange={(e) => setTuning(e.target.value)}>
            {tunings.map((t) => (
              <option key={t.id} value={t.id}>
                {t.name}
              </option>
            ))}
          </select>
        </label>

        <label>
          Capo
          <select value={capo} onChange={(e) => setCapo(Number(e.target.value))}>
            {Array.from({ length: maxCapo + 1 }, (_, fret) => (
              <option key={fret} value={fret}>
                {fret === 0 ? 'None' : `Fret ${fret}`}
              </option>
            ))}
          </select>
        </label>
      </div>

      <div className="fieldRow">
        <label>
          Pitch
          <select value={pitchMode} onChange={(e) => setPitchMode(e.target.value as PitchMode)}>
            <option value="auto">Keep the key, best octave</option>
            <option value="any-key">Best key for guitar</option>
            <option value="fixed">Transpose by…</option>
          </select>
        </label>

        {pitchMode === 'fixed' && (
          <label>
            Semitones
            <input type="number" min={-12} max={12} value={transpose} onChange={(e) => setTranspose(Math.max(-12, Math.min(12, Number(e.target.value) || 0)))} />
          </label>
        )}
      </div>

      {pdfBlocked && <p className="notice">{capabilities?.omrUnavailableReason}</p>}

      <button type="submit" className="primary" disabled={disabled}>
        {busy ? 'Converting…' : sheet ? `Convert “${sheet.fileName}”` : 'Upload a sheet first'}
      </button>
    </form>
  )
}
