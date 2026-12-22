#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Local preparation and inspection only. Never upload, sign or publish.
set -euo pipefail
cd "$(dirname "$0")/.."

fail() { printf '%s\n' "$1" >&2; exit 1; }
inspect() {
   local app=$1
   local info="$app/Contents/Info.plist"
   local binary="$app/Contents/MacOS/Unda22"
   plutil -lint "$info"
   [[ $(plutil -extract CFBundleIdentifier raw "$info") == "$2" ]] || fail "Unexpected app ID"
   [[ $(plutil -extract CFBundleExecutable raw "$info") == Unda22 ]] || fail "Unexpected executable"
   [[ -x "$binary" && -s "$app/Contents/Resources/Eclipse.metal.txt" ]] || fail "Incomplete app"
   [[ $(lipo -archs "$binary") == arm64 ]] || fail "Expected Apple silicon"
   otool -L "$binary" | awk 'NR > 1 && $1 !~ /^\/(System\/Library|usr\/lib)\// {print; bad=1} END {exit bad}'
}

case "${1:-}" in
   build)
      [[ $(uname -m) == arm64 ]] || fail "Build on Apple silicon"
      swift build -c release --product Unda22Mac
      bin=$(swift build -c release --show-bin-path)
      mkdir -p out
      app=$(mktemp -d "$PWD/out/mac.XXXXXX")/Unda22.app
      mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
      cp "$bin/Unda22Mac" "$app/Contents/MacOS/Unda22"
      cp apple/Eclipse/Eclipse.metal.txt LICENSE "$app/Contents/Resources/"
      cp apple/Info.plist "$app/Contents/"
      # Isolate a local test bundle from the signed release and its preferences.
      plutil -replace CFBundleIdentifier -string com.kof22.Unda22.preview "$app/Contents/Info.plist"
      inspect "$app" com.kof22.Unda22.preview
      printf 'Local development bundle %s\n' "$app"
      ;;
   verify)
      [[ $# == 3 && $2 == /* && -d $2 && -n $3 ]] || fail "Supply absolute app path and expected Team ID"
      inspect "$2" com.kof22.Unda22
      codesign --verify --deep --strict --verbose=2 "$2"
      details=$(codesign -dv --verbose=4 "$2" 2>&1)
      grep -Fxq "TeamIdentifier=$3" <<< "$details" || fail "Unexpected signing team"
      grep -q '^Authority=Developer ID Application:' <<< "$details" || fail "Missing Developer ID"
      grep -q 'flags=.*runtime' <<< "$details" || fail "Missing hardened runtime"
      xcrun stapler validate "$2"
      spctl --assess --type execute --verbose=4 "$2"
      shasum -a 256 "$2/Contents/MacOS/Unda22"
      ;;
   *) fail "Use build or verify /absolute/Unda22.app TEAM_ID" ;;
esac
