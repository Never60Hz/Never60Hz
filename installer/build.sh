#!/bin/bash
# Builds the Windows installer from a finished app build. Needs: apt install nsis zip
# Usage: ./build.sh <folder with the app and its files> <app.ico> <output folder>
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
app=$(realpath "$1"); icon=$(realpath "$2"); mkdir -p "$3"; out=$(realpath "$3")

value() { sed -n "s/.*const string $1 = \"\(.*\)\";.*/\1/p" "$here/../app-shared/AppInfo.cs"; }
name=$(value Name); id=$(value Id); repo=$(value Repo)
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$here/../app/PCMonitor.csproj")
[[ -n "$name" && "$id" =~ ^[A-Za-z0-9]+$ && -n "$repo" ]] || { echo "Could not read the names in AppInfo.cs"; exit 1; }
# The app looks for a release under the short form of its number, so 1.0.0 would never be found.
[[ "$version" =~ ^[0-9]+\.[0-9]+(\.[1-9][0-9]*)?$ ]] || { echo "Write the version as 1.0 or 1.0.1, not as \"$version\""; exit 1; }
numbers=$version.0; [[ $version == *.*.* ]] || numbers=$version.0.0
[[ -f "$app/$id.exe" ]] || { echo "No $id.exe in $app"; exit 1; }
[[ -f "$app/battery-reader.exe" ]] || echo "WARNING: battery-reader.exe is missing, so mouse and headset rows will be empty"

# The exact official PawnIO 2.2.0 installer. It may be passed on unmodified, so never edit or re-sign it.
echo "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032  $here/PawnIO_setup.exe" | sha256sum -c --quiet

work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
mkdir "$work/stage"
cp -r "$app/." "$work/stage/"
find "$work/stage" -name '*.pdb' -delete
mkdir -p "$work/stage/licenses"; cp "$here"/licenses/* "$work/stage/licenses/"
notice="$here/../battery-reader/NOTICE.txt"
[[ ! -f "$notice" ]] || cp "$notice" "$work/stage/licenses/battery-reader-NOTICE.txt"
cp "$icon" "$work/app.ico"

# The uninstaller removes exactly what was installed, and nothing else that may be in the folder.
python3 - "$work/stage" > "$work/files.nsh" <<'PY'
import os, sys
root = sys.argv[1]; files = []; dirs = []
for d, _, names in os.walk(root):
    rel = os.path.relpath(d, root)
    if rel != '.': dirs.append(rel)
    files += [os.path.normpath(os.path.join(rel, n)) for n in names]
win = lambda p: p.replace('/', '\\').replace('$', '$$')
for f in sorted(files): print(f'Delete "$INSTDIR\\{win(f)}"')
for d in sorted(dirs, key=len, reverse=True): print(f'RMDir "$INSTDIR\\{win(d)}"')
PY

file="$out/$id-Setup-$version.exe"
makensis -V2 -WX "-DNAME=$name" "-DID=$id" "-DVERSION=$version" "-DNUMBERS=$numbers" "-DREPO=$repo" "-DSTAGE=$work/stage" "-DOUT=$file" "$here/installer.nsi"
echo "Built $file ($(stat -c %s "$file") bytes)"
# The app's updater looks for exactly this file beside the installer.
(cd "$out" && sha256sum "$(basename "$file")" | tee "$(basename "$file").sha256")
