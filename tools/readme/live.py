#!/usr/bin/env python3
"""Draws the README's live panels: hero, numbers, releases and issues.

.github/workflows/readme-live.yml runs this every hour, and on every release and push. Nothing on these panels is typed
in here; to change what they say, change the source:

  hero       title: the repository's name. Tagline: its description on GitHub. Orange line: releases, downloads, commits
  numbers    GitHub Releases (drafts included, they are archived releases), git history, the tests in the source,
             re_notes/known_issues.md
  releases   GitHub Releases, with each headline from its PATCHNOTES.md heading
  issues     the table at the top of re_notes/known_issues.md

If a source is missing or looks wrong the script stops, nothing is published, and the last good panels stay up.

Usage: GITHUB_TOKEN=... python3 tools/readme/live.py --repo k8se10/BorderlessComputing --out live
Needs the full commit history (git fetch --unshallow) and: pip install fonttools brotli
"""
import argparse
import collections
import datetime as dt
import json
import os
import re
import subprocess
import urllib.request
from pathlib import Path
from zoneinfo import ZoneInfo

from kit import AMBER, BG, BLUE, BOX, CURSOR, GREEN, ICONS, INK, LINE, MID, ORANGE, PINK, PURPLE, RED, SOFT, Panel, width, wrap

ROOT = Path(__file__).resolve().parents[2]
LONDON = ZoneInfo("Europe/London")
MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "June", "July", "Aug", "Sept", "Oct", "Nov", "Dec"]
STATUS_COLOR = {"Open": RED, "Investigating": PINK, "Partially Resolved": AMBER, "Deferred": MID, "Roadmap Idea": BLUE}
STATUS_ORDER = list(STATUS_COLOR)


# ------------------------------------------------------------------------------------------------ live data
def api(path):
    req = urllib.request.Request(f"https://api.github.com/{path}", headers={
        "Accept": "application/vnd.github+json", "User-Agent": "readme-live"})
    token = os.environ.get("GITHUB_TOKEN")
    if token:
        req.add_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.load(resp)


def releases(repo):
    out, page = [], 1
    while True:
        batch = api(f"repos/{repo}/releases?per_page=100&page={page}")
        out += batch
        if len(batch) < 100:
            break
        page += 1
    if not out:
        raise SystemExit("GitHub returned no releases, keeping the last panels")
    for r in out:
        r["day"] = day(r["published_at"] or r["created_at"])
        r["got"] = sum(a["download_count"] for a in r["assets"])
        r["archived"] = r["draft"] or "[archived]" in (r["name"] or "").lower()
    return sorted(out, key=lambda r: r["published_at"] or r["created_at"], reverse=True)


def day(stamp):
    return dt.datetime.fromisoformat(stamp.replace("Z", "+00:00")).astimezone(LONDON).date()


def commit_days():
    log = subprocess.run(["git", "log", "--format=%aI%x09%an"], cwd=ROOT, check=True, capture_output=True,
                         text=True, encoding="utf-8").stdout
    days = collections.Counter(day(line.split("\t", 1)[0]) for line in log.splitlines() if "[bot]" not in line)
    if not days:
        raise SystemExit("no commits found, keeping the last panels")
    return days


def test_count():
    """Test methods in the C# projects and test cases in the relay."""
    n = 0
    for path in (ROOT / "src").glob("*.Tests/**/*.cs"):
        if not {"bin", "obj"} & set(path.parts):
            n += len(re.findall(r"^\s*\[(?:Fact|Theory|TestMethod|DataTestMethod)\b", path.read_text(encoding="utf-8-sig"), re.M))
    for path in (ROOT / "relay" / "test").glob("*.test.ts"):
        n += len(re.findall(r"^\s*(?:it|test)\(", path.read_text(encoding="utf-8"), re.M))
    if not n:
        raise SystemExit("no tests found, keeping the last panels")
    return n


def issues():
    text = (ROOT / "re_notes" / "known_issues.md").read_text(encoding="utf-8")
    rows = re.findall(r"^\|\s*#(\d+)\s*\|\s*(.+?)\s*\|\s*([^|]+?)\s*\|\s*$", text, re.M)
    if not rows:
        raise SystemExit("the table in known_issues.md was not found, keeping the last panels")
    return [(int(n), title.replace("`", ""), status) for n, title, status in rows]


def headlines():
    """{'v0.5.5': 'Sign in from your other PCs, ...'} from the headings in PATCHNOTES.md."""
    text = (ROOT / "PATCHNOTES.md").read_text(encoding="utf-8")
    return {m[1]: m[2].strip() for m in re.finditer(r"^## (v[\d.]+)\b[^\n]*?\)\s*[—-]\s*([^\n]+)$", text, re.M)}


# ------------------------------------------------------------------------------------------------ words
def nice(d):
    return f"{d.day} {MONTHS[d.month - 1]}"


def plural(n, word):
    return f"{n:,} {word}" + ("" if n == 1 else "s")


