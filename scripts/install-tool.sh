#!/usr/bin/env bash
# Packs the interviewer CLI and installs (or updates) it as a local dotnet tool for this repository.
#
#   1. dotnet pack src/Interviewer.Cli -c Release -o artifacts/nupkg
#   2. removes the package from the global NuGet cache, so a rebuild with the same version is not shadowed
#   3. dotnet tool restore (reads .config/dotnet-tools.json, source: artifacts/nupkg via nuget.config)
#   4. dotnet interviewer --version
#
# Safe to run repeatedly. Run it from anywhere; it always works on the repository that contains this script.
set -euo pipefail

fail() {
  echo "install-tool failed: $*" >&2
  exit 1
}

command -v dotnet >/dev/null 2>&1 \
  || fail "the 'dotnet' command was not found. Install the .NET 10 SDK from https://dotnet.microsoft.com/download and open a new terminal."

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[ -f "$repo_root/ai-interviewer.slnx" ] \
  || fail "cannot find ai-interviewer.slnx in '$repo_root'. Keep this script inside the repository's scripts folder."

cd "$repo_root"
mkdir -p artifacts/nupkg

echo "==> Pack src/Interviewer.Cli into artifacts/nupkg"
dotnet pack src/Interviewer.Cli -c Release -o artifacts/nupkg --nologo \
  || fail "dotnet pack failed (see the output above)"

packages_root="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
cached="$packages_root/aiinterviewer.cli"
if [ -d "$cached" ]; then
  echo "==> Remove stale package from the NuGet cache: $cached"
  rm -rf "$cached"
fi

echo "==> Restore the local tool (dotnet tool restore)"
dotnet tool restore || fail "dotnet tool restore failed (see the output above)"

echo "==> Check the installed tool (dotnet interviewer --version)"
dotnet interviewer --version || fail "the tool was restored but 'dotnet interviewer --version' failed"

echo
echo "Done. Next: dotnet interviewer init"
