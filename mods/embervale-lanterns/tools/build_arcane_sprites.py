"""Generate the Arcanist's local additive sprites in white with straight alpha."""
from math import cos, exp, hypot, sin, tau
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageChops


OUT = Path(__file__).resolve().parents[1] / "vfx"


def export(name, mask, resolution):
    sprite = Image.new("RGBA", (resolution, resolution), "white")
    sprite.putalpha(mask.resize(sprite.size, Image.Resampling.LANCZOS))
    sprite.save(OUT / f"{name}.png")


def sprite(name, opacity):
    mask = Image.new("L", (256, 256))
    for y in range(256):
        for x in range(256):
            u, v = abs((x - 127.5) / 128), abs((y - 127.5) / 128)
            r = hypot(u, v)
            value = 0 if r >= 1 else min(1, opacity(u, v, r) * min(1, (1 - r) * 8))
            mask.putpixel((x, y), round(255 * value))
    export(name, mask, 64)


def mote(x, y, r):
    # A broad core survives minification. The four rays resolve at close range.
    rays = exp(-14 * min(x, y)) * (1 - r)
    return 1.05 * exp(-10 * r * r) + .62 * rays + .2 * exp(-3 * r * r)


def sigil():
    mask = Image.new("L", (1024, 1024))
    draw = ImageDraw.Draw(mask)

    def xy(radius, angle):
        return (512 + radius * cos(angle), 512 + radius * sin(angle))

    for radius, width in [(483, 9), (458, 7), (323, 7)]:
        draw.ellipse((512-radius, 512-radius, 512+radius, 512+radius), outline=255, width=width)
    for i in range(12):
        glyph = [xy(r, tau*i/12 + da) for r, da in
                 ((368, -.07), (432, 0), (368, .07), (387, 0), (368, -.07))]
        draw.line(glyph, fill=255, width=10, joint="curve")
    for start in (0, 1):
        draw.line([xy(320, tau*(2*i+start)/6) for i in range(4)], fill=255, width=8, joint="curve")
    export("arcanist-sigil", ImageChops.add(mask, mask.filter(ImageFilter.GaussianBlur(9))), 512)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    sprite("arcane-mote", mote)
    sprite("arcane-stream", lambda x, y, r: 1.3 * exp(-6.5 * r*r))
    sprite("arcane-halo", lambda x, y, r: exp(-4 * r*r))
    sigil()
