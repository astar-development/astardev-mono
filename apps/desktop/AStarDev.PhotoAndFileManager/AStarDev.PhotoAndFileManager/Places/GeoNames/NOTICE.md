# GeoNames place names

The photo and file manager names the town, region and country nearest a photo's GPS position: the photo index stores them, the viewer shows them and the timeline filters by them.
The memories view names the town and country when the photo has no CloudSync place tag.
It looks them up offline in the three files in this folder; nothing is sent over the network.

## Attribution

The data comes from [GeoNames](https://www.geonames.org/), licensed under the [Creative Commons Attribution 4.0 License](https://creativecommons.org/licenses/by/4.0/).
The data is provided "as is" without warranty or any representation of accuracy, timeliness or completeness.
The memories view shows the attribution under its photos.

## Changes made

- `cities.tsv.gz` is `cities5000.txt` (towns of 5,000 people or more) without sections of towns (feature code `PPLX`) or historical, abandoned and destroyed places (`PPLH`, `PPLQ`, `PPLW`, `PPLCH`),
  reduced to the name, country code, latitude and longitude rounded to 3 decimals, population and region (admin1) code, sorted and gzipped.
- `countries.tsv` is `countryInfo.txt` reduced to the country code and the English country name.
- `regions.tsv` is `admin1CodesASCII.txt` reduced to the region key (such as `ES.51`) and its name, sorted.

## Regenerating

Download `cities5000.zip`, `countryInfo.txt` and `admin1CodesASCII.txt` from <https://download.geonames.org/export/dump/>, unzip the first, then run:

```bash
python3 make_places.py cities5000.txt countryInfo.txt admin1CodesASCII.txt cities.tsv.gz countries.tsv regions.tsv
```
