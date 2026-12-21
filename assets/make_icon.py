# Builds the app icon (assets/icon.png, assets/icon.ico, src/BorderlessComputing/Logo.ico) from the full logo:
# crops the "BC" mark, feathers it onto the logo's background, and writes a multi-size .ico.
# Usage: python assets/make_icon.py assets/logo.png assets/icon.png assets/icon.ico
# The tray icon has its own, tighter crop: see make_tray_icon.py.
import sys
from PIL import Image, ImageFilter, ImageDraw

src, out_png, out_ico = sys.argv[1], sys.argv[2], sys.argv[3]
img = Image.open(src).convert("RGBA")
w, h = img.size
box = (int(w * 0.125), int(h * 0.19), int(w * 0.835), int(h * 0.565))
mark = img.crop(box)
bg = img.getpixel((int(w * 0.5), int(h * 0.03)))
side = int(max(mark.size) * 1.06)
canvas = Image.new("RGBA", (side, side), bg)

# Feather the crop's edges so its faint glow fades into the plain background instead of showing a box.
feather = 40
mask = Image.new("L", mark.size, 0)
ImageDraw.Draw(mask).rectangle((feather, feather, mark.size[0] - feather, mark.size[1] - feather), fill=255)
mask = mask.filter(ImageFilter.GaussianBlur(feather / 2))
canvas.paste(mark, ((side - mark.size[0]) // 2, (side - mark.size[1]) // 2), mask)
canvas.save(out_png)
canvas.save(out_ico, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)])
small = canvas.resize((32, 32), Image.LANCZOS).resize((128, 128), Image.NEAREST)
small.save(out_png.replace(".png", "-32px-preview.png"))
print(img.size, box, canvas.size)
