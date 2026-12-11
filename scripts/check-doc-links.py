"""Check relative links in Markdown files selected by Git's ignore rules."""

import pathlib
import re
import subprocess
import sys
from urllib.parse import unquote


ROOT = pathlib.Path(__file__).resolve().parents[1]
paths = subprocess.check_output(
    ["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z", "--", "*.md"],
    cwd=ROOT,
).decode().split("\0")
missing = []
links = 0
files = 0
for name in filter(None, paths):
    path = ROOT / name
    files += 1
    for raw in re.findall(r"\[[^\]]+\]\(([^)]+)\)", path.read_text(encoding="utf-8")):
        target = raw.strip("<>").split("#", 1)[0]
        if not target or re.match(r"^[a-z]+://|^mailto:", target):
            continue
        links += 1
        if not (path.parent / unquote(target)).exists():
            missing.append(f"{name}: {raw}")
print(f"markdown_files={files} relative_links={links} missing={len(missing)}")
for item in missing:
    print(item)
sys.exit(1 if missing else 0)
