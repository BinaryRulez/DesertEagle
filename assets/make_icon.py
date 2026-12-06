"""Draws a Desert-Eagle-style pistol silhouette and writes a multi-size .ico
(BMP frames for <=64 px so every Windows API reads them, PNG frame for 256)."""
import io, struct, sys
from PIL import Image, ImageDraw, ImageFilter

S = 1024  # master canvas


def master():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    OUT = (22, 24, 28, 255)
    STEEL = (196, 200, 207, 255)
    STEEL_D = (132, 138, 148, 255)
    GRIP = (104, 92, 82, 255)
    W = 26  # outline width

    # gun faces right; grip at the left
    slide = [(150, 262), (900, 262), (992, 300), (992, 418), (150, 418), (128, 395), (128, 285)]
    frame = [(300, 410), (930, 410), (930, 462), (640, 476), (300, 476)]
    grip = [(150, 410), (440, 410), (430, 470), (372, 870), (118, 870), (110, 840), (178, 520), (150, 470)]
    hammer = [(96, 228), (150, 252), (176, 300), (130, 318), (86, 268)]
    trigger_guard_outer = (412, 430, 640, 640)
    trigger_guard_inner = (452, 470, 600, 600)

    # outlines first (thick dark), then fills
    for poly in (hammer, grip, frame, slide):
        d.polygon(poly, fill=OUT)
        d.line(poly + [poly[0]], fill=OUT, width=W * 2, joint="curve")
    d.ellipse(trigger_guard_outer, fill=OUT)
    d.ellipse(trigger_guard_inner, fill=(0, 0, 0, 0))

    d.polygon(hammer, fill=STEEL_D)
    d.polygon(grip, fill=GRIP)
    d.polygon(frame, fill=STEEL_D)
    d.polygon(slide, fill=STEEL)
    # trigger
    d.polygon([(500, 470), (530, 470), (520, 560), (498, 560)], fill=OUT)
    # barrel/slide groove + muzzle
    d.line([(360, 338), (992, 338)], fill=STEEL_D, width=22)
    d.rectangle((960, 300, 992, 380), fill=STEEL_D)
    # slide serrations at the rear
    for x in range(190, 300, 34):
        d.line([(x, 280), (x, 400)], fill=STEEL_D, width=12)
    # grip panel texture
    for y in range(500, 840, 46):
        d.line([(190 + (840 - y) // 6, y), (380 - (y - 470) // 7, y)], fill=(78, 68, 60, 255), width=10)
    # top highlight
    d.line([(160, 278), (955, 278)], fill=(236, 238, 242, 255), width=12)
    return img


def fit(img, size):
    # crop to content, pad to square, resize with supersampling
    bbox = img.getbbox()
    c = img.crop(bbox)
    w, h = c.size
    side = max(w, h)
    sq = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    sq.paste(c, ((side - w) // 2, (side - h) // 2))
    out = sq.resize((size, size), Image.LANCZOS)
    if size <= 24:
        out = out.filter(ImageFilter.UnsharpMask(radius=0.6, percent=120, threshold=0))
    return out


def bmp_frame(im):
    w, h = im.size
    px = im.load()
    rows = []
    for y in range(h - 1, -1, -1):
        for x in range(w):
            r, g, b, a = px[x, y]
            rows.append(struct.pack("BBBB", b, g, r, a))
    xor = b"".join(rows)
    mask_row = ((w + 31) // 32) * 4
    and_mask = b"\x00" * (mask_row * h)
    hdr = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, len(xor) + len(and_mask), 0, 0, 0, 0)
    return hdr + xor + and_mask


def write_ico(path, m):
    frames = []
    for s in (16, 20, 24, 32, 40, 48, 64):
        frames.append((s, bmp_frame(fit(m, s))))
    buf = io.BytesIO()
    fit(m, 256).save(buf, "PNG", optimize=True)
    frames.append((256, buf.getvalue()))
    out = struct.pack("<HHH", 0, 1, len(frames))
    off = 6 + 16 * len(frames)
    data = b""
    for s, blob in frames:
        dim = 0 if s >= 256 else s
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(blob), off + len(data))
        data += blob
    open(path, "wb").write(out + data)


if __name__ == "__main__":
    m = master()
    write_ico(sys.argv[1], m)
    # preview sheet
    sheet = Image.new("RGBA", (16 + 32 + 48 + 256 + 80, 280), (40, 40, 44, 255))
    x = 10
    for s in (16, 32, 48, 256):
        sheet.paste(fit(m, s), (x, 10), fit(m, s))
        x += s + 20
    light = Image.new("RGBA", sheet.size, (243, 243, 243, 255))
    x = 10
    for s in (16, 32, 48, 256):
        light.paste(fit(m, s), (x, 10), fit(m, s))
        x += s + 20
    both = Image.new("RGBA", (sheet.width, 560))
    both.paste(sheet, (0, 0)); both.paste(light, (0, 280))
    both.save(sys.argv[2])
