#!/bin/bash
# Films on the Mac's GPU from the PC: copies the tool, the Kiln files it runs, the cooked effects and the scores over (only what
# changed), renders there, brings the pictures and videos back.
#
#   KILN_SRC=<Kiln checkout> tools/vfx-preview/on-mac.sh COOKED SCORE.json... --out DIR [preview.py's options]
#                                                        [--then SCORE.json... [options]]...
#
# The arguments are preview.py's: many scores, --view and --sky take lists, and --then starts another round with its own scores
# and options. A whole set of stills or loops is one call, and the effects load once.
# MAC (default crosspane-mac) is the ssh name, MAC_DIR (default kiln-vfx-preview) the one folder used in its home.
# Exit code: the render's own. 4: the Mac doesn't answer (asleep, away) or the connection broke. 1: setting up or copying failed.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
mac="${MAC:-crosspane-mac}"
dir="${MAC_DIR:-kiln-vfx-preview}"
ssh_=(ssh -o BatchMode=yes -o ConnectTimeout=6 -o ServerAliveInterval=5 -o ServerAliveCountMax=3)

say() { echo "on-mac: $*" >&2; }
die() { say "$2"; exit "$1"; }

# preview.py's arguments, kept in order. Scores and --out are paths on this PC: they are copied over and renamed.
cooked="" out="" video=0 round=1 in_round=0
args=()       # what preview.py gets; "@N" stands for score N
scores=()     # the scores' paths here, and the round each belongs to
round_of=()
while [ $# -gt 0 ]; do
    case "$1" in
        --out|--out=*)
            [ -z "$out" ] || die 2 "one --out for all rounds"
            if [ "$1" = --out ]; then [ $# -ge 2 ] || die 2 "--out needs a folder"; out="$2"; shift 2; else out="${1#--out=}"; shift; fi ;;
        --then) [ "$in_round" -gt 0 ] || die 2 "a round without a score"; args+=(--then); round=$((round + 1)); in_round=0; shift ;;
        --view|--sky|--size|--from|--to|--fps|--stills|--columns|--only)
            [ $# -ge 2 ] || die 2 "$1 needs a value"
            args+=("$1" "$2"); shift 2 ;;
        --view=*|--sky=*|--size=*|--from=*|--to=*|--fps=*|--stills=*|--columns=*|--only=*|--poster|--sheet|--clean) args+=("$1"); shift ;;
        --video) args+=("$1"); video=1; shift ;;
        -h|--help) sed -n '2,13p' "$0"; exit 0 ;;
        -*) die 2 "unknown option $1" ;;
        *)
            if [ -z "$cooked" ]; then cooked="$1"
            else args+=("@${#scores[@]}"); scores+=("$1"); round_of+=("$round"); in_round=$((in_round + 1)); fi
            shift ;;
    esac
done
usage="usage: on-mac.sh COOKED SCORE.json... --out DIR [options] [--then SCORE.json... [options]]..."
[ -n "$cooked" ] && [ "$in_round" -gt 0 ] && [ -n "$out" ] || die 2 "$usage"
[ -f "$cooked/report.json" ] || die 2 "$cooked is not a cooked folder (no report.json)"
for s in "${scores[@]}"; do [ -f "$s" ] || die 2 "no such score: $s"; done
src="${KILN_SRC:-}"
[ -f "$src/native/services/vfx/shaders/test/gpu.py" ] || die 2 "set KILN_SRC to the Kiln checkout"

# one render at a time: the Mac's GPU is one, and the Mac is also a test runner
exec {lock}> "${XDG_RUNTIME_DIR:-/tmp}/kiln-vfx-on-mac.lock"
flock -n "$lock" || { say "another render is running on the Mac: waiting for it"; flock "$lock"; }

timeout 9 "${ssh_[@]}" "$mac" true < /dev/null > /dev/null 2>&1 || die 4 "the Mac ($mac) does not answer: asleep or away"

# a failed step: 4 if the connection went, else 1
failed() {
    timeout 9 "${ssh_[@]}" "$mac" true < /dev/null > /dev/null 2>&1 || die 4 "lost the Mac while $1"
    die 1 "$1 failed"
}
remote() { "${ssh_[@]}" "$mac" bash -s; }     # a script on standard input
export RSYNC_RSH="${ssh_[*]}"
copy() { rsync -a --exclude __pycache__ "$@"; }
q() { printf '%q' "$1"; }

began=$SECONDS
run="$(date +%Y%m%d-%H%M%S)-$$"
full="$(cd "$cooked" && pwd)"
key="$(basename "$(dirname "$full")")-$(basename "$full")-$(printf '%s' "$full" | cksum | cut -d' ' -f1)"

