#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT_DIR/EasySCP.csproj"
PACKAGING_DIR="$ROOT_DIR/packaging/appimage"
ARTIFACTS_DIR="$ROOT_DIR/artifacts"
PUBLISH_DIR="$ARTIFACTS_DIR/linux-x64/publish"
APPDIR="$ARTIFACTS_DIR/appimage/EasySCP.AppDir"
OUTPUT_FILE="$ARTIFACTS_DIR/EasySCP-x86_64.AppImage"

APPIMAGETOOL_VERSION="1.9.1"
APPIMAGETOOL_URL="https://github.com/AppImage/appimagetool/releases/download/${APPIMAGETOOL_VERSION}/appimagetool-x86_64.AppImage"
APPIMAGETOOL_SHA256="ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0"
TOOLS_DIR="$ROOT_DIR/.tools"

die() {
  echo "error: $*" >&2
  exit 1
}

checksum_matches() {
  local file="$1"
  local actual
  actual="$(sha256sum "$file" | awk '{print $1}')"
  [[ "$actual" == "$APPIMAGETOOL_SHA256" ]]
}

download_appimagetool() {
  local destination="$1"
  local partial="${destination}.part"

  rm -f "$partial"
  echo "Downloading appimagetool ${APPIMAGETOOL_VERSION}..." >&2
  if command -v curl >/dev/null 2>&1; then
    curl --fail --location --retry 3 --output "$partial" "$APPIMAGETOOL_URL" \
      || { rm -f "$partial"; die "failed to download appimagetool"; }
  elif command -v wget >/dev/null 2>&1; then
    wget --output-document="$partial" "$APPIMAGETOOL_URL" \
      || { rm -f "$partial"; die "failed to download appimagetool"; }
  else
    die "curl or wget is required to download appimagetool"
  fi

  if ! checksum_matches "$partial"; then
    rm -f "$partial"
    die "appimagetool checksum mismatch; expected ${APPIMAGETOOL_SHA256}"
  fi

  chmod 0755 "$partial"
  mv -f "$partial" "$destination"
}

resolve_appimagetool() {
  local candidate

  if [[ -n "${APPIMAGETOOL:-}" ]]; then
    candidate="$APPIMAGETOOL"
    [[ -x "$candidate" ]] || die "APPIMAGETOOL is not executable: $candidate"
    printf '%s\n' "$candidate"
    return
  fi

  for candidate in appimagetool appimagetool-x86_64.AppImage; do
    if command -v "$candidate" >/dev/null 2>&1; then
      command -v "$candidate"
      return
    fi
  done

  candidate="$TOOLS_DIR/appimagetool-x86_64.AppImage"
  if [[ ! -f "$candidate" ]] || ! checksum_matches "$candidate"; then
    mkdir -p "$TOOLS_DIR"
    download_appimagetool "$candidate"
  fi
  printf '%s\n' "$candidate"
}

command -v dotnet >/dev/null 2>&1 || die "dotnet SDK not found in PATH"
command -v sha256sum >/dev/null 2>&1 || die "sha256sum not found in PATH"

APPIMAGETOOL_BIN="$(resolve_appimagetool)"

echo "Publishing EasySCP for linux-x64..."
rm -rf "$PUBLISH_DIR" "$APPDIR"
mkdir -p "$PUBLISH_DIR" "$APPDIR"

dotnet publish "$PROJECT" \
  --configuration Release \
  --runtime linux-x64 \
  --self-contained true \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  --output "$PUBLISH_DIR"

echo "Assembling AppDir..."
mkdir -p \
  "$APPDIR/usr/bin" \
  "$APPDIR/usr/share/applications" \
  "$APPDIR/usr/share/icons/hicolor/scalable/apps"

cp -a "$PUBLISH_DIR/." "$APPDIR/usr/bin/"
install -m 0755 "$PACKAGING_DIR/AppRun" "$APPDIR/AppRun"
install -m 0644 "$PACKAGING_DIR/easyscp.desktop" "$APPDIR/easyscp.desktop"
install -m 0644 "$PACKAGING_DIR/easyscp.desktop" "$APPDIR/usr/share/applications/easyscp.desktop"
install -m 0644 "$PACKAGING_DIR/easyscp.svg" "$APPDIR/easyscp.svg"
install -m 0644 "$PACKAGING_DIR/easyscp.svg" "$APPDIR/usr/share/icons/hicolor/scalable/apps/easyscp.svg"

echo "Building AppImage..."
mkdir -p "$ARTIFACTS_DIR"
rm -f "$OUTPUT_FILE"

if [[ "$APPIMAGETOOL_BIN" == *.AppImage ]]; then
  APPIMAGE_EXTRACT_AND_RUN=1 ARCH=x86_64 VERSION="${VERSION:-1.0.0}" \
    "$APPIMAGETOOL_BIN" "$APPDIR" "$OUTPUT_FILE"
else
  ARCH=x86_64 VERSION="${VERSION:-1.0.0}" \
    "$APPIMAGETOOL_BIN" "$APPDIR" "$OUTPUT_FILE"
fi

[[ -f "$OUTPUT_FILE" ]] || die "AppImage was not created"
chmod 0755 "$OUTPUT_FILE"

echo "Created: $OUTPUT_FILE"
