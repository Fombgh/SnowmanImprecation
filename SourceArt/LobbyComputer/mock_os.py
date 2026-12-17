# Mock-up of the Snowman OS screen (mirrors the layout in Runtime/Lobby/SnowmanOS.cs) for previews.
import sys
from PIL import Image, ImageDraw, ImageFont
OUT = sys.argv[1] if len(sys.argv) > 1 else "/tmp/os/"
import os; os.makedirs(OUT, exist_ok=True)
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"
BG = (6, 8, 14); PANEL = (14, 19, 30); LINE = (225, 235, 250); TEXT = (238, 244, 255); DIM = (120, 135, 160)
ACC = (139, 195, 74); WARN = (235, 90, 80); AMBER = (240, 190, 70)
TABS = ["ROOM", "NAME", "COLOR", "MICROPHONE", "PLAYERS", "SHOP", "CREDITS"]
FOOT = {
    "ROOM": "ENTER  JOIN CODE     OPTION 1  QUICK JOIN     OPTION 2  LEAVE     OPTION 3  RANDOM CODE",
    "NAME": "TYPE YOUR NAME     BACKSPACE  DELETE     ENTER  SAVE",
    "COLOR": "OPTION 1 / 2 / 3  RED / GREEN / BLUE     0-9  AMOUNT     ENTER  SAVE",
    "MICROPHONE": "OPTION 1  MIC ON/OFF     OPTION 2  MIC VOLUME     OPTION 3  VOICE VOLUME",
    "PLAYERS": "1-9  PICK PLAYER     OPTION 1  MUTE / UNMUTE     OPTION 2 / 3  PAGE",
    "SHOP": "1-9  PICK ITEM     ENTER / OPTION 1  BUY",
    "CREDITS": "▲ ▼  CHANGE TAB",
}
fonts = {}
def F(sz):
    if sz not in fonts: fonts[sz] = ImageFont.truetype(FONT, int(sz))
    return fonts[sz]

class S:
    def __init__(s): s.im = Image.new("RGB", (1600, 900), BG); s.d = ImageDraw.Draw(s.im)
    def rect(s, x, y, w, h, c): s.d.rectangle([x, y, x + w - 1, y + h - 1], fill=c)
    def text(s, t, x, y, sz, c, anchor="mm"):
        if not t: return
        a = {"mm": "mm", "lm": "lm", "rm": "rm"}[anchor]
        s.d.text((x, y), t, font=F(sz * 0.78), fill=c, anchor=a)  # TextMesh em ~ 0.78 of a PIL size visually

def frame(tab, net="ONLINE", room="ROOM SNOW7   4/20", mic=True):
    s = S()
    s.rect(0, 0, 380, 900, PANEL); s.rect(380, 0, 8, 900, LINE)
    s.text("SNOWMAN OS", 190, 58, 50, TEXT); s.text("* * *", 190, 104, 26, DIM)
    y = 140
    for i, n in enumerate(TABS):
        s.rect(0, y - 6, 380, 6, LINE)
        on = n == tab
        s.rect(0, y, 380, 84, ACC if on else PANEL)
        s.text(n, 190, y + 42, 40 if len(n) > 8 else 46, (255, 255, 255) if on else TEXT)
        y += 90
    s.rect(0, y - 6, 380, 6, LINE)
    s.text("▲ ▼  CHANGE TAB", 190, 860, 26, DIM)
    s.rect(388, 0, 1212, 76, PANEL)
    s.rect(420, 26, 24, 24, ACC if net == "ONLINE" else AMBER)
    s.text(net, 458, 38, 30, TEXT, "lm"); s.text(room, 1020, 38, 30, TEXT)
    s.text("MIC ON" if mic else "MIC OFF", 1570, 38, 30, ACC if mic else WARN, "rm")
    s.rect(388, 824, 1212, 76, PANEL); s.text(FOOT[tab], 994, 862, 27, DIM)
    return s

def slots(s, count, y, txt, size, cursor=True):
    slotW = 64 if count > 10 else 70; gap = 14
    total = count * slotW + (count - 1) * gap; x0 = 994 - total / 2
    for i in range(count):
        x = x0 + i * (slotW + gap)
        col = ACC if (i == len(txt) and cursor) else TEXT if i < len(txt) else DIM
        s.rect(x, y, slotW, 8, col)
        if i < len(txt): s.text(txt[i], x + slotW / 2, y - size * 0.48, size, TEXT)

