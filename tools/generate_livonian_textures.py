"""Generate seamless surface textures for the Livonian Ring.

Run with:
    python tools/generate_livonian_textures.py
"""

from __future__ import annotations

import math
import os
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join("unity-project", "Assets", "Resources", "Textures")


def periodic_noise(size: int, frequency: int, seed: int) -> np.ndarray:
    """Tileable value noise with smooth interpolation."""
    rng = np.random.default_rng(seed)
    grid = rng.random((frequency, frequency)).astype(np.float32)
    x = np.linspace(0.0, frequency, size, endpoint=False, dtype=np.float32)
    x0 = np.floor(x).astype(np.int32) % frequency
    x1 = (x0 + 1) % frequency
    tx = x - np.floor(x)
    tx = tx * tx * (3.0 - 2.0 * tx)
    rows = grid[:, x0] * (1.0 - tx) + grid[:, x1] * tx
    y = np.linspace(0.0, frequency, size, endpoint=False, dtype=np.float32)
    y0 = np.floor(y).astype(np.int32) % frequency
    y1 = (y0 + 1) % frequency
    ty = y - np.floor(y)
    ty = ty * ty * (3.0 - 2.0 * ty)
    out = rows[y0, :] * (1.0 - ty)[:, None] + rows[y1, :] * ty[:, None]
    return out.astype(np.float32)


def fbm(size: int, seed: int, octaves: int = 5, base: int = 4) -> np.ndarray:
    total = np.zeros((size, size), dtype=np.float32)
    weight = 0.0
    for i in range(octaves):
        frequency = base * (2 ** i)
        amp = 0.5 ** i
        total += periodic_noise(size, frequency, seed + i * 101) * amp
        weight += amp
    return total / weight


def normal_from_height(height: np.ndarray, strength: float = 2.2) -> Image.Image:
    dx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    dy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -dx * strength
    ny = -dy * strength
    nz = np.ones_like(height)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx /= length
    ny /= length
    nz /= length
    rgb = np.stack(((nx * 0.5 + 0.5) * 255.0, (ny * 0.5 + 0.5) * 255.0, (nz * 0.5 + 0.5) * 255.0), axis=-1)
    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB")


def save(image: Image.Image, name: str) -> None:
    path = os.path.join(OUT, name)
    image.save(path, optimize=True)
    print("wrote", path)


def make_asphalt(size: int = 1024) -> None:
    seed = 191204
    aggregate = fbm(size, seed, 6, 8)
    coarse = fbm(size, seed + 19, 4, 3)
    patches = fbm(size, seed + 41, 3, 2)
    fine = periodic_noise(size, 256, seed + 7)

    value = 0.30 + aggregate * 0.11 + fine * 0.045 + coarse * 0.035
    value = np.clip(value, 0.16, 0.52)

    # Damp/dry patches and old repairs.
    repair = (patches > 0.62).astype(np.float32)
    value -= repair * 0.035
    value += (patches < 0.34).astype(np.float32) * 0.018

    rng = random.Random(seed)
    crack = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(crack)
    for _ in range(18):
        x = rng.uniform(0, size)
        y = rng.uniform(0, size)
        points = [(x, y)]
        angle = rng.uniform(0, math.tau)
        for _ in range(rng.randint(5, 15)):
            angle += rng.uniform(-0.55, 0.55)
            length = rng.uniform(8, 34)
            x += math.cos(angle) * length
            y += math.sin(angle) * length
            points.append((x, y))
        for ox in (-size, 0, size):
            for oy in (-size, 0, size):
                draw.line([(px + ox, py + oy) for px, py in points], fill=210, width=rng.randint(1, 3))
    crack = crack.filter(ImageFilter.GaussianBlur(0.55))
    crack_array = np.asarray(crack, dtype=np.float32) / 255.0
    value -= crack_array * 0.11

    # Aggregate speckles.
    speck = periodic_noise(size, 384, seed + 77)
    value += (speck > 0.76).astype(np.float32) * 0.055
    value -= (speck < 0.20).astype(np.float32) * 0.04

    color = np.stack((value * 1.02, value * 1.0, value * 0.96), axis=-1)
    base = Image.fromarray(np.clip(color * 255, 0, 255).astype(np.uint8), "RGB")
    save(base, "road_asphalt_basecolor.png")

    height = aggregate * 0.55 + fine * 0.22 + coarse * 0.23 - crack_array * 0.35
    save(normal_from_height(height, 3.0), "road_asphalt_normal.png")

    roughness = np.clip(0.82 - aggregate * 0.18 - fine * 0.08 + repair * 0.07 + crack_array * 0.08, 0.35, 1.0)
    save(Image.fromarray((roughness * 255).astype(np.uint8), "L"), "road_asphalt_roughness.png")


