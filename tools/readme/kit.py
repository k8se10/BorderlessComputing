"""Shared drawing kit for the README panels. Used by build_cards.py (the explainers) and live.py (the live data).

Every panel is one self-contained SVG: Isotherm Sans is subset and embedded, all motion is CSS, and
prefers-reduced-motion stops it. Needs fonttools and brotli.
"""
import base64
import io
from pathlib import Path
from xml.sax.saxutils import escape

from fontTools import subset
from fontTools.ttLib import TTFont

FONTS = Path(__file__).resolve().parent / "fonts"
BG, BOX, LINE, DIM, MID, SOFT, INK = "#0f1214", "#171c1f", "#252b2f", "#3a4348", "#98a4aa", "#c5cdd1", "#f1f3ee"
ORANGE, PURPLE = "#ff8a00", "#b04dff"
GREEN, AMBER, BLUE, PINK, RED = "#35d07f", "#ffb52e", "#4d9dff", "#ff6ac1", "#ff4b3e"
STILL = "@media (prefers-reduced-motion:reduce){*{animation:none!important}}"
FACES = {800: "ExtraBold", 500: "Medium"}
METRICS = {w: TTFont(FONTS / f"IsothermSans-{n}.ttf") for w, n in FACES.items()}

ICONS = {
    "globe": ["...#####...", "..#..#..#..", ".#...#...#.", "###########", "#....#....#", "#....#....#",
              "#....#....#", "###########", ".#...#...#.", "..#..#..#..", "...#####..."],
    "window": ["###########", "#.#.#.....#", "###########", "#.........#", "#.###.###.#", "#.###.###.#",
               "#.........#", "#.###.###.#", "#.###.###.#", "#.........#", "###########"],
    "lock": ["...#####...", "..#.....#..", "..#.....#..", "..#.....#..", "###########", "#.........#",
             "#....#....#", "#...###...#", "#....#....#", "#.........#", "###########"],
    "unlock": ["......#####...", ".....#.....#..", ".....#.....#..", ".....#........", "###########...",
               "#.........#...", "#....#....#...", "#...###...#...", "#....#....#...", "#.........#...",
               "###########..."],
    "clip": ["...#####...", "####...####", "#..#####..#", "#.........#", "#.#######.#", "#.........#",
             "#.#######.#", "#.........#", "#.#####...#", "#.........#", "###########"],
    "pad": ["..###...###..", ".###########.", "##.#######.##", "#...#####...#", "##.###.##.###", "#############",
            "####.....####", "###.......###", "##.........##"],
    "screen": ["#########", "#.......#", "#.......#", "#.......#", "#.......#", "#.......#", "#########",
               "....#....", "..#####.."],
}
CURSOR = ["#...", "##..", "###.", "####", "##..", "#..."]


def width(text, size, weight=500):
    font = METRICS[weight]
    cmap, hmtx = font.getBestCmap(), font["hmtx"]
    return sum(hmtx[cmap.get(ord(c), ".notdef")][0] for c in text) * size / font["head"].unitsPerEm


def wrap(text, size, room, weight=500):
    lines = [""]
    for word in text.split():
        trial = f"{lines[-1]} {word}".strip()
        if not lines[-1] or width(trial, size, weight) <= room:
            lines[-1] = trial
        else:
            lines.append(word)
    return lines


def shorten(text, size, room, weight=500):
    if width(text, size, weight) <= room:
        return text
    while text and width(text + "...", size, weight) > room:
        text = text[:-1]
    return text.rstrip(" ,;:.-") + "..."


