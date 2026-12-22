# SPDX-License-Identifier: MIT
"""What a score's camera requests and screen effects give at a time: the rules of Kiln's native camera and screen services, copied from
native/services/camera (timeline.h, shake.h) and native/services/screen (core.cpp)."""
import math

import numpy as np


def smooth(u):
    u = min(max(u, 0.0), 1.0)
    return u * u * (3 - 2 * u)


def slerp(a, b, u):
    a, b = np.array(a, float), np.array(b, float)
    d = a @ b
    if d < 0:
        b, d = -b, -d
    if d > 0.9999995:
        q = a + (b - a) * u
    else:
        t = math.acos(min(d, 1.0))
        q = (a * math.sin((1 - u) * t) + b * math.sin(u * t)) / math.sin(t)
    return q / np.linalg.norm(q)


def mix(a, b, w):
    if w <= 0:
        return a
    if w >= 1:
        return b
    return (np.array(a[0]) + (np.array(b[0]) - np.array(a[0])) * w, slerp(a[1], b[1], w), a[2] + (b[2] - a[2]) * w)


def rotate(q, v):
    q, v = np.array(q, float), np.array(v, float)
    t = 2 * np.cross(q[:3], v)
    return v + q[3] * t + np.cross(q[:3], t)


def look_at(eye, target):
    f = np.array(target, float) - np.array(eye, float)
    f /= np.linalg.norm(f)
    r = np.cross((0, 1, 0), f)
    r /= np.linalg.norm(r)
    u = np.cross(f, r)
    m = np.array([r, u, f]).T
    w = math.sqrt(max(0, 1 + m[0, 0] + m[1, 1] + m[2, 2])) / 2
    if w > 1e-4:
        q = np.array([(m[2, 1] - m[1, 2]) / (4 * w), (m[0, 2] - m[2, 0]) / (4 * w), (m[1, 0] - m[0, 1]) / (4 * w), w])
    else:
        q = np.array([0, 1, 0, 0.0])
    return q / np.linalg.norm(q)


def path_at(keys, ms):
    if ms <= keys[0]["at"]:
        k = keys[0]
        return k["pos"], k["rot"], k.get("fov")
    if ms >= keys[-1]["at"]:
        k = keys[-1]
        return k["pos"], k["rot"], k.get("fov")
    for a, b in zip(keys, keys[1:]):
        if a["at"] <= ms < b["at"]:
            u = (ms - a["at"]) / (b["at"] - a["at"])
            fov = a["fov"] + (b["fov"] - a["fov"]) * u if a.get("fov") is not None else None
            return np.array(a["pos"]) + (np.array(b["pos"]) - np.array(a["pos"])) * u, slerp(a["rot"], b["rot"], u), fov


def shake(s, ms, duration):
    x = s.get("seed") or 0x9e3779b9
    phase = []
    for _ in range(3):
        x ^= (x << 13) & 0xffffffff
        x ^= x >> 17
        x ^= (x << 5) & 0xffffffff
        phase.append((x >> 8) * 2 * math.pi / 16777216)
    fall = s.get("falloff", 0)
    gain = min(max((duration - ms) / fall, 0), 1) if fall else (1.0 if ms < duration else 0.0)
    w = 2 * math.pi * s["hz"] * ms / 1000
    return [s["metres"] / math.sqrt(3) * gain * math.sin(w + p) for p in phase]


class Camera:
    """ops: [{at, op: set | update | end, request: {path, lens, shake, duration, blendIn, blendOut}}], milliseconds."""

    def __init__(self, ops):
        self.ops = sorted(ops, key=lambda o: o["at"])
        self.request = None
        self.start = 0
        self.origin = None    # what a blend starts from; None: the player's own live view
        self.ending = None
        self.last = None

    def at(self, ms, natural):
        while self.ops and self.ops[0]["at"] <= ms:
            o = self.ops.pop(0)
            if o["op"] == "end":
                if self.request:
                    self.ending = (o["at"], self.request.get("blendOut", 0), self.last or natural)
                    self.request = None
            else:
                self.origin = self.last if self.request else None
                self.request, self.start, self.ending = o["request"], o["at"], None
        if self.request and ms - self.start >= self.request["duration"]:
            self.request = None
        if not self.request:
            view = natural
            if self.ending:
                at, length, seen = self.ending
                view = mix(seen, natural, smooth((ms - at) / length)) if length and ms < at + length else natural
            self.last = view
            return view
        r, t = self.request, ms - self.start
        pos, rot, fov = natural
        if r.get("path"):
            pos, rot, keyed = path_at(r["path"], t)
            fov = keyed if keyed is not None else fov
        if r.get("lens"):
            fov = r["lens"]
        view = (np.array(pos, float), np.array(rot, float), fov)
        if r.get("blendIn"):
            view = mix(self.origin or natural, view, smooth(t / r["blendIn"]))
        if r.get("blendOut"):
            view = mix(view, natural, smooth((t - (r["duration"] - r["blendOut"])) / r["blendOut"]))
        if r.get("shake"):
            view = (view[0] + rotate(view[1], shake(r["shake"], t, r["duration"])), view[1], view[2])
        self.last = view
        return view


def linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def row(e, weight):
    t = e.get("temperature", 0.0)
    red, blue = 1 + 0.25 * t, 1 - 0.25 * t
    luma = 0.2126 * red + 0.7152 + 0.0722 * blue
    tint, vig, fill = (e.get(k) or [1, 1, 1, 0] for k in ("tint", "vignette", "fill"))
    return [2 ** e.get("exposure", 0.0), e.get("contrast", 1.0), e.get("saturation", 1.0), 1 / e.get("gamma", 1.0),
            red / luma, 1 / luma, blue / luma, 0,
            *map(linear, tint[:3]), tint[3], *map(linear, vig[:3]), vig[3],
            e.get("vignetteRadius", 0.5), e.get("vignetteSoftness", 0.5), 0, weight, *map(linear, fill[:3]), fill[3]]


def level(e, t, stop=None):
    """Seconds since it started; stop: when it was told to stop. None once it is gone."""
    fade_in, length, out = e.get("fadeIn", 0), e.get("seconds"), e.get("fadeOut", 0)
    rising = lambda x: x / fade_in if fade_in > 0 and x < fade_in else 1.0
    due = fade_in + length if length is not None else math.inf
    start = min(due, stop if stop is not None else math.inf)
    if t < start:
        return rising(t)
    top = 1.0 if start == due else rising(start)
    return None if out <= 0 or t - start >= out else top * (1 - (t - start) / out)


def screen(ops, ms):
    """ops: [{at, stop?, immediate?, effect}]. The rows playing now, in order, at most eight."""
    rows = []
    for o in sorted(ops, key=lambda o: (o["effect"].get("order", 0), o["at"])):
        if ms < o["at"] or o.get("immediate") and o.get("stop") is not None and ms >= o["stop"]:
            continue
        w = level(o["effect"], (ms - o["at"]) / 1000, (o["stop"] - o["at"]) / 1000 if o.get("stop") is not None else None)
        if w is not None and w * o["effect"].get("strength", 1.0) > 0:
            rows.append(row(o["effect"], w * o["effect"].get("strength", 1.0)))
    return rows[:8]
