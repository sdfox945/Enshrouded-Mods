"""Generate the Character panel's transparent, unlit outline icon."""
from pathlib import Path
from PIL import Image, ImageDraw

out = Path(__file__).resolve().parents[1] / "assets" / "src" / "empty-slot.png"
scale = 4
image = Image.new("RGBA", (256*scale, 256*scale))
draw = ImageDraw.Draw(image)
ink = (218, 225, 226, 153)


def stroke(points, width=6, color=ink):
    draw.line([(x*scale, y*scale) for x, y in points], fill=color, width=width*scale, joint="curve")


draw.arc(tuple(x*scale for x in (88, 20, 168, 108)), 168, 372, fill=ink, width=6*scale)
stroke([(89, 68), (94, 84), (162, 84), (167, 68)])
stroke([(105, 83), (105, 70), (151, 70), (151, 83)])
stroke([(95, 84), (65, 109), (65, 114), (191, 114), (191, 109), (161, 84)])
stroke([(79, 115), (72, 196), (184, 196), (177, 115)])
stroke([(74, 196), (63, 214), (63, 224), (193, 224), (193, 214), (182, 196)])
for x in (102, 154):
    stroke([(x, 116), (x, 193)], 4, (218, 225, 226, 87))
image.resize((256, 256), Image.Resampling.LANCZOS).save(out, optimize=True)
