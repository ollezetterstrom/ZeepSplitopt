#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GAME_DIR="${1:-${ZEEPKIST_DIR:-}}"

if [ -z "$GAME_DIR" ]; then
  echo "Usage: ./build.sh /path/to/Zeepkist  (or set ZEEPKIST_DIR)" >&2
  exit 1
fi

if [ ! -d "$GAME_DIR/Zeepkist_Data/Managed" ]; then
  echo "Error: Could not find '$GAME_DIR/Zeepkist_Data/Managed'" >&2
  exit 1
fi

dotnet build "$ROOT/src/SplitScreen.Mod/SplitScreen.Mod.csproj" -c Release -p:ZeepkistDir="$GAME_DIR"
mkdir -p "$ROOT/artifacts"
cp "$ROOT/src/SplitScreen.Mod/bin/Release/net472/SplitScreenTimeAttack.dll" "$ROOT/artifacts/"
echo "Built: $ROOT/artifacts/SplitScreenTimeAttack.dll"