# ROOM
s = frame("ROOM")
s.text("CURRENT ROOM: SNOW7", 994, 125, 34, TEXT); s.text("4 PLAYERS IN YOUR ROOM", 994, 172, 30, DIM)
s.text("ROOM CODE:", 994, 290, 96, TEXT); slots(s, 10, 480, "FROSTY", 84); s.text("37 PEOPLE ONLINE", 994, 610, 50, TEXT)
s.rect(594, 670, 800, 76, PANEL); s.rect(594, 670, 10, 76, ACC); s.text("PRESS OPTION 1 TO JOIN A RANDOM PUBLIC LOBBY", 1004, 708, 30, ACC)
s.im.save(OUT + "os_room.png")
# NAME
s = frame("NAME")
s.text("CURRENT NAME: PLAYER1", 994, 150, 34, DIM); s.text("NAME:", 994, 290, 96, TEXT)
slots(s, 12, 480, "SNOWBALL", 80); s.text("ENTER TO SAVE", 994, 640, 46, TEXT)
s.im.save(OUT + "os_name.png")
# COLOR
s = frame("COLOR")
s.text("COLOR:", 994, 150, 90, TEXT)
names = ["RED", "GREEN", "BLUE"]; cols = [(230, 64, 64), (77, 217, 89), (77, 140, 242)]; rgb = [0, 3, 9]; sel = 2
for c in range(3):
    y = 270 + c * 130
    s.rect(430, y - 14, 830, 104, tuple(int(a * 0.35 + b * 0.65) for a, b in zip(ACC, BG)) if c == sel else BG)
    s.text(f"OPTION {c + 1}", 450, y + 18, 22, DIM, "lm"); s.text(names[c], 450, y + 56, 40, cols[c], "lm")
    for i in range(9): s.rect(640 + i * 58, y + 10, 50, 56, cols[c] if i < rgb[c] else PANEL)
    s.text(str(rgb[c]), 1210, y + 40, 50, TEXT)
def colors(c):
    import colorsys
    r, g, b = [x / 255 for x in c]
    if min(r, g, b) > 0.99: return (c, (9, 9, 10), (140, 8, 13))
    h, sat, v = colorsys.rgb_to_hsv(r, g, b)
    mit = tuple(int(x * 0.55) for x in c)
    if sat < 0.2:
        hv = (0.85 + 0.15 * (1 - v * 2)) if v < 0.5 else (0.15 + (0.04 - 0.15) * (v - 0.5) * 2)
        hat = colorsys.hsv_to_rgb(h, sat, hv)
    else:
        hv = 0.85 if v < 0.35 else v * 0.55
        hat = colorsys.hsv_to_rgb((h + 1 / 3) % 1, max(sat, 0.6), hv)
    return (c, tuple(int(x * 255) for x in hat), mit)
def mini(s, ox, oy, c, k=1.0):
    snow, hat, mit = colors(c)
    R = lambda x, y, w, h, col: s.rect(ox + (x - 1300) * k, oy + (y - 240) * k, w * k, h * k, col)
    R(1385, 240, 90, 76, hat); R(1362, 316, 136, 16, hat); R(1380, 332, 100, 100, snow); R(1350, 442, 160, 170, snow)
    R(1300, 470, 40, 56, mit); R(1520, 470, 40, 56, mit); R(1340, 492, 10, 12, (100, 60, 30)); R(1510, 492, 10, 12, (100, 60, 30))
mini(s, 1300, 240, tuple(int(v / 9 * 255) for v in rgb)); s.text("PREVIEW", 1430, 650, 28, DIM)
s.im.save(OUT + "os_color.png")
# MIC
s = frame("MICROPHONE")
s.text("MICROPHONE:", 994, 150, 84, TEXT)
s.text("OPTION 1  MIC", 450, 290, 34, DIM, "lm"); s.rect(1150, 255, 220, 70, ACC); s.text("ON", 1260, 290, 44, BG)
s.text("OPTION 2  MIC VOLUME", 450, 400, 34, DIM, "lm")
for i in range(7): s.rect(450 + i * 58, 430, 50, 40, ACC if i <= 3 else PANEL)
s.text("100%", 1000, 452, 40, TEXT, "lm")
s.text("OPTION 3  VOICE VOLUME", 450, 540, 34, DIM, "lm")
for i in range(7): s.rect(450 + i * 58, 570, 50, 40, ACC if i <= 5 else PANEL)
s.text("150%", 1000, 592, 40, TEXT, "lm")
s.text("MIC LEVEL", 450, 680, 30, DIM, "lm")
for i in range(20): s.rect(650 + i * 42, 662, 34, 36, (ACC if i < 12 else AMBER if i < 16 else WARN) if i < 14 else PANEL)
s.im.save(OUT + "os_mic.png")
# PLAYERS
s = frame("PLAYERS")
s.text("PLAYERS  4/20", 994, 125, 50, TEXT)
rows = [("SNOWBALL  (YOU)", "QUEST 3   MIC ON", (127, 199, 255), True, False), ("FROSTBITE", "QUEST 2   MIC ON", (28, 200, 60), False, True),
        ("ICEMAN", "STEAM FRAME   MUTED", (240, 190, 70), False, False), ("FLURRY", "QUEST 3S   MIC OFF", (200, 60, 200), False, False)]
