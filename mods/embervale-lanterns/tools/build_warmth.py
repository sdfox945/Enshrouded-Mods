"""Bake a radial falloff lookup for the additive Kiln billboard. No source image."""
from pathlib import Path
from math import exp
from PIL import Image

size = 128
def falloff(i, j):
    r2 = ((2*i+1)/size-1)**2 + ((2*j+1)/size-1)**2
    # White-hot center, soft mantle and broad, black-bordered halo.
    l = .51*exp(-92*r2) + .31*exp(-18*r2) + .18*exp(-5*r2)
    c = round(255*l*max(0, 1-r2)**2)
    return (c, c, c, 255)

image = Image.new("RGBA", (size, size))
image.putdata([falloff(i,j) for j in range(size) for i in range(size)])
image.save(Path(__file__).resolve().parents[1]/"vfx"/"warmth-falloff.png")