def ago(d, today):
    n = (today - d).days
    return "today" if n <= 0 else "yesterday" if n == 1 else f"{n:,} days ago"


def version(tag):
    """v0.5.5-beta -> v0.5.5 Beta"""
    number, _, stage = tag.partition("-")
    return f"{number} {stage.replace('-', ' ').title()}".strip()


def clauses(text, size, room):
    """Drops whole phrases from the end of a comma list until it fits."""
    while width(text, size) > room and ", " in text:
        text = text.rpartition(", ")[0]
    return text


def spaced(name):
    """BorderlessComputing -> Borderless Computing"""
    return re.sub(r"(?<=[a-z])(?=[A-Z])", " ", name)


# ------------------------------------------------------------------------------------------------ panels
def hero(info, rels, days, today):
    name = spaced(info["name"])
    current = next((r for r in rels if not r["archived"]), rels[0])
    last = max(days)
    p = Panel(1200, 400, name, live=True)
    p.add(f'<rect x="40" y="0" width="120" height="6" fill="{ORANGE}"/>')
    p.text(40, 92, name, 62, weight=800, room=790)
    first, _, rest = info["description"].strip().partition(". ")
    y = 146
    for line in wrap(first.rstrip(".") + ".", 27, 740)[:2]:
        p.text(40, y, line, 27, INK, room=780)
        y += 36
    if rest:
        p.text(40, y + 6, rest, 23, MID, room=780)

    lines = [f"{version(current['tag_name'])}, released {ago(current['day'], today)}",
             f"{plural(sum(r['got'] for r in rels), 'download')} across {plural(len(rels), 'release')}",
             f"{plural(sum(days.values()), 'commit')}, the latest {ago(last, today)}"]
    p.style(".r{opacity:0;animation:r 9s infinite}.r0{opacity:1}@keyframes r{0%{opacity:0;transform:translateY(10px)}"
            "3%,30%{opacity:1;transform:none}33%,100%{opacity:0;transform:translateY(-10px)}}")
    for i, line in enumerate(lines):
        p.text(40, 284, line, 23, ORANGE, room=780, extra=f'class="r r{i}" style="animation-delay:{i*3}s"')

    # The name is typed across two PCs: the pointer sits on the one whose keys are lighting up.
    letters = name.upper()[:20]
    split = letters.find(" ") if " " in letters else len(letters) // 2
    pitch = 1120 / len(letters)
    p.style(".t{animation:9s infinite}")
    for i, ch in enumerate(letters):
        if ch == " ":
            continue
        x, w = 40 + i * pitch, pitch - 8
        color = ORANGE if i < split else PURPLE
        at = (0.3 + i * .2 if i < split else 1.3 + i * .2) / 9 * 100
        p.style(f"@keyframes t{i}{{0%,{at:.1f}%{{opacity:0}}{at+1:.1f}%,92%{{opacity:1}}96%,100%{{opacity:0}}}}")
        p.rect(x, 322, w, 46, BOX, 8, LINE)
        p.text(x + w / 2, 353, ch, 22, MID, 800, room=w, anchor="middle")
        p.add(f'<g class="t" style="animation-name:t{i}">')
        p.rect(x, 322, w, 46, color, 8)
        p.text(x + w / 2, 353, ch, 22, BG, 800, room=w, anchor="middle")
        p.add("</g>")

    cell, top = 14, 84
    p.pixels(ICONS["screen"], 866, top, cell, ORANGE)
    p.pixels(ICONS["screen"], 1034, top, cell, PURPLE)
    p.style(".cur{animation:hop 9s cubic-bezier(.6,0,.3,1) infinite}@keyframes hop{0%,25%{transform:none}"
            "36%,88%{transform:translateX(168px)}98%,100%{transform:none}}")
    p.add('<g class="cur">')
    p.pixels(CURSOR, 866 + 3 * cell, top + 1.4 * cell, cell * .7, INK)
    p.add("</g>")
    return p


def numbers(rels, days, tests, bugs, today):
    first = min(r["day"] for r in rels)
    fixed = sum(1 for *_, s in bugs if s == "Resolved")
    age = (today - first).days
    tiles = [(sum(r["got"] for r in rels), "downloads", RED), (len(rels), "releases", AMBER),
             (sum(days.values()), "commits", GREEN), (tests, "automated tests", BLUE),
             (fixed, "known issues fixed", PURPLE), (age, "days since the first beta", PINK)]
    p = Panel(1200, 412, "Borderless Computing in numbers", live=True, frame=False)
    p.style(".o{animation:o 10s cubic-bezier(.2,.9,.2,1) infinite both}@keyframes o{0%{transform:translateY(84px)}"
            "7%,95%{transform:none}100%{transform:translateY(-84px)}}")
    for i, (value, label, color) in enumerate(tiles):
        x, y = 8 + i % 3 * 400, 8 + i // 3 * 206
        if value == 1:
            label = {"downloads": "download", "releases": "release", "commits": "commit"}.get(label, label).replace("days", "day")
        p.rect(x, y, 384, 190, color)
        p.add(f'<clipPath id="t{i}"><rect x="{x}" y="{y+34}" width="384" height="76"/></clipPath><g clip-path="url(#t{i})">'
              f'<g class="o" style="animation-delay:{i*.18:.2f}s">')
        p.text(x + 28, y + 98, f"{value:,}", 66, BG, 800, room=330)
        p.add("</g></g>")
        p.text(x + 28, y + 154, label, 23, BG, room=330)
    return p


