#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."
node scripts/generate-web-campaign-catalog.mjs --check
# Publishing into an existing output can retain old fingerprinted framework files.
rm -rf -- rendered/android-web
(
    cd android
    dotnet publish ../web/IC2.Web/IC2.Web.csproj -c Release -o ../rendered/android-web --nologo
)
node scripts/check-web-publish.mjs rendered/android-web/wwwroot
if (( $# == 0 )); then
    set -- assembleDebug
fi
exec android/gradlew -p android "$@"
