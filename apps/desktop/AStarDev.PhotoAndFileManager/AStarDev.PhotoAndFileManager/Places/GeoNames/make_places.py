"""Reduces GeoNames' cities5000.txt, countryInfo.txt and admin1CodesASCII.txt to the three files the photo and file manager embeds.

Usage: python3 make_places.py cities5000.txt countryInfo.txt admin1CodesASCII.txt cities.tsv.gz countries.tsv regions.tsv

cities.tsv.gz: one town per line (name, ISO country code, latitude and longitude to 3 decimals, population, region code), tab separated, sorted and gzipped;
sections of a town (such as Paris 16 Passy) and historical, abandoned or destroyed places are left out.
countries.tsv: ISO country code and English country name, tab separated.
regions.tsv: region key (ISO country code, a dot and the GeoNames admin1 code, such as ES.51) and the region's name, tab separated.
"""
import gzip
import sys

SKIPPED = {'PPLX', 'PPLH', 'PPLQ', 'PPLW', 'PPLCH'}

src, countries_src, regions_src, out_cities, out_countries, out_regions = sys.argv[1:7]
rows = []
with open(src, encoding='utf-8') as f:
    for line in f:
        c = line.rstrip('\n').split('\t')
        if c[7] in SKIPPED:
            continue
        rows.append(f"{c[1]}\t{c[8]}\t{float(c[4]):.3f}\t{float(c[5]):.3f}\t{int(c[14] or 0)}\t{c[10]}")
rows.sort()
with gzip.GzipFile(out_cities, 'wb', compresslevel=9, mtime=0) as g:
    g.write(('\n'.join(rows) + '\n').encode('utf-8'))
with open(countries_src, encoding='utf-8') as f, open(out_countries, 'w', encoding='utf-8', newline='\n') as o:
    for line in f:
        if line.startswith('#') or not line.strip():
            continue
        c = line.rstrip('\n').split('\t')
        o.write(f"{c[0]}\t{c[4]}\n")
with open(regions_src, encoding='utf-8') as f, open(out_regions, 'w', encoding='utf-8', newline='\n') as o:
    for line in sorted(f):
        c = line.rstrip('\n').split('\t')
        o.write(f"{c[0]}\t{c[1]}\n")
