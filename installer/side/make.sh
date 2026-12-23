#!/bin/bash
# Redraws the installer's pictures for each display scale: the side picture (100.bmp and so on) from side.svg and the
# corner logo (header-100.bmp and so on) from header.svg. Both use ../../app/art/logo.svg. Only needed after changing one of those.
# Needs: apt install librsvg2-bin imagemagick fonts-inter
set -euo pipefail
cd "$(dirname "$0")"
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
cp ../../app/art/logo.svg "$work/"
draw() { # svg, view, width, height, output
  sed "s/viewBox=\"[^\"]*\"/viewBox=\"$2\" width=\"$3\" height=\"$4\"/" "$1" > "$work/page.svg"
  rsvg-convert "$work/page.svg" | convert png:- -type truecolor "BMP3:$5"
}
# Windows rounds the installer's panels differently at each scale. These are its real sizes, so nothing gets stretched.
for size in 100:164:314:150:57 125:191:386:175:70 150:245:458:225:83 200:327:603:300:109; do
  IFS=: read -r scale w h hw hh <<< "$size"
  draw side.svg "$(awk "BEGIN { v = $w * 314 / $h; printf \"%.3f 0 %.3f 314\", 82 - v / 2, v }")" "$w" "$h" "$scale.bmp"
  draw header.svg "$(awk "BEGIN { v = $hh * 150 / $hw; printf \"0 %.3f 150 %.3f\", 28.5 - v / 2, v }")" "$hw" "$hh" "header-$scale.bmp"
done
