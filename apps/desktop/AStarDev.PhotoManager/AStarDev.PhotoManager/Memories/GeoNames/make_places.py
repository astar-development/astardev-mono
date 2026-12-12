"""Reduces GeoNames' cities5000.txt and countryInfo.txt to the two files the photo manager embeds.

Usage: python3 make_places.py cities5000.txt countryInfo.txt cities.tsv.gz countries.tsv

cities.tsv.gz: one town per line (name, ISO country code, latitude and longitude to 3 decimals, population), tab separated, sorted and gzipped; sections of a town (such as Paris 16 Passy) and historical, abandoned or destroyed places are left out.
countries.tsv: ISO country code and English country name, tab separated.
"""
import gzip
import sys

SKIPPED = {'PPLX', 'PPLH', 'PPLQ', 'PPLW', 'PPLCH'}

src, countries_src, out_cities, out_countries = sys.argv[1:5]
rows = []
with open(src, encoding='utf-8') as f:
    for line in f:
        c = line.rstrip('\n').split('\t')
        if c[7] in SKIPPED:
            continue
        rows.append(f"{c[1]}\t{c[8]}\t{float(c[4]):.3f}\t{float(c[5]):.3f}\t{int(c[14] or 0)}")
rows.sort()
with gzip.GzipFile(out_cities, 'wb', compresslevel=9, mtime=0) as g:
    g.write(('\n'.join(rows) + '\n').encode('utf-8'))
with open(countries_src, encoding='utf-8') as f, open(out_countries, 'w', encoding='utf-8', newline='\n') as o:
    for line in f:
        if line.startswith('#') or not line.strip():
            continue
        c = line.rstrip('\n').split('\t')
        o.write(f"{c[0]}\t{c[4]}\n")
