import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { MainCanvas } from './mainCanvas'
import { mockFetch } from '../test/mockFetch'

const renderHome = () =>
  render(
    <MemoryRouter initialEntries={['/']}>
      <Routes>
        <Route path="/" element={<MainCanvas />} />
        <Route path="/project/:projectId" element={<p>Project page</p>} />
      </Routes>
    </MemoryRouter>
  )

describe('MainCanvas', () => {
  it('lists projects', async () => {
    mockFetch([{ path: '/api/getProjects', body: [{ projectId: 'p1', name: 'Ode practice', createdAt: '2026-11-01T10:00:00Z' }] }])

    renderHome()

    expect(await screen.findByRole('button', { name: /Ode practice/ })).toBeInTheDocument()
  })

  it('shows an empty state', async () => {
    mockFetch([{ path: '/api/getProjects', body: [] }])

    renderHome()

    expect(await screen.findByText(/No projects yet/)).toBeInTheDocument()
  })

  it('creates a project and opens it', async () => {
    const { calls } = mockFetch([
      { path: '/api/getProjects', body: [] },
      { method: 'POST', path: '/api/newProject', body: { projectId: 'new-id', name: 'Untitled project' } }
    ])

    renderHome()
    await userEvent.click(screen.getByRole('button', { name: 'New project' }))

    expect(await screen.findByText('Project page')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.url === '/api/newProject')).toBe(true)
  })

  it('shows server errors', async () => {
    mockFetch([{ path: '/api/getProjects', status: 500, body: { detail: 'Something went wrong on the server.' } }])

    renderHome()

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong on the server.')
  })
})