def make_grass(size: int = 1024) -> None:
    seed = 191205
    broad = fbm(size, seed, 4, 3)
    clumps = fbm(size, seed + 17, 6, 8)
    blades = periodic_noise(size, 256, seed + 33)
    dry = fbm(size, seed + 55, 3, 4)

    green = np.stack(
        (
            0.16 + broad * 0.12 + clumps * 0.08,
            0.26 + broad * 0.18 + clumps * 0.12,
            0.10 + broad * 0.07 + clumps * 0.05,
        ),
        axis=-1,
    )
    # Sun-bleached patches and darker clumps.
    dry_mask = np.clip((dry - 0.52) * 3.2, 0, 1)
    green = green * (1.0 - dry_mask[:, :, None] * 0.38) + np.array([0.40, 0.36, 0.20]) * dry_mask[:, :, None] * 0.38
    green += (blades[:, :, None] - 0.5) * 0.055
    green = np.clip(green, 0.0, 1.0)

    # Tiny flowers / light flecks.
    rng = random.Random(seed)
    base = Image.fromarray((green * 255).astype(np.uint8), "RGB")
    draw = ImageDraw.Draw(base)
    for _ in range(1500):
        x = rng.randrange(size)
        y = rng.randrange(size)
        color = (226, 214, 158) if rng.random() < 0.55 else (204, 172, 198)
        radius = 1 if rng.random() < 0.8 else 2
        draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=color)
    save(base, "ground_grass_basecolor.png")

    height = clumps * 0.6 + blades * 0.3 + broad * 0.1
    save(normal_from_height(height, 1.6), "ground_grass_normal.png")

    roughness = np.clip(0.88 - clumps * 0.1 + blades * 0.05, 0.55, 1.0)
    save(Image.fromarray((roughness * 255).astype(np.uint8), "L"), "ground_grass_roughness.png")


