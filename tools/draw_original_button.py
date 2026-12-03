"""
Draws src/Resources/OriginalButton.png, the Original button of the scene load panel, in the style of the game's
Load / Import / Cancel / Delete buttons.

The game's buttons are 64x24 sprites (sp_sn_38_00_xx in CharaStudio_Data/sharedassets5.assets) with the label drawn
in MS Gothic. The frame is taken from the Cancel sprite and the inside is stretched from a column without text; the
label is MS Gothic at the same height (16 px for capitals), letters placed by their ink width 2.5 px apart because
"Original" is too long for the font's fixed advance.

    pip install UnityPy Pillow
    python tools/draw_original_button.py H:/Koikatsu
"""
import os
import sys

import UnityPy
from PIL import Image, ImageDraw, ImageFont

GAP = 2.5          # px between letters
TEXT = "Original"
TOP = 3            # like Import, whose p also hangs below the line


def cancel_sprite(game_dir):
    env = UnityPy.load(os.path.join(game_dir, "CharaStudio_Data", "sharedassets5.assets"))
    for obj in env.objects:
        if obj.type.name == "Sprite" and obj.peek_name() == "sp_sn_38_00_00":
            return obj.read().image.convert("RGBA")
    raise SystemExit("Cancel sprite sp_sn_38_00_00 not found")


def main():
    game_dir = sys.argv[1]
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Resources", "OriginalButton.png")
    cancel = cancel_sprite(game_dir)

    font = ImageFont.truetype("C:/Windows/Fonts/msgothic.ttc", 400, index=0)

    def big(text):
        im = Image.new("L", (8000, 800), 0)
        ImageDraw.Draw(im).text((100, 100), text, font=font, fill=255)
        return im

    scale = 16 / (lambda b: b[3] - b[1])(big("Cancel").getbbox())

    line = Image.new("L", (8000, 800), 0)
    x = 100
    for ch in TEXT:
        glyph = big(ch)
        box = glyph.getbbox()
        piece = glyph.crop((box[0], 0, box[2], 800))
        line.paste(piece, (x, 0), piece)
        x += box[2] - box[0] + round(GAP / scale)
    box = line.getbbox()
    tw, th = round((box[2] - box[0]) * scale), round((box[3] - box[1]) * scale)
    text = line.crop(box).resize((tw, th), Image.LANCZOS)

    width = tw + 8
    image = Image.new("RGBA", (width, 24))
    image.paste(cancel.crop((0, 0, 3, 24)), (0, 0))
    image.paste(cancel.crop((3, 0, 4, 24)).resize((width - 6, 24), Image.NEAREST), (3, 0))
    image.paste(cancel.crop((61, 0, 64, 24)), (width - 3, 0))

    # White label blended over the background, as in the game's sprites
    px, gl = image.load(), text.load()
    x0 = (width - tw) // 2
    for y in range(th):
        for x in range(tw):
            a = gl[x, y] / 255
            if a <= 0:
                continue
            r, g, b, alpha = px[x0 + x, TOP + y]
            px[x0 + x, TOP + y] = (round(r + (255 - r) * a), round(g + (255 - g) * a), round(b + (255 - b) * a), alpha)

    image.save(out)
    print("saved", out, image.size)


if __name__ == "__main__":
    main()
