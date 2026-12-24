"""Builds the README's explainer panels (assets/readme/*.svg): how the app works, in pictures.
Run: python tools/readme/build_cards.py   (needs fonttools and brotli)

Nothing here may hold a version, a date, a count or a status. Those are live data and belong in live.py, which a
workflow redraws. Font: Isotherm Sans (SIL OFL, see tools/readme/fonts/OFL.txt).
"""
from pathlib import Path

from kit import BG, BOX, CURSOR, DIM, GREEN, ICONS, INK, LINE, MID, ORANGE, PURPLE, SOFT, Panel

OUT = Path(__file__).resolve().parents[2] / "assets" / "readme"


def tile(file, name, lines, foot, icon, color):
    p = Panel(590, 250, name)
    rows = ICONS[icon]
    p.text(30, 66, name, 36, weight=800, room=410)
    for i, line in enumerate(lines):
        p.text(30, 108 + i * 30, line, 22, MID, room=410)
    p.text(30, 224, foot, 19, color, room=530)
    p.pixels(rows, 560 - len(rows[0]) * 10, 30, 10, color, flow=True)
    p.add(f'<rect x="30" y="0" width="70" height="6" fill="{color}"/>')
    p.save(OUT / file)


def setup():
    p = Panel(1200, 316, "Up and running in three steps")
    p.heading("Up and running in three steps", "The same setup file on each PC. No account to make.", ORANGE)
    p.style(".s{opacity:0;animation:s 7.5s infinite both}@keyframes s{0%{opacity:0}5%,28%{opacity:1}36%,100%{opacity:0}}")
    steps = [("Install", ["Run the setup on each PC.", "Everything it needs is inside."], "One file"),
             ("Pair", ["Type one PC's code into", "the other. That's the pairing."], "Any network"),
             ("Arrange", ["Drag the screens to match", "your desk, then cross over."], "Like Display settings")]
    for i, (name, lines, foot) in enumerate(steps):
        x = 40 + i * 384
        p.rect(x, 138, 352, 148)
        p.rect(x, 138, 352, 148, ORANGE, extra=f'class="s" style="animation-delay:{i*2.5}s" fill-opacity=".15" stroke="{ORANGE}" stroke-width="3"')
        p.text(x + 20, 178, i + 1, 26, ORANGE, 800)
        p.text(x + 48, 178, name, 26, weight=800, room=280)
        for j, line in enumerate(lines):
            p.text(x + 20, 210 + j * 25, line, 19, SOFT, room=316)
        p.text(x + 20, 270, foot, 17, ORANGE, room=316)
        if i < 2:
            p.wire(f"M{x+354} 212L{x+382} 212", ORANGE)
    p.save(OUT / "setup.svg")


def route():
    p = Panel(1200, 436, "The relay makes the introduction, then leaves")
    p.heading("The relay makes the introduction, then leaves", "Two PCs with the same code, anywhere. Your input never goes through a server.", ORANGE)
    p.style(".go{animation:go 2.6s cubic-bezier(.5,0,.5,1) infinite}@keyframes go{0%{transform:none}100%{transform:translateX(720px)}}")

    def box(x, y, name, sub, stroke=LINE):
        p.rect(x, y, 196, 78, BOX, 10, stroke)
        p.text(x + 98, y + 34, name, 21, anchor="middle", room=180)
        p.text(x + 98, y + 60, sub, 16, MID, anchor="middle", room=180)

    p.text(40, 160, "First: finding each other", 20, PURPLE, 800)
    p.wire("M236 214L500 214", PURPLE)
    p.wire("M964 214L700 214", PURPLE)
    box(40, 175, "Your PC", "Home")
    box(502, 175, "Relay", "Swaps addresses")
    box(964, 175, "Your other PC", "Anywhere")
    p.text(40, 302, "Then: everything else", 20, ORANGE, 800)
    p.wire("M236 356L964 356", ORANGE)
    p.add(f'<rect class="go" x="230" y="348" width="16" height="16" rx="3" fill="{INK}"/>')
    box(40, 317, "Your PC", "Home")
    box(964, 317, "Your other PC", "Anywhere")
    p.text(600, 338, "Mouse, keys, controller, clipboard and files", 19, SOFT, anchor="middle", room=700)
    p.text(600, 388, "Straight from PC to PC, encrypted with your pairing code", 17, ORANGE, anchor="middle", room=700)
    p.save(OUT / "route.svg")