class Panel:
    """One SVG. Text that is too wide for its room stops an explainer build; live panels shorten it instead."""

    def __init__(self, w, h, title, live=False, frame=True):
        self.w, self.h, self.title, self.live = w, h, title, live
        self.css, self.body, self.used = [], [], set()
        if frame:
            self.add(f'<rect x="1" y="1" width="{w-2}" height="{h-2}" rx="14" fill="{BG}" stroke="{LINE}" stroke-width="2"/>')

    def add(self, markup):
        self.body.append(markup)

    def style(self, css):
        if css not in self.css:
            self.css.append(css)

    def text(self, x, y, s, size, fill=INK, weight=500, room=None, anchor="", extra=""):
        s = str(s)
        room = room or self.w - 80
        if width(s, size, weight) > room:
            if not self.live:
                raise SystemExit(f"{self.title}: '{s}' is {width(s, size, weight):.0f}px wide, room is {room}px")
            s = shorten(s, size, room, weight)
        self.used.update(s)
        at = f' text-anchor="{anchor}"' if anchor else ""
        self.add(f'<text x="{x:g}" y="{y:g}" fill="{fill}" font-size="{size}" font-weight="{weight}"{at}{extra and " " + extra}>{escape(s)}</text>')

    def rect(self, x, y, w, h, fill=BOX, rx=10, stroke="", extra=""):
        line = f' stroke="{stroke}" stroke-width="2"' if stroke else ""
        self.add(f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" rx="{rx}" fill="{fill}"{line}{extra and " " + extra}/>')

    def pixels(self, rows, x, y, cell, color, flow=False):
        if flow:
            self.style(".i rect{animation:flow 2.4s linear infinite}@keyframes flow{0%,45%,100%{opacity:.35}15%{opacity:1}}")
        dots = "".join(
            f'<rect x="{x+c*cell:g}" y="{y+r*cell:g}" width="{cell*.86:.4g}" height="{cell*.86:.4g}" rx="{min(1.5, cell*.15):.3g}"'
            + (f' style="animation-delay:{c*.12:.2f}s"' if flow else "") + "/>"
            for r, row in enumerate(rows) for c, ch in enumerate(row) if ch == "#")
        self.add(f'<g fill="{color}"{" class=" + chr(34) + "i" + chr(34) if flow else ""}>{dots}</g>')

    def heading(self, title, sub, color, size=36):
        self.text(40, 66, title, size, weight=800)
        self.text(40, 106, sub, 22, MID)
        self.add(f'<rect x="40" y="0" width="120" height="6" fill="{color}"/>')

    def wire(self, path, color, moving=True):
        """A line with dashes running along it."""
        self.style(".w{animation:w 1s linear infinite}@keyframes w{to{stroke-dashoffset:-24}}")
        self.add(f'<path d="{path}" fill="none" stroke="{LINE}" stroke-width="4"/>')
        self.add(f'<path{" class=" + chr(34) + "w" + chr(34) if moving else ""} d="{path}" fill="none" stroke="{color}" '
                 'stroke-width="4" stroke-dasharray="10 14" stroke-linecap="round"/>')

    def key(self, x, y, w, label, color=INK, h=44, size=20):
        """A keycap. Returns the x where the next one goes."""
        self.rect(x, y, w, h, BOX, 8, LINE)
        self.text(x + w / 2, y + h / 2 + size * .36, label, size, color, room=w - 10, anchor="middle")
        return x + w + 10

    def fonts(self):
        css = ""
        for weight, name in FACES.items():
            font = TTFont(FONTS / f"IsothermSans-{name}.ttf", recalcTimestamp=False)
            opts = subset.Options()
            opts.layout_features = ["kern", "liga"]
            cut = subset.Subsetter(opts)
            cut.populate(text="".join(sorted(self.used)))
            cut.subset(font)
            font.flavor = "woff2"
            buf = io.BytesIO()
            font.save(buf)
            data = base64.b64encode(buf.getvalue()).decode()
            css += (f"@font-face{{font-family:Iso;font-weight:{weight};src:url(data:font/woff2;base64,{data}) "
                    "format('woff2');font-display:swap}")
        return css + "text{font-family:Iso,system-ui,sans-serif}"

    def save(self, path):
        path = Path(path)
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(
            f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {self.w} {self.h}" width="{self.w}" height="{self.h}" role="img">'
            f'<title>{escape(self.title)}</title><style>{self.fonts()}{"".join(self.css)}{STILL}</style>{"".join(self.body)}</svg>\n',
            encoding="utf-8", newline="\n")
