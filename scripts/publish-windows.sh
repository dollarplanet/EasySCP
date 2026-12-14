#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT_DIR/EasySCP.csproj"
ARTIFACTS_DIR="$ROOT_DIR/artifacts"
RID="win-x64"
PUBLISH_DIR="$ARTIFACTS_DIR/$RID/publish"
OUTPUT_FILE="$ARTIFACTS_DIR/EasySCP-win-x64.exe"

die() {
  echo "error: $*" >&2
  exit 1
}

command -v dotnet >/dev/null 2>&1 || die "dotnet SDK not found in PATH"

echo "Publishing EasySCP as a single-file Windows executable ($RID)..."
rm -rf "$ARTIFACTS_DIR/$RID"
mkdir -p "$PUBLISH_DIR" "$ARTIFACTS_DIR"

dotnet publish "$PROJECT" \
  --configuration Release \
  --runtime "$RID" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  --output "$PUBLISH_DIR"

EXE_FILE="$PUBLISH_DIR/EasySCP.exe"
[[ -f "$EXE_FILE" ]] || die "published executable was not created"

EXTRA_FILES="$(find "$PUBLISH_DIR" -mindepth 1 -maxdepth 1 ! -name 'EasySCP.exe' -print)"
if [[ -n "$EXTRA_FILES" ]]; then
  printf 'Unexpected extra files in publish output:\n%s\n' "$EXTRA_FILES" >&2
  die "single-file publish did not produce exactly one executable"
fi

rm -f "$OUTPUT_FILE"
cp "$EXE_FILE" "$OUTPUT_FILE"

echo "Created: $OUTPUT_FILE"