# the folder, and a Python with NumPy and Pillow in it (Homebrew's own stays untouched)
remote <<EOF || failed "setting up $dir on the Mac"
set -e
mkdir -p "\$HOME"/$(q "$dir")/{kiln,tool,tmp,build,cooked,scores,out}
cd "\$HOME"/$(q "$dir")
export PATH=/opt/homebrew/bin:\$PATH TMPDIR=\$PWD/tmp PIP_CACHE_DIR=\$PWD/tmp/pip PIP_DISABLE_PIP_VERSION_CHECK=1
[ -x venv/bin/python ] || python3 -m venv --system-site-packages venv
venv/bin/python -I -B -c 'import numpy, PIL' 2>/dev/null || venv/bin/python -I -m pip install --no-cache-dir -q numpy pillow
for tool in glslangValidator ffmpeg clang++; do command -v \$tool > /dev/null || { echo "missing on the Mac: \$tool" >&2; exit 1; }; done
EOF

copy --delete "$here/" "$mac:$dir/tool/" || failed "copying the previewer"
(cd "$src" && copy --delete -R ./native/services/vfx/shaders ./tools/kfc ./tools/vfxcook "$mac:$dir/kiln/") || failed "copying the Kiln files"
copy --delete "$cooked/" "$mac:$dir/cooked/$key/" || failed "copying the cooked effects"
for ((r = 1; r <= round; r++)); do
    files=()
    for i in "${!scores[@]}"; do [ "${round_of[$i]}" != "$r" ] || files+=("${scores[$i]}"); done
    copy "${files[@]}" "$mac:$dir/scores/$run-$r/" || failed "copying the scores"
done

environment="set -e
cd \"\$HOME\"/$(q "$dir")
export PATH=/opt/homebrew/bin:\$PATH TMPDIR=\$PWD/tmp KILN_SRC=\$PWD/kiln KILN_OUT=\$PWD/build"
remote <<EOF || failed "building libvfxgpu on the Mac"
$environment
bash tool/build.sh
EOF

render="$environment
mkdir -p $(q "out/$run")     # there even if the render writes nothing: it is copied back and removed either way
aborted() { rm -rf $(q "out/$run") $(q "scores/$run")-*; }     # what an interrupted call leaves behind
export KILN_VFX_VALIDATE=$(q "${KILN_VFX_VALIDATE:-}") KILN_VFX_DEVICE=$(q "${KILN_VFX_DEVICE:-}")
set +e
caffeinate -i -w \$\$ > /dev/null 2>&1 &     # no sleep while this runs
waited=0      # one render at a time on the Mac: the test runner's GPU jobs may run this previewer too
while ps -axo ucomm=,args= | awk 'tolower(\$1) ~ /^python/ && /preview\\.py/ { busy = 1 } END { exit !busy }'; do
    [ \$waited -gt 0 ] || echo \"on-mac: another previewer is rendering on the Mac: waiting for it\" >&2
    [ \$waited -lt 1800 ] || { echo \"on-mac: still busy after 30 minutes\" >&2; exit 1; }
    sleep 3; waited=\$((waited + 3))
done
nice -n 10 venv/bin/python -I -B tool/preview.py $(q "cooked/$key")"
first=1     # --out goes into the first round: the others take it from there
for a in "${args[@]}"; do
    case "$a" in
        @*) i="${a#@}"; render+=" $(q "scores/$run-${round_of[$i]}/$(basename "${scores[$i]}")")" ;;
        --then) [ "$first" = 0 ] || render+=" --out $(q "out/$run")"; first=0; render+=" --then" ;;
        *) render+=" $(q "$a")" ;;
    esac
done
[ "$first" = 0 ] || render+=" --out $(q "out/$run")"
render+=' < /dev/null &
job=$!
( cat > /dev/null; kill $job; sleep 1; aborted ) <&0 > /dev/null 2>&1 &     # this PC went away or gave up: so does the render
watch=$!
wait $job
rc=$?
kill $watch 2> /dev/null
exit $rc'

# the remote side watches standard input, so it gets a pipe that stays open as long as this script runs
exec {hold}< <(exec sleep 86400 {lock}>&-)     # without the lock: a killed script must not leave it held
holder=$!
job=""
trap 'kill $holder $job 2> /dev/null' EXIT
trap 'exit 129' HUP; trap 'exit 130' INT; trap 'exit 143' TERM
rendering=$SECONDS
# waited for in the background, so that a signal to this script stops the connection (and with it the render) at once
"${ssh_[@]}" "$mac" "bash -c $(q "$render")" <&"$hold" &
job=$!
wait $job
rc=$?
job=""
[ "$rc" != 255 ] || die 4 "lost the Mac during the render"
say "render took $((SECONDS - rendering)) s, exit $rc"

mkdir -p "$out" || die 1 "can't make $out"
copy "$mac:$dir/out/$run/" "$out/"
got=$?
if [ "$got" = 0 ]; then
    remote <<EOF
rm -rf "\$HOME"/$(q "$dir")/out/$(q "$run") "\$HOME"/$(q "$dir")/scores/$(q "$run")-*
EOF
elif [ "$rc" = 0 ]; then
    failed "bringing the pictures back (they are still on the Mac in $dir/out/$run)"
fi
[ "$rc" = 0 ] || say "the render failed (exit $rc), see above"
[ "$rc" != 0 ] || say "done in $((SECONDS - began)) s: pictures$([ "$video" = 0 ] || echo " and videos") are in $out"
exit "$rc"