def make_stone(size: int = 512) -> None:
    seed = 191206
    rng = random.Random(seed)
    base = Image.new("RGB", (size, size), (62, 61, 56))
    height = Image.new("L", (size, size), 96)
    draw = ImageDraw.Draw(base)
    draw_h = ImageDraw.Draw(height)
    rows = 7
    row_height = size // rows
    for row in range(rows):
        y0 = row * row_height
        y1 = y0 + row_height
        offset = (row % 2) * (size // 10)
        x = -offset
        while x < size:
            width = rng.randint(size // 11, size // 7)
            gap = 3
            shade = rng.randint(82, 132)
            color = (shade + rng.randint(-5, 5), shade, shade - 4)
            draw.rectangle((x + gap, y0 + gap, x + width - gap, y1 - gap), fill=color)
            draw_h.rectangle((x + gap + 3, y0 + gap + 3, x + width - gap - 3, y1 - gap - 3), fill=190)
            # Weathering streaks.
            for _ in range(2):
                sx = rng.randint(x + gap + 2, max(x + gap + 3, x + width - gap - 3))
                draw.line((sx, y0 + gap, sx + rng.randint(-3, 3), y1 - gap), fill=(shade - 12, shade - 13, shade - 15), width=1)
            x += width

    arr = np.asarray(base, dtype=np.float32) / 255.0
    noise = fbm(size, seed + 8, 5, 8)
    arr = np.clip(arr + (noise[:, :, None] - 0.5) * 0.16, 0, 1)
    base = Image.fromarray((arr * 255).astype(np.uint8), "RGB")
    save(base, "stone_wall_basecolor.png")

    h = np.asarray(height.filter(ImageFilter.GaussianBlur(1.2)), dtype=np.float32) / 255.0
    h = h * 0.75 + noise * 0.25
    save(normal_from_height(h, 2.6), "stone_wall_normal.png")
    save(Image.fromarray((np.clip(0.9 - noise * 0.16, 0.55, 1.0) * 255).astype(np.uint8), "L"), "stone_wall_roughness.png")


def make_cobble(size: int = 512) -> None:
    seed = 191207
    rng = random.Random(seed)
    base = Image.new("RGB", (size, size), (44, 42, 38))
    height = Image.new("L", (size, size), 50)
    draw = ImageDraw.Draw(base)
    draw_h = ImageDraw.Draw(height)
    cols = 13
    rows = 11
    cw = size / cols
    ch = size / rows
    for row in range(rows):
        for col in range(cols):
            cx = col * cw + cw * 0.5 + (rng.random() - 0.5) * cw * 0.14
            cy = row * ch + ch * 0.5 + (rng.random() - 0.5) * ch * 0.14
            rx = cw * 0.40
            ry = ch * 0.40
            shade = rng.randint(70, 122)
            warm = rng.randint(0, 12)
            color = (shade + warm, shade + warm // 2, shade - 4)
            draw.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=color)
            draw_h.ellipse((cx - rx * 0.72, cy - ry * 0.72, cx + rx * 0.72, cy + ry * 0.72), fill=200)
    arr = np.asarray(base, dtype=np.float32) / 255.0
    noise = fbm(size, seed + 4, 5, 8)
    arr = np.clip(arr + (noise[:, :, None] - 0.5) * 0.13, 0, 1)
    save(Image.fromarray((arr * 255).astype(np.uint8), "RGB"), "cobble_basecolor.png")
    h = np.asarray(height.filter(ImageFilter.GaussianBlur(1.6)), dtype=np.float32) / 255.0
    h = h * 0.8 + noise * 0.2
    save(normal_from_height(h, 3.0), "cobble_normal.png")
    save(Image.fromarray((np.clip(0.86 - noise * 0.14, 0.55, 1.0) * 255).astype(np.uint8), "L"), "cobble_roughness.png")


def make_plaster(size: int = 512) -> None:
    seed = 191208
    grime = fbm(size, seed, 4, 4)
    fine = periodic_noise(size, 192, seed + 9)
    value = 0.72 + grime * 0.16 + (fine - 0.5) * 0.035
    color = np.stack((value * 1.02, value * 0.98, value * 0.9), axis=-1)
    arr = np.clip(color, 0, 1)
    # Damp stains near the lower edge, like a weathered Baltic wall.
    stain = np.clip((grime - 0.55) * 2.8, 0, 1) * 0.18
    arr[:, :, 0] -= stain * 0.4
    arr[:, :, 1] -= stain * 0.35
    arr[:, :, 2] -= stain * 0.25
    save(Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8), "RGB"), "plaster_basecolor.png")
    h = grime * 0.7 + fine * 0.3
    save(normal_from_height(h, 0.9), "plaster_normal.png")
    save(Image.fromarray((np.clip(0.92 - grime * 0.1, 0.65, 1.0) * 255).astype(np.uint8), "L"), "plaster_roughness.png")


def make_wood(size: int = 512) -> None:
    seed = 191209
    grain = fbm(size, seed, 5, 3)
    fine = periodic_noise(size, 128, seed + 3)
    rows = 8
    y = np.arange(size, dtype=np.float32)[:, None] / size
    plank = np.floor(y * rows).astype(np.float32)
    seam = np.abs((y * rows) - np.floor(y * rows) - 0.5)
    seam_mask = np.clip((seam - 0.46) * 18.0, 0, 1)
    tone = 0.36 + grain * 0.16 + (plank / rows) * 0.035 + (fine - 0.5) * 0.03 - seam_mask * 0.13
    color = np.stack((tone * 1.08, tone * 0.78, tone * 0.5), axis=-1)
    save(Image.fromarray((np.clip(color, 0, 1) * 255).astype(np.uint8), "RGB"), "wood_planks_basecolor.png")
    h = grain * 0.75 + fine * 0.25 - seam_mask * 0.45
    save(normal_from_height(h, 1.6), "wood_planks_normal.png")
    save(Image.fromarray((np.clip(0.9 - grain * 0.12, 0.6, 1.0) * 255).astype(np.uint8), "L"), "wood_planks_roughness.png")