def release_list(rels, words):
    shown = rels[:6]
    row = 62
    p = Panel(1200, 134 + len(shown) * row + 18, "Releases", live=True)
    p.heading("Every release, newest first", f"{plural(len(rels), 'release')} since {nice(rels[-1]['day'])} {rels[-1]['day'].year}. "
              "The bars compare downloads.", ORANGE)
    most = max(r["got"] for r in rels) or 1
    current = next((r for r in rels if not r["archived"]), None)
    p.style(".g{transform-box:fill-box;transform-origin:left;animation:g 9s cubic-bezier(.2,.9,.2,1) infinite both}"
            "@keyframes g{0%{transform:scaleX(0)}14%,95%{transform:none}100%{transform:scaleX(0)}}")
    for i, r in enumerate(shown):
        y = 134 + i * row
        latest = r is current
        color = ORANGE if latest else MID if r["archived"] else PURPLE
        number = r["tag_name"].partition("-")[0]
        p.rect(40, y, 1120, row - 10, "#33210c" if latest else BOX, 10, ORANGE if latest else "")
        p.text(60, y + 34, number, 23, color, 800, room=100)
        p.text(160, y + 33, nice(r["day"]), 18, MID, room=84)
        note = "Archived. " if r["archived"] else ""
        line = clauses(note + words.get(number, r["name"] or r["tag_name"]), 19, 620)
        p.text(252, y + 33, line, 19, INK if latest else SOFT, room=620)
        p.rect(900, y + 21, 130, 10, LINE, 5)
        if r["got"]:
            p.rect(900, y + 21, max(10, 130 * r["got"] / most), 10, color, 5, extra=f'class="g" style="animation-delay:{i*.12:.2f}s"')
        p.text(1144, y + 33, plural(r["got"], "download"), 17, color, anchor="end", room=106)
    return p


def issue_list(bugs):
    left = [b for b in bugs if b[2] != "Resolved"]
    left.sort(key=lambda b: (STATUS_ORDER.index(b[2]) if b[2] in STATUS_ORDER else len(STATUS_ORDER), b[0]))
    fixed = len(bugs) - len(left)
    row = 50
    p = Panel(1200, 184 + max(1, len(left)) * row + 10, "Known issues", live=True)
    p.heading("What's fixed, and what isn't yet", f"{fixed} of {len(bugs)} known issues are resolved. The rest are below, ideas included.", PURPLE)
    p.style(".g{transform-box:fill-box;transform-origin:left;animation:g 9s cubic-bezier(.2,.9,.2,1) infinite both}"
            "@keyframes g{0%{transform:scaleX(0)}14%,95%{transform:none}100%{transform:scaleX(0)}}")
    p.rect(40, 132, 1120, 14, LINE, 7)
    if fixed:
        p.rect(40, 132, 1120 * fixed / len(bugs), 14, GREEN, 7, extra='class="g"')
    if not left:
        p.text(40, 200, "Nothing is open right now.", 21, GREEN)
    for i, (n, title, status) in enumerate(left):
        y = 170 + i * row
        color = STATUS_COLOR.get(status, MID)
        p.rect(40, y, 1120, row - 8, BOX, 8)
        p.rect(40, y, 6, row - 8, color, 3)
        p.text(64, y + 28, f"#{n}", 18, color, 800, room=60)
        p.text(124, y + 28, title, 19, SOFT, room=780)
        p.text(1140, y + 28, status, 18, color, anchor="end", room=210)
    return p


def main():
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--repo", required=True)
    args.add_argument("--out", required=True, type=Path)
    args = args.parse_args()

    info = api(f"repos/{args.repo}")
    if not (info.get("description") or "").strip():
        raise SystemExit("the repository has no description, keeping the last panels")
    rels, days, tests, bugs, words = releases(args.repo), commit_days(), test_count(), issues(), headlines()
    today = dt.datetime.now(LONDON).date()
    panels = {"hero": hero(info, rels, days, today), "numbers": numbers(rels, days, tests, bugs, today),
              "releases": release_list(rels, words), "issues": issue_list(bugs)}
    for name, panel in panels.items():
        panel.save(args.out / f"{name}.svg")
    print(f"{len(rels)} releases, {sum(r['got'] for r in rels)} downloads, {sum(days.values())} commits, {tests} tests, "
          f"{len(bugs)} known issues: {len(panels)} panels in {args.out}")


if __name__ == "__main__":
    main()
