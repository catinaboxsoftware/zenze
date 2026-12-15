#!/usr/bin/env python3
"""Verifica la documentazione: i link relativi e le ancore dei README e di docs/ puntano a file e titoli che esistono,
e la versione inglese e quella italiana dicono le stesse cose (stessi file, stessi titoli per livello, stessi blocchi di codice).

Uso: check-docs.py [cartella del repository]
"""
import re
import sys
from pathlib import Path

root = Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
github = "https://github.com/catinaboxsoftware/zenze/blob/main/"
errors: list[str] = []


def slugify(title: str) -> str:
    # le regole delle ancore di GitHub: minuscolo, via la punteggiatura, spazi in trattini
    title = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", title).lower()
    return re.sub(r"[^\w\- ]", "", title).replace(" ", "-")


def parse(path: Path):
    """Restituisce i titoli (livello, testo), le ancore e i blocchi di codice (linguaggio) fuori e dentro i blocchi."""
    headings, anchors, blocks, links = [], set(), [], []
    fence = False
    counts: dict[str, int] = {}
    for number, line in enumerate(path.read_text().split("\n"), 1):
        if line.startswith("```"):
            if not fence:
                blocks.append(line[3:].strip())
            fence = not fence
            continue
        if fence:
            continue
        match = re.match(r"(#{1,6}) (.*)", line)
        if match:
            headings.append((len(match.group(1)), match.group(2)))
            slug = slugify(match.group(2))
            counts[slug] = counts.get(slug, 0) + 1
            anchors.add(slug if counts[slug] == 1 else f"{slug}-{counts[slug] - 1}")
        for link in re.findall(r"\]\(([^)\s]+)\)", line):
            links.append((number, link))
    return headings, anchors, blocks, links


pages = [p for p in [*root.glob("README*.md"), *root.glob("docs/**/*.md")]]
parsed = {p: parse(p) for p in pages}

for page, (_, _, _, links) in parsed.items():
    for number, link in links:
        if link.startswith(github):
            link = link[len(github):]
            target_base = root
        elif link.startswith(("http://", "https://", "mailto:")):
            continue
        else:
            target_base = page.parent
        path, _, anchor = link.partition("#")
        target = (target_base / path).resolve() if path else page
        where = f"{page.relative_to(root)}:{number}"
        if not target.exists():
            errors.append(f"{where}: il file {link} non esiste")
            continue
        if anchor and target.suffix == ".md":
            if target not in parsed:
                parsed[target] = parse(target)
            if anchor not in parsed[target][1]:
                errors.append(f"{where}: l'ancora #{anchor} non esiste in {target.relative_to(root)}")


def compare(english: Path, italian: Path):
    h1, _, b1, _ = parsed[english]
    h2, _, b2, _ = parsed[italian]
    if [level for level, _ in h1] != [level for level, _ in h2]:
        errors.append(f"{english.relative_to(root)} e {italian.relative_to(root)}: i titoli non hanno gli stessi livelli")
    if b1 != b2:
        errors.append(f"{english.relative_to(root)} e {italian.relative_to(root)}: i blocchi di codice non sono gli stessi")


compare(root / "README.md", root / "README.it.md")
english_files = {p.name for p in (root / "docs/en").glob("*.md")}
italian_files = {p.name for p in (root / "docs/it").glob("*.md")}
for name in sorted(english_files ^ italian_files):
    errors.append(f"docs: {name} esiste in una sola lingua")
for name in sorted(english_files & italian_files):
    compare(root / "docs/en" / name, root / "docs/it" / name)

if errors:
    print("\n".join(errors), file=sys.stderr)
    sys.exit(1)
print(f"Documentazione ok: {len(pages)} pagine, link e ancore risolti, inglese e italiano allineati")
