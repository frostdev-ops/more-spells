# VFX preview

Films a spell without the game: the mod's cooked particle blocks and shader hooks, through its camera path and screen
effects, in a small landscape with people, trees and huts for scale.

What is real: the particles (Kiln's own GPU modules and the mod's hooks, run by Kiln's test harness at 60 steps a second), the
curves, textures and flipbooks, the camera path with its blends and shake, and the screen effects' maths. What is not: the
game's exposure, fog, bloom, terrain lighting and level of detail. Judge shape, timing, scale and framing here, and
brightness in the game. `quad-xz` meshes are not drawn.

You need Linux with an NVIDIA or Mesa GPU (Vulkan and EGL), Python with NumPy, Pillow and PyOpenGL, ffmpeg for videos, a
Kiln checkout and its two tools:

```sh
export KILN_SRC=<Kiln checkout>          # native/services/vfx/shaders/test holds the harness
export KILN_OUT=<folder with libvfxgpu.so>  # built from that harness
```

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

Give it many scores and it loads the effects once: `preview.py COOKED scores/*.json --out out --view piece --sky day,night --sheet`. A view that a
score doesn't have means its `day` and `night` views. `--poster` adds a picture to each video.

A score is JSON. `plays` lists which effect starts when (`vfx`, `at` in seconds, `pos`, optional `path`, `stop`, `cut`).
`views` holds a player each: `eye`, `turn` or `target`, `fov`, and the `camera` and `screen` requests with `at` in
milliseconds, and `people` to stand around (`[x, z, turn]`). A play may name the `view` it belongs to and bring `params` (`color`, `size`, `speed`, `brightness`, `count`),
`rot`, `scale` and `seed`. `stills` (or `stillsBy` view) are the seconds of its sheet. `dig` cuts a crater into the ground.
`tools/looks.py --scores` writes the scores of the library.