def arrange():
    p = Panel(1200, 440, "Your screens, the way they really sit")
    p.heading("Your screens, the way they really sit", "Drag them until they match your desk. The pointer crosses exactly where they touch.", PURPLE)
    # name, x, y, w, h, colour. They touch, like the real editor makes them.
    a = (330, 232, 300, 170)
    b = (630, 268, 230, 134)
    c = (390, 140, 180, 92)
    cycle = 9
    p.style(f".sa,.sb,.sc{{animation:{cycle}s infinite both;fill-opacity:.12}}.sa{{animation-name:sa}}.sb{{animation-name:sb}}.sc{{animation-name:sc}}"
            "@keyframes sa{0%,26%,56%,66%,94%,100%{fill-opacity:.4}31%,52%,70%,90%{fill-opacity:.12}}"
            "@keyframes sb{0%,26%,56%,100%{fill-opacity:.12}31%,52%{fill-opacity:.4}}"
            "@keyframes sc{0%,66%,94%,100%{fill-opacity:.12}70%,90%{fill-opacity:.4}}")
    p.style(f".mv{{animation:mv {cycle}s cubic-bezier(.5,0,.4,1) infinite}}@keyframes mv{{0%,14%{{transform:none}}36%,46%{{transform:translate(262px,24px)}}"
            "60%{transform:translate(8px,-6px)}78%,84%{transform:translate(6px,-114px)}100%{transform:none}}")
    for cls, (x, y, w, h), color, name, n in (("sa", a, ORANGE, "DESKTOP", "1"), ("sb", b, PURPLE, "LAPTOP", "2"), ("sc", c, GREEN, "STREAM PC", "3")):
        p.rect(x + 2, y + 2, w - 4, h - 4, color, 8, color, f'class="{cls}"')
        p.text(x + 16, y + 28, name, 16, INK, 800, room=w - 50)
        p.text(x + w - 18, y + 28, n, 16, MID, anchor="end", room=20)
    p.add('<g class="mv">')
    p.pixels(CURSOR, 470, 300, 7, INK)
    p.add("</g>")
    notes = [("Any side", "Beside, above or below"), ("Any size", "Every monitor to scale"), ("Always safe", "Windows isn't changed")]
    for i, (head, sub) in enumerate(notes):
        p.text(900, 186 + i * 82, head, 22, PURPLE, 800, room=260)
        p.text(900, 214 + i * 82, sub, 19, SOFT, room=270)
    p.text(40, 186, "Real monitors", 22, PURPLE, 800, room=270)
    p.text(40, 214, "Each PC shows its own", 19, SOFT, room=270)
    p.text(40, 268, "Shared", 22, PURPLE, 800, room=270)
    p.text(40, 296, "Arrange once, every", 19, SOFT, room=270)
    p.text(40, 320, "PC follows", 19, SOFT, room=270)
    p.save(OUT / "arrange.svg")


def controllers():
    p = Panel(1200, 420, "One controller, every PC")
    p.heading("One controller, every PC", "It's plugged into one PC and plays on whichever PC you're on. Games never see it unplug.", ORANGE)
    p.style(".on{opacity:0;animation:on 7.5s infinite both}.n0{opacity:1}@keyframes on{0%{opacity:0}4%,30%{opacity:1}35%,100%{opacity:0}}")
    p.rect(40, 150, 250, 230, BOX, 10, LINE)
    p.pixels(ICONS["pad"], 87, 182, 12, INK)
    p.text(165, 330, "Your controller", 21, anchor="middle", room=230)
    p.text(165, 356, "Rumble comes back to it", 16, MID, anchor="middle", room=234)
    names = ["Gaming PC", "Living room PC", "Laptop"]
    for i, name in enumerate(names):
        y = 150 + i * 80
        mid = y + 35
        path = f"M290 265L430 265L430 {mid}L560 {mid}" if mid != 265 else "M290 265L560 265"
        p.add(f'<path d="{path}" fill="none" stroke="{LINE}" stroke-width="4"/>')
        p.rect(560, y, 600, 70, BOX, 10, LINE)
    for i, name in enumerate(names):
        y = 150 + i * 80
        mid = y + 35
        path = f"M290 265L430 265L430 {mid}L560 {mid}" if mid != 265 else "M290 265L560 265"
        p.pixels(ICONS["pad"], 584, y + 17, 4, DIM)
        p.text(660, mid + 7, name, 21, room=230)
        p.text(1136, mid + 6, "Plugged in, resting", 18, MID, anchor="end", room=220)
        p.add(f'<g class="on n{i}" style="animation-delay:{i*2.5}s">')
        p.style(".w{animation:w 1s linear infinite}@keyframes w{to{stroke-dashoffset:-24}}")
        p.add(f'<path class="w" d="{path}" fill="none" stroke="{ORANGE}" stroke-width="4" stroke-dasharray="10 14" stroke-linecap="round"/>')
        p.rect(560, y, 600, 70, "#33210c", 10, ORANGE)
        p.pixels(ICONS["pad"], 584, y + 17, 4, ORANGE)
        p.text(660, mid + 7, name, 21, room=230)
        p.text(1136, mid + 6, "You're here: playing", 18, ORANGE, anchor="end", room=220)
        p.add("</g>")
    p.save(OUT / "controllers.svg")


