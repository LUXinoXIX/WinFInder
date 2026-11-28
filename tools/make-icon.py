"""
Ikona aplikácie Finder pre Windows (pôvodný návrh): biely zaoblený štvorec, v ňom modré okno Windowsu
s titulkovým pruhom a priateľskou tvárou. Vygeneruje Assets/AppIcon.png (256 px) a AppIcon.ico (16–256 px).
Spustenie: python tools/make-icon.py   (potrebuje Pillow)
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

S = 1024
OUT = Path(__file__).resolve().parent.parent / "src" / "Finder.App.Wpf" / "Assets"


def lerp(a, b, t):
    return tuple(round(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def vertical_gradient(size, top, bottom):
    w, h = size
    img = Image.new("RGBA", size)
    d = ImageDraw.Draw(img)
    for y in range(h):
        d.line([(0, y), (w, y)], fill=lerp(top, bottom, y / max(1, h - 1)))
    return img


def rounded_mask(size, box, radius):
    mask = Image.new("L", size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(box, radius=radius, fill=255)
    return mask


def make():
    icon = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # Tieň a biely podklad
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((72, 92, 952, 972), radius=200, fill=(0, 40, 90, 70))
    icon.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(28)))
    base = vertical_gradient((S, S), (255, 255, 255, 255), (236, 242, 249, 255))
    icon.paste(base, (0, 0), rounded_mask((S, S), (64, 64, 960, 960), 200))
    ImageDraw.Draw(icon).rounded_rectangle((64, 64, 960, 960), radius=200, outline=(205, 216, 230, 255), width=6)

    # Okno: modré telo s jemným prechodom
    win = (168, 206, 856, 836)
    body = vertical_gradient((S, S), (70, 160, 245, 255), (0, 95, 190, 255))
    icon.paste(body, (0, 0), rounded_mask((S, S), win, 64))

    # Titulkový pruh (svetlejší) s ovládacími prvkami okna vpravo
    bar = vertical_gradient((S, S), (232, 242, 253, 255), (208, 226, 247, 255))
    bar_mask = Image.new("L", (S, S), 0)
    bm = ImageDraw.Draw(bar_mask)
    bm.rounded_rectangle(win, radius=64, fill=255)
    bm.rectangle((0, win[1] + 128, S, S), fill=0)
    icon.paste(bar, (0, 0), bar_mask)
    d = ImageDraw.Draw(icon)
    d.line((win[0], win[1] + 128, win[2], win[1] + 128), fill=(0, 84, 170, 255), width=6)
    blue = (0, 103, 192, 255)
    y = win[1] + 64
    d.line((600, y, 640, y), fill=blue, width=12)                       # minimalizovať
    d.rectangle((680, y - 20, 720, y + 20), outline=blue, width=10)      # maximalizovať
    d.line((762, y - 20, 802, y + 20), fill=blue, width=12)              # zavrieť
    d.line((762, y + 20, 802, y - 20), fill=blue, width=12)
    d.rounded_rectangle((216, y - 18, 420, y + 18), radius=18, fill=(150, 190, 235, 255))  # „karta" v titulku

    # Tvár: dve oči a úsmev (bielou)
    white = (255, 255, 255, 255)
    d.rounded_rectangle((380, 450, 426, 580), radius=23, fill=white)
    d.rounded_rectangle((598, 450, 644, 580), radius=23, fill=white)
    d.arc((330, 470, 694, 760), start=28, end=152, fill=white, width=34)
    # zaoblené konce úsmevu
    import math
    cx, cy, rx, ry = 512, 615, 182 - 17, 145 - 17
    for ang in (28, 152):
        a = math.radians(ang)
        px, py = cx + rx * math.cos(a), cy + ry * math.sin(a)
        d.ellipse((px - 17, py - 17, px + 17, py + 17), fill=white)

    return icon


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    big = make()
    big.resize((256, 256), Image.LANCZOS).save(OUT / "AppIcon.png")
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    big.resize((256, 256), Image.LANCZOS).save(OUT / "AppIcon.ico", sizes=[(s, s) for s in sizes])
    big.resize((512, 512), Image.LANCZOS).save(OUT.parent.parent.parent / "design" / "AppIcon-512.png")
    print("OK", OUT)


if __name__ == "__main__":
    main()
