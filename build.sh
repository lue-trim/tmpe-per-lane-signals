#!/usr/bin/env bash
# Build TM:PE Per-Lane Signals (Cities: Skylines 1 local mod, net35).
#
# Usage:
#   ./build.sh [output_dir]
# Environment overrides:
#   MANAGED   path to the game's Cities_Data/Managed directory
#             (default: /opt/data/workspace/savefile_save/Managed if present)
#   CHARMONY  path to CitiesHarmony.Harmony.dll (net35, from CitiesHarmony 2.0.4)
#   DOTNET_DIR path to a dotnet SDK (default: /opt/data/dotnet then `dotnet` on PATH)
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${1:-$HERE/dist}"

DOTNET_DIR="${DOTNET_DIR:-}"
if [ -z "$DOTNET_DIR" ]; then
  if [ -d /opt/data/dotnet ]; then DOTNET_DIR=/opt/data/dotnet; fi
fi
if [ -n "$DOTNET_DIR" ]; then export PATH="$DOTNET_DIR:$PATH"; fi
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

MANAGED="${MANAGED:-/opt/data/workspace/savefile_save/Managed}"
CHARMONY="${CHARMONY:-/opt/data/workspace/savefile_save/EML_work/packages/CitiesHarmony.Harmony.2.0.4/lib/net35/CitiesHarmony.Harmony.dll}"

CSC="$(find "$DOTNET_DIR" "${HOME:-/nonexistent}/.dotnet" /usr/share/dotnet /usr/local/share/dotnet -path '*/Roslyn/bincore/csc.dll' 2>/dev/null | head -1 || true)"
[ -n "$CSC" ] || { echo "csc.dll not found; set DOTNET_DIR to a dotnet SDK install" >&2; exit 1; }
[ -f "$MANAGED/Assembly-CSharp.dll" ] || { echo "Invalid MANAGED dir: $MANAGED" >&2; exit 1; }
[ -f "$CHARMONY" ] || { echo "CitiesHarmony.Harmony.dll not found: $CHARMONY" >&2; exit 1; }

mkdir -p "$OUT"
dotnet exec "$CSC" -nologo -nostdlib -noconfig -target:library -langversion:latest \
  -out:"$OUT/TMPEPerLaneSignals.dll" \
  -r:"$MANAGED/mscorlib.dll" -r:"$MANAGED/System.dll" -r:"$MANAGED/System.Core.dll" \
  -r:"$MANAGED/Assembly-CSharp.dll" -r:"$MANAGED/ColossalManaged.dll" \
  -r:"$MANAGED/UnityEngine.dll" -r:"$MANAGED/ICities.dll" \
  -r:"$CHARMONY" \
  "$HERE/src/TMPEPerLaneSignals.cs"

echo "OK: $OUT/TMPEPerLaneSignals.dll"
md5sum "$OUT/TMPEPerLaneSignals.dll"
