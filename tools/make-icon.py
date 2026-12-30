"""Draws assets/BinaryRulezOneRing.ico, assets/icon.png: a gold ring with a glowing inscription.

The ring is an elliptical torus, found by sphere tracing. The letters are invented strokes, not real words.
Needs numpy and Pillow.
"""
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def inscription(simple):
    """A strip that goes once around the ring: how much each point glows, from 0 to 1."""
    width, height = 4096, 256
    strip = Image.new("L", (width, height), 0)
    draw = ImageDraw.Draw(strip)
    if simple:  # letters cannot be seen on a 16-pixel icon: a dashed line of fire
        step = width // 16
        for i in range(16):
            draw.rounded_rectangle([i * step, 90, i * step + step * 0.7, 166], 38, fill=255)
    else:
        rnd = random.Random(9)
        x, pen = 20, 11
        while x < width - 110:
            w = rnd.choice([54, 62, 70])
            kind = rnd.randrange(4)
            draw.arc([x, 96, x + w, 170], 150, 450, fill=255, width=pen)  # bowl
            if kind in (0, 2):
                draw.line([x + w, 40, x + w - 6, 134], fill=255, width=pen)  # stem up
            if kind in (1, 2):
                draw.line([x + 4, 130, x - 8, 222], fill=255, width=pen)  # stem down
            if kind == 3:
                draw.arc([x + w - 8, 96, x + 2 * w - 8, 170], 170, 440, fill=255, width=pen)
                x += w - 8
            for d in range(rnd.randrange(4)):  # dots above
                draw.ellipse([x + 6 + d * 18, 56 - (d == 1) * 14, x + 18 + d * 18, 68 - (d == 1) * 14], fill=255)
            if rnd.random() < 0.3:
                draw.arc([x - 4, 196, x + w + 10, 236], 190, 350, fill=255, width=8)
            x += w + rnd.choice([20, 26, 44])
    return np.asarray(strip.filter(ImageFilter.GaussianBlur(1.5)), dtype=float) / 255


def ring(size, simple=False):
    n = size * 4 if size >= 128 else 512
    radius, thick, half = (1.0, 0.19, 0.42) if simple else (1.0, 0.10, 0.30)
    tilt = np.radians(40 if simple else 48)  # between the axis of the ring and the eye
    span = 1.2 if simple else 1.16
    ys, xs = np.mgrid[0:n, 0:n]
    x = ((xs + 0.5) / n * 2 - 1) * span
    y = -((ys + 0.5) / n * 2 - 1) * span
    turn = np.radians(-28 if simple else -18)
    x, y = x * np.cos(turn) - y * np.sin(turn), x * np.sin(turn) + y * np.cos(turn)
    c, s = np.cos(tilt), np.sin(tilt)
    # In the space of the ring, whose axis is z. The eye is far away: all rays are parallel.
    direction = np.array([0, s, -c])
    origin = np.stack([x, y * c, y * s], -1) - direction * 3

    def field(p):
        r = np.hypot(p[..., 0], p[..., 1]) - radius
        q = ((np.abs(r) / thick) ** 2.6 + (np.abs(p[..., 2]) / half) ** 2.6) ** (1 / 2.6)
        return (q - 1) * thick * 0.6

    t = np.zeros((n, n))
    for _ in range(160):
        t += np.clip(field(origin + t[..., None] * direction), -0.02, 0.2)
    p = origin + t[..., None] * direction
    hit = np.abs(field(p)) < 0.01

    e = 1e-3
    normal = np.stack([field(p + np.eye(3)[i] * e) - field(p - np.eye(3)[i] * e) for i in range(3)], -1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True) + 1e-9
    # Back to the space of the picture, where the light is easier to place.
    nx, ny, nz = normal[..., 0], normal[..., 1] * c + normal[..., 2] * s, -(normal[..., 1] * s - normal[..., 2] * c)
    nx, ny = nx * np.cos(turn) + ny * np.sin(turn), -nx * np.sin(turn) + ny * np.cos(turn)
    light = np.array([-0.45, 0.70, 0.55]) / np.linalg.norm([-0.45, 0.70, 0.55])
    diffuse = np.clip(nx * light[0] + ny * light[1] + nz * light[2], 0, 1)
    rx, ry, rz = 2 * nz * nx, 2 * nz * ny, 2 * nz * nz - 1
    shine = np.clip(rx * light[0] + ry * light[1] + rz * light[2], 0, 1)
    # Polished metal mirrors its surroundings: a bright horizon and a dark ground.
    mirror = 0.5 + 0.5 * np.tanh(4 * (ry + 0.15)) - 0.25 * np.exp(-((ry - 0.55) / 0.18) ** 2)
    level = np.clip(0.16 + 0.42 * diffuse + 0.42 * mirror, 0, 1)
    stops = [0, 0.3, 0.6, 0.85, 1]
    colour = np.stack([np.interp(level, stops, v) for v in ([70, 150, 226, 255, 255], [28, 84, 158, 214, 244], [4, 14, 38, 96, 190])], -1)
    colour += (shine ** 28)[..., None] * np.array([255, 245, 210]) * 0.8

    strip = inscription(simple)
    angle = (np.arctan2(p[..., 1], p[..., 0]) / (2 * np.pi)) % 1
    across = p[..., 2] / half * (0.62 if simple else 0.72) + 0.5
    glow = strip[np.clip(((1 - across) * strip.shape[0]).astype(int), 0, strip.shape[0] - 1), (angle * strip.shape[1]).astype(int) % strip.shape[1]]
    inside = np.hypot(p[..., 0], p[..., 1]) < radius
    glow = glow * hit * np.where(inside, 0.75 if not simple else 0, 1)

    def spread(pixels):
        return np.asarray(Image.fromarray((glow * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(pixels)), dtype=float) / 255

    halo = np.clip(spread(n / 90) * 1.5, 0, 1)[..., None]
    colour = colour * (1 - 0.75 * halo) + np.array([255, 70, 0]) * 0.75 * halo
    core = np.clip(glow, 0, 1)[..., None]
    colour = colour * (1 - core) + np.array([255, 214, 90] if not simple else [255, 60, 0]) * core
    picture = np.dstack([np.clip(colour, 0, 255), hit * 255]).astype("uint8")
    # Colours weighted by opacity, so that the edge keeps no dark line.
    return Image.fromarray(picture, "RGBA").convert("RGBa").resize((size, size), Image.LANCZOS).convert("RGBA")


if __name__ == "__main__":
    assets = Path(__file__).resolve().parent.parent / "assets"
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    pictures = [ring(s, simple=s <= 40) for s in sizes]
    pictures[-1].save(assets / "BinaryRulezOneRing.ico", sizes=[(s, s) for s in sizes], append_images=pictures[:-1])
    pictures[-1].save(assets / "icon.png")
