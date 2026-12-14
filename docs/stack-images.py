#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.10"
# dependencies = ["Pillow"]
# ///

"""Combine images on one canvas with a fixed offset between layers.

Examples:
  uv run docs/stack-images.py base.png label.png -x 24 -y -8 --resize -b lavender -o stack.png
  uv run docs/stack-images.py first.png second.png third.png --x-offset 12 --y-offset 40 --order below -o stack.jpg
"""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image, ImageColor, ImageOps


def parse_background(value: str) -> tuple[int, int, int, int]:
    try:
        return ImageColor.getcolor(value, "RGBA")
    except ValueError as error:
        raise argparse.ArgumentTypeError(f"invalid color: {value!r}") from error


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description=(
            "Stack two or more images with a signed pixel step between consecutive "
            "images. The canvas expands to include every image."
        ),
        epilog=(
            "Each image after the first is placed one more offset step from the prior "
            "image (for example, --x-offset 10 gives x positions 0, 10, 20). "
            "With --order above, later files cover earlier files where they overlap. "
            "With --order below, earlier files cover later files. The default "
            "background is transparent for PNG and white for JPEG."
        ),
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    parser.add_argument("images", nargs="+", type=Path, metavar="IMAGE", help="input image paths (at least two)")
    parser.add_argument(
        "-x", "--x-offset", type=int, default=0, metavar="PIXELS",
        help="signed horizontal step between consecutive images (default: 0)",
    )
    parser.add_argument(
        "-y", "--y-offset", type=int, default=0, metavar="PIXELS",
        help="signed vertical step between consecutive images (default: 0)",
    )
    parser.add_argument(
        "--stack", "--order", choices=("above", "below"), default="above",
        help="overlap order: later images cover earlier ones (above, default), or earlier cover later (below)",
    )
    parser.add_argument(
        "-b", "--background", type=parse_background, metavar="COLOR",
        help="canvas color such as navy or '#e6e6fa' (JPEG flattens transparency onto white)",
    )
    parser.add_argument(
        "--resize", action="store_true",
        help="match the dimensions of the input with the smallest pixel area (first in a tie). "
        "Aspect ratios may change.",
    )
    parser.add_argument("-o", "--output", required=True, type=Path, metavar="PATH", help="output image path (.png, .jpg, or .jpeg)")
    return parser


def stack_images(
    paths: list[Path], offsets: list[tuple[int, int]], order: str,
    background: tuple[int, int, int, int] = (0, 0, 0, 0),
    *, resize: bool = False,
) -> Image.Image:
    loaded: list[tuple[Image.Image, tuple[int, int]]] = []
    for path, offset in zip(paths, offsets):
        with Image.open(path) as source:
            image = ImageOps.exif_transpose(source).convert("RGBA")
        loaded.append((image, offset))

    if resize:
        smallest_image, _ = min(loaded, key=lambda layer: layer[0].width * layer[0].height)
        target_size = smallest_image.size
        loaded = [
            (image if image.size == target_size else image.resize(target_size, Image.Resampling.LANCZOS), offset)
            for image, offset in loaded
        ]

    min_x = min(x for _, (x, _) in loaded)
    min_y = min(y for _, (_, y) in loaded)
    max_x = max(x + image.width for image, (x, _) in loaded)
    max_y = max(y + image.height for image, (_, y) in loaded)
    canvas = Image.new("RGBA", (max_x - min_x, max_y - min_y), background)

    paint_order = loaded if order == "above" else list(reversed(loaded))
    for image, (x, y) in paint_order:
        canvas.alpha_composite(image, (x - min_x, y - min_y))
    return canvas


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    if len(args.images) < 2:
        parser.error("provide at least two input images")
    offsets = [(index * args.x_offset, index * args.y_offset) for index in range(len(args.images))]

    suffix = args.output.suffix.lower()
    if suffix not in {".png", ".jpg", ".jpeg"}:
        parser.error("output path must end in .png, .jpg, or .jpeg")

    try:
        background = args.background if args.background is not None else (0, 0, 0, 0)
        result = stack_images(args.images, offsets, args.stack, background, resize=args.resize)
        args.output.parent.mkdir(parents=True, exist_ok=True)
        if suffix == ".png":
            result.save(args.output, format="PNG")
        else:
            flattened = Image.new("RGB", result.size, "white")
            flattened.paste(result, mask=result.getchannel("A"))
            flattened.save(args.output, format="JPEG", quality=95)
    except (OSError, ValueError) as error:
        parser.error(str(error))

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
