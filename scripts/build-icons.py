from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageOps

src = Path(r"C:\Users\Sunny\.cursor\projects\e-Coding-blanker\assets\blanker-icon-source.jpg")
out = Path(__file__).resolve().parents[1] / "Assets"
out.mkdir(parents=True, exist_ok=True)

RADIUS_RATIO = 0.22
SIZES = [16, 32, 48, 64, 128, 256]


def round_corners(img: Image.Image, radius_ratio: float = RADIUS_RATIO) -> Image.Image:
    img = img.convert("RGBA")
    w, h = img.size
    r = max(1, int(round(min(w, h) * radius_ratio)))
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, w - 1, h - 1), radius=r, fill=255)
    out_img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out_img.paste(img, (0, 0), mask)
    return out_img


def make_inactive(img: Image.Image) -> Image.Image:
    """Grayed / muted version for tray when blanking is off."""
    gray = ImageOps.grayscale(img).convert("RGBA")
    # Keep alpha from rounded source
    gray.putalpha(img.split()[-1])
    # Slightly darker so it reads as inactive in the tray
    return ImageEnhance.Brightness(gray).enhance(0.72)


def save_ico(base: Image.Image, path: Path) -> None:
    frames = [base.resize((s, s), Image.Resampling.LANCZOS) for s in SIZES]
    frames[-1].save(path, format="ICO", sizes=[(s, s) for s in SIZES])


def main() -> None:
    raw = Image.open(src).convert("RGBA")
    active = round_corners(raw)
    inactive = make_inactive(active)

    for name, img in (("icon", active), ("icon-off", inactive)):
        for s in SIZES:
            img.resize((s, s), Image.Resampling.LANCZOS).save(out / f"{name}-{s}.png", optimize=True)
        img.resize((512, 512), Image.Resampling.LANCZOS).save(out / f"{name}.png", optimize=True)
        save_ico(img, out / f"{name}.ico")

    print("wrote", out)
    for p in sorted(out.iterdir()):
        print(p.name, p.stat().st_size)


if __name__ == "__main__":
    main()
