#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# The iOS app icon is the original 1024-pixel artwork for both products.
set -euo pipefail
iconset="$SCRIPT_OUTPUT_FILE_0"
mkdir -p "$iconset"
for size in 16 32 128 256 512; do
   sips -z "$size" "$size" "$SCRIPT_INPUT_FILE_0" --out "$iconset/icon_${size}x${size}.png" >/dev/null
   pixels=$((size * 2))
   sips -z "$pixels" "$pixels" "$SCRIPT_INPUT_FILE_0" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$SCRIPT_OUTPUT_FILE_1"
