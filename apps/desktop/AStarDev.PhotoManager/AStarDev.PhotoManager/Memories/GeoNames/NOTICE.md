# GeoNames place names

The memories view names the town and country nearest a photo's GPS position when the photo has no CloudSync place tag.
It looks them up offline in the two files in this folder; nothing is sent over the network.

## Attribution

The data comes from [GeoNames](https://www.geonames.org/), licensed under the [Creative Commons Attribution 4.0 License](https://creativecommons.org/licenses/by/4.0/).
The data is provided "as is" without warranty or any representation of accuracy, timeliness or completeness.
The memories view shows the attribution under its photos.

## Changes made

- `cities.tsv.gz` is `cities5000.txt` (towns of 5,000 people or more) without sections of towns (feature code `PPLX`) or historical, abandoned and destroyed places (`PPLH`, `PPLQ`, `PPLW`, `PPLCH`),
  reduced to the name, country code, latitude and longitude rounded to 3 decimals, and population, sorted and gzipped.
- `countries.tsv` is `countryInfo.txt` reduced to the country code and the English country name.

## Regenerating

Download `cities5000.zip` and `countryInfo.txt` from <https://download.geonames.org/export/dump/>, unzip the first, then run:

```bash
python3 make_places.py cities5000.txt countryInfo.txt cities.tsv.gz countries.tsv
```
