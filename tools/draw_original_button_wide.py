"""
Draws src/Resources/OriginalButtonWide.png, the Original button of the character list, from OriginalButton.png
(see draw_original_button.py): the character list's buttons are 210x20, so the frame is widened to the same ratio
with the label kept as it is instead of being stretched.

    pip install Pillow
    python tools/draw_original_button_wide.py
"""
import os

from PIL import Image

WIDTH = 252        # 24 px high like the source, 210:20 like the character list's buttons
FRAME = 3          # px of frame on each side
FILL = 3           # column inside the frame without text


def main():
    res = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Resources")
    src = Image.open(os.path.join(res, "OriginalButton.png")).convert("RGBA")
    w, h = src.size

    image = Image.new("RGBA", (WIDTH, h))
    image.paste(src.crop((0, 0, FRAME, h)), (0, 0))
    image.paste(src.crop((FILL, 0, FILL + 1, h)).resize((WIDTH - FRAME * 2, h), Image.NEAREST), (FRAME, 0))
    image.paste(src.crop((w - FRAME, 0, w, h)), (WIDTH - FRAME, 0))

    # The label with the inside around it, centred
    label = src.crop((FRAME, 0, w - FRAME, h))
    image.paste(label, ((WIDTH - label.width) // 2, 0))

    out = os.path.join(res, "OriginalButtonWide.png")
    image.save(out)
    print("saved", out, image.size)


if __name__ == "__main__":
    main()
