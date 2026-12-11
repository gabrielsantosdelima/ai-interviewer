#!/usr/bin/env bash
# Builds the web front end and starts the local web app on 127.0.0.1 (default port 5080).
# Usage: scripts/start-web.sh [--port <1024-65535>]
set -euo pipefail

port=5080
if [ "${1:-}" = "--port" ]; then
  port="${2:?--port needs a number}"
fi

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

if ! command -v node >/dev/null 2>&1; then
  echo "Node.js 22 or newer is required (https://nodejs.org). 'node' was not found." >&2
  exit 1
fi
node_major="$(node -v | sed -E 's/^v([0-9]+).*/\1/')"
if [ "$node_major" -lt 22 ]; then
  echo "Node.js 22 or newer is required (found $(node -v))." >&2
  exit 1
fi

if ! command -v dotnet >/dev/null 2>&1; then
  echo "The .NET 10 SDK is required (https://dotnet.microsoft.com/download). 'dotnet' was not found." >&2
  exit 1
fi
dotnet_major="$(dotnet --version | sed -E 's/^([0-9]+).*/\1/')"
if [ "$dotnet_major" -lt 10 ]; then
  echo "The .NET 10 SDK is required (found $(dotnet --version))." >&2
  exit 1
fi

cd "$repo/web"
if [ ! -d node_modules ]; then
  npm ci
fi
npm run build

cd "$repo"
echo "Starting ai-interviewer at http://127.0.0.1:$port (Ctrl+C stops it)"
exec dotnet run --project src/Interviewer.Web -c Release -- --port "$port"
