# Matrica puteva automobilom (tmpJOBS)

Aplikacija ne zove nijedan servis za puteve: čita gotovu matricu iz `planiranje.tmpPlanPutAuto` (km i minuti za svaki par stanica).
Matrica se pravi van aplikacije, na računaru programera, i ponavlja se kad se otvori važan put ili doda stanica (dovoljno jednom godišnje).

Podaci o putevima: **© OpenStreetMap contributors**, licenca ODbL 1.0 (https://www.openstreetmap.org/copyright). Sirovi podaci se ne čuvaju u repozitorijumu.

1. Preuzeti `serbia-latest.osm.pbf` sa https://download.geofabrik.de/europe/serbia.html u folder van repozitorijuma.
2. Python 3 sa bibliotekama `osmium`, `numpy`, `scipy` (posebno okruženje, nije deo aplikacije).
3. Izvesti stanice u `stanice.csv` (zarez, UTF-8): `SELECT ID, Naziv, Latitude, Longitude, KoordIzvor FROM planiranje.OP_Stanice WHERE Aktivna = 1 AND DuplikatOd IS NULL AND Latitude IS NOT NULL`.
4. `python -I pripremi_stanice.py serbia-latest.osm.pbf stanice.csv st.csv` – ispravlja procenjene koordinate po nazivu stanice ili naselja sa mape i ispisuje spisak ispravki.
5. `python -I matrica_puteva.py serbia-latest.osm.pbf st.csv put.csv` – oko 10 min.
6. `Upisi-Puteve.ps1 -Matrica put.csv -Stanice st.csv` je proba; sa `-Potvrdi` upisuje.

Brzine: ograničenje sa mape, a gde ga nema autoput 130, motorni put 100, van naselja 80, naselje 50, lokalni put 40 km/h.
`Min` je vreme pri ograničenju. Aplikacija ga deli sa `AUTO_FAKTOR_BRZINE` (0,85), dodaje `AUTO_GUZVA_PCT` (10 %), 5 min za polazak i parkiranje,
a radnim danom 07–09 i 15–18 h još `AUTO_GUZVA_SPIC_PCT` (30 %) na deo puta kroz Beograd, Novi Sad i Niš (`MinGrad`).
Par kojeg nema u matrici računa se kao vazdušna linija × 1,3 pri 60 km/h i u planu nosi oznaku „procena“.

Provera od 26.12.2026. na 111 stvarnih vožnji iz GPS-a (67 bez zadržavanja usput): stvarno vreme je 1,18 puta duže od vremena pri ograničenju, što je faktor 0,85.
