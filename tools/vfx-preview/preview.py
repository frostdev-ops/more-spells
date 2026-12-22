# SPDX-License-Identifier: MIT
"""Plays a score (which effects start when, what the camera and the screen do) and films it: see README.md in this folder.

  KILN_SRC=<Kiln checkout> KILN_OUT=<folder with libvfxgpu.so> python3 -I tools/vfx-preview/preview.py COOKED SCORE.json --out DIR
      [--view NAME] [--sky day|night] [--size 1280x720] [--from S] [--to S] [--stills 0.5,1,...] [--video] [--sheet]
"""
import argparse
import json
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import numpy as np  # noqa: E402
from PIL import Image, ImageDraw, ImageFont  # noqa: E402

import show  # noqa: E402
import sim  # noqa: E402
from stage import Stage  # noqa: E402


def label(image, text):
    d = ImageDraw.Draw(image)
    try:
        font = ImageFont.truetype("DejaVuSansMono.ttf", max(12, image.height // 30))
    except OSError:
        font = ImageFont.load_default()
    d.text((9, 7), text, fill=(0, 0, 0), font=font)
    d.text((8, 6), text, fill=(255, 255, 255), font=font)
    return image


def ease(a, b, x):
    return show.smooth((x - a) / (b - a)) if b > a else float(x >= a)


def main():
    a = argparse.ArgumentParser()
    a.add_argument("cooked")
    a.add_argument("score")
    a.add_argument("--out", required=True)
    a.add_argument("--view", default="caster")
    a.add_argument("--sky", default="day")
    a.add_argument("--size", default="1280x720")
    a.add_argument("--from", dest="first", type=float, default=0)
    a.add_argument("--to", dest="last", type=float)
    a.add_argument("--fps", type=int, default=30)
    a.add_argument("--stills", default="")
    a.add_argument("--video", action="store_true")
    a.add_argument("--sheet", action="store_true")
    a.add_argument("--columns", type=int, default=4)
    a.add_argument("--clean", action="store_true", help="without the screen effects")
    a.add_argument("--only", default="", help="only effects whose name holds this")
    o = a.parse_args()
    began = time.time()
    score = json.loads(Path(o.score).read_text())
    out = Path(o.out)
    out.mkdir(parents=True, exist_ok=True)
    width, height = map(int, o.size.split("x"))
    view = score["views"][o.view]
    centre = score.get("centre", [0, 0, 0])
    natural = (np.array(view["eye"], float), view.get("turn") or show.look_at(view["eye"], view["target"]), view.get("fov", 60))
    camera = show.Camera(view.get("camera", []))
    plays = sorted((p for p in score["plays"] if o.only in p["vfx"] and p.get("view") in (None, o.view)), key=lambda p: p["at"])
    bank = sim.Bank(o.cooked)
    bank.start(sorted({p["vfx"] for p in plays}))
    stage = Stage(width, height, o.sky, centre, [p for v in score["views"].values() if (p := v.get("person"))])
    stage.textures(bank)
    stills = sorted(float(x) for x in o.stills.split(",") if x)
    end = o.last or score["seconds"]
    if stills and not o.video:
        end = min(end, stills[-1] + 1e-6)
    live, cells, film, peak, busiest = [], [], None, 0, {}
    name = f"{Path(o.score).stem}-{o.view}" + ("-night" if o.sky == "night" else "")
    if o.video:
        film = subprocess.Popen(["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", o.size, "-r", str(o.fps), "-i", "-",
                                 "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p", str(out / f"{name}.mp4")], stdin=subprocess.PIPE)
    per = 60 // o.fps
    dig = score.get("dig", {})
    frame = 0
    while frame / o.fps <= end:
        t = frame / o.fps
        records, lights = [], []
        for k in range(per):
            now = t - (per - 1 - k) / 60
            while plays and plays[0]["at"] <= now + 1e-9:
                p = plays.pop(0)
                live.append((p, bank.play(p["vfx"], p["pos"], p.get("rot", (0, 0, 0, 1)), p.get("scale", 1), p.get("params"), p.get("seed", 1 + len(live)))))
            seen = camera.at(now * 1000, natural)
            records, lights = [], []
            for p, w in list(live):
                if p.get("stop") is not None and now >= p["stop"] and not w.stopped:
                    w.stop()
                if p.get("path"):
                    ts = [m[0] for m in p["path"]]
                    if ts[0] <= now <= ts[-1] + 0.1:
                        w.move([float(np.interp(now, ts, [m[1 + i] for m in p["path"]])) for i in range(3)])
                r, l = w.tick(seen[0], seen[1])
                records.append(r)
                lights += l
                busiest[p["vfx"]] = w.peak
                if (w.stopped or w.age > 0.5) and not w.alive or p.get("cut") is not None and now >= p["cut"]:
                    w.close()
                    live.remove((p, w))
        records = np.concatenate(records) if records else np.zeros((0, sim.RECORD), np.uint8)
        peak = max(peak, len(records))
        wanted = [s for s in stills if abs(s - t) < 0.5 / o.fps]
        if t + 1e-9 >= o.first and (film or wanted):
            s0, c0 = dig.get("sear", 1e9), dig.get("crater", 1e9)
            pit = (0 if t < c0 else dig["depth"], dig.get("searRadius", 0), 0 if t < s0 else dig["searDepth"], ease(c0, c0 + 0.2, t))
            image = stage.frame(t, seen, records, lights, (dig.get("radius", 20), *pit), [] if o.clean else show.screen(view.get("screen", []), t * 1000))
            if film:
                film.stdin.write(image.tobytes())
            if wanted:
                pic = label(Image.fromarray(image), f"{t:.2f} s")
                if not o.sheet:
                    pic.save(out / f"{name}-{int(round(t * 1000)):05d}.png")
                cells.append(pic)
        frame += 1
    if film:
        film.stdin.close()
        film.wait()
    if o.sheet and cells:
        rows = (len(cells) + o.columns - 1) // o.columns
        sheet = Image.new("RGB", (width * o.columns, height * rows))
        for i, c in enumerate(cells):
            sheet.paste(c, (i % o.columns * width, i // o.columns * height))
        sheet.save(out / f"{name}-sheet.png")
    print(f"{name}: {frame} frames in {time.time() - began:.1f} s on {stage.info}; most sprites at once {peak}; per effect {busiest}")


if __name__ == "__main__":
    main()
