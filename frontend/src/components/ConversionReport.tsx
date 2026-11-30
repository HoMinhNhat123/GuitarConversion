import type { ConversionReport as Report } from '../projectType'
import { describeTransposition, difficultyInfo } from '../format'

export function ConversionReport({ report }: { report: Report }) {
  const { stats } = report
  const tiles = [
    { label: 'Melody kept', value: `${stats.melodyRetainedPercent}%` },
    { label: 'Notes', value: `${stats.arrangedNotes} of ${stats.sourceNotes}` },
    { label: 'Highest fret', value: String(stats.highestFret) },
    { label: 'Widest stretch', value: `${stats.widestSpan} fret${stats.widestSpan === 1 ? '' : 's'}` },
    { label: 'Pitch', value: describeTransposition(report.transposition) }
  ]

  return (
    <section className="report" aria-label="Arrangement summary">
      <p className="reportLine">
        {difficultyInfo[report.difficulty]?.label ?? report.difficulty} arrangement · {report.tuning}
        {report.capo > 0 ? ` · capo ${report.capo}` : ''} · {report.measures} bars
      </p>

      <dl className="tiles">
        {tiles.map((tile) => (
          <div key={tile.label} className="tile">
            <dt>{tile.label}</dt>
            <dd>{tile.value}</dd>
          </div>
        ))}
      </dl>

      {report.playabilityIssues.length > 0 && (
        <p className="notice error">
          {report.playabilityIssues.length} spot(s) may be hard to play. Try a higher difficulty or a different tuning.
        </p>
      )}

      {report.warnings.length > 0 && (
        <details className="warnings">
          <summary>
            {report.warnings.length} note{report.warnings.length > 1 ? 's' : ''} about this arrangement
          </summary>
          <ul>
            {report.warnings.map((w, i) => (
              <li key={`${w.code}-${i}`}>{w.message}</li>
            ))}
          </ul>
        </details>
      )}
    </section>
  )
}
