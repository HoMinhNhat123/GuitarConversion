import { useEffect, useRef, useState } from 'react'
import * as alphaTab from '@coderline/alphatab'
import './TabViewer.css'

interface TabViewerProps {
  /** URL of a MusicXML file with string and fret on every note. */
  url: string
}

type LoadState = 'loading' | 'ready' | 'error'

/**
 * Renders guitar notation with linked tablature using alphaTab, with synthesized playback
 * and a cursor that follows the music.
 */
export function TabViewer({ url }: TabViewerProps) {
  const hostRef = useRef<HTMLDivElement>(null)
  const scrollRef = useRef<HTMLDivElement>(null)
  const apiRef = useRef<alphaTab.AlphaTabApi | null>(null)
  const [state, setState] = useState<LoadState>('loading')
  const [playerReady, setPlayerReady] = useState(false)
  const [playing, setPlaying] = useState(false)
  const [speed, setSpeed] = useState(1)

  useEffect(() => {
    const host = hostRef.current
    if (!host) return
    setState('loading')
    setPlayerReady(false)
    setPlaying(false)

    const api = new alphaTab.AlphaTabApi(host, {
      core: { fontDirectory: '/font/' },
      display: { staveProfile: alphaTab.StaveProfile.ScoreTab, layoutMode: alphaTab.LayoutMode.Page, scale: 0.95 },
      player: {
        playerMode: alphaTab.PlayerMode.EnabledSynthesizer,
        soundFont: '/soundfont/sonivox.sf2',
        scrollElement: scrollRef.current ?? undefined,
        enableCursor: true,
        enableUserInteraction: true
      }
    })
    apiRef.current = api
    api.renderFinished.on(() => setState('ready'))
    api.error.on(() => setState('error'))
    api.playerReady.on(() => setPlayerReady(true))
    api.playerStateChanged.on((e) => setPlaying(e.state === alphaTab.synth.PlayerState.Playing))

    const controller = new AbortController()
    fetch(url, { signal: controller.signal })
      .then((res) => {
        if (!res.ok) throw new Error(`HTTP ${res.status}`)
        return res.arrayBuffer()
      })
      .then((buffer) => {
        // alphaTab's importer treats a six-line tuned staff as tab only; guitarists usually want notation above it too.
        const score = alphaTab.importer.ScoreLoader.loadScoreFromBytes(new Uint8Array(buffer), api.settings)
        for (const track of score.tracks) {
          for (const staff of track.staves) {
            staff.showStandardNotation = true
            staff.showTablature = true
          }
        }
        api.renderScore(score)
      })
      .catch((e: unknown) => {
        if (!(e instanceof DOMException && e.name === 'AbortError')) setState('error')
      })

    return () => {
      controller.abort()
      api.destroy()
      apiRef.current = null
    }
  }, [url])

  const changeSpeed = (value: number) => {
    setSpeed(value)
    if (apiRef.current) apiRef.current.playbackSpeed = value
  }

  return (
    <div className="tabViewer">
      <div className="tabToolbar" role="toolbar" aria-label="Playback">
        <button type="button" onClick={() => apiRef.current?.playPause()} disabled={!playerReady}>
          {playing ? 'Pause' : 'Play'}
        </button>
        <button type="button" className="secondary" onClick={() => apiRef.current?.stop()} disabled={!playerReady}>
          Stop
        </button>
        <label className="speed">
          Speed
          <select value={speed} onChange={(e) => changeSpeed(Number(e.target.value))}>
            <option value={0.5}>50%</option>
            <option value={0.75}>75%</option>
            <option value={1}>100%</option>
          </select>
        </label>
        <button type="button" className="secondary" onClick={() => apiRef.current?.print()} disabled={state !== 'ready'}>
          Print
        </button>
        {!playerReady && state === 'ready' && <span className="hint">Loading sounds…</span>}
      </div>

      {state === 'loading' && <div className="tabStatus">Drawing the tab…</div>}
      {state === 'error' && <div className="tabStatus error">The tab could not be displayed. You can still download it below.</div>}

      <div className="tabScroll" ref={scrollRef}>
        <div ref={hostRef} className="tabHost" data-testid="alphatab-host" />
      </div>
    </div>
  )
}
