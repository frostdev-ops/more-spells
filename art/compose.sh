#!/usr/bin/env bash
# ImageMagick 7 and the two Noto fonts below. Run this via tools/run exec.
# The unlettered art and its generation prompts live together in source/.
set -euo pipefail
cd "$(dirname "$0")"
bold=/usr/share/fonts/noto/NotoSerifDisplay-Bold.ttf
regular=/usr/share/fonts/noto/NotoSerif-Regular.ttf
export MAGICK_THREAD_LIMIT=2

# Kiln reserves 21 pixels on each edge of the 256px mod slot.
magick source/emblem.png -trim +repage -resize 214x214 -background none \
  -gravity center -extent 256x256 -colorspace sRGB -depth 8 PNG32:../mod-icon.png
magick -size 512x512 radial-gradient:'#2c4b6c-#06141f' \
  \( source/emblem.png -trim +repage -resize 460x460 \) -gravity center -composite \
  -depth 8 PNG24:thumb_512.png
magick thumb_512.png -resize 256x256 PNG24:icon_256.png

# Position each line by its visible top-left corner. Use a soft shadow for small previews.
line() {
  local font=$1 pts=$2 color=$3 copy=$4 x=$5 y=$6
  text+=( '(' +size -gravity northwest -background none -fill "$color" -font "$font" -pointsize "$pts"
           "label:$copy" -trim +repage '(' +clone -background '#020709' -shadow 91x4+1+4 ')'
           +swap -background none -layers merge +repage ')'
           -gravity northwest -geometry "+$((x-7))+$((y-4))" -composite )
}

# name width height source title-size left top line-step [caption size left top]
card() {
  local name=$1 w=$2 h=$3 source=$4 pts=$5 x=$6 y=$7 step=$8
  local -a text=() shade=()
  line "$bold" "$pts" '#fff2d7' More "$x" "$y"
  line "$bold" "$pts" '#fff2d7' Spells "$x" "$((y+step))"
  shift 8
  if (( $# )); then
    line "$regular" "$2" '#f0e5d3' "$1" "$3" "$4"
    shade+=( '(' -size "1x$((h/4))" gradient:'#02111b00-#02111bc4' -resize "${w}x$((h/4))!" ')' -gravity south -composite )
  fi
  magick "source/$source.png" -resize "${w}x${h}^" -gravity center -extent "${w}x${h}" +repage \
    \( -size "${h}x$((w/2))" gradient:'#04121c90-#04121c00' -rotate -90 \) -gravity west -composite \
    "${shade[@]}" "${text[@]}" -depth 8 -set title 'More Spells' "PNG24:$name.png"
}
spells=73   # the progression spells in the README and the Spells tab (src/SpellMenu.cs)
caption="$spells new staff spells for Enshrouded  ·  a Kiln mod"
card thumb_1920x1080       1920 1080 hero     186 96 325 176 "$caption" 40 99 949
card nexus_main_1280x720   1280  720 hero     124 64 217 117 "$caption" 27 66 633
card nexus_banner_1920x480 1920  480 panorama 106 62 135 102
card banner_1300x372       1300  372 panorama  72 42 112  69
card github_social_1280x640 1280 640 hero     112 90 172 106 "$spells staff spells for Enshrouded" 26 92 448
card discord_1200x630      1200  630 hero     113 56 174 107 "$spells spells and their Eternal twins" 24 58 450
magick github_social_1280x640.png -sampling-factor 4:4:4 -interlace Plane -quality 92 github_social_1280x640.jpg

# All layouts together, including launcher icon previews at 48 and 32 pixels.
magick -size 1600x1133 xc:'#101c25' \
  \( thumb_1920x1080.png -resize 944x531 \) -geometry +24+24 -composite \
  \( github_social_1280x640.png -resize 584x292 \) -geometry +992+24 -composite \
  \( nexus_banner_1920x480.png -resize 944x236 \) -geometry +24+579 -composite \
  \( banner_1300x372.png -resize 944x270 \) -geometry +24+839 -composite \
  \( discord_1200x630.png -resize 584x307 \) -geometry +992+340 -composite \
  \( nexus_main_1280x720.png -resize 584x329 \) -geometry +992+671 -composite \
  \( thumb_512.png -resize 85x85 \) -geometry +992+1024 -composite \
  \( icon_256.png -resize 85x85 \) -geometry +1101+1024 -composite \
  \( ../mod-icon.png -resize 85x85 \) -geometry +1210+1024 -composite \
  \( ../mod-icon.png -resize 48x48 \) -geometry +1319+1042 -composite \
  \( ../mod-icon.png -resize 32x32 \) -geometry +1391+1050 -composite \
  -background '#101c25' -trim +repage -bordercolor '#101c25' -border 24 PNG24:contact_sheet.png
magick identify -format '%f %wx%h %[channels] %b\n' ../mod-icon.png *.png *.jpg
