#!/bin/bash
# Redraws the installer's side picture for each display scale. Only needed after changing side.svg.
# Needs: apt install librsvg2-bin imagemagick fonts-inter
set -euo pipefail
cd "$(dirname "$0")"
# Windows rounds the installer's panel differently at each scale. These are its real sizes, so nothing gets stretched.
for size in 100:164:314 125:191:386 150:245:458 200:327:603; do
  IFS=: read -r scale w h <<< "$size"
  view=$(awk "BEGIN { v = $w * 314 / $h; printf \"%.3f 0 %.3f 314\", 82 - v / 2, v }")
  sed "s/viewBox=\"[^\"]*\"/viewBox=\"$view\" width=\"$w\" height=\"$h\"/" side.svg | rsvg-convert | convert png:- -type truecolor "BMP3:$scale.bmp"
done
