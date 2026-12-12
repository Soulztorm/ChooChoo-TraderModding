"""Builds the mod page images in shots/final/ from the raw full-res captures in shots/ (raw_*.png)."""
import os
import re
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, "shots")
OUT = os.path.join(RAW, "final")
os.makedirs(OUT, exist_ok=True)

BG = (17, 19, 23)
FG = (214, 217, 221)
DIM = (140, 146, 153)
ACCENT = (154, 205, 50)
FONT = "C:/Windows/Fonts/segoeui.ttf"
FONT_B = "C:/Windows/Fonts/segoeuib.ttf"


def font(size, bold=False):
    return ImageFont.truetype(FONT_B if bold else FONT, size)


def raw(name, box=None):
    im = Image.open(os.path.join(RAW, name + ".png")).convert("RGB")
    return im.crop(box) if box else im


def scale(im, f):
    return im.resize((round(im.width * f), round(im.height * f)), Image.LANCZOS)


def text_size(d, s, f):
    l, t, r, b = d.textbbox((0, 0), s, font=f)
    return r - l, b - t


RICH = re.compile(r"\[\[(#[0-9a-fA-F]{6})\|(.*?)\]\]")


def plain(text):
    """Caption text without the [[#rrggbb|colored]] markup, for measuring."""
    return RICH.sub(lambda m: m.group(2), text)


def draw_rich(d, xy, text, f, fill):
    """Draws text where [[#rrggbb|word]] parts get their own color."""
    x, y = xy
    pos = 0
    for m in list(RICH.finditer(text)) + [None]:
        chunk = text[pos:m.start()] if m else text[pos:]
        if chunk:
            d.text((x, y), chunk, font=f, fill=fill); x += d.textlength(chunk, font=f)
        if m:
            d.text((x, y), m.group(2), font=f, fill=m.group(1)); x += d.textlength(m.group(2), font=f)
            pos = m.end()


