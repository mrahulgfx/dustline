# What runs on a computer while the player works at it: sixteen pictures in one, a field of digits that is solved bit by bit. No words.
import os, random
from PIL import Image, ImageDraw, ImageFilter, ImageFont
W, H = 512, 320; random.seed(7); font = ImageFont.truetype('C:/Windows/Fonts/consola.ttf', 17); small = ImageFont.truetype('C:/Windows/Fonts/consola.ttf', 11)
AMBER, DIM, DARK = (255, 172, 52), (128, 82, 24), (13, 9, 5); COLS, ROWS = 15, 9
word = [(r, c) for r, c0, n in ((1, 2, 5), (4, 8, 6), (7, 4, 4)) for c in range(c0, c0 + n)]; last = {(r, c): str(random.randint(0, 9)) for r in range(ROWS) for c in range(COLS)}
sheet = Image.new('RGB', (W * 4, H * 4))
for f in range(16):
    im = Image.new('RGB', (W, H), DARK); d = ImageDraw.Draw(im); done = 1 if f > 13 else max(0, (f - 1) / 12); solved = word[:round(done * len(word))]
    d.rectangle((8, 8, W - 9, 24), fill=AMBER); [d.rectangle((14 + i * 26, 13, 32 + i * 26, 19), fill=DARK) for i in range(3)]; d.rectangle((8, 30, W - 9, 246), outline=DIM)
    for (r, c), n in last.items():
        x, y = 24 + c * 24, 38 + r * 22.5
        if (r, c) in solved: d.rectangle((x - 5, y - 1, x + 15, y + 19), fill=AMBER); d.text((x, y), n, font=font, fill=DARK)
        else: d.text((x, y), n if f < 2 else str(random.randint(0, 9)), font=font, fill=AMBER if random.random() < .25 else DIM)
    if f in (0, *range(2, 14)): r, c = word[min(len(solved), len(word) - 1)]; x, y = 24 + c * 24, 38 + r * 22.5; d.rectangle((x - 6, y - 2, x + 16, y + 20), outline=(255, 226, 160), width=2)
    for i in range(17): n = random.randint(12, 96) if f > 1 else 30 + (i * 37) % 60; d.rectangle((398, 40 + i * 12, 398 + n, 46 + i * 12), fill=AMBER if i / 17 < done else DIM)
    for r in range(2): d.text((14, 254 + r * 14), ' '.join(''.join(random.choice('0123456789ABCDEF') for _ in range(4)) for _ in range(13)), font=small, fill=DIM)
    d.rectangle((8, 290, W - 9, 308), outline=AMBER); d.rectangle((11, 293, 11 + (W - 23) * done, 305), fill=AMBER)
    if f > 13: d.rectangle((178, 96, 334, 186), fill=DARK, outline=AMBER, width=3); d.line((222, 142, 246, 166, 292, 116), fill=AMBER, width=10, joint='curve')
    im = Image.blend(im, im.filter(ImageFilter.GaussianBlur(4)), .28)
    for y in range(0, H, 3): ImageDraw.Draw(im).line((0, y, W, y), fill=tuple(v // 2 for v in DARK))
    sheet.paste(im, (f % 4 * W, f // 4 * H))
sheet.save(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'textures', 'terminal.png'), optimize=True)
