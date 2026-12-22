#!/bin/bash
# Films on the Mac's GPU from the PC, as a job of the Kiln test runners (tools/run exec --need mac-gpu): this checkout as it is,
# the Kiln files it runs, the cooked effects and the scores go over (only what changed); pictures and videos come back.
#
#   KILN_SRC=<Kiln checkout> tools/vfx-preview/on-mac.sh COOKED SCORE.json... --out DIR [preview.py's options]
#                                                        [--then SCORE.json... [options]]...
#
# The arguments are preview.py's: many scores, --view and --sky take lists, and --then starts another round with its own scores
# and options. A whole set of stills or loops is one call, and the effects load once.
# KILN_RUN names tools/run. The runner takes one graphics job at a time; another call waits its turn.
# Exit code: the job's own; nothing comes back unless it is 0. 2: wrong arguments. 4: the Mac doesn't answer (asleep, away).
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
run="${KILN_RUN:-/mnt/Dongus/kiln-wave/tools/run}"

die() { echo "on-mac: $1" >&2; exit 2; }

# preview.py's arguments, kept in order. Scores and --out are paths on this PC: the scores are sent, as scores/ROUND/NAME.
work="$(mktemp -d)" || exit 1
job=""
trap '[ -z "$job" ] || kill "$job" 2> /dev/null; rm -rf -- "$work"' EXIT
trap 'exit 129' HUP; trap 'exit 130' INT; trap 'exit 143' TERM
cooked="" out="" round=1 in_round=0
args=()
while [ $# -gt 0 ]; do
    case "$1" in
        --out|--out=*)
            [ -z "$out" ] || die "one --out for all rounds"
            if [ "$1" = --out ]; then [ $# -ge 2 ] || die "--out needs a folder"; out="$2"; shift 2; else out="${1#--out=}"; shift; fi ;;
        --then) [ "$in_round" -gt 0 ] || die "a round without a score"; args+=(--then); round=$((round + 1)); in_round=0; shift ;;
        --view|--sky|--size|--from|--to|--fps|--stills|--columns|--only)
            [ $# -ge 2 ] || die "$1 needs a value"
            args+=("$1" "$2"); shift 2 ;;
        --view=*|--sky=*|--size=*|--from=*|--to=*|--fps=*|--stills=*|--columns=*|--only=*|--poster|--sheet|--clean|--video) args+=("$1"); shift ;;
        -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
        -*) die "unknown option $1" ;;
        *)
            if [ -z "$cooked" ]; then cooked="$1"
            else
                [ -f "$1" ] || die "no such score: $1"
                name="scores/$round/$(basename "$1")"
                [ ! -e "$work/$name" ] || die "two scores of one round are called $(basename "$1")"
                mkdir -p "$work/scores/$round" && cp "$1" "$work/$name" || die "can't copy $1"
                args+=("$name"); in_round=$((in_round + 1))
            fi
            shift ;;
    esac
done
[ -n "$cooked" ] && [ "$in_round" -gt 0 ] && [ -n "$out" ] ||
    die "usage: on-mac.sh COOKED SCORE.json... --out DIR [options] [--then SCORE.json... [options]]..."
[ -f "$cooked/report.json" ] || die "$cooked is not a cooked folder (no report.json)"
src="${KILN_SRC:-}"
[ -f "$src/native/services/vfx/shaders/test/gpu.py" ] || die "set KILN_SRC to the Kiln checkout"
[ -x "$run" ] || die "no $run: set KILN_RUN to the runners' tools/run"
mkdir -p "$out" || die "can't make $out"

send=(--send "$cooked:vfx-preview/cooked" --send "$work/scores:vfx-preview/scores")
for f in native/services/vfx/shaders tools/kfc tools/vfxcook; do send+=(--send "$src/$f:vfx-preview/kiln/$f"); done
# in the background, so that a signal to this script stops the job at once
"$run" exec "$(git -C "$here" rev-parse --show-toplevel)" --dirty --need mac-gpu "${send[@]}" --result "@out/pictures:$out" -- \
    env KILN_VFX_VALIDATE="${KILN_VFX_VALIDATE:-}" KILN_VFX_DEVICE="${KILN_VFX_DEVICE:-}" bash tools/vfx-preview/mac-job.sh "${args[@]}" &
job=$!
wait "$job"
rc=$?
job=""
[ "$rc" != 0 ] || echo "on-mac: the pictures are in $out" >&2
exit "$rc"
