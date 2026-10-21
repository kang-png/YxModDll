"""Rebuild the embedded offline emoji atlas from pinned upstream releases.

Requires Pillow and requests. Downloads stay in memory; only deliverable resources
are written. Run from any directory. Missing runtime packs use the Mod's cache/download system.
"""
import hashlib
import io
import json
from pathlib import Path
import re
import zipfile

from PIL import Image
import requests

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "YxModDll/Mod/Emoji/UnicodeAssets"
TWEMOJI = "https://codeload.github.com/jdecked/twemoji/zip/refs/tags/v17.0.3"
BASE = "https://www.unicode.org/Public/17.0.0/"
SOURCES = {
    "emoji-test.txt": BASE + "emoji/emoji-test.txt",
    "emoji-data.txt": BASE + "ucd/emoji/emoji-data.txt",
    "emoji-variation-sequences.txt": BASE + "ucd/emoji/emoji-variation-sequences.txt",
    "GraphemeBreakProperty.txt": BASE + "ucd/auxiliary/GraphemeBreakProperty.txt",
    "DerivedCoreProperties.txt": BASE + "ucd/DerivedCoreProperties.txt",
    "unicode-license.txt": "https://www.unicode.org/license.txt",
}


def main():
    session = requests.Session()
    sources = {}

    def fetch(url):
        response = session.get(url, timeout=120)
        response.raise_for_status()
        sources[url] = hashlib.sha256(response.content).hexdigest()
        return response.content

    archive = zipfile.ZipFile(io.BytesIO(fetch(TWEMOJI)))
    files = {name.split("/", 1)[1]: name for name in archive.namelist() if "/" in name}
    data = {name: fetch(url).decode("utf-8") for name, url in SOURCES.items()}
    rows = []
    canonical = {}
    for line in data["emoji-test.txt"].splitlines():
        match = re.match(r"^([0-9A-F ]+);\s*(fully-qualified|minimally-qualified|unqualified|component)\s*#", line)
        if not match:
            continue
        seq = "-".join(f"{int(code, 16):x}" for code in match[1].split())
        normalized = seq.replace("-fe0f", "")
        if match[2] in ("fully-qualified", "component"):
            asset = seq if "-200d-" in seq else normalized
            if f"assets/72x72/{asset}.png" not in files:
                asset = normalized
            if f"assets/72x72/{asset}.png" not in files:
                raise ValueError(f"Missing RGI asset: {seq} -> {asset}")
            canonical[normalized] = asset
        rows.append((seq, normalized))

    assets = sorted(set(canonical.values()))
    side, cell, columns = 2048, 76, 26
    per_page = columns * columns
    pages = []
    positions = {}
    for index, asset in enumerate(assets):
        page, slot = divmod(index, per_page)
        if page == len(pages):
            pages.append(Image.new("RGBA", (side, side)))
        x, y = (slot % columns) * cell + 2, (slot // columns) * cell + 2
        image = Image.open(io.BytesIO(archive.read(files[f"assets/72x72/{asset}.png"]))).convert("RGBA")
        pages[page].paste(image, (x, y))
        positions[asset] = (page, x, y)

    OUT.mkdir(parents=True, exist_ok=True)
    for page, image in enumerate(pages):
        image.save(OUT / f"atlas-{page}.png", optimize=True)
    mapping = []
    for seq, normalized in rows:
        page, x, y = positions[canonical[normalized]]
        mapping.append(f"{seq}\t{page}\t{x}\t{y}")
    (OUT / "sequences.tsv").write_text("\n".join(mapping) + "\n", encoding="utf-8")

    properties = []
    for filename in ("GraphemeBreakProperty.txt", "emoji-data.txt", "DerivedCoreProperties.txt"):
        for line in data[filename].splitlines():
            fields = line.split("#", 1)[0].strip().split(";")
            if len(fields) < 2:
                continue
            code_range, prop = fields[0].strip(), fields[1].strip()
            if filename == "emoji-data.txt" and prop not in ("Emoji_Presentation", "Extended_Pictographic"):
                continue
            if filename == "DerivedCoreProperties.txt":
                if prop != "InCB" or len(fields) < 3:
                    continue
                prop = "InCB_" + fields[2].strip()
            limits = code_range.split("..")
            properties.append(f"{prop}\t{limits[0]}\t{limits[-1]}")
    variation_url = SOURCES["emoji-variation-sequences.txt"]
    for line in data["emoji-variation-sequences.txt"].splitlines():
        match = re.match(r"^([0-9A-F]+) FE0F\s*;\s*emoji style;", line)
        if match:
            properties.append(f"Emoji_Variation\t{match[1]}\t{match[1]}")
    (OUT / "properties.tsv").write_text("\n".join(properties) + "\n", encoding="utf-8")
    # Parser-only metadata stays outside the PNG pack's source manifest, so
    # correcting recognition doesn't invalidate an unchanged 8 MB image cache.
    (OUT / "variation-sources.json").write_text(json.dumps(dict(unicode="17.0", source=variation_url,
        sha256=sources.pop(variation_url)), indent=2) + "\n", encoding="utf-8")
    (ROOT / "tests/data/emoji-variation-sequences-17.0.txt").write_text(data["emoji-variation-sequences.txt"], encoding="utf-8")
    (OUT / "emoji-test.txt").write_text(data["emoji-test.txt"], encoding="utf-8")
    (OUT / "LICENSE-UNICODE.txt").write_text(data["unicode-license.txt"], encoding="utf-8")
    (OUT / "LICENSE-GRAPHICS.txt").write_bytes(archive.read(files["LICENSE-GRAPHICS"]))
    (OUT / "NOTICE.txt").write_text(
        "Twemoji 17.0.3 graphics: Copyright Twitter, Inc. and other contributors.\n"
        "https://github.com/jdecked/twemoji/tree/v17.0.3\n"
        "Graphics licensed under CC BY 4.0; see LICENSE-GRAPHICS.txt.\n"
        "Changes: original 72x72 PNGs arranged into padded atlas pages.\n"
        "Unicode Emoji 17.0 and grapheme properties: Unicode, Inc.; see LICENSE-UNICODE.txt.\n",
        encoding="utf-8",
    )
    manifest = dict(twemoji="17.0.3", unicode="17.0", sequences=len(rows),
                    images=len(assets), pages=len(pages), page_size=side,
                    glyph_size=72, source_sha256=sources)
    (OUT / "sources.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: v for k, v in manifest.items() if k != "source_sha256"}))


if __name__ == "__main__":
    main()
