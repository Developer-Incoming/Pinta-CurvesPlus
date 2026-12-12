#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT_DIR"

MAUTIL_BIN="$(command -v mautil || true)"
if [[ -z "$MAUTIL_BIN" && -x "$HOME/.dotnet/tools/mautil" ]]; then
  MAUTIL_BIN="$HOME/.dotnet/tools/mautil"
fi

if [[ -z "$MAUTIL_BIN" ]]; then
  echo "Error: mautil not found. Install it with: dotnet tool install --global Mono.Addins.UtilTool" >&2
  exit 1
fi

echo "==> Building CurvesPlus solution (Release)..."
dotnet build CurvesPlus.sln -c Release

echo "==> Running unit tests..."
dotnet test CurvesPlus.sln -c Release --no-build --logger "console;verbosity=normal"

echo "==> Packaging Mono.Addins .mpack..."
rm -f CurvesPlus.1.0.0.mpack
DOTNET_ROLL_FORWARD=Major "$MAUTIL_BIN" pack CurvesPlus/bin/Release/net8.0/CurvesPlus.dll

echo "==> Inspecting add-in manifest & package contents..."
DOTNET_ROLL_FORWARD=Major "$MAUTIL_BIN" info CurvesPlus/bin/Release/net8.0/CurvesPlus.dll --full --xml
unzip -l CurvesPlus.1.0.0.mpack

echo "==> Build complete: $ROOT_DIR/CurvesPlus.1.0.0.mpack"
