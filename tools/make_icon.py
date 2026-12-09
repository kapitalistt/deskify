"""Generates assets/deskify.ico and assets/deskify.png (the app logo): two frosted cards on a graphite tile."""
from PIL import Image, ImageDraw, ImageFilter
import os, sys

S = 1024
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "assets")

def logo(size=S):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((40, 40, S - 40, S - 40), radius=230, fill=(26, 28, 36, 255))
    hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(hl).rounded_rectangle((40, 40, S - 40, S // 2), radius=230, fill=(255, 255, 255, 14))
    img = Image.alpha_composite(img, hl)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((300, 250, 760, 620), radius=90, fill=(124, 160, 255, 255))
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((250, 420, 720, 790), radius=90, fill=(0, 0, 0, 140))
    img = Image.alpha_composite(img, shadow.filter(ImageFilter.GaussianBlur(24)))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((250, 400, 720, 770), radius=90, fill=(240, 242, 248, 255))
    d.rounded_rectangle((330, 520, 560, 560), radius=20, fill=(26, 28, 36, 255))
    d.rounded_rectangle((330, 610, 470, 650), radius=20, fill=(26, 28, 36, 150))
    return img.resize((size, size), Image.LANCZOS)

big = logo()
big.resize((256, 256), Image.LANCZOS).save(os.path.join(out, "deskify.png"))
big.save(os.path.join(out, "deskify.ico"), sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (256, 256)])
print("ok")
