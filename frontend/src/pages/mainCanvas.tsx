import { useNavigate } from 'react-router-dom'
import './mainCanvas.css'
import { useEffect, useState } from 'react'
import { type ProjectType } from '../projectType'
import { api } from '../api'
import { formatDate } from '../format'

export function MainCanvas() {
  const [projects, setProjects] = useState<ProjectType[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const navigate = useNavigate()

  // get all the projects under .GuitarConversion/
  // run when the UI is first loaded
  useEffect(() => {
    let active = true
    api
      .listProjects()
      .then((out) => active && setProjects(out))
      .catch((e: Error) => active && setError(e.message))
    return () => {
      active = false
    }
  }, [])

  /**
   * Create a new project in /.GuitarConversion (with a valid uuid) and open it straight away
   */
  const onNewProject = async () => {
    setCreating(true)
    setError(null)
    try {
      const project = await api.createProject('Untitled project')
      navigate(`/project/${project.projectId}`)
    } catch (e) {
      setError((e as Error).message)
      setCreating(false)
    }
  }

  // ---- UI ----
  return (
    <>
      <header className="topBar">
        <span className="brand">Guitar Conversion</span>
      </header>

      <main className="page">
        <section className="hero">
          <h1>Turn sheet music into guitar tab you can actually play</h1>
          <p>
            Upload a PDF or MusicXML score for piano, voice or any instrument. Guitar Conversion finds the melody and bass, fits
            them to the fretboard and picks fingerings a real hand can reach.
          </p>
          <button type="button" className="primary" onClick={onNewProject} disabled={creating}>
            {creating ? 'Creating…' : 'New project'}
          </button>
        </section>

        {error && (
          <p className="notice error" role="alert">
            {error}
          </p>
        )}

        <section aria-label="Your projects">
          <h2>Your projects</h2>
          {projects === null && !error && <p className="muted">Loading projects…</p>}
          {projects?.length === 0 && <p className="muted">No projects yet. Create one to upload your first sheet.</p>}
          <div className="projectRow">
            {projects?.map((project) => (
              <button
                type="button"
                key={project.projectId}
                className="projectBox"
                onClick={() => navigate(`/project/${project.projectId}`)}
              >
                <span className="projectName">{project.name}</span>
                <span className="projectDate">{formatDate(project.createdAt)}</span>
              </button>
            ))}
          </div>
        </section>
      </main>
    </>
  )
}