for i, (n, info, c, me, talk) in enumerate(rows):
    y = 180 + i * 64; sel = i == 2
    s.rect(420, y, 1150, 58, tuple(int(a * 0.45 + b * 0.55) for a, b in zip(ACC, PANEL)) if sel else PANEL)
    s.text(str(i + 1), 455, y + 29, 34, DIM); s.rect(495, y + 12, 34, 34, c); s.text(n, 550, y + 29, 34, TEXT, "lm")
    s.text(info, 1500, y + 29, 26, WARN if "MUTED" in info else DIM, "rm")
    if talk: s.rect(1520, y + 19, 20, 20, ACC)
s.im.save(OUT + "os_players.png")
# SHOP
ART = ["....hHHHHh....", "..hHHHHHHHHh..", ".hHHh.WW.hHHh.", "hHh...WW...hHh", "Hh....Ww....hH", "H.....Ww.....H", "......Ww......",
       "......Ww......", "......Ww......", "......GG......", "......GG......", "......GG......", "......Ww......", "......hh......"]
PAL = {"H": (170, 178, 190), "h": (105, 112, 124), "W": (176, 120, 70), "w": (122, 78, 40), "G": (150, 25, 25)}
def shop(status=None):
    s = frame("SHOP")
    s.text("SHOP:", 994, 140, 84, TEXT)
    y = 230
    s.rect(420, y, 520, 70, tuple(int(a * 0.45 + b * 0.55) for a, b in zip(ACC, PANEL)))
    s.text("1  PICKAXE", 445, y + 35, 34, TEXT, "lm"); s.text("FREE", 920, y + 35, 30, ACC, "rm")
    s.rect(980, 230, 590, 470, PANEL)
    px = 19.2; ox = 1275 - 7 * px; oy = 255
    for r, row in enumerate(ART):
        for c, ch in enumerate(row):
            if ch != ".": s.rect(ox + c * px, oy + r * px, px, px, PAL[ch])
    s.text("PICKAXE", 1275, 560, 50, TEXT); s.text("FREE", 1275, 612, 40, ACC); s.text("BREAKS ICE AND ROCK", 1275, 662, 26, DIM)
    if status: s.text(status, 994, 735, 34, AMBER); s.text("PICKAXE IS COMING! LOOK IN THE BOX", 994, 792, 36, ACC)
    else: s.text("PRESS ENTER TO BUY", 994, 735, 34, ACC)
    return s
shop().im.save(OUT + "os_shop.png")
shop("YOUR ITEM IS ON ITS WAY...").im.save(OUT + "os_shop_buying.png")
# CREDITS
s = frame("CREDITS")
s.text("CREDITS", 994, 150, 84, TEXT)
y = 260
for l in ["SNOWMAN IMPRECTION", "", "A GAME BY", "FOMBGH", "", "SNOWMAN OS V1.0", "", "THANKS FOR PLAYING!"]:
    if l: s.text(l, 994, y, 52 if l == "SNOWMAN IMPRECTION" else 38, ACC if l == "SNOWMAN IMPRECTION" else TEXT)
    y += 30 if not l else 60
s.im.save(OUT + "os_credits.png")
# contact sheet
ims = [Image.open(OUT + f"os_{n}.png").resize((800, 450)) for n in ["room", "name", "color", "mic", "players", "shop", "credits", "shop_buying"]]
sheet = Image.new("RGB", (1620, 1850), (40, 40, 40))
for i, im in enumerate(ims): sheet.paste(im, (10 + (i % 2) * 810 - 0, 10 + (i // 2) * 460))
sheet.save(OUT + "os_all_tabs.png")
print("ok")

# colour examples
ex = Image.new("RGB", (1500, 560), BG); e = S(); e.im = ex; e.d = ImageDraw.Draw(ex)
for i, (nm, c) in enumerate([("WHITE (DEFAULT)", (255, 255, 255)), ("BLACK", (0, 0, 0)), ("BLUE", (0, 0, 255)), ("RED", (255, 0, 0)), ("GREEN", (0, 255, 0)), ("PURPLE", (141, 0, 255))]):
    mini(e, 30 + i * 245, 40, c, 0.75); e.text(nm, 30 + i * 245 + 98, 470, 26, TEXT)
ex.save(OUT + "snowman_colors.png")
