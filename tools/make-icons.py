"""生成应用图标：桌面 .ico、窗口 .png、Android mipmap。

用法：python tools/make-icons.py
依赖：Pillow
"""

from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ACCENT_TOP = (90, 151, 255)
ACCENT_BOTTOM = (59, 107, 224)
BG = (11, 15, 23)


def rounded_gradient(size: int) -> Image.Image:
    """深色圆角底 + 对角蓝色渐变块，中间画一条上扬折线。"""
    scale = 4
    big = size * scale
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # 渐变底
    for y in range(big):
        t = y / max(1, big - 1)
        color = (
            int(ACCENT_TOP[0] + (ACCENT_BOTTOM[0] - ACCENT_TOP[0]) * t),
            int(ACCENT_TOP[1] + (ACCENT_BOTTOM[1] - ACCENT_TOP[1]) * t),
            int(ACCENT_TOP[2] + (ACCENT_BOTTOM[2] - ACCENT_TOP[2]) * t),
            255,
        )
        draw.line([(0, y), (big, y)], fill=color)

    radius = int(big * 0.24)
    mask = Image.new("L", (big, big), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, big - 1, big - 1], radius=radius, fill=255)

    out = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    out.paste(img, (0, 0), mask)

    # 折线
    draw = ImageDraw.Draw(out)
    width = int(big * 0.075)
    points = [
        (big * 0.20, big * 0.68),
        (big * 0.38, big * 0.46),
        (big * 0.53, big * 0.58),
        (big * 0.78, big * 0.28),
    ]
    draw.line(points, fill=(255, 255, 255, 255), width=width, joint="curve")
    for point in points[1:3]:
        r = width * 0.75
        draw.ellipse([point[0] - r, point[1] - r, point[0] + r, point[1] + r], fill=(255, 255, 255, 255))

    return out.resize((size, size), Image.LANCZOS)


def main() -> None:
    desktop_assets = ROOT / "src" / "StockLab.Desktop" / "Assets"
    ui_assets = ROOT / "src" / "StockLab.UI" / "Assets"
    android_res = ROOT / "src" / "StockLab.Android" / "Resources"
    docs = ROOT / "docs" / "images"

    for folder in (desktop_assets, ui_assets, docs, android_res / "drawable", android_res / "mipmap-mdpi",
                   android_res / "mipmap-hdpi", android_res / "mipmap-xhdpi", android_res / "mipmap-xxhdpi",
                   android_res / "mipmap-xxxhdpi"):
        folder.mkdir(parents=True, exist_ok=True)

    master = rounded_gradient(512)
    master.save(desktop_assets / "app.png")
    master.save(ui_assets / "app.png")
    master.save(docs / "app-icon.png")

    master.save(
        desktop_assets / "app.ico",
        sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )

    for density, size in {
        "mipmap-mdpi": 48,
        "mipmap-hdpi": 72,
        "mipmap-xhdpi": 96,
        "mipmap-xxhdpi": 144,
        "mipmap-xxxhdpi": 192,
    }.items():
        rounded_gradient(size).save(android_res / density / "ic_launcher.png")

    rounded_gradient(192).save(android_res / "drawable" / "icon.png")
    print("图标已生成：desktop/app.png|ico, ui/app.png, android mipmaps, docs/images/app-icon.png")


if __name__ == "__main__":
    main()