class Canvas:
    """Lays tiles out left to right, each tile = optional caption above an image."""

    def __init__(self, pad=28, gap=22, caption_size=22, sub_size=17):
        self.pad, self.gap = pad, gap
        self.cf, self.sf = font(caption_size, True), font(sub_size)
        self.items = []  # ("tile", im, caption, sub) or ("arrow", text)

    def tile(self, im, caption="", sub=""):
        self.items.append(("tile", im, caption, sub)); return self

    def arrow(self, label=""):
        self.items.append(("arrow", label)); return self

    def render(self, title=None, path=None):
        d0 = ImageDraw.Draw(Image.new("RGB", (1, 1)))
        tf = font(30, True)
        title_h = text_size(d0, title, tf)[1] + 26 if title else 0
        cap_h = 0
        for it in self.items:
            if it[0] == "tile":
                h = 0
                if it[2]: h += text_size(d0, plain(it[2]), self.cf)[1] + 8
                if it[3]: h += sum(text_size(d0, l, self.sf)[1] + 6 for l in it[3].split("\n"))
                cap_h = max(cap_h, h + (10 if h else 0))
        img_h = max(it[1].height for it in self.items if it[0] == "tile")
        widths = []
        for it in self.items:
            if it[0] == "tile":
                w = it[1].width
                if it[2]: w = max(w, text_size(d0, plain(it[2]), self.cf)[0])
                if it[3]: w = max([w] + [text_size(d0, l, self.sf)[0] for l in it[3].split("\n")])
                widths.append(w)
            else:
                widths.append(max(70, text_size(d0, it[1], self.sf)[0] + 16) if it[1] else 70)
        W = self.pad * 2 + sum(widths) + self.gap * (len(widths) - 1)
        H = self.pad * 2 + title_h + cap_h + img_h
        im = Image.new("RGB", (W, H), BG)
        d = ImageDraw.Draw(im)
        if title:
            d.text((self.pad, self.pad - 6), title, font=tf, fill=FG)
        x = self.pad
        top = self.pad + title_h
        for it, w in zip(self.items, widths):
            if it[0] == "tile":
                _, t, cap, sub = it
                y = top
                if cap:
                    draw_rich(d, (x, y), cap, self.cf, FG); y += text_size(d, plain(cap), self.cf)[1] + 8
                if sub:
                    for l in sub.split("\n"):
                        d.text((x, y), l, font=self.sf, fill=DIM); y += text_size(d, l, self.sf)[1] + 6
                im.paste(t, (x, top + cap_h))
            else:
                cy = top + cap_h + img_h // 2
                ax0, ax1 = x + 10, x + w - 10
                d.line([(ax0, cy), (ax1 - 12, cy)], fill=ACCENT, width=5)
                d.polygon([(ax1, cy), (ax1 - 18, cy - 12), (ax1 - 18, cy + 12)], fill=ACCENT)
                if it[1]:
                    tw, th = text_size(d, it[1], self.sf)
                    d.text((x + (w - tw) // 2, cy - th - 18), it[1], font=self.sf, fill=ACCENT)
            x += w + self.gap
        im.save(path)
        print(path, im.size)
        return im


def callouts(img, notes, left_pad=16, width=360):
    """img + a column of labels on the right. y = a line to that spot on the image's right edge,
    (y0, y1) = a bracket next to the image spanning those rows, the label line starts at its middle."""
    f = font(19)
    brackets = any(isinstance(n[0], tuple) for n in notes)
    if brackets:
        left_pad = max(left_pad, 26)
    W = img.width + left_pad + width
    out = Image.new("RGB", (W, img.height), BG)
    out.paste(img, (0, 0))
    d = ImageDraw.Draw(out)
    for y, text, color in notes:
        tx = img.width + left_pad + 40
        if isinstance(y, tuple):
            y0, y1 = y
            bx = img.width + 12
            d.line([(bx - 7, y0), (bx, y0), (bx, y1), (bx - 7, y1)], fill=color, width=2)
            y = (y0 + y1) // 2
            d.line([(bx, y), (tx - 8, y)], fill=color, width=2)
        else:
            d.line([(img.width - 4, y), (tx - 8, y)], fill=color, width=2)
            d.ellipse([img.width - 8, y - 4, img.width, y + 4], fill=color)
        lines = text.split("\n")
        th = sum(text_size(d, l, f)[1] + 4 for l in lines)
        ty = y - th // 2 - 2
        for l in lines:
            d.text((tx, ty), l, font=f, fill=FG); ty += text_size(d, l, f)[1] + 4
    return out


def pad(im, top=0, bottom=0, left=0, right=0):
    out = Image.new("RGB", (im.width + left + right, im.height + top + bottom), BG)
    out.paste(im, (left, top))
    return out


def stack(*ims, gap=10):
    W = max(i.width for i in ims)
    out = Image.new("RGB", (W, sum(i.height for i in ims) + gap * (len(ims) - 1)), BG)
    y = 0
    for i in ims:
        out.paste(i, (0, y)); y += i.height + gap
    return out


# Real pixel boxes (1920x1080 captures)
PANEL_HERO = (45, 303, 195, 505)
PANEL_DONE = (45, 303, 195, 422)
PANEL_FULL = (45, 303, 195, 586)
BUTTONS_AND_PANEL = (40, 228, 200, 505)
CHECKBOX = (1188, 96, 1410, 122)
MUZZLE_ALL = (348, 425, 790, 955)
MUZZLE_SMALL = (345, 605, 580, 895)
SCOPES_ALL = (1165, 255, 1792, 925)
SCOPES_TRADER = (1165, 255, 1590, 790)
GRIPS = (1090, 620, 1390, 965)
MAGS = (1195, 632, 1500, 960)
LRP_SLOT = (1160, 170, 1245, 252)
CTR_SLOT = (1390, 645, 1470, 722)
TD_SLOT = (1085, 772, 1210, 855)
BLUE_SLOT = (1190, 755, 1270, 835)
QB_TOASTS = (1415, 930, 1700, 1040)
BARTER_TOAST = (1415, 872, 1800, 902)


def hero():
    im = raw("raw_hero", (6, 6, 1914, 1074))
    p = os.path.join(OUT, "01_hero.png"); im.save(p); print(p, im.size)


def trader_toggle():
    off = stack(raw("raw_scopes_all", CHECKBOX), raw("raw_scopes_all", SCOPES_ALL))
    on = stack(raw("raw_scopes_trader", CHECKBOX), raw("raw_scopes_trader", SCOPES_TRADER))
    Canvas().tile(off, "Everything", "every sight and mount in the game,\nflea prices in red") \
        .arrow("tick") \
        .tile(on, "Only what you can get", "your traders at your loyalty levels\n+ parts you own") \
        .render("Level 28, mid-game traders: sights and mounts", os.path.join(OUT, "02_trader_only.png"))


def sorting():
    s = 1.25
    price = scale(raw("raw_muzzle_traderonly", MUZZLE_SMALL), s)
    recoil = scale(raw("raw_muzzle_alt_1", MUZZLE_SMALL), s)
    ergo = scale(raw("raw_grips_alt_1", GRIPS), s * 0.94)
    Canvas().tile(price, "Sort buttons", "Name / Price / Game,\nin every dropdown") \
        .tile(recoil, "Hold Alt: [[#c58bff|recoil]]", "change vs your current part,\nbest first") \
        .tile(ergo, "Alt + mouse wheel: [[#ffb347|ergo]]", "or weight, on any slot") \
        .render(None, os.path.join(OUT, "03_sorting.png"))


def build_cost():
    panel = scale(raw("raw_allsources", PANEL_FULL), 2)
    k = 2  # panel rows in scaled px (measured on the 1x crop)
    notes = [
        ((24 * k, 62 * k), "Trader prices per currency", (120, 200, 120)),
        ((64 * k, 80 * k), "Parts from the flea (N = how many)", (212, 106, 106)),
        ((88 * k, 104 * k), "Total in roubles", FG),
        ((111 * k, 154 * k), "Barter: items you hand over", (106, 154, 212)),
        ((159 * k, 188 * k), "Parts nobody sells you, by name", DIM),
        ((200 * k, 280 * k), "Buy + assemble in one click", ACCENT),
    ]
    out = callouts(panel, notes, width=470)
    Canvas().tile(out).render(None, os.path.join(OUT, "04_build_cost.png"))


def quick_buy():
    s = 1.6
    before = scale(raw("raw_detach_after", PANEL_HERO), s)
    toasts = scale(raw("raw_qb_toasts", QB_TOASTS), 1.3)
    after = scale(raw("raw_qb_after", PANEL_DONE), s)
    Canvas().tile(before, "Before", "3 parts missing") \
        .arrow("click") \
        .tile(toasts, "Bought + assembled", "trader $ / ₽ and the flea") \
        .arrow() \
        .tile(after, "Done", "") \
        .render(None, os.path.join(OUT, "05_quick_buy.png"))


def detach():
    s = 1.6
    def side(name):
        slots = Image.new("RGB", (2 * 85 + 20, 82), BG)
        slots.paste(raw(name, LRP_SLOT), (0, 0)); slots.paste(raw(name, CTR_SLOT), (105, 0))
        return stack(scale(raw(name, BUTTONS_AND_PANEL), s), pad(scale(slots, s), top=6), gap=14)
    Canvas().tile(side("raw_detach_before"), "Parts on your other guns", "yellow, still counted as to buy") \
        .arrow("detach") \
        .tile(side("raw_detach_after"), "Pulled off, ready to use", "green, cost drops") \
        .render(None, os.path.join(OUT, "06_detach.png"))


def highlights():
    mags = scale(raw("raw_mags", MAGS), 1.5)
    blue = scale(raw("raw_hero", BLUE_SLOT), 1.5)
    col = stack(pad(blue, bottom=10), mags, gap=6)
    off = blue.height + 16
    # (target point on the image, label y, text, color); tile centers measured on the 1.5x crops
    notes = [
        ((blue.width // 2, blue.height // 2), blue.height // 2, "On the gun you're editing", (120, 190, 255)),
        ((158, off + 159), off + 159, "In your stash, ready to use", (110, 200, 90)),
        ((56, off + 367), off + 330, "On another gun, can be bought", (230, 230, 60)),
        ((261, off + 367), off + 400, "On another gun, nobody sells it", (255, 150, 40)),
    ]
    f = font(19)
    lx = col.width + 60
    out = Image.new("RGB", (lx + 340, col.height), BG)
    out.paste(col, (0, 0))
    d = ImageDraw.Draw(out)
    for (tx, ty), ly, text, color in notes:
        d.line([(tx, ty), (lx - 10, ly)], fill=color, width=3)
        d.ellipse([tx - 6, ty - 6, tx + 6, ty + 6], outline=color, width=3)
        th = text_size(d, text, f)[1]
        d.text((lx, ly - th // 2 - 4), text, font=f, fill=FG)
    Canvas().tile(out).render(None, os.path.join(OUT, "07_highlights.png"))


def barter():
    s = 1.7
    slot = scale(raw("raw_allsources", TD_SLOT), s)
    rows = scale(raw("raw_allsources", (45, 413, 195, 459)), s)
    toast = scale(raw("raw_barter_toast", BARTER_TOAST), 1.3)
    Canvas().tile(slot, "Barter tag", "what the trader wants") \
        .arrow() \
        .tile(rows, "In the build cost", "summed up per item") \
        .arrow("quick buy") \
        .tile(toast, "Traded", "loose stash items only") \
        .render("Trader barters (opt-in, F12)", os.path.join(OUT, "08_barter.png"))


def config():
    im = raw("raw_config", (632, 44, 1290, 1034))
    p = os.path.join(OUT, "09_config.png"); im.save(p); print(p, im.size)


if __name__ == "__main__":
    hero(); trader_toggle(); sorting(); build_cost(); quick_buy(); detach(); highlights(); barter(); config()
