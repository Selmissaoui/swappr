#!/bin/bash
# Builds build/Swappr.app (Apple silicon + Intel). Needs Xcode or its Command Line Tools.
set -euo pipefail
cd "$(dirname "$0")"

rm -rf build
app=build/Swappr.app
mkdir -p "$app/Contents/MacOS"

for arch in arm64 x86_64; do
  xcrun swiftc -O -target "$arch-apple-macos13.0" -o "build/Swappr-$arch" Sources/*.swift
done
lipo -create -output "$app/Contents/MacOS/Swappr" build/Swappr-arm64 build/Swappr-x86_64
rm build/Swappr-arm64 build/Swappr-x86_64

cp Info.plist "$app/Contents/Info.plist"
codesign --force --sign - "$app"
(cd build && ditto -c -k --keepParent Swappr.app Swappr.zip)
echo "Built $app"
