#!/bin/bash
# The half of on-mac.sh that runs on the Mac, in the job's checkout of this repository: mac-job.sh PREVIEW-ARGUMENTS...
# $KILN_KEEP/vfx-preview stays between jobs. on-mac.sh fills cooked/, scores/ and kiln/ there; the Python environment (NumPy, Pillow)
# and the built libvfxgpu are made here when they are missing or old. Pictures and videos go to $KILN_OUT/pictures.
set -euo pipefail
tool="$(cd "$(dirname "$0")" && pwd)"
pictures="$KILN_OUT/pictures"
mkdir -p "$KILN_KEEP/vfx-preview" "$pictures"
cd "$KILN_KEEP/vfx-preview"
for t in glslangValidator ffmpeg clang++; do command -v "$t" > /dev/null || { echo "missing on the Mac: $t" >&2; exit 1; }; done
if ! venv/bin/python -I -B -c 'import numpy, PIL' 2> /dev/null; then
    python3 -m venv --clear --system-site-packages venv
    venv/bin/python -I -m pip install --disable-pip-version-check --no-cache-dir -q numpy pillow
fi
export KILN_SRC="$PWD/kiln" KILN_OUT="$PWD/build"
bash "$tool/build.sh"
venv/bin/python -I -B "$tool/preview.py" --out "$pictures" cooked "$@"
