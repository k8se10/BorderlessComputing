# Builds the tray icon (assets/tray.ico) from the full logo: the "BC" mark cropped tight on a rounded navy tile
# with transparent corners, so it reads at 16-32 px. Usage: python assets/make_tray_icon.py assets/logo.png assets/tray.ico
import sys
from PIL import Image, ImageDraw, ImageFilter

src, out_ico = sys.argv[1], sys.argv[2]
img = Image.open(src).convert("RGBA")
w, h = img.size
# Tight crop: just the letters (the swoosh is invisible at tray size anyway).
mark = img.crop((int(w * 0.195), int(h * 0.235), int(w * 0.795), int(h * 0.525)))
navy = (13, 10, 36, 255)

def tile(size):
    scale = 4
    big = size * scale
    canvas = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    mask = Image.new("L", (big, big), 0)
    radius = int(big * 0.22)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, big - 1, big - 1), radius=radius, fill=255)
    bg = Image.new("RGBA", (big, big), navy)
    canvas.paste(bg, (0, 0), mask)
    pad = int(big * 0.045)
    target_w = big - 2 * pad
    m = mark.resize((target_w, int(target_w * mark.size[1] / mark.size[0])), Image.LANCZOS)
    y = (big - m.size[1]) // 2
    # Feather the crop edge so its glow blends into the tile.
    f = max(2, int(m.size[1] * 0.06))
    fm = Image.new("L", m.size, 0)
    ImageDraw.Draw(fm).rectangle((f, f, m.size[0] - f, m.size[1] - f), fill=255)
    fm = fm.filter(ImageFilter.GaussianBlur(f / 2))
    layer = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    layer.paste(m, (pad, y), fm)
    canvas = Image.alpha_composite(canvas, Image.composite(layer, Image.new("RGBA", (big, big), (0, 0, 0, 0)), mask))
    return canvas.resize((size, size), Image.LANCZOS)

sizes = [16, 20, 24, 32, 40, 48, 64, 256]
frames = [tile(s) for s in sizes]
frames[-1].save(out_ico, sizes=[(s, s) for s in sizes], append_images=frames[:-1])
preview = Image.new("RGBA", (16 * 8 + 32 * 8 + 48, 32 * 8 + 32), (32, 32, 32, 255))
preview.paste(frames[0].resize((128, 128), Image.NEAREST), (16, 16), frames[0].resize((128, 128), Image.NEAREST))
preview.paste(frames[3].resize((256, 256), Image.NEAREST), (16 + 128 + 16, 16), frames[3].resize((256, 256), Image.NEAREST))
preview.save(out_ico.replace(".ico", "-preview.png"))
print("ok", sizes)
