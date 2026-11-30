#!/usr/bin/env python3
"""Unisce i report di copertura di coverlet (test unitari e di integrazione) e fallisce sotto la soglia di righe.

Uso: check-coverage.py <cartella dei risultati> <soglia in percentuale>

Una riga è coperta se almeno una suite la esegue: i test di integrazione provano i database veri, quelli unitari il resto.
Il codice generato (*.g.cs, obj/) e il Program.cs della CLI, che inoltra i comandi a classi già provate, non contano.
"""
import collections
import glob
import sys
import xml.etree.ElementTree as ET

EXCLUDED_SUFFIXES = (".g.cs", "Zenze.Cli/Program.cs")


def is_counted(path):
    return not path.endswith(EXCLUDED_SUFFIXES) and "/obj/" not in path


def main():
    folder, threshold = sys.argv[1], float(sys.argv[2])
    hits = collections.defaultdict(int)
    reports = glob.glob(f"{folder}/**/coverage.cobertura.xml", recursive=True)
    if not reports:
        sys.exit(f"nessun report di copertura in {folder}")
    for report in reports:
        for cls in ET.parse(report).getroot().iter("class"):
            path = cls.get("filename")
            if not is_counted(path):
                continue
            for line in cls.iter("line"):
                key = (path, int(line.get("number")))
                hits[key] = max(hits[key], int(line.get("hits")))
    total = len(hits)
    covered = sum(1 for value in hits.values() if value > 0)
    percentage = 100 * covered / total
    print(f"copertura delle righe: {covered}/{total} = {percentage:.1f}% (soglia {threshold:.1f}%)")
    if percentage < threshold:
        sys.exit(1)


main()