def make_roof_tile(size: int = 512) -> None:
    seed = 191210
    rng = random.Random(seed)
    base = Image.new("RGB", (size, size), (86, 43, 28))
    height = Image.new("L", (size, size), 70)
    draw = ImageDraw.Draw(base)
    draw_h = ImageDraw.Draw(height)
    cols = 12
    rows = 10
    cw = size / cols
    ch = size / rows
    for row in range(rows):
        for col in range(cols):
            x = col * cw + (cw * 0.5 if row % 2 else 0.0)
            y = row * ch
            shade = rng.randint(102, 154)
            color = (shade + 26, shade // 2 + 8, shade // 4 + 4)
            draw.rounded_rectangle((x + 2, y + 2, x + cw - 3, y + ch + 6), radius=5, fill=color)
            draw_h.rounded_rectangle((x + 5, y + 5, x + cw - 6, y + ch + 2), radius=4, fill=205)
    arr = np.asarray(base, dtype=np.float32) / 255.0
    noise = fbm(size, seed + 4, 4, 8)
    arr = np.clip(arr + (noise[:, :, None] - 0.5) * 0.12, 0, 1)
    save(Image.fromarray((arr * 255).astype(np.uint8), "RGB"), "roof_tile_basecolor.png")
    h = np.asarray(height.filter(ImageFilter.GaussianBlur(1.4)), dtype=np.float32) / 255.0
    h = h * 0.8 + noise * 0.2
    save(normal_from_height(h, 2.2), "roof_tile_normal.png")
    save(Image.fromarray((np.clip(0.88 - noise * 0.12, 0.55, 1.0) * 255).astype(np.uint8), "L"), "roof_tile_roughness.png")


def make_roof_slate(size: int = 512) -> None:
    seed = 191211
    rng = random.Random(seed)
    base = Image.new("RGB", (size, size), (52, 54, 56))
    height = Image.new("L", (size, size), 70)
    draw = ImageDraw.Draw(base)
    draw_h = ImageDraw.Draw(height)
    cols = 8
    rows = 12
    cw = size / cols
    ch = size / rows
    for row in range(rows):
        for col in range(cols):
            x = col * cw + (cw * 0.5 if row % 2 else 0.0)
            y = row * ch
            shade = rng.randint(62, 94)
            draw.rectangle((x + 1, y + 1, x + cw - 2, y + ch + 5), fill=(shade, shade + 2, shade + 5))
            draw_h.rectangle((x + 4, y + 4, x + cw - 5, y + ch + 1), fill=190)
    arr = np.asarray(base, dtype=np.float32) / 255.0
    noise = fbm(size, seed + 6, 4, 8)
    arr = np.clip(arr + (noise[:, :, None] - 0.5) * 0.1, 0, 1)
    save(Image.fromarray((arr * 255).astype(np.uint8), "RGB"), "roof_slate_basecolor.png")
    h = np.asarray(height.filter(ImageFilter.GaussianBlur(1.4)), dtype=np.float32) / 255.0
    h = h * 0.8 + noise * 0.2
    save(normal_from_height(h, 2.0), "roof_slate_normal.png")
    save(Image.fromarray((np.clip(0.82 - noise * 0.1, 0.5, 1.0) * 255).astype(np.uint8), "L"), "roof_slate_roughness.png")


def make_gravel(size: int = 512) -> None:
    seed = 191212
    rng = random.Random(seed)
    base = Image.new("RGB", (size, size), (92, 86, 74))
    height = Image.new("L", (size, size), 50)
    draw = ImageDraw.Draw(base)
    draw_h = ImageDraw.Draw(height)
    for _ in range(5000):
        x = rng.randrange(size)
        y = rng.randrange(size)
        r = rng.randint(1, 4)
        shade = rng.randint(84, 156)
        draw.ellipse((x - r, y - r, x + r, y + r), fill=(shade + 6, shade, shade - 8))
        draw_h.ellipse((x - max(1, r // 2), y - max(1, r // 2), x + max(1, r // 2), y + max(1, r // 2)), fill=180)
    arr = np.asarray(base, dtype=np.float32) / 255.0
    noise = fbm(size, seed + 6, 5, 8)
    arr = np.clip(arr + (noise[:, :, None] - 0.5) * 0.12, 0, 1)
    save(Image.fromarray((arr * 255).astype(np.uint8), "RGB"), "gravel_basecolor.png")
    h = np.asarray(height.filter(ImageFilter.GaussianBlur(0.8)), dtype=np.float32) / 255.0
    h = h * 0.8 + noise * 0.2
    save(normal_from_height(h, 2.2), "gravel_normal.png")
    save(Image.fromarray((np.clip(0.92 - noise * 0.12, 0.55, 1.0) * 255).astype(np.uint8), "L"), "gravel_roughness.png")


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    make_asphalt()
    make_grass()
    make_stone()
    make_cobble()
    make_plaster()
    make_wood()
    make_roof_tile()
    make_roof_slate()
    make_gravel()
