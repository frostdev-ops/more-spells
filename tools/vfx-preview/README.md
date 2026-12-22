# VFX preview

Films a spell without the game: the mod's cooked particle blocks and shader hooks, through its camera path and screen
effects, in a small landscape with people, trees and huts for scale. It runs on Linux, and on an Apple-silicon Mac, also
started from the Linux machine (`on-mac.sh`).

What is real: the particles (Kiln's own GPU modules and the mod's hooks, run by Kiln's test harness at 60 steps a second), the
curves, textures and flipbooks, the camera path with its blends and shake, and the screen effects' maths. What is not: the
game's exposure, fog, bloom, terrain lighting and level of detail. Judge shape, timing, scale and framing here, and
brightness in the game. Of the meshes only `quad` and `quad-xz` are drawn, both from either side: whether the game shows the back of a
flat quad is not known.

## What it needs

- A Vulkan GPU: on Linux the driver's own, on a Mac MoltenVK (Homebrew's `vulkan-loader` and `molten-vk`, or a Vulkan SDK
  named by `VULKAN_SDK`).
- Python with NumPy and Pillow, `glslangValidator`, a C++ compiler (`g++`, or Apple's `clang++`), `ffmpeg` for videos.
- A Kiln checkout.

```sh
export KILN_SRC=<Kiln checkout>                # native/services/vfx/shaders/test holds the harness
export KILN_OUT=<folder for libvfxgpu>
bash tools/vfx-preview/build.sh                # builds libvfxgpu, which simulates and draws; only when something changed
```

Until Kiln's own `vfxgpu.cpp` can draw and runs on macOS, `build.sh` and `preview.py` use the two files in `kiln-patched/`
instead. Once the checkout has them, the folder can be deleted.

## Filming

1. Build the mod, then cook its effects: `kiln-vfxcook cook --mod <built mod folder> --out COOKED`.
2. Write a score. Orbital Strike's comes from its own code:
   `dotnet run --project tests/Offline.csproj -c Release -p:KilnHost=<host> -- score show.json`
3. Film it:

```sh
python3 -I tools/vfx-preview/preview.py COOKED show.json --out out --view caster --video
python3 -I tools/vfx-preview/preview.py COOKED show.json --out out --view bystander --sheet --stills 1,2.6,4.1,5.3,6,6.5,8
```

`--view` is one of the score's views, `--sky night` changes the light, `--only NAME` draws matching effects alone, `--clean`
leaves the screen effects out.

Give it many scores and it loads the effects once. `--view` and `--sky` take lists (`--view caster,side --sky day,night`), and
`--then` starts another round in the same call with its own scores and options (same effects, same `--out`):

```sh
python3 -I tools/vfx-preview/preview.py COOKED pieces/*.json --out out --view piece --sky day,night --sheet --size 480x270 \
    --then demos/*.json --view caster,side --sheet --size 640x360
```

A view that a score doesn't have means its `day` and `night` views. `--poster` adds a picture to each video. Two films of one
call that would write the same file are refused.

## On the Mac, from the Linux machine

```sh
KILN_SRC=<Kiln checkout> tools/vfx-preview/on-mac.sh COOKED show.json --out out --view caster --sky day,night --video
```

The arguments are `preview.py`'s, `--then` included, so a whole round of stills or loops is one call. It is a job of the Kiln test
runners (`tools/run exec --need mac-gpu`): this checkout as it is, the Kiln files it runs, the cooked effects and the scores go
over (only what changed), the Mac builds and renders (`mac-job.sh`), and the results come into `--out`.

- `KILN_RUN` names the runners' `tools/run`, if it isn't in its usual place.
- The runner takes one graphics job at a time, at low priority; another call waits its turn in the queue. Other jobs keep running.
- On the Mac the Python environment, the built library and the sent files stay in the runner's folder for this repository
  (`$KILN_KEEP/vfx-preview`); deleting it only costs the next job a few seconds. `glslangValidator`, `ffmpeg`, `clang++`, the
  Vulkan loader and MoltenVK must already be there.
- Exit code: the job's own, and pictures come back only when it is 0; 4 if the Mac doesn't answer; 2 for wrong arguments.
- Stopping the script (Ctrl+C or `kill`) stops the render on the Mac.

A 15 s video at 1280x720 takes 6 to 8 s on an M5 Pro. 128 library sheets take about 20 s, 128 library loops about 30 s.

## Settings

- `KILN_VFX_DEVICE`: part of the Vulkan device's name (default `Apple` on a Mac, `NVIDIA` elsewhere).
- `KILN_VFX_VALIDATE=1`: the Khronos validation layer with synchronization checks, findings printed at the end (`2`:
  GPU-assisted). On MoltenVK one warning about `VK_KHR_portability_subset` is normal.

## What can differ between two machines

- **Sprites on exactly the same spot** (a black disc and its corona, the layers of a sun) are drawn in the order the GPU wrote
  them, which Vulkan doesn't define. It showed as a thin ring around a black disc, or a disc up to 7 px smaller or larger, or
  another pattern on a sun; an NVIDIA card did it either way from one run to the next. If an effect must have one on top, give
  it a small offset towards the camera.
- A few of the lightning bolts can take another path: GPUs round differently, and noise made by hashing large numbers
  magnifies that.

A Mac draws up to about 250 cooked textures in one mod (MoltenVK's limit of 256 per shader).

## Scores

A score is JSON. `plays` lists which effect starts when (`vfx`, `at` in seconds, `pos`, optional `path`, `stop`, `cut`).
`views` holds a player each: `eye`, `turn` or `target`, `fov`, and the `camera` and `screen` requests with `at` in
milliseconds, and `people` to stand around (`[x, z, turn]`). A play may name the `view` it belongs to and bring `params` (`color`, `size`, `speed`, `brightness`, `count`),
`rot`, `scale` and `seed`. `stills` (or `stillsBy` view) are the seconds of its sheet. `dig` cuts a crater into the ground.
`tools/looks.py --scores` writes the scores of the library.
