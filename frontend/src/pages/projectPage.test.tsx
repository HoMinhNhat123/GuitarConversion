import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ProjectPage } from './projectPage'
import { mockFetch, type Route as FetchRoute } from '../test/mockFetch'
import type { Capabilities, ConversionJob, Sheet } from '../projectType'

// alphaTab needs a real browser (canvas, audio, workers); the viewer is covered by the contract test and E2E.
vi.mock('../components/TabViewer', () => ({
  TabViewer: ({ url }: { url: string }) => <div data-testid="tab-viewer">{url}</div>
}))

const project = { projectId: 'p1', name: 'Ode practice', createdAt: '2026-11-01T10:00:00Z' }
const xmlSheet: Sheet = { fileId: '11111111-1111-1111-1111-111111111111.musicxml', fileName: 'ode.musicxml', kind: 'musicXml', size: 2048 }
const pdfSheet: Sheet = { fileId: '22222222-2222-2222-2222-222222222222.pdf', fileName: 'ode.pdf', kind: 'pdf', size: 64000 }

const capabilities = (omrAvailable: boolean): Capabilities => ({
  omrAvailable,
  omrUnavailableReason: omrAvailable ? null : 'PDF recognition needs Audiveris.',
  maxUploadMegabytes: 25,
  tunings: [
    { id: 'standard', name: 'Standard (E A D G B E)' },
    { id: 'drop-d', name: 'Drop D (D A D G B E)' }
  ],
  difficulties: ['beginner', 'intermediate', 'advanced'],
  maxCapo: 9
})

const job = (overrides: Partial<ConversionJob>): ConversionJob => ({
  conversionId: 'c1',
  projectId: 'p1',
  sheetId: xmlSheet.fileId,
  sheetName: xmlSheet.fileName,
  settings: { tuning: 'standard', capo: 0, difficulty: 'beginner', transpose: null, allowKeyChange: false },
  status: 'queued',
  createdAt: '2026-11-01T10:05:00Z',
  updatedAt: '2026-11-01T10:05:00Z',
  isFinished: false,
  ...overrides
})

const report = {
  title: 'Ode to Joy',
  tuning: 'Standard (E A D G B E)',
  capo: 0,
  difficulty: 'beginner' as const,
  transposition: 0,
  measures: 8,
  stats: {
    sourceNotes: 102,
    arrangedNotes: 46,
    melodyNotes: 30,
    melodyNotesKept: 30,
    notesDropped: 56,
    notesMerged: 0,
    notesOctaveShifted: 0,
    notesShortened: 0,
    highestFret: 3,
    widestSpan: 3,
    melodyRetainedPercent: 100
  },
  warnings: [{ code: 'notes-simplified', message: '56 accompaniment note(s) were left out.' }],
  playabilityIssues: []
}

const baseRoutes = (sheets: Sheet[], conversions: ConversionJob[] = [], omr = true): FetchRoute[] => [
  { path: '/api/getProject/p1', body: project },
  { path: '/api/fileHandling/getSheets/p1', body: sheets },
  { path: '/api/conversions/p1', body: conversions },
  { path: '/api/capabilities', body: capabilities(omr) }
]

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/project/p1']}>
      <Routes>
        <Route path="/project/:projectId" element={<ProjectPage />} />
        <Route path="/" element={<p>Home</p>} />
      </Routes>
    </MemoryRouter>
  )

