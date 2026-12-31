#!/usr/bin/env bash
# Builds what is given to people: the program folder, the installer and the .zip, all for the version in game/project.godot.
# Usage: tools/release.sh [Windows|Linux]. Needs Godot 4.8 (.NET) as "godot" or $GODOT, its export templates, the .NET 10 SDK, and makensis (NSIS 3).
set -euo pipefail
cd "$(dirname "$0")/.."; GODOT="${GODOT:-godot}"; FOR="${1:-Windows}"; case "$FOR" in Windows) EXE=OstrichFarm.exe;; Linux) EXE=OstrichFarm;; *) echo "Windows or Linux" >&2; exit 2;; esac
VERSION=$(sed -n 's/^config\/version="\(.*\)"/\1/p' game/project.godot); [[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] || { echo "The version '$VERSION' is not usable" >&2; exit 1; }
grep -q "^## $VERSION," game/config/changelog.md || { echo "game/config/changelog.md has no entry for $VERSION" >&2; exit 1; }
# Windows wants four numbers. A release candidate counts below the finished version: 1.0.0-rc.1 is 1.0.0.1, and 1.0.0 is 1.0.0.1000.
LAST=1000; [[ "$VERSION" == *-* ]] && LAST=$(grep -oE '[0-9]+$' <<<"$VERSION" || echo 0); NUMBER="${VERSION%%-*}.$LAST"
OUT="$PWD/build/$FOR/OstrichFarm"; mkdir -p "$OUT"; find "$OUT" -mindepth 1 -delete
cp game/export_presets.cfg build/presets.original; trap 'cp build/presets.original game/export_presets.cfg' EXIT
sed -i "s/FILE_VERSION/$NUMBER/" game/export_presets.cfg
"$GODOT" --headless --path game --import > build/import.log 2>&1 || true
"$GODOT" --headless --path game --export-release "$FOR" "$OUT/$EXE" 2>&1 | tee build/export.log | grep -iE "error|warning" || true
[ -s "$OUT/$EXE" ] && compgen -G "$OUT/data_OstrichFarm_*/OstrichFarm.dll" > /dev/null || { echo "The export did not work, see build/export.log" >&2; exit 1; }
# Browsers need the original pages, sounds and fonts. Inside the program Godot keeps its own versions.
mkdir -p "$OUT/web/sounds" "$OUT/web/fonts"; cp -r game/alerts "$OUT/web/alerts"; cp game/assets/sounds/*.ogg "$OUT/web/sounds/"; cp game/assets/ui/fonts/*.woff2 "$OUT/web/fonts/"; cp game/assets/ui/body.woff2 "$OUT/web/"
cp docs/THIRD-PARTY.txt game/assets/ui/FONT-LICENSES.txt "$OUT/"; cp game/config/changelog.md "$OUT/Update log.md"
[ "$FOR" = Windows ] || { echo "$OUT"; exit 0; }
( cd build/Windows; rm -f ./OstrichFarm-*; zip -qr "OstrichFarm-$VERSION-portable.zip" OstrichFarm; makensis -V2 -DVERSION="$VERSION" -DNUMBER="$NUMBER" -DFILES="$OUT" -DOUTFILE="$PWD/OstrichFarm-Setup-$VERSION.exe" "$OLDPWD/tools/installer.nsi"; sha256sum "OstrichFarm-Setup-$VERSION.exe" "OstrichFarm-$VERSION-portable.zip" > "OstrichFarm-$VERSION-sha256.txt"; ls -l OstrichFarm-* )
