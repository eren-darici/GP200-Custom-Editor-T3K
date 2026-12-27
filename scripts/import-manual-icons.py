"""Import the 11 category icons from a locally supplied GP-200 v1.8.0 manual.

No manufacturer artwork is bundled or downloaded by this script.
Use only a copy and assets you are authorized to use locally.
"""
import argparse
import os
from pathlib import Path

import fitz
from PIL import Image, ImageDraw

# Positions measured from the English v1.8.0 manual cover, normalized
# against its full 1448 x 2048 reference rendering. Not model-specific art.
BOXES = {
    "PRE": (166, 1370, 257, 1483),
    "WAH": (269, 1370, 337, 1483),
    "DST": (348, 1370, 440, 1483),
    "AMP": (453, 1370, 566, 1483),
    "NR": (578, 1370, 668, 1483),
    "CAB": (680, 1370, 789, 1483),
    "EQ": (801, 1370, 891, 1483),
    "MOD": (904, 1370, 995, 1483),
    "DLY": (1008, 1370, 1100, 1483),
    "RVB": (1114, 1370, 1204, 1483),
    "VOL": (1217, 1370, 1283, 1483),
}


def choose_pdf():
    from tkinter import Tk, filedialog
    root = Tk()
    root.withdraw()
    try:
        return filedialog.askopenfilename(
            title="Select GP-200 English manual (firmware V1.8.0)",
            filetypes=[("PDF documents", "*.pdf")],
        )
    finally:
        root.destroy()


def crop_icon(page, bounds):
    x0, y0, x1, y1 = bounds
    p = page.rect
    clip = fitz.Rect(p.x0 + p.width*x0/1448, p.y0 + p.height*y0/2048,
                     p.x0 + p.width*x1/1448, p.y0 + p.height*y1/2048)
    scale = 480 / clip.height
    pix = page.get_pixmap(matrix=fitz.Matrix(scale, scale), clip=clip,
                          colorspace=fitz.csRGB, alpha=False)
    image = Image.frombytes("RGB", (pix.width, pix.height), pix.samples).convert("RGBA")
    # Remove only near-black background connected to the outside of the crop,
    # preserving black details enclosed by the artwork.
    if max(image.getpixel((0, 0))[:3]) > 20:
        raise ValueError("Unexpected cover background; check the manual edition.")
    ImageDraw.floodfill(image, (0, 0), (0, 0, 0, 0), thresh=20)
    crop = image.getbbox()
    if not crop:
        raise ValueError("An expected icon was not found; check the manual edition.")
    return image.crop(crop)


def main():
    default = Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "GP200 Replica" / "LocalArtwork"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pdf", nargs="?", help="Local English v1.8.0 PDF (or choose in dialog)")
    parser.add_argument("--output", type=Path, default=default)
    parser.add_argument("--force", action="store_true", help="Replace existing chain icons")
    args = parser.parse_args()
    pdf = args.pdf or choose_pdf()
    if not pdf:
        parser.exit(1, "No PDF selected.\n")
    output = args.output.expanduser().resolve()
    repo = Path(__file__).resolve().parent.parent
    if output == repo or repo in output.parents:
        parser.error("Choose a local artwork directory outside the repository.")
    with fitz.open(pdf) as doc:
        if not doc.is_pdf or len(doc) != 80:
            parser.error("Expected the 80-page English GP-200 firmware V1.8.0 manual.")
        page = doc[0]
        cover_text = "".join(page.get_text().upper().split())
        if "USERMANUAL" not in cover_text or "V1.8.0" not in cover_text:
            parser.error("The cover does not match the expected English V1.8.0 manual.")
        icons = {name: crop_icon(page, bounds) for name, bounds in BOXES.items()}
    directory = output / "Background"
    states = ("on", "off", "on_selected", "off_selected")
    targets = [(directory / f"chain_icon_{name}_{state}.png", icon)
               for name, icon in icons.items() for state in states]
    if not args.force and any(path.exists() for path, _ in targets):
        parser.error("Existing chain icons found. Use --force only if you want to replace them.")
    directory.mkdir(parents=True, exist_ok=True)
    for path, icon in targets:
        icon.save(path)
    print(f"Imported {len(icons)} category icons ({len(targets)} state files).")
    print(f"In Settings > Application > Valeton artwork, select: {output}")
    print("These are category icons, not the individual amplifier/pedal graphics.")


if __name__ == "__main__":
    main()
