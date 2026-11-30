import { lazy, Suspense, useCallback, useEffect, useRef, useState } from 'react'
import './projectPage.css'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, sheetAccept } from '../api'
import type { Capabilities, ConversionJob, ConversionSettings, ProjectType, Sheet } from '../projectType'
import { ConvertPanel } from '../components/ConvertPanel'
import { ConversionReport } from '../components/ConversionReport'
import { downloadName, formatDate, formatSize, statusLabel, summarizeSettings } from '../format'

const POLL_MS = 1000

// alphaTab is large; load it only when there is a tab to show.
const TabViewer = lazy(() => import('../components/TabViewer').then((m) => ({ default: m.TabViewer })))

export function ProjectPage() {
  const { projectId = '' } = useParams<{ projectId: string }>()
  const navigate = useNavigate()
  const [project, setProject] = useState<ProjectType | null>(null)
  const [notFound, setNotFound] = useState(false)
  const [capabilities, setCapabilities] = useState<Capabilities | null>(null)
  const [sheets, setSheets] = useState<Sheet[]>([])
  const [selectedSheetId, setSelectedSheetId] = useState<string | null>(null)
  const [conversions, setConversions] = useState<ConversionJob[]>([])
  const [selectedConversionId, setSelectedConversionId] = useState<string | null>(null)
  const [uploading, setUploading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [renaming, setRenaming] = useState(false)
  const [nameDraft, setNameDraft] = useState('')
  const fileInput = useRef<HTMLInputElement>(null)

  /*
   Load the project (package.json under .GuitarConversion/{projectId}), its sheets and its conversions
   */
  useEffect(() => {
    let active = true
    const load = async () => {
      try {
        const [p, s, c, caps] = await Promise.all([
          api.getProject(projectId),
          api.listSheets(projectId),
          api.listConversions(projectId),
          api.capabilities()
        ])
        if (!active) return
        setProject(p)
        setSheets(s)
        setSelectedSheetId(s[0]?.fileId ?? null)
        setConversions(c)
        setSelectedConversionId(c.find((j) => j.status === 'completed')?.conversionId ?? c[0]?.conversionId ?? null)
        setCapabilities(caps)
      } catch (e) {
        if (!active) return
        if ((e as { status?: number }).status === 404) setNotFound(true)
        else setError((e as Error).message)
      }
    }
    load()
    return () => {
      active = false
    }
  }, [projectId])

  const activeJob = conversions.find((j) => !j.isFinished) ?? null
  const activeJobId = activeJob?.conversionId ?? null

  /*
    While a conversion is running, poll it once a second and swap the fresh record into the list
   */
  const refreshJob = useCallback(
    async (conversionId: string) => {
      const job = await api.getConversion(projectId, conversionId)
      setConversions((all) => all.map((j) => (j.conversionId === job.conversionId ? job : j)))
      if (job.isFinished) setSelectedConversionId(job.conversionId)
    },
    [projectId]
  )

  useEffect(() => {
    if (!activeJobId) return
    const timer = window.setInterval(() => {
      refreshJob(activeJobId).catch((e: Error) => setError(e.message))
    }, POLL_MS)
    return () => window.clearInterval(timer)
  }, [activeJobId, refreshJob])

  /*
    input event handler
    upload a PDF or MusicXML file under .GuitarConversion/:projectId and select it
  */
  const onFile = async (file: File | null) => {
    if (!file) return
    setUploading(true)
    setError(null)
    try {
      const sheet = await api.uploadSheet(projectId, file)
      setSheets((all) => [sheet, ...all])
      setSelectedSheetId(sheet.fileId)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setUploading(false)
      if (fileInput.current) fileInput.current.value = ''
    }
  }

  const onConvert = async (settings: ConversionSettings) => {
    if (!selectedSheetId) return
    setError(null)
    try {
      const job = await api.startConversion(projectId, selectedSheetId, settings)
      setConversions((all) => [job, ...all])
      setSelectedConversionId(job.conversionId)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const onRename = async () => {
    const name = nameDraft.trim()
    if (!name || !project || name === project.name) {
      setRenaming(false)
      return
    }
    try {
      setProject(await api.renameProject(projectId, name))
      setRenaming(false)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const onDelete = async () => {
    if (!project || !window.confirm(`Delete “${project.name}” and all of its sheets and conversions?`)) return
    try {
      await api.deleteProject(projectId)
      navigate('/')
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const selectedSheet = sheets.find((s) => s.fileId === selectedSheetId) ?? null
  const selectedJob = conversions.find((j) => j.conversionId === selectedConversionId) ?? null

  if (notFound) {
    return (
      <>
        <header className="topBar">
          <span className="brand">Guitar Conversion</span>
        </header>
        <main className="projectPage">
          <h1>Project not found</h1>
          <p>
            It may have been deleted. <Link to="/">Back to all projects</Link>
          </p>
        </main>
      </>
    )
  }

  return (
    <>
      <header className="topBar">
        <Link to="/" className="backLink">
          ← All projects
        </Link>
        <span className="brand">Guitar Conversion</span>
      </header>

      <main className="projectPage">
        <div className="titleRow">
          {renaming ? (
            <form
              className="renameForm"
              onSubmit={(e) => {
                e.preventDefault()
                onRename()
              }}
            >
              <input aria-label="Project name" value={nameDraft} maxLength={80} autoFocus onChange={(e) => setNameDraft(e.target.value)} />
              <button type="submit">Save</button>
              <button type="button" className="secondary" onClick={() => setRenaming(false)}>
                Cancel
              </button>
            </form>
          ) : (
            <>
              <h1>{project?.name ?? 'Loading…'}</h1>
              {project && (
                <div className="titleActions">
                  <button
                    type="button"
                    className="secondary"
                    onClick={() => {
                      setNameDraft(project.name)
                      setRenaming(true)
                    }}
                  >
                    Rename
                  </button>
                  <button type="button" className="danger" onClick={onDelete}>
                    Delete
                  </button>
                </div>
              )}
            </>
          )}
        </div>
        <p className="projectMeta">Created {formatDate(project?.createdAt) || '—'}</p>

        {error && (
          <p className="notice error" role="alert">
            {error}
          </p>
        )}

        <div className="workspace">
          <section className="panel sheetSection" aria-label="Music sheets">
            <h2>Music sheets</h2>

            <label className="uploadLabel">
              {uploading ? 'Uploading…' : 'Upload PDF or MusicXML'}
              <input ref={fileInput} type="file" accept={sheetAccept} disabled={uploading} onChange={(e) => onFile(e.target.files?.[0] ?? null)} />
            </label>
            <p className="muted small">
              MusicXML (.musicxml, .xml, .mxl) is the most accurate. PDFs are read with optical music recognition
              {capabilities && !capabilities.omrAvailable ? ', which is not available on this server' : ''}.
            </p>

            {sheets.length > 0 && (
              <ul className="sheetList">
                {sheets.map((sheet) => (
                  <li key={sheet.fileId}>
                    <button
                      type="button"
                      className={sheet.fileId === selectedSheetId ? 'sheetItem selected' : 'sheetItem'}
                      aria-pressed={sheet.fileId === selectedSheetId}
                      onClick={() => setSelectedSheetId(sheet.fileId)}
                    >
                      <span className={`badge ${sheet.kind}`}>{sheet.kind === 'pdf' ? 'PDF' : 'MusicXML'}</span>
                      <span className="sheetName">{sheet.fileName}</span>
                      <span className="muted small">{formatSize(sheet.size)}</span>
                    </button>
                  </li>
                ))}
              </ul>
            )}

            {selectedSheet?.kind === 'pdf' ? (
              <iframe className="pdfFrame" src={api.sheetUrl(projectId, selectedSheet.fileId)} title="PDF viewer" />
            ) : selectedSheet ? (
              <div className="emptyPdf">
                MusicXML score ready to convert. <a href={api.sheetUrl(projectId, selectedSheet.fileId)}>Download original</a>
              </div>
            ) : (
              <div className="emptyPdf">No sheets yet — upload one above</div>
            )}
          </section>

          <div className="sideColumn">
            <ConvertPanel sheet={selectedSheet} capabilities={capabilities} busy={activeJob !== null} onConvert={onConvert} />

            {conversions.length > 0 && (
              <section className="panel" aria-label="Conversions">
                <h2>Conversions</h2>
                <ul className="jobList">
                  {conversions.map((job) => (
                    <li key={job.conversionId}>
                      <button
                        type="button"
                        className={job.conversionId === selectedConversionId ? 'jobItem selected' : 'jobItem'}
                        onClick={() => setSelectedConversionId(job.conversionId)}
                      >
                        <span className={`status ${job.status}`}>
                          {!job.isFinished && <span className="spinner" aria-hidden="true" />}
                          {statusLabel[job.status]}
                        </span>
                        <span className="jobName">{job.sheetName}</span>
                        <span className="muted small">
                          {summarizeSettings(job)} · {formatDate(job.createdAt)}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              </section>
            )}
          </div>
        </div>

        {selectedJob && (
          <section className="panel resultSection" aria-label="Guitar tab">
            <div className="resultHeader">
              <h2>Guitar tab — {selectedJob.sheetName}</h2>
              {selectedJob.status === 'completed' && (
                <div className="downloads">
                  <a className="button secondary" href={api.resultUrl(projectId, selectedJob.conversionId, 'musicxml')} download={downloadName(selectedJob.sheetName, 'musicxml')}>
                    Download MusicXML
                  </a>
                  <a className="button secondary" href={api.resultUrl(projectId, selectedJob.conversionId, 'tab')} download={downloadName(selectedJob.sheetName, 'txt')}>
                    Download text tab
                  </a>
                </div>
              )}
            </div>

            {selectedJob.status === 'failed' && <p className="notice error">{selectedJob.error}</p>}
            {!selectedJob.isFinished && (
              <p className="notice">
                <span className="spinner" aria-hidden="true" /> {statusLabel[selectedJob.status]}…
                {selectedJob.status === 'recognizing' && ' Reading a PDF takes about 10–30 seconds per page.'}
              </p>
            )}
            {selectedJob.status === 'completed' && selectedJob.report && (
              <>
                <ConversionReport report={selectedJob.report} />
                <Suspense fallback={<div className="tabStatus">Loading the tab viewer…</div>}>
                  <TabViewer url={api.resultUrl(projectId, selectedJob.conversionId, 'musicxml')} />
                </Suspense>
              </>
            )}
          </section>
        )}
      </main>
    </>
  )
}
