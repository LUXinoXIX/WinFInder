"""
Ikona aplikácie Finder pre Windows (variant B): modrý zaoblený štvorec s bledomodrým pásom a priateľskou tvárou. Vygeneruje Assets/AppIcon.png (256 px) a AppIcon.ico (16–256 px).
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


def face(d, cx=512, cy=560, k=1.0, color=(255, 255, 255, 255)):
    import math
    ew, eh, dx = 46 * k, 130 * k, 109 * k
    for x in (cx - dx, cx + dx):
        d.rounded_rectangle((x - ew / 2, cy - 110 * k, x + ew / 2, cy - 110 * k + eh), radius=ew / 2, fill=color)
    rx, ry, top, w = 182 * k, 145 * k, cy - 90 * k, int(34 * k)
    d.arc((cx - rx, top, cx + rx, top + 2 * ry), start=28, end=152, fill=color, width=w)
    ccx, ccy, rx2, ry2 = cx, top + ry, rx - w / 2, ry - w / 2
    for a in (28, 152):                                   # zaoblené konce úsmevu
        a = math.radians(a)
        px, py = ccx + rx2 * math.cos(a), ccy + ry2 * math.sin(a)
        d.ellipse((px - w / 2, py - w / 2, px + w / 2, py + w / 2), fill=color)


def make():
    """Variant B (schválený 28. 11.): modrý zaoblený štvorec bez rámu, bledomodrý oblúkový pás hore, biela tvár."""
    icon = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    box, r = (80, 80, 944, 944), 200
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((box[0], box[1] + 20, box[2], box[3] + 20), radius=r, fill=(0, 30, 70, 80))
    icon.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(26)))
    shape = rounded_mask((S, S), box, r)
    icon.paste(vertical_gradient((S, S), (60, 150, 240, 255), (0, 84, 178, 255)), (0, 0), shape)

    # Bledomodrý pás hore (oblúk), orezaný tvarom ikony
    band = Image.new("L", (S, S), 0)
    ImageDraw.Draw(band).ellipse((-200, -700, 1224, 420), fill=255)
    band = Image.composite(band, Image.new("L", (S, S), 0), shape)
    icon.paste(vertical_gradient((S, S), (178, 216, 252, 255), (128, 186, 246, 255)), (0, 0), band)

    face(ImageDraw.Draw(icon), cy=580, k=1.1)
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