def unlock():
    p = Panel(1200, 330, "Past the screens other apps can't touch")
    p.heading("Past the screens other apps can't touch", "Windows guards these from ordinary apps. A small service carries only your mouse and keys.", PURPLE)
    p.style(".s{opacity:0;animation:s 10s infinite both}@keyframes s{0%{opacity:0}4%,22%{opacity:1}28%,100%{opacity:0}}")
    for i, (name, lines) in enumerate([("Sign-in screen", ["After a boot, a restart", "or signing out"]),
                                       ("Lock screen", ["Unlock it from the", "keyboard you're using"]),
                                       ("UAC prompts", ["Say yes or no without", "walking over"]),
                                       ("Admin windows", ["Task Manager, installers,", "driver questions"])]):
        x = 40 + i * 286
        p.rect(x, 142, 262, 152)
        p.rect(x, 142, 262, 152, PURPLE, extra=f'class="s" style="animation-delay:{i*2.5}s" fill-opacity=".15" stroke="{PURPLE}" stroke-width="3"')
        p.text(x + 20, 190, name, 22, weight=800, room=180)
        for j, line in enumerate(lines):
            p.text(x + 20, 228 + j * 27, line, 18, SOFT, room=228)
        p.pixels(ICONS["unlock"], x + 206, 170, 3, PURPLE)
    p.save(OUT / "unlock.svg")


def shortcuts():
    rows = [(["Ctrl", "Alt", "F1 - F4"], "Go straight to PC 1, 2, 3 or 4"),
            (["Ctrl", "Alt", "End"], "Ctrl+Alt+Del, on the PC you're controlling"),
            (["Win", "Ctrl", "Alt", "L"], "Press it twice, quickly, to lock every PC"),
            (["Win", "Ctrl", "Alt", "E"], "Edge switching on or off"),
            (["Win", "Ctrl", "Alt", "R"], "Reconnect")]
    p = Panel(1200, 138 + len(rows) * 62 + 12, "Shortcuts")
    p.heading("Your hands stay on the keys", "The shortcuts it starts with.", ORANGE)
    p.style(".k{animation:k 10s infinite both}@keyframes k{0%,18%{opacity:1}22%,100%{opacity:.62}}")
    for i, (keys, what) in enumerate(rows):
        y = 138 + i * 62
        p.add(f'<g class="k" style="animation-delay:{i*2}s">')
        x = 40
        for key in keys:
            last = key == keys[-1]
            x = p.key(x, y, 118 if len(key) > 5 else 76, key, ORANGE if last else INK)
        p.text(440, y + 30, what, 22, SOFT, room=720)
        p.add("</g>")
    p.save(OUT / "shortcuts.svg")


tile("networks.svg", "Any network", ["Direct links between PCs,", "even across the internet."], "Hole punching over QUIC", "globe", ORANGE)
tile("pads.svg", "Controllers too", ["Your controller follows", "you, rumble and all."], "Games never see it unplug", "pad", PURPLE)
tile("private.svg", "Private by design", ["End to end encrypted with", "your own pairing code."], "No telemetry, no accounts", "lock", PURPLE)
tile("familiar.svg", "Everything you know", ["Clipboard, files, edge", "switching and shortcuts."], "All of Mouse Without Borders", "clip", ORANGE)
tile("look.svg", "Brand new look", ["See-through glass, dark or", "light. Screens to scale."], "Built from scratch in WPF", "window", ORANGE)
tile("signin.svg", "No locked doors", ["Sign in, unlock, answer UAC", "and use admin windows."], "No second keyboard needed", "unlock", PURPLE)
setup()
route()
arrange()
controllers()
unlock()
shortcuts()
print("explainer panels written to", OUT)
