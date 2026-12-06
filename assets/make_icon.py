"""Draws the app icon: assets/AppIcon.png (1024×1024, Mac) and the Windows .ico.

    python3 assets/make_icon.py      (requires Pillow: pip install pillow)

mac/scripts/build-app.sh turns the PNG into AppIcon.icns on macOS; the .ico is embedded in the exe.
"""
from pathlib import Path

from PIL import Image, ImageDraw

S = 1024
OUT = Path(__file__).with_name("AppIcon.png")
ICO = Path(__file__).parent.parent / "windows/src/SuperBattery/Resources/SuperBattery.ico"


def lerp(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def main():
    # Rounded square with a vertical green gradient (macOS icon grid: 824 px body, 100 px margin)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    top, bottom = (52, 199, 89), (20, 120, 60)
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    for y in range(S):
        gd.line([(0, y), (S, y)], fill=lerp(top, bottom, y / S) + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([100, 100, 924, 924], radius=185, fill=255)
    img.paste(grad, (0, 0), mask)

    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)
    # Battery body and terminal
    d.rounded_rectangle([230, 360, 740, 664], radius=58, outline=white, width=34)
    d.rounded_rectangle([752, 450, 800, 574], radius=20, fill=white)
    # Charge level (about 70 %)
    d.rounded_rectangle([282, 412, 580, 612], radius=26, fill=white)
    # Small clock hands drawn in the empty part: "time left"
    cx, cy = 662, 512
    d.ellipse([cx - 40, cy - 40, cx + 40, cy + 40], outline=white, width=14)
    d.line([(cx, cy), (cx, cy - 26)], fill=white, width=12)
    d.line([(cx, cy), (cx + 20, cy + 8)], fill=white, width=12)

    img.save(OUT)
    print(f"wrote {OUT}")
    # Windows: crop the transparent margin so the icon fills its square like other Windows icons.
    win = img.crop((88, 88, 936, 936))
    ICO.parent.mkdir(parents=True, exist_ok=True)
    win.save(ICO, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (256, 256)])
    print(f"wrote {ICO}")


if __name__ == "__main__":
    main()
