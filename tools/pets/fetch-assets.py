"""Vendor authorized upstream pet sprites; runtime also fills missing upstream assets."""
import concurrent.futures
import hashlib
import json
import pathlib
import requests
import struct

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "YxModDll/Mod/Pets/Assets"
DIRECTORIES = ("_shared", "cupcake", "jellyfish", "bear", "matcha", "capybara", "kuromi", "cat")


def get(url):
    response = requests.get(url, timeout=45)
    response.raise_for_status()
    return response


def download(item):
    relative = item
    raw = get("https://gitee.com/hr-test/emojis/raw/master/pets/" + requests.utils.quote(relative, safe="/")).content
    if not raw.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError(relative + " is not PNG")
    return relative, raw


def main():
    # Pin the complete catalog matching ef55f41; no per-file API rate limit.
    names = {"_shared": ["bond_l_1", "crack_9", "incubator_1", "snack_1", "stage1_8", "stage2_8", "stage3_8"],
        "cupcake": ["baby_10", "mature_12", "mature_茶杯_12", "mature_草莓_12"],
        "jellyfish": ["baby_11", "mature_12", "mature_万圣节_12", "mature_海盗_12", "mature_阳光沙滩_12"],
        "bear": ["baby_8", "mature_10", "mature_红色_10", "mature_黄色_10", "mature_棕色_10"],
        "matcha": ["baby_9", "mature_9", "mature_小蜜蜂_9", "mature_小红帽_9", "mature_魔法师_9"],
        "capybara": ["baby_8", "mature_8", "mature_小骑士团_8", "mature_睡衣_8", "mature_财神爷_8"],
        "kuromi": ["baby_8", "mature_8", "mature_冬日恋歌_8", "mature_小香风_8", "mature_洛丽塔_8", "mature_甜酷哥特_8", "mature_节日庆典_8"],
        "cat": ["baby_8", "mature_8"]}
    items = [directory + "/" + name + ".png" for directory in DIRECTORIES for name in names[directory]]
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
        files = sorted(pool.map(download, items))
    OUT.mkdir(parents=True, exist_ok=True)
    manifest = []
    with (OUT / "pets.pack").open("wb") as archive:
        archive.write(struct.pack("<IH", 0x59585041, len(files)))
        for name, data in files:
            encoded = name.encode("utf-8")
            archive.write(struct.pack("<HI", len(encoded), len(data)) + encoded + data)
            manifest.append({"path": name, "size": len(data), "sha256": hashlib.sha256(data).hexdigest()})
    (OUT / "manifest.json").write_text(json.dumps({"source": "hr-test/emojis/pets", "files": manifest}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Vendored {len(files)} PNGs; archive={(OUT / 'pets.pack').stat().st_size} bytes")


if __name__ == "__main__":
    main()
