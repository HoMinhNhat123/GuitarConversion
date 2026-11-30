# Guitar Conversion

**Turn ordinary sheet music into guitar tab you can actually play.**

Upload a PDF or MusicXML score written for piano, voice or any other instrument. Guitar Conversion reads it, finds the melody and the bass line, fits them onto the fretboard and chooses fingerings that a real hand can reach. You get standard notation with linked tablature, audio playback, and downloads.

![The Minuet in G converted to guitar: standard notation above tablature, with the playback toolbar and a summary of the arrangement](docs/images/guitar-tab.png)

*Bach's (Petzold's) Minuet in G, from a two-hand piano score to an intermediate guitar arrangement. The whole melody is kept, nothing goes above the 5th fret, and the result matches the fingering found in published classical-guitar editions.*

---

## Contents

1. [Overview](#overview)
2. [Features](#features)
3. [Try the demo](#try-the-demo)
4. [How it works](#how-it-works)
5. [Tech stack and project structure](#tech-stack-and-project-structure)
6. [API](#api)
7. [Testing and CI/CD](#testing-and-cicd)
8. [Development timeline](#development-timeline)
9. [Bugs we found and fixed](#bugs-we-found-and-fixed)
10. [Known limitations and roadmap](#known-limitations-and-roadmap)
11. [Credits and licences](#credits-and-licences)

---

## Overview

Most music is not written for guitar. A piano score has two staves of notes, often more than ten at once, spread over seven octaves. A guitar has six strings, about four octaves, and one hand that can cover roughly four frets. Copying the notes across doesn't work. Someone has to make **arranging decisions**:

- **What to keep.** The melody is essential, the bass line is important, and inner harmony notes are negotiable.
- **Where to play it.** The same note can usually be played in two to four places on the neck, and the choice decides whether a passage is easy or impossible.
- **How the hand moves.** Fingerings have to be considered across the whole piece, not one chord at a time, so the hand isn't jumping around or stretching beyond reach.

Guitar Conversion makes these decisions automatically. Its goal is **playability first**. Every arrangement is checked, instant by instant, by an independent checker that confirms each shape can be held by one hand with one note per string. The app reports how much of the melody survived (normally 100%) so you can trust the result.

Who it is for:

- Guitarists who want to play a piece that only exists as a piano or vocal score.
- Teachers preparing material at **beginner**, **intermediate** or **advanced** level from the same source.
- Anyone with a scanned PDF who would like to *hear* it and read it as tab.

## Features

| | |
|---|---|
| **Inputs** | PDF (read with optical music recognition via [Audiveris](https://github.com/Audiveris/audiveris)) and MusicXML (`.musicxml`, `.xml`, compressed `.mxl`) |
| **Difficulty levels** | Beginner (melody and bass, frets 0–9, small stretches), Intermediate (up to 4-note chords, frets 0–12), Advanced (full harmony, frets up to 17) |
| **Guitar setup** | Standard, half-step down, Drop D, DADGAD, Open G; capo on frets 1–9 (tab is read from the capo) |
| **Pitch** | Keep the original key and choose the best octave automatically, choose the best key for guitar, or transpose by a fixed amount |
| **Output** | Standard notation and tablature drawn in the browser, playback with a moving cursor and speed control, printing, and downloads as MusicXML (opens in MuseScore or Guitar Pro) and plain-text tab |
| **Report** | Melody kept, notes kept, highest fret, widest stretch, transposition, and plain-language warnings, e.g. "3 notes were moved by an octave" |
| **Projects** | Group sheets and their conversions; rename and delete; every past conversion stays available |

![The project page: uploaded sheets on the left, conversion settings and history on the right](docs/images/project-page.png)

## Try the demo

### Option 1: Docker (recommended, includes PDF recognition)

```bash
docker compose up --build
```

Open <http://localhost:8080>. The first build takes a few minutes because it downloads Audiveris (about 80 MB, pinned and checksum-verified). Data is kept in the `gc-data` Docker volume.

### Option 2: run locally for development

Requirements: [.NET SDK 10](https://dotnet.microsoft.com/download) and Node.js 24.

```bash
npm install                 # root: installs the script runner
npm --prefix frontend install
npm run dev                 # starts Vite on :5173 and the API on :8000
```

Open <http://localhost:5173>. Without Audiveris installed locally, **MusicXML works fully and PDF conversion is switched off**, and the UI says so. Projects are stored in `.GuitarConversion/` at the repository root.

### A two-minute demo script

The [`samples/`](samples) folder has public-domain pieces arranged for piano for this project:

| File | What it shows |
|---|---|
| `ode-to-joy-piano.pdf` | The full PDF pipeline: Audiveris reads the printed score, then it is arranged |
| `ode-to-joy-piano.musicxml` | The same piece as MusicXML, for comparing the two inputs |
| `minuet-in-g-piano.musicxml` | A moving melody over held bass notes, the harder case for fingering |

1. Click **New project**, then **Rename** it to something like "Demo".
2. **Upload** `ode-to-joy-piano.pdf`. It appears in the built-in PDF viewer.
3. Choose **Beginner** and click **Convert**. The status changes from *Reading the sheet music* to *Arranging for guitar* to *Done* in about 10 seconds.
4. Press **Play**. The cursor follows the music and you hear the arrangement.
5. Convert again at **Intermediate**. Open chord shapes (C and G) now appear under the melody. Both conversions stay in the list, so you can compare them.
6. Upload `minuet-in-g-piano.musicxml` and convert it. The app moves it down an octave ("Pitch: 1 octave lower") because G5 is out of range for an intermediate player, which is also what printed guitar editions do.
7. **Download text tab** to get tab you can paste anywhere (shown below).

## How it works

![Architecture: the browser talks to the ASP.NET Core API, which queues background conversions through Audiveris and the arrangement engine](docs/images/architecture.svg)

The browser uploads a sheet to the **ASP.NET Core API**, which validates it and stores it under `.GuitarConversion/{projectId}/`. Starting a conversion returns immediately (HTTP 202). A **background worker** processes the job while the browser polls its status. The job record on disk is the source of truth, so a server restart can never leave a job spinning forever.

For a PDF, the worker first runs **Audiveris** in a separate process with a time limit to recognise the notes as MusicXML. MusicXML then goes through the **arrangement engine**, a self-contained .NET library (`engine/`) with no web dependencies:

1. **Read.** It parses partwise or timewise MusicXML into notes on one timeline. That includes ties merged across barlines, multiple voices, transposing instruments (e.g. B♭ clarinet), parts that use different rhythmic resolutions, key, tempo and repeats. The parser never resolves external XML entities (XXE-safe) and limits decompressed `.mxl` size (zip bombs). OMR output is often imperfect, so rhythm errors become warnings rather than failures.
2. **Arrange.** The *melody* is the top line of the first part. The *bass* is the lowest note under it at each moment. Everything else is inner harmony. The arranger tries candidate transpositions (whole octaves by default) and keeps the one that fits the guitar best. Keeping the written pitch earns a bonus, because fidelity matters. Notes still out of range are moved by an octave. Chords are then thinned to the difficulty level, keeping notes that add a new pitch class and dropping octave doublings first.
3. **Finger.** A **beam search** chooses a string and fret for every note across the whole piece. Each hypothesis tracks which notes are still ringing and where the hand is. Costs cover position shifts (more expensive when there is little time to move), stretches (worse near the nut, where frets are wider), barre chords, high frets, and releasing a held note early. Hand position is part of the search state, so look-ahead decides where the hand settles.
4. **Verify.** An independent **playability checker** re-examines every instant. It confirms one note per string, frets within range, and that string plus fret produces the right pitch. It also confirms the hand shape is holdable: at most four fingers, or a barre with no open string under it, within the allowed stretch.
5. **Write.** The output is MusicXML with one tuned staff and an explicit string and fret on every note. Durations are split into writable values (dotted notes, tuplets, ties across barlines), with the melody in voice 1 and accompaniment in voice 2. The same arrangement is also written as plain-text tab.

The browser draws the result with **alphaTab**, showing standard notation above tablature, and plays it with a General MIDI soundfont.

Here is the *Ode to Joy* piano score arranged at intermediate level, as produced by the app (first four bars):

```text
e|-0-0-1-3-|-3-1-0---|-------0-|-0-----|
B|---------|-------3-|-1-1-3---|---3-3-|
G|-0---0---|-0---0---|-0---0---|-0---0-|
D|-2---2---|-0---2---|-2---0---|-2---0-|
A|-3---3---|-2---3---|-3---2---|-3---2-|
E|---------|---------|---------|-------|
```

The melody sits on the top two strings, and the left-hand piano chords became the open **C** (`x32010`) and **G** shapes every guitarist learns first. No rule in the code says "use open chords". That choice falls out of the cost model.

## Tech stack and project structure

| Layer | Technology |
|---|---|
| Frontend | React 19, TypeScript 6, Vite 8, React Router 7, [alphaTab](https://alphatab.net) 1.9 for notation, tab and audio |
| Backend | ASP.NET Core minimal APIs on .NET 10, background worker using `System.Threading.Channels` |
| Arrangement engine | Plain .NET 10 class library with no dependencies |
| Music recognition | Audiveris 5.11 (Java, run as a sandboxed child process) |
| Storage | JSON and files on disk, compatible with the original `.GuitarConversion/` layout |
| Tests | xUnit, ASP.NET Core `WebApplicationFactory`, Vitest, Testing Library, plus a Docker smoke test |
| Delivery | Multi-stage Dockerfile, Docker Compose, GitHub Actions, GitHub Container Registry, Dependabot |

```text
.
├── backend/                     ASP.NET Core API (kept the original routes)
│   ├── API/                     projectEndpoints, fileHandlingEndpoints, conversionEndpoints
│   └── Services/                ProjectStore (storage), ConversionWorker, Audiveris OMR wrapper
├── engine/GuitarConversion.Engine/
│   ├── Music/                   MusicXML reader, score model, pitch spelling
│   ├── Guitar/                  tunings, difficulty profiles, hand-shape rules
│   ├── Arrangement/             arranger, voicing generator, fingering beam search, checker
│   └── Output/                  MusicXML (notation + tab) and plain-text tab writers
├── frontend/src/
│   ├── pages/                   mainCanvas (home) and projectPage
│   ├── components/              TabViewer (alphaTab), ConvertPanel, ConversionReport
│   └── api.ts, helper.tsx       typed API client and error handling
├── tests/                       engine unit/property tests and API integration tests
├── samples/                     demo scores (MusicXML, PDF and LilyPond source)
├── scripts/                     sample generator, smoke test, screenshot capture
├── Dockerfile, docker-compose.yml
└── .github/                     CI/CD workflow and Dependabot
```

## API

All endpoints return JSON, and errors use [RFC 9457 problem details](https://www.rfc-editor.org/rfc/rfc9457) with a human-readable `detail`. Ids must be server-issued GUIDs. Anything else is a 404, so request input can never steer a file path.

| Method and path | Purpose |
|---|---|
| `POST /api/newProject` | Create a project (optional body `{ "name": "…" }`) |
| `GET /api/getProjects` · `GET /api/getProject/{projectId}` | List projects / read one |
| `PATCH /api/projects/{projectId}` · `DELETE /api/projects/{projectId}` | Rename / delete |
| `POST /api/fileHandling/{projectId}/newPdf` · `…/newScore` | Upload a PDF / MusicXML (multipart field `file`, max 25 MB) |
| `GET /api/fileHandling/getSheets/{projectId}` | List sheets with their original file names |
| `GET /api/fileHandling/{projectId}/{fileId}` | Download a sheet (PDFs inline for the viewer) |
| `POST /api/conversions/{projectId}` | Start a conversion: `{ "sheetId", "settings": { "difficulty", "tuning", "capo", "transpose", "allowKeyChange" } }` → `202` |
| `GET /api/conversions/{projectId}[/{conversionId}]` | List conversions / poll one (`queued` → `recognizing` → `arranging` → `completed` or `failed`) |
| `GET /api/conversions/{projectId}/{conversionId}/musicxml` · `…/tab` | The result as MusicXML / plain-text tab |
| `GET /api/capabilities` | Tunings, difficulties, upload limit, and whether PDF recognition is available |
| `GET /health` | Health check for containers and load balancers |

[`backend/MyApp.Api.http`](backend/MyApp.Api.http) has ready-to-run requests for VS Code or Rider.

## Testing and CI/CD

```bash
npm test                                   # everything below except Docker
dotnet test MyApp.slnx                     # 112 engine tests + 34 API tests
npm --prefix frontend test                 # 34 frontend tests
npm --prefix frontend run lint             # oxlint
docker compose up -d && npm run smoke      # end-to-end against the running container
```

What the tests cover:

- **Engine (112 tests).** These include MusicXML edge cases (ties, voices, transposing instruments, pickups, timewise scores, `.mxl`), security cases (an XXE payload, broken archives, non-scores), hand-shape rules on real chords (open C, the F barre, impossible shapes), and the arranger's musical decisions. There are also **property tests**: 30 random scores across every difficulty, tuning and several capo positions must produce zero playability issues and keep 100% of the melody. A fixed-seed determinism test and end-to-end runs over the demo scores round it out.
- **API (34 tests).** The real HTTP pipeline runs in memory against a temporary folder, with a scriptable fake for Audiveris. The tests check project lifecycle, compatibility with data written by the original version, path-traversal attempts, rejected uploads, MusicXML served only as a download, conversion jobs from start to finish, OMR failures, invalid settings, and jobs interrupted by a restart.
- **Frontend (34 tests).** Component tests drive the pages like a user would: upload, choose settings, convert, follow progress, rename, and the error states. A **contract test** loads MusicXML generated by the real engine into the real alphaTab and checks that every string, fret and pitch survives. The engine has a matching test that keeps that fixture up to date (`UPDATE_GOLDEN=1 dotnet test` regenerates it).
- **Smoke test.** [`scripts/smoke-test.sh`](scripts/smoke-test.sh) drives a running container through the public API. It converts both MusicXML samples, runs the PDF through real Audiveris, and checks that the web app, music font and soundfont are all served.

**Continuous integration** ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) runs on every pull request and every push to `main`:

1. **Backend.** Restore, build in Release with warnings as errors (which includes NuGet vulnerability audits), then run the tests with coverage.
2. **Frontend.** `npm ci`, lint, type-check, tests with coverage, and a production build.
3. **Docker.** Build the image and run the end-to-end smoke test against it, including real PDF recognition.

**Continuous delivery.** On a push to `main`, after every check has passed, the image is published to the GitHub Container Registry as `ghcr.io/<owner>/guitarconversion:latest` and `:sha-<commit>`. It can be deployed to any container host (Azure Container Apps, Fly.io, Render, a VM with Docker…) with a volume mounted at `/data`. Dependabot proposes weekly updates for NuGet, npm, Docker and GitHub Actions.

## Development timeline

| When | Milestone |
|---|---|
| **31 Jul 2026** | Project scaffolded: React + TypeScript (Vite) frontend, ASP.NET Core (.NET 10) backend, and one `npm run dev` script that starts both |
| **1–3 Aug** | Top bar and project list on the home page. Projects saved as folders under `.GuitarConversion/`, each with its own `package.json`. Clicking a project opens its page, which loads the project by id |
| **7–9 Aug** | PDF upload API wired to the project page, a PDF viewer endpoint, and an endpoint listing a project's PDFs |
| **25 Aug** | Endpoints reorganised by category (`/api/fileHandling/…`) |
| **Nov 2026, engine** | Arrangement engine: MusicXML reader, melody and bass detection, octave choice, beam-search fingering, the independent playability checker, and the MusicXML and text-tab writers, with unit and property tests |
| **Nov 2026, product** | Conversion API with background jobs, Audiveris PDF recognition, and a new UI with conversion settings, progress, alphaTab notation, tab and playback |
| **Nov 2026, delivery** | Integration and component tests, the alphaTab contract test, Docker image, smoke test, GitHub Actions CI/CD, and this README |

## Bugs we found and fixed

Some bugs were in the original code, some appeared while the converter was being built, and several were caught by the tests and checks described above.

| Bug | Effect | Fix |
|---|---|---|
| **Path traversal in file downloads.** The only guard was `pdfId.Contains("..")`, and an experimental `/cybersec/` endpoint had no check at all | A crafted id could reach files outside a project folder | Every id is parsed as a GUID before it touches a path; file ids must match `{guid}.pdf\|musicxml\|mxl`. Tests try `..%2F`, `package.json` and bogus extensions |
| **One broken project folder broke the home page.** A folder with an empty `package.json` made `/api/getProjects` throw | The whole project list failed to load | Invalid or unreadable folders are skipped and logged. A test recreates the exact broken folder |
| **Uploads trusted the browser's content type** | Any file renamed to `.pdf` was accepted; upload errors were only printed to the console | Content is checked (`%PDF-` header; MusicXML is actually parsed) and the reason is shown to the user |
| **Stale project page.** The page's effect had an empty dependency list but read `projectId` | Moving between projects could show the previous project's data | Effects depend on `projectId`, and polling depends only on the active job's id |
| **PDF list route mismatch** (work in progress) | The route moved to `/api/fileHandling/api/getPdfArray/…` while the page still called `/api/fileHandling/getPdfArray/…`, so PDFs never listed | Route restored. A sheet listing with original file names replaces the bare id list |
| **PDF viewer pointed at a disk path** (work in progress) | The iframe pointed at `.GuitarConversion/…`, which the web server does not serve | The viewer uses the API's inline PDF endpoint |
| **Crash on wide stretches** in the fingering search: `Math.Clamp` received min > max for a four-fret stretch | Any intermediate-level piece with such a stretch failed to convert | Explicit handling for stretches wider than the hand window. Found by the random-score property tests |
| **Melodies dropped an octave for no reason** | The arranger preferred slightly lower frets over the composer's octave | A fidelity cost for transposing. Hand position became part of the search state, which also fixed C4 being played at G-string fret 5 instead of B-string fret 1 |
| **Tab drawn one string off** | alphaTab maps the tuning by the staff's line count, so a 5-line staff with 6 strings shifted every note | One staff line per string. Caught by the alphaTab **contract test** on its first run |
| **No sound in the Docker build** | The server refused to serve the `.sf2` soundfont (unknown file type), so Play never became available | Registered the type. The smoke test now checks that the soundfont and music font are served |
| **Tablature without notation** | alphaTab's importer treats a six-line tuned staff as tab only | The viewer switches both standard notation and tab on before drawing |
| **`POST /api/newProject` without a body returned 404** after adding the optional name | The original frontend call would have broken | The body is read only when JSON is sent. A test covers the empty-body call |
| **Vulnerable dependencies** | `Microsoft.OpenApi` 2.1.0 ([GHSA-v5pm-xwqc-g5wc](https://github.com/advisories/GHSA-v5pm-xwqc-g5wc)) and high-severity advisories in Vite 8.2.0 and two of its dependencies | Upgraded to patched versions. CI now fails on known vulnerable NuGet packages |

## Known limitations and roadmap

- **No user accounts yet.** Everyone who can reach the server sees every project. Add authentication before exposing it on the public internet.
- **OMR quality depends on the PDF.** Clean, printed scores work well; phone photos, handwriting and dense orchestral scores do not. MusicXML exported from MuseScore, Sibelius, Finale or Dorico is always the most accurate input. Only the first movement of a multi-movement PDF is converted.
- **Musical scope.** Lyrics, chord symbols, dynamics, articulations and grace notes are not carried over. Left-hand finger numbers, right-hand patterns and an automatic capo suggestion are natural next steps.
- **Single server.** Storage is the local file system and jobs run one at a time, which is fine for a classroom or a small group. More users would need a database, object storage and a shared queue.
- **Platform.** The Docker image is x86-64 only, because Audiveris publishes x86-64 Linux packages. The PDF preview relies on the browser's built-in PDF viewer.

## Video Implementation

https://drive.google.com/file/d/1rDYS-2O2lVheCN4TPw45rfK4tRA24lJv/view?usp=sharing

## Credits and licences

- [Audiveris](https://github.com/Audiveris/audiveris) (AGPL-3.0) performs optical music recognition. It is included unmodified in the Docker image and runs as a separate program. If you distribute the image or run it as a public service, honour the AGPL for Audiveris by pointing users to its source code.
- [alphaTab](https://alphatab.net) (MPL-2.0) renders notation and tablature and plays audio. It ships the [Bravura](https://github.com/steinbergmedia/bravura) music font (SIL Open Font License) and the SONiVOX soundfont (Apache-2.0).
- *Ode to Joy* (Beethoven) and *Minuet in G* (Petzold) are in the public domain. The piano settings in `samples/` were written for this project and generated by [`scripts/generate_samples.py`](scripts/generate_samples.py). The PDF was engraved with LilyPond from [`samples/ode-to-joy-piano.ly`](samples/ode-to-joy-piano.ly).
- Screenshots were captured from the running app with [`scripts/capture-screenshots.mjs`](scripts/capture-screenshots.mjs) (Playwright).