describe('ProjectPage', () => {
  beforeEach(() => {
    vi.useRealTimers()
  })

  it('shows the project with its sheets, selecting the newest', async () => {
    mockFetch(baseRoutes([xmlSheet, pdfSheet]))

    renderPage()

    expect(await screen.findByRole('heading', { name: 'Ode practice' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /^MusicXML\s*ode\.musicxml/ })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByRole('button', { name: /Convert “ode\.musicxml”/ })).toBeEnabled()
  })

  it('previews PDFs in a viewer', async () => {
    mockFetch(baseRoutes([pdfSheet]))

    renderPage()

    expect(await screen.findByTitle('PDF viewer')).toHaveAttribute('src', `/api/fileHandling/p1/${pdfSheet.fileId}`)
  })

  it('converts a sheet, follows progress and shows the tab', async () => {
    let polls = 0
    const { calls } = mockFetch([
      ...baseRoutes([xmlSheet]),
      { method: 'POST', path: '/api/conversions/p1', status: 202, body: job({}) },
      {
        path: '/api/conversions/p1/c1',
        handler: () => (++polls < 2 ? job({ status: 'arranging' }) : job({ status: 'completed', isFinished: true, report }))
      }
    ])
    renderPage()
    const user = userEvent.setup()

    await user.click(await screen.findByLabelText(/Beginner/))
    await user.selectOptions(screen.getByLabelText('Tuning'), 'drop-d')
    await user.click(screen.getByRole('button', { name: /Convert “ode\.musicxml”/ }))

    const viewer = await screen.findByTestId('tab-viewer', {}, { timeout: 4000 })
    expect(viewer).toHaveTextContent('/api/conversions/p1/c1/musicxml')
    const summary = screen.getByRole('region', { name: 'Arrangement summary' })
    expect(within(summary).getByText('100%')).toBeInTheDocument()
    expect(within(summary).getByText('46 of 102')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Download MusicXML' })).toHaveAttribute('download', 'ode (guitar).musicxml')

    const start = calls.find((c) => c.method === 'POST' && c.url === '/api/conversions/p1')
    expect(JSON.parse(String(start?.init?.body))).toEqual({
      sheetId: xmlSheet.fileId,
      settings: { difficulty: 'beginner', tuning: 'drop-d', capo: 0, transpose: null, allowKeyChange: false }
    })
  })

  it('shows why a conversion failed', async () => {
    mockFetch(baseRoutes([pdfSheet], [job({ status: 'failed', isFinished: true, error: 'No music could be recognised in this PDF.' })]))

    renderPage()

    expect(await screen.findByText('No music could be recognised in this PDF.')).toBeInTheDocument()
  })

  it('explains why a PDF cannot be converted when recognition is unavailable', async () => {
    mockFetch(baseRoutes([pdfSheet], [], false))

    renderPage()

    expect(await screen.findByText('PDF recognition needs Audiveris.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Convert/ })).toBeDisabled()
  })

  it('uploads a file and shows the server’s reason when it is rejected', async () => {
    mockFetch([
      ...baseRoutes([]),
      { method: 'POST', path: '/api/fileHandling/p1/newPdf', status: 400, body: { detail: 'Upload a PDF of sheet music or a MusicXML file.' } }
    ])
    renderPage()
    const input = (await screen.findByLabelText(/Upload PDF or MusicXML/)) as HTMLInputElement

    await act(async () => {
      await userEvent.upload(input, new File(['%PDF-1.7'], 'scan.pdf', { type: 'application/pdf' }))
    })

    expect(await screen.findByRole('alert')).toHaveTextContent('Upload a PDF of sheet music or a MusicXML file.')
  })

  it('adds an uploaded sheet to the list and selects it', async () => {
    mockFetch([
      ...baseRoutes([]),
      { method: 'POST', path: '/api/fileHandling/p1/newScore', body: { fileId: xmlSheet.fileId, sheet: xmlSheet } }
    ])
    renderPage()
    const input = (await screen.findByLabelText(/Upload PDF or MusicXML/)) as HTMLInputElement

    await userEvent.upload(input, new File(['<score-partwise/>'], 'ode.musicxml'))

    expect(await screen.findByRole('button', { name: /^MusicXML\s*ode\.musicxml/ })).toHaveAttribute('aria-pressed', 'true')
  })

  it('renames a project', async () => {
    mockFetch([...baseRoutes([]), { method: 'PATCH', path: '/api/projects/p1', body: { ...project, name: 'Minuet' } }])
    renderPage()
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Rename' }))
    const field = screen.getByLabelText('Project name')
    await user.clear(field)
    await user.type(field, 'Minuet{Enter}')

    expect(await screen.findByRole('heading', { name: 'Minuet' })).toBeInTheDocument()
  })

  it('shows a friendly page for a missing project', async () => {
    mockFetch([
      { path: '/api/getProject/p1', status: 404, body: {} },
      { path: '/api/fileHandling/getSheets/p1', status: 404, body: {} },
      { path: '/api/conversions/p1', status: 404, body: {} },
      { path: '/api/capabilities', body: capabilities(true) }
    ])

    renderPage()

    expect(await screen.findByRole('heading', { name: 'Project not found' })).toBeInTheDocument()
  })
})
