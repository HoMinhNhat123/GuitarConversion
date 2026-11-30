// Captures the README screenshots from a running instance in a real browser.
//   docker run --rm --network host -v "$PWD":/repo -w /repo mcr.microsoft.com/playwright:v1.65.1-noble \
//     sh -c 'npm i --no-save --prefix /tmp/pw playwright@1.65.1 && NODE_PATH=/tmp/pw/node_modules node scripts/capture-screenshots.mjs http://localhost:8080'
// Seeds a demo project through the API, opens it, waits for alphaTab to draw, and writes docs/images/*.png.
import { createRequire } from 'node:module'
import { readFileSync } from 'node:fs'
import path from 'node:path'

const require = createRequire(import.meta.url)
const { chromium } = require('playwright')
const base = process.argv[2] ?? 'http://localhost:8080'
const out = path.resolve('docs/images')

async function api(route, init) {
  const res = await fetch(base + route, init)
  if (!res.ok) throw new Error(`${init?.method ?? 'GET'} ${route} -> ${res.status} ${await res.text()}`)
  return res.status === 204 ? null : res.json()
}

async function upload(projectId, file, route) {
  const form = new FormData()
  form.append('file', new Blob([readFileSync(path.resolve('samples', file))]), file)
  return (await api(`/api/fileHandling/${projectId}/${route}`, { method: 'POST', body: form })).sheet
}

async function convert(projectId, sheetId, settings) {
  const job = await api(`/api/conversions/${projectId}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ sheetId, settings })
  })
  for (let i = 0; i < 180; i++) {
    const current = await api(`/api/conversions/${projectId}/${job.conversionId}`)
    if (current.isFinished) {
      if (current.status !== 'completed') throw new Error(current.error)
      return current
    }
    await new Promise((r) => setTimeout(r, 1000))
  }
  throw new Error('conversion timed out')
}

const project = await api('/api/newProject', {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ name: 'Ode to Joy — demo' })
})
const pdf = await upload(project.projectId, 'ode-to-joy-piano.pdf', 'newPdf')
await convert(project.projectId, pdf.fileId, { difficulty: 'intermediate' })
const minuet = await api('/api/newProject', {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ name: 'Minuet in G' })
})
const minuetSheet = await upload(minuet.projectId, 'minuet-in-g-piano.musicxml', 'newScore')
await convert(minuet.projectId, minuetSheet.fileId, { difficulty: 'intermediate' })

const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1400, height: 1000 }, deviceScaleFactor: 1 })
const errors = []
page.on('pageerror', (e) => errors.push(e.message))
page.on('console', (m) => m.type() === 'error' && errors.push(m.text()))

await page.goto(`${base}/`)
await page.getByRole('button', { name: /Minuet in G/ }).waitFor()
await page.screenshot({ path: `${out}/home.png` })

// The MusicXML project: headless Chromium has no built-in PDF viewer, so a PDF preview would show up blank.
await page.goto(`${base}/project/${minuet.projectId}`)
const tab = page.locator('.resultSection')
await tab.scrollIntoViewIfNeeded()
// alphaTab draws lazily as the score scrolls into view; wait for drawn notation and for the soundfont.
await page.locator('.tabHost .at-surface svg').first().waitFor({ timeout: 60000 })
await page.getByRole('button', { name: 'Play' }).and(page.locator(':enabled')).waitFor({ timeout: 60000 })
await page.waitForTimeout(1500)
await page.evaluate(() => window.scrollTo(0, 0))
await page.screenshot({ path: `${out}/project-page.png` })
await tab.scrollIntoViewIfNeeded()
await page.waitForTimeout(500)
await tab.screenshot({ path: `${out}/guitar-tab.png` })

// The PDF project, to confirm OMR output renders too.
await page.goto(`${base}/project/${project.projectId}`)
await page.locator('.resultSection').scrollIntoViewIfNeeded()
await page.locator('.tabHost .at-surface svg').first().waitFor({ timeout: 60000 })

const svg = await browser.newPage({ viewport: { width: 1000, height: 590 } })
await svg.goto('file://' + path.resolve('docs/images/architecture.svg'))
await svg.screenshot({ path: '/tmp/architecture-check.png' })

await browser.close()
console.log(JSON.stringify({ project: project.projectId, errors }, null, 2))
