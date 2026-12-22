# SPDX-License-Identifier: MIT
"""Plays a score (which effects start when, what the camera and the screen do) and films it: see README.md in this folder.

  KILN_SRC=<Kiln checkout> KILN_OUT=<folder with libvfxgpu.so> python3 -I tools/vfx-preview/preview.py COOKED SCORE.json --out DIR
      [--view NAME] [--sky day|night] [--size 1280x720] [--from S] [--to S] [--stills 0.5,1,...] [--video [--poster]] [--sheet]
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


def options(args=None):
    a = argparse.ArgumentParser()
    a.add_argument("cooked")
    a.add_argument("score", nargs="+", help="one score, or many: then the effects are loaded once")
    a.add_argument("--out", required=True)
    a.add_argument("--view", default="caster")
    a.add_argument("--sky", default="day", help="day, night, or both as day,night")
    a.add_argument("--size", default="1280x720")
    a.add_argument("--from", dest="first", type=float, default=0)
    a.add_argument("--to", dest="last", type=float)
    a.add_argument("--fps", type=int, default=30)
    a.add_argument("--stills", default="", help="seconds; a score may bring its own as \"stills\"")
    a.add_argument("--video", action="store_true")
    a.add_argument("--poster", action="store_true", help="with --video: a picture too, NAME.jpg, the second of the stills")
    a.add_argument("--sheet", action="store_true")
    a.add_argument("--columns", type=int, default=4)
    a.add_argument("--clean", action="store_true", help="without the screen effects")
    a.add_argument("--only", default="", help="only effects whose name holds this")
    return a.parse_args(args)


def film(bank, stage, name, sky, score, o):
    began = time.time()
    out = Path(o.out)
    width, height = map(int, o.size.split("x"))
    view = score["views"][o.view if o.view in score["views"] else sky]
    natural = (np.array(view["eye"], float), view.get("turn") or show.look_at(view["eye"], view["target"]), view.get("fov", 60))
    camera = show.Camera(view.get("camera", []))
    plays = wanted_plays(score, o, sky)
    stills = sorted(float(x) for x in o.stills.split(",") if x) or (score.get("stillsBy", {}).get(o.view) or score.get("stills", []) if o.sheet or not o.video else [])
    end = o.last or score["seconds"]
    moments = score.get("stillsBy", {}).get(o.view) or score.get("stills") or [end / 2]
    poster = round(moments[min(1, len(moments) - 1)] * o.fps) if o.poster and o.video else None
    if stills and not o.video:
        end = min(end, stills[-1] + 0.5 / o.fps)
    live, cells, reel, peak, busiest = [], [], None, 0, {}
    if o.video:
        reel = subprocess.Popen(["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", o.size, "-r", str(o.fps), "-i", "-",
                                 "-c:v", "libx264", "-preset", "veryfast", "-crf", str(score.get("crf", 18)), "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(out / f"{name}.mp4")], stdin=subprocess.PIPE)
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
        wanted = any(round(s * o.fps) == frame for s in stills)
        if t + 1e-9 >= o.first and (reel or wanted):
            s0, c0 = dig.get("sear", 1e9), dig.get("crater", 1e9)
            pit = (0 if t < c0 else dig["depth"], dig.get("searRadius", 0), 0 if t < s0 else dig["searDepth"], ease(c0, c0 + 0.2, t))
            image = stage.frame(t, seen, records, lights, (dig.get("radius", 20), *pit), [] if o.clean else show.screen(view.get("screen", []), t * 1000))
            if reel:
                reel.stdin.write(image.tobytes())
            if frame == poster:
                Image.fromarray(image).save(out / f"{name}.jpg", quality=86)
            if wanted:
                pic = label(Image.fromarray(image), f"{t:.2f} s")
                if not o.sheet:
                    pic.save(out / f"{name}-{int(round(t * 1000)):05d}.png")
                cells.append(pic)
        frame += 1
    if reel:
        reel.stdin.close()
        reel.wait()
    if o.sheet and cells:
        rows = (len(cells) + o.columns - 1) // o.columns
        sheet = Image.new("RGB", (width * o.columns, height * rows))
        for i, c in enumerate(cells):
            sheet.paste(c, (i % o.columns * width, i // o.columns * height))
        sheet.save(out / f"{name}-sheet.png")
    for _, w in live:
        w.close()
    print(f"{name}: {frame} frames in {time.time() - began:.1f} s on {stage.info}; most sprites at once {peak}; per effect {busiest}", flush=True)


def wanted_plays(score, o, sky=None):
    return sorted((p for p in score["plays"] if o.only in p["vfx"] and (sky is None or p.get("view") in (None, o.view, sky))), key=lambda p: p["at"])


def main():
    o = options()
    scores = {Path(p).stem: json.loads(Path(p).read_text()) for p in o.score}
    Path(o.out).mkdir(parents=True, exist_ok=True)
    bank = sim.Bank(o.cooked)
    bank.start(sorted({p["vfx"] for s in scores.values() for p in wanted_plays(s, o)}))
    stage = None
    for sky in o.sky.split(","):
        for name, score in scores.items():
            people = [p for v in score["views"].values() for p in ([v["person"]] if v.get("person") else []) + v.get("people", [])]
            if stage is None:
                stage = Stage(*map(int, o.size.split("x")), sky, score.get("centre", [0, 0, 0]), people)
                stage.textures(bank)
            else:
                stage.set(sky, score.get("centre", [0, 0, 0]), people)
            film(bank, stage, f"{name}-{o.view}" + ("-night" if sky == "night" else "") if o.view in score["views"] else f"{name}-{sky}", sky, score, o)


if __name__ == "__main__":
    main()
