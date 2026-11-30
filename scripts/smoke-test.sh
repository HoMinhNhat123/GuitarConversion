#!/usr/bin/env bash
# End-to-end smoke test against a running instance:
#   scripts/smoke-test.sh [base-url]        (default http://localhost:8080)
# Creates a project, converts the MusicXML demo score and, when the server has Audiveris, the PDF one,
# and checks that real guitar tab comes back. Needs curl and python3.
set -euo pipefail

BASE="${1:-http://localhost:8080}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
json() { python3 -c "import json,sys; d=json.load(sys.stdin); print($1)"; }

echo "Waiting for $BASE/health ..."
for _ in $(seq 1 60); do
  if curl -fsS "$BASE/health" >/dev/null 2>&1; then break; fi
  sleep 1
done
curl -fsS "$BASE/health" >/dev/null

project=$(curl -fsS -X POST "$BASE/api/newProject" -H 'Content-Type: application/json' -d '{"name":"Smoke test"}' | json 'd["projectId"]')
echo "Project $project"

convert() {
  local file="$1" route="$2" difficulty="$3"
  local sheet job status
  sheet=$(curl -fsS -F "file=@$ROOT/samples/$file" "$BASE/api/fileHandling/$project/$route" | json 'd["fileId"]')
  job=$(curl -fsS -X POST "$BASE/api/conversions/$project" -H 'Content-Type: application/json' \
        -d "{\"sheetId\":\"$sheet\",\"settings\":{\"difficulty\":\"$difficulty\"}}" | json 'd["conversionId"]')
  for _ in $(seq 1 180); do
    status=$(curl -fsS "$BASE/api/conversions/$project/$job" | json 'd["status"]')
    case "$status" in completed|failed) break ;; esac
    sleep 1
  done
  if [ "$status" != "completed" ]; then
    echo "FAIL: $file ended as '$status':" >&2
    curl -fsS "$BASE/api/conversions/$project/$job" >&2
    exit 1
  fi
  curl -fsS "$BASE/api/conversions/$project/$job" | json '"  melody kept %s%%, %s notes, %s playability issues" % (d["report"]["stats"]["melodyRetainedPercent"], d["report"]["stats"]["arrangedNotes"], len(d["report"]["playabilityIssues"]))'
  curl -fsS "$BASE/api/conversions/$project/$job/musicxml" | grep -q "<technical>" || { echo "FAIL: no tab in MusicXML" >&2; exit 1; }
  curl -fsS "$BASE/api/conversions/$project/$job/tab" | grep -q "^e|" || { echo "FAIL: no text tab" >&2; exit 1; }
  echo "OK: $file ($difficulty)"
}

convert ode-to-joy-piano.musicxml newScore beginner
convert minuet-in-g-piano.musicxml newScore advanced

if [ "$(curl -fsS "$BASE/api/capabilities" | json 'd["omrAvailable"]')" = "True" ]; then
  convert ode-to-joy-piano.pdf newPdf intermediate
else
  echo "SKIP: PDF recognition is not available on this server"
fi

# alphaTab's music font and soundfont must be served as files, not as the web app's HTML.
[ "$(curl -fsS -r 0-3 "$BASE/soundfont/sonivox.sf2")" = "RIFF" ] || { echo "FAIL: soundfont not served" >&2; exit 1; }
[ "$(curl -fsS -r 0-3 "$BASE/font/Bravura.woff2")" = "wOF2" ] || { echo "FAIL: music font not served" >&2; exit 1; }

# The built web app is served, and unknown API routes are not swallowed by it.
curl -fsS "$BASE/" | grep -q '<div id="root">' || { echo "FAIL: web app not served" >&2; exit 1; }
[ "$(curl -s -o /dev/null -w '%{http_code}' "$BASE/api/nope")" = "404" ] || { echo "FAIL: unknown API route not 404" >&2; exit 1; }

curl -fsS -X DELETE "$BASE/api/projects/$project" >/dev/null
echo "Smoke test passed."
