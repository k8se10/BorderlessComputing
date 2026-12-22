"""Builds the README's SVG cards (assets/readme/*.svg) in the same style as the OfficialK8 profile cards.
Run: python tools/readme/build_cards.py   (needs fonttools and brotli)
Font: Isotherm Sans (SIL OFL, see tools/readme/fonts/OFL.txt), subset and embedded per card.
"""
import base64, io
from pathlib import Path
from xml.sax.saxutils import escape
from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parents[2]
FONTS = Path(__file__).resolve().parent / "fonts"
OUT = ROOT / "assets" / "readme"
OUT.mkdir(parents=True, exist_ok=True)

BG, LINE, MID, INK = "#0f1214", "#252b2f", "#98a4aa", "#f1f3ee"
ORANGE, PURPLE = "#ff8a00", "#b04dff"
STILL = "@media (prefers-reduced-motion:reduce){*{animation:none!important}}"

ICONS = {
    # Two monitors; the cursor (drawn separately) hops between them.
    "screens": ["#########...#########", "#.......#...#.......#", "#.......#...#.......#", "#.......#...#.......#",
                "#.......#...#.......#", "#.......#...#.......#", "#########...#########", "....#...........#....",
                "..#####.......#####.."],
    "globe": ["...#####...", "..#..#..#..", ".#...#...#.", "###########", "#....#....#", "#....#....#",
              "#....#....#", "###########", ".#...#...#.", "..#..#..#..", "...#####..."],
    "window": ["###########", "#.#.#.....#", "###########", "#.........#", "#.###.###.#", "#.###.###.#",
               "#.........#", "#.###.###.#", "#.###.###.#", "#.........#", "###########"],
    "lock": ["...#####...", "..#.....#..", "..#.....#..", "..#.....#..", "###########", "#.........#",
             "#....#....#", "#...###...#", "#....#....#", "#.........#", "###########"],
    "clip": ["...#####...", "####...####", "#..#####..#", "#.........#", "#.#######.#", "#.........#",
             "#.#######.#", "#.........#", "#.#####...#", "#.........#", "###########"],
}
CURSOR = ["#...", "##..", "###.", "####", "##..", "#..."]


def font_css(text):
    css = ""
    for name, weight in (("ExtraBold", 800), ("Medium", 500)):
        f = TTFont(FONTS / f"IsothermSans-{name}.ttf", recalcTimestamp=False)
        o = subset.Options()
        o.layout_features = ["kern", "liga"]
        s = subset.Subsetter(o)
        s.populate(text=text)
        s.subset(f)
        f.flavor = "woff2"
        b = io.BytesIO()
        f.save(b)
        data = base64.b64encode(b.getvalue()).decode()
        css += f"@font-face{{font-family:Iso;font-weight:{weight};src:url(data:font/woff2;base64,{data}) format('woff2')}}"
    return css + "text{font-family:Iso,system-ui,sans-serif}"


def svg(w, h, title, css, body):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}" role="img">'
            f"<title>{escape(title)}</title><style>{css}</style>"
            f'<rect x="1" y="1" width="{w-2}" height="{h-2}" rx="14" fill="{BG}" stroke="{LINE}" stroke-width="2"/>{body}</svg>')


def pixels(rows, x, y, cell, color, flow=False):
    return "".join(f'<rect x="{x+c*cell}" y="{y+r*cell}" width="{cell-2}" height="{cell-2}" rx="1.5" fill="{color}"'
                   + (f' style="animation-delay:{c*0.12:.2f}s"' if flow else "") + "/>"
                   for r, row in enumerate(rows) for c, ch in enumerate(row) if ch == "#")


def card(file, name, lines, foot, ic, color, wide=False):
    w, h = (1200, 270) if wide else (590, 250)
    size, body, lead = (56, 26, 38) if wide else (36, 22, 30)
    cell = 14 if wide else 10
    pad = 40 if wide else 30
    rows = ICONS[ic]
    iw, ih = len(rows[0]) * cell, len(rows) * cell
    css = font_css(name + "".join(lines) + "".join(foot))
    ty = 88 if wide else 66
    b = [f'<text x="{pad}" y="{ty}" fill="{INK}" font-size="{size}" font-weight="800">{escape(name)}</text>']
    for i, l in enumerate(lines):
        b.append(f'<text x="{pad}" y="{ty + (52 if wide else 42) + i*lead}" fill="{MID}" font-size="{body}" font-weight="500">{escape(l)}</text>')
    if len(foot) > 1:
        share = 100 / len(foot)
        css += (f".r{{opacity:0;animation:r {3*len(foot)}s infinite}}.r0{{opacity:1}}@keyframes r{{0%{{opacity:0;transform:translateY(10px)}}"
                f"3%,{share-3:.0f}%{{opacity:1;transform:none}}{share:.0f}%,100%{{opacity:0;transform:translateY(-10px)}}}}")
    for i, l in enumerate(foot):
        cls = f' class="r r{i}" style="animation-delay:{i*3}s"' if len(foot) > 1 else ""
        b.append(f'<text{cls} x="{pad}" y="{h-pad+4}" fill="{color}" font-size="{body-3}" font-weight="500">{escape(l)}</text>')
    ix, iy = w - pad - iw, (h - ih) / 2 if wide else pad
    if ic == "screens":
        # The cursor glides from the left screen to the right one and back, like crossing a screen edge.
        hop = 12 * cell
        css += (f".cur{{animation:hop 4s cubic-bezier(.6,0,.3,1) infinite}}@keyframes hop{{0%,18%{{transform:translateX(0)}}"
                f"45%,68%{{transform:translateX({hop}px)}}95%,100%{{transform:translateX(0)}}}}")
        b.append(pixels(rows, ix, iy, cell, color))
        b.append(f'<g class="cur">{pixels(CURSOR, ix + 3*cell, iy + 1.5*cell, cell*0.7, INK)}</g>')
    else:
        css += ".i rect{animation:flow 2.4s linear infinite}@keyframes flow{0%,45%,100%{opacity:.35}15%{opacity:1}}"
        b.append(f'<g class="i">{pixels(rows, ix, iy, cell, color, flow=True)}</g>')
    css += STILL
    b.append(f'<rect x="{pad}" y="0" width="{120 if wide else 70}" height="6" fill="{color}"/>')
    (OUT / file).write_text(svg(w, h, name, css, "".join(b)), encoding="utf-8")


card("hero.svg", "Borderless Computing",
     ["One mouse and keyboard across all your PCs,", "on any network. A modern fork of Mouse Without Borders."],
     ["v0.5.3 Beta for Windows 11", "Peer to peer. The relay only introduces your PCs", "No telemetry. MIT licensed"],
     "screens", ORANGE, wide=True)
card("networks.svg", "Any network", ["Direct links between PCs,", "even across the internet."],
     ["Hole punching over QUIC"], "globe", ORANGE)
card("look.svg", "Brand new look", ["Animated, dark, simple.", "Drag your PCs into place."],
     ["Built from scratch in WPF"], "window", PURPLE)
card("private.svg", "Private by design", ["End to end encrypted with", "your own pairing code."],
     ["No telemetry, no accounts"], "lock", PURPLE)
card("familiar.svg", "Everything you know", ["Clipboard, files, edge", "switching and shortcuts."],
     ["All of Mouse Without Borders"], "clip", ORANGE)
print("cards written to", OUT)
