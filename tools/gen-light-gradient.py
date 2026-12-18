#!/usr/bin/env python3
"""Bakes MapEditor.Core MapLightMath.Falloff into Assets/Textures/light_gradient.png.

The texture spans Reach × the light radius; keep the constants in step with MapLightMath.cs.
"""
import math, os, random
from PIL import Image

SIZE = 256
REACH = 1.7
TAIL_SOFTNESS = 5.0
EDGE_WOBBLE = [(2, 0.05, 0.6), (3, 0.04, 2.1), (5, 0.025, 4.0), (7, 0.015, 5.3)]
WOBBLE_MAX = 1.0 + sum(a for _, a, _ in EDGE_WOBBLE)


def edge_scale(angle):
    return (1.0 + sum(a * math.sin(n * angle + p) for n, a, p in EDGE_WOBBLE)) / WOBBLE_MAX


def falloff(fraction, angle):
    x = max(0.0, fraction) / (REACH * edge_scale(angle))
    if x >= 1.0:
        return 0.0
    w = 1.0 - x * x
    return w * w / (1.0 + TAIL_SOFTNESS * x * x)


def main():
    rng = random.Random(1)
    half = SIZE / 2
    img = Image.new("RGBA", (SIZE, SIZE))
    px = img.load()
    for y in range(SIZE):
        for x in range(SIZE):
            dx, dy = x + 0.5 - half, y + 0.5 - half
            f = falloff(math.hypot(dx, dy) / half * REACH, math.atan2(dy, dx))
            # Random dither hides 8-bit banding in the long, dim tail.
            a = int(min(255, max(0, f * 255 + rng.random()))) if f > 0 else 0
            px[x, y] = (255, 255, 255, a)
    out = os.path.join(os.path.dirname(__file__), "..", "Assets", "Textures", "light_gradient.png")
    img.save(out)


if __name__ == "__main__":
    main()
