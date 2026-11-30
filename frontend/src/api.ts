import { runBasicApi } from './helper'
import type { Capabilities, ConversionJob, ConversionSettings, ProjectType, Sheet } from './projectType'

const json = (body: unknown): RequestInit => ({
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify(body)
})

const id = (value: string) => encodeURIComponent(value)

/** Accepted upload types, as shown to the file picker. */
export const sheetAccept = '.pdf,.musicxml,.xml,.mxl,application/pdf'

export const isPdfFile = (file: File) => file.name.toLowerCase().endsWith('.pdf') || file.type === 'application/pdf'

export const api = {
  capabilities: () => runBasicApi<Capabilities>('/api/capabilities'),

  listProjects: () => runBasicApi<ProjectType[]>('/api/getProjects'),
  createProject: (name?: string) => runBasicApi<ProjectType>('/api/newProject', 'POST', json({ name })),
  getProject: (projectId: string) => runBasicApi<ProjectType>(`/api/getProject/${id(projectId)}`),
  renameProject: (projectId: string, name: string) => runBasicApi<ProjectType>(`/api/projects/${id(projectId)}`, 'PATCH', json({ name })),
  deleteProject: (projectId: string) => runBasicApi<void>(`/api/projects/${id(projectId)}`, 'DELETE'),

  listSheets: (projectId: string) => runBasicApi<Sheet[]>(`/api/fileHandling/getSheets/${id(projectId)}`),
  uploadSheet: async (projectId: string, file: File) => {
    const form = new FormData()
    form.append('file', file)
    const route = isPdfFile(file) ? 'newPdf' : 'newScore'
    const out = await runBasicApi<{ fileId: string; sheet: Sheet }>(`/api/fileHandling/${id(projectId)}/${route}`, 'POST', { body: form })
    return out.sheet
  },
  sheetUrl: (projectId: string, fileId: string) => `/api/fileHandling/${id(projectId)}/${id(fileId)}`,

  listConversions: (projectId: string) => runBasicApi<ConversionJob[]>(`/api/conversions/${id(projectId)}`),
  getConversion: (projectId: string, conversionId: string) =>
    runBasicApi<ConversionJob>(`/api/conversions/${id(projectId)}/${id(conversionId)}`),
  startConversion: (projectId: string, sheetId: string, settings: ConversionSettings) =>
    runBasicApi<ConversionJob>(`/api/conversions/${id(projectId)}`, 'POST', json({ sheetId, settings })),
  resultUrl: (projectId: string, conversionId: string, format: 'musicxml' | 'tab') =>
    `/api/conversions/${id(projectId)}/${id(conversionId)}/${format}`
}
