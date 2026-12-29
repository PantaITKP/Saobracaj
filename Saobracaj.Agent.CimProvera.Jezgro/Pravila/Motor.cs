using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    internal static class Tezina
    {
        public const string Greska = "error";
        public const string Upozorenje = "warning";
        public const string Info = "info";
        public const string Preporuka = "recommendation";

        public static int Red(string t) => t == Greska ? 3 : t == Upozorenje ? 2 : t == Preporuka ? 1 : 0;
    }

    /// <summary>Jedan nalaz u poruci.</summary>
    internal sealed class Nalaz
    {
        public string Pravilo;
        public string Rubrika;
        /// <summary>Težina prikazane stavke (najveća u grupi preklapanja).</summary>
        public string Tezina;
        /// <summary>Težina samog pravila iz JSON-a.</summary>
        public string TezinaPravila;
        public string Tekst;
        /// <summary>Konkretan nalaz za ovaj list (npr. "Nedostaje: adresa, ISO 3166 šifra zemlje.").</summary>
        public string Detalj = "";
        /// <summary>Opšte uputstvo iz pravila (poruka iz JSON-a).</summary>
        public string Uputstvo = "";
        /// <summary>Šta je upisano u rubriku (sa lista), za tabelu u izveštaju.</summary>
        public string Vrednost = "";
        /// <summary>Primer ispravnog upisa (polje "primer" pravila u JSON-u).</summary>
        public string Primer = "";
        /// <summary>Ključ preklapanja: nalazi istog ključa se prikazuju jednom (prvo pojavljivanje), ostali kao referenca.</summary>
        public string Kljuc;
        /// <summary>Samo za internu kopiju izveštaja (KP), ne šalje se spoljnom pošiljaocu (npr. r49 koju popunjava KP kao prevoznik).</summary>
        public bool SamoInterno;
        /// <summary>v3.0.2 (3): ublaženo samoproverom (npr. KP naveden u susednoj rubrici – upozorenje umesto greške).</summary>
        public bool Ublazeno;
        public List<Nalaz> Takodje = new List<Nalaz>();
        /// <summary>
        /// v2.8.1 – PDF primer: šta se crvenom (narandžastom) bojom dopisuje u rubriku – stvarna vrednost iz dokumenata (zemlja, datum,
        /// NHM iz JCI, 3212 KP…) ili realan primer u istom obliku („Marko Marković“, „11-13-08“), nikad opis formata. Prazno = samo oznaka.
        /// </summary>
        public string Dopuna = "";
        /// <summary>Pogrešan deo upisa koji se u primeru precrtava (npr. „2520“ kada je ispravno „252010“); prazno = ništa se ne precrtava.</summary>
        public string Pogresno = "";
        /// <summary>Napomena (narandžasto): dopuna se upisuje samo kada je predlog siguran (NHM iz JCI, ISO šifra zemlje…).</summary>
        public bool DopunaSigurna;
        /// <summary>v2.8.2: dopuna po redovima (r25: „703 000 kg“ uz oznaku „Tare:“ / „X kg“); null = jedan tekst.</summary>
        public List<string> DopunaRedovi;
        /// <summary>Redovi dopune idu uz postojeće oznake u rubrici (npr. „T= …“, „Netto:“), a ne kao poseban blok teksta.</summary>
        public bool DopunaUzOznake;
        /// <summary>v2.8.2: dopuna po poljima obrasca (r62: „62.3“ → „3212“, „62.4“ → „XXXXX-X“); null = jedan tekst.</summary>
        public Dictionary<string, string> DopunaPoPoljima;
        /// <summary>v2.9.2 (2): dopuna samo u novom redu ispod teksta rubrike (ne desno od reda – r57: nikad uz stranu deonicu).</summary>
        public bool DopunaIspod;
        /// <summary>v2.9.2 (2): red rubrike uz koji ide dopuna (r57: srpska deonica „Subotica br. – Bor Teretna“); null = posle poslednjeg reda.</summary>
        public string DopunaUz;

        public override string ToString() => Tezina + " " + Pravilo + " r" + Rubrika + ": " + Tekst;
    }

    /// <summary>Ulaz u proveru: svi dokumenti iz maila (ili foldera) i podaci o pošiljaocu.</summary>
    internal sealed class UlazProvere
    {
        public List<Dokument> Dokumenti = new List<Dokument>();
        public string Posiljalac;
        public bool InterniPosiljalac;
        /// <summary>Vreme prijema maila (za "datum u budućnosti").</summary>
        public DateTime ReferentniDatum = DateTime.Today;
        /// <summary>auto | kp | spoljni</summary>
        public string RezimKp = "auto";
        public bool Engleski;
        public double Prag = 0.7;
    }

    internal sealed class RezultatLista
    {
        public Dokument Dokument;
        public CimList Cim;
        public string Oznaka;
        public bool KpRezim;
        /// <summary>v3.3.14 (A2): KP je prvi prevoznik u Srbiji, list pre overe (r62 prazna) – KP tovarni list (interno).</summary>
        public bool KpPrvi;
        public List<Nalaz> Nalazi = new List<Nalaz>();
        public bool ZaRucnuProveru;
        /// <summary>v3.1 (3.0.6 tačka 3.8): broj primeraka istog lista u mailu (1 = samo ovaj); nalazi se prijavljuju jednom.</summary>
        public int IstiListKopija = 1;
        /// <summary>v3.1 (3.0.6 tačka 2.3): prevozni put nema Srbiju (72 / SRB / KP / srpska stanica) – nije KP pošiljka: bez pravila, posla i događaja.</summary>
        public bool NijeKp;
        /// <summary>v3.0.1 (3.5): dosije je prepoznao isti tovarni list iz ranijeg maila („UID 46“) – mail se vezuje za taj posao i kada je r62 nesiguran.</summary>
        public string DosijeVeza;
        /// <summary>v3.0.1 (3.5): skenirana i overena verzija već proverenog digitalnog lista (isti list – ne dodaje nova kola ni mase).</summary>
        public bool OverenaVerzija;
        /// <summary>v3.0.2 (4): CIT 18 – prateći dokument za otkačena kola (samo INTERNO; upis kao napomena uz posao originalne pošiljke).</summary>
        public bool Cit18;
        /// <summary>v3.0.4: pečat prevoznika – „postoji / nema / nesigurno – znak“ (ANALIZA.md).</summary>
        public string Pecat = "";
    }

    internal sealed class RezultatProvere
    {
        public List<RezultatLista> Listovi = new List<RezultatLista>();
        /// <summary>v2.9.1 (4.1): kopije istog tovarnog lista (ista pouzdana r62: original, faktura, list prijema, duplikat…) – proverava se
        /// i prijavljuje samo najbolje pročitana kopija; ostale ostaju ovde (bez nalaza) za upis u bazu (najbolje pročitano polje).</summary>
        public List<RezultatLista> KopijeListova = new List<RezultatLista>();
        public List<Dokument> Dokumenti = new List<Dokument>();
        public List<string> NijeImplementirano = new List<string>();
        public List<string> GreskePravila = new List<string>();
        /// <summary>Svi prilozi maila i kako je svaki klasifikovan („Trainlist.xlsx – spisak tovarnih jedinica“) – za izveštaj.</summary>
        public List<string> OpisPriloga = new List<string>();
        public bool ImaTovarniList => Listovi.Count > 0;
        /// <summary>v3.1 (3.0.6 tačka 2.3): svi listovi su pošiljke van Srbije – bez odgovora, posla i događaja.</summary>
        public bool SamoNijeKp => Listovi.Count > 0 && Listovi.All(l => l.NijeKp);
        public int BrojGresaka => Listovi.Sum(l => l.Nalazi.Count(n => n.Tezina == Tezina.Greska));
        public int BrojUpozorenja => Listovi.Sum(l => l.Nalazi.Count(n => n.Tezina == Tezina.Upozorenje));
        public bool Ispravan => ImaTovarniList && BrojGresaka == 0;
        public bool ZaRucnuProveru => Listovi.Any(l => l.ZaRucnuProveru);
        public bool ImaInternih => Listovi.Any(l => l.Nalazi.Any(n => n.SamoInterno));
        /// <summary>v2.8.1: CIT 7 (naknadni zahtevi) iz maila – veza sa tovarnim listom, izmene, provere. Samo interno.</summary>
        public List<Cit7Rezultat> Cit7 = new List<Cit7Rezultat>();
        /// <summary>v2.8.4 (8): uvod iz dosijea („Ovo je nova verzija tovarnog lista od …“ / „skenirana i overena verzija…“); null ako nema.</summary>
        public string UvodDosijea;
        /// <summary>v3.7.0 (N50, UID 4314 → 4442): svi listovi maila su nova verzija već prijavljenog lista u kojoj ništa nije ispravljeno – izveštaj pošiljaocu
        /// je već poslat, drugi ide samo INTERNO (isti list ne daje dva izveštaja pošiljaocu).</summary>
        public bool NovaVerzijaBezIspravki;
        /// <summary>v3.0.1 (2.3): samoprovera pre slanja – nalazi za pošiljaoca bez pouzdanog dokaza („list: pravilo rN“); prazno = sve u redu.</summary>
        public List<string> BezDokaza = new List<string>();
        /// <summary>v3.1 (3.0.6 tačka 2.5): mail je poslao neko iz KP-a (priprema@, disp@, @kprevoz.co.rs) – izveštaj je samo interni.</summary>
        public bool InterniPosiljalac;

        /// <summary>Isti rezultat bez nalaza "samo interno" (izveštaj za spoljnog pošiljaoca).</summary>
        public RezultatProvere BezInternih() => new RezultatProvere
        {
            Dokumenti = Dokumenti, NijeImplementirano = NijeImplementirano, GreskePravila = GreskePravila, OpisPriloga = OpisPriloga, UvodDosijea = UvodDosijea, InterniPosiljalac = InterniPosiljalac,
            Listovi = Listovi.Select(l => new RezultatLista { Dokument = l.Dokument, Cim = l.Cim, Oznaka = l.Oznaka, KpRezim = l.KpRezim, KpPrvi = l.KpPrvi, ZaRucnuProveru = l.ZaRucnuProveru, Nalazi = l.Nalazi.Where(n => !n.SamoInterno).ToList() }).ToList(),
        };
    }

    /// <summary>Pogodak pravila pre formatiranja poruke.</summary>
    internal sealed class Pogodak
    {
        public string Rubrika;
        public string Kljuc;
        public string Tezina;  // samo kada JSON propisuje drugu težinu za slučaj (G11: severity_if_reference_missing)
        public Dictionary<string, string> V = new Dictionary<string, string>();
        public string Dodatak;
        /// <summary>Predlog ispravnog upisa iz pratećih dokumenata ili drugog dela lista (ima prednost nad formatom iz JSON-a).</summary>
        public string Predlog;
        /// <summary>Poruka za ovaj slučaj umesto poruke pravila (npr. R25-MASA za prazna kola).</summary>
        public string Poruka;
        /// <summary>Samo za interni izveštaj (npr. „r62 nečitljiva – proveriti ručno“), i kada pravilo inače ide pošiljaocu.</summary>
        public bool SamoInterno;
        /// <summary>v2.8.1: dopuna za PDF primer koju je pravilo samo odredilo (ima prednost nad <see cref="Dopune"/>).</summary>
        public string Dopuna;
        public string Pogresno;
        public bool DopunaSigurna;
        /// <summary>v3.0.2 (3): nalaz ublažen samoproverom (podatak je pronađen u susednoj rubrici) – red „ublaženo samoproverom“ u SAŽETKU.</summary>
        public bool Ublazeno;
        public Pogodak Dop(string dopuna, string pogresno = null, bool sigurna = true) { Dopuna = dopuna; Pogresno = pogresno; DopunaSigurna = sigurna; return this; }

        public Pogodak(string rubrika, string kljuc = null) { Rubrika = rubrika; Kljuc = kljuc; }
        public Pogodak S(string k, string v) { V[k] = v; return this; }
        public Pogodak D(string dodatak) { Dodatak = dodatak; return this; }
        public Pogodak Pr(string predlog) { Predlog = predlog; return this; }
    }

    /// <summary>
    /// Deterministički rules engine. Grupe idu redom iz PravilaSkup.RedGrupa. Težina i tekst poruke su iz JSON-a;
    /// kod samo utvrđuje da li je uslov pravila ispunjen.
    /// </summary>
    internal sealed class Motor
    {
        private readonly PravilaSkup p;
        private readonly Log log;

        public Motor(PravilaSkup pravila, Log log = null) { p = pravila; this.log = log; }

        /// <summary>Prosečna pouzdanost OCR-a strane ispod koje je sken „nečitljiv“ (v2.8).</summary>
        public const double PragSkena = 0.75;

        public RezultatProvere Proveri(UlazProvere u)
        {
            var rez = new RezultatProvere { Dokumenti = u.Dokumenti, InterniPosiljalac = u.InterniPosiljalac };
            rez.NijeImplementirano = NijeImplementirano(p);

            var listovi = u.Dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim.Select(c => (d, c))).ToList();
            // v2.9.1 (4.1): kopije istog lista (ista pouzdana r62) – proverava se jednom, najbolje pročitana kopija (tekst PDF-a, pa veća pouzdanost OCR-a)
            var kopijaOd = new Dictionary<CimList, CimList>();
            foreach (var g in listovi.Where(x => string.IsNullOrEmpty(x.c.NeprepoznatObrazac) && !R62Nepouzdana(x.c)).GroupBy(x => Ponavljanja.KljucLista(x.c))
                         .Where(g => g.Key != null && g.Key.StartsWith("r62:", StringComparison.Ordinal) && g.Count() > 1))
            {
                var glavni = g.OrderByDescending(x => x.c.PouzdanostStrane <= 0 ? 1.0 : x.c.PouzdanostStrane).ThenBy(x => listovi.IndexOf(x)).First();
                foreach (var x in g) if (!ReferenceEquals(x.c, glavni.c)) kopijaOd[x.c] = glavni.c;
            }
            // v3.1 (3.0.6 tačke 2.2 i 3.8, UID 044 – 004NISBAR26 u tri primerka, UID 009 – CIM u dva primerka): r62 nije pouzdano pročitana, ali sve
            // tri mase iz r25 su iste (± 0,1 %) i ista je vrsta (CIM/CUV) – kopija istog lista: nalazi jednom, uz „isti list u N kopija“
            var bezKljuca = listovi.Where(x => string.IsNullOrEmpty(x.c.NeprepoznatObrazac) && !kopijaOd.ContainsKey(x.c) && !kopijaOd.Values.Contains(x.c)).ToList();
            for (int i = 0; i < bezKljuca.Count; i++)
            {
                if (kopijaOd.ContainsKey(bezKljuca[i].c)) continue;
                var mi = Baza.PosaoIzDokumenata.Mase(bezKljuca[i].c);
                if (!(mi.neto > 0 && mi.tara > 0 && mi.bruto > 0)) continue;
                for (int j = i + 1; j < bezKljuca.Count; j++)
                {
                    if (kopijaOd.ContainsKey(bezKljuca[j].c)) continue;
                    // dve pouzdane r62 – samo grupa iznad; v3.5.0 (R-L562, UID 3291/3371 009NISBAR: „12 126019“ 0,85 – nepotpuna r62 bez ključa nije pouzdana za razlikovanje)
                    if (!SlabaR62ZaKopiju(bezKljuca[i].c) && !SlabaR62ZaKopiju(bezKljuca[j].c)) continue;
                    if (!string.Equals(bezKljuca[i].c.Obrazac, bezKljuca[j].c.Obrazac, StringComparison.OrdinalIgnoreCase)) continue;
                    var mj = Baza.PosaoIzDokumenata.Mase(bezKljuca[j].c);
                    bool Ista(double? x, double? y) => x > 0 && y > 0 && Math.Abs(x.Value - y.Value) <= 0.001 * Math.Max(x.Value, y.Value);
                    if (!(Ista(mi.neto, mj.neto) && Ista(mi.tara, mj.tara) && Ista(mi.bruto, mj.bruto))) continue;
                    // glavni: bolje pročitana (pouzdana r62, pa veća pouzdanost strane)
                    //   v3.5.0 (R-L567, zlatni 2199 COFCO 284): redosled – puna r62, pa pouzdano pročitana r62 (nepotpuna 0,76 pobeđuje nepouzdanu 0,55), pa pouzdanost strane
                    int ri = RangGlavnogLista(bezKljuca[i].c), rj = RangGlavnogLista(bezKljuca[j].c);
                    var (gl, ko) = rj > ri || (rj == ri && bezKljuca[j].c.PouzdanostStrane > bezKljuca[i].c.PouzdanostStrane + 0.02)
                        ? (bezKljuca[j].c, bezKljuca[i].c) : (bezKljuca[i].c, bezKljuca[j].c);
                    foreach (var kv in kopijaOd.Where(kv => ReferenceEquals(kv.Value, ko)).ToList()) kopijaOd[kv.Key] = gl;
                    kopijaOd[ko] = gl;
                    if (ReferenceEquals(ko, bezKljuca[i].c)) break;
                }
            }
            int rb = 0;
            foreach (var (dok, cim) in listovi)
            {
                rb++;
                if (kopijaOd.ContainsKey(cim))
                {
                    rez.KopijeListova.Add(new RezultatLista { Dokument = dok, Cim = cim, Oznaka = dok.Fajl + " – list " + cim.RedniBroj + " (kopija)" });
                    continue;
                }
                PoznatiPodaciKp(cim, p.Kp);
                // v2.8.4: r62 na skenu niske pouzdanosti (rukom upisana: YU DIN COMMERCE „72 / 165092 / 3212 / 162600“ pročitano kao
                // „72 10502-2 3242 62600“) ne koristi se za odluke (KP tovarni list, ponavljanje, dosije) – „r62 nečitljiva – ručna provera“
                // v3.6.0 (A1, odluka korisnika): r62 sa skena koju je API pročitao i koja prolazi proveru (oblik, kontrolna cifra stanice, RICS ↔ država) je pouzdana
                // (D3.4 pravilo 2) – samo INTERNO napomena, bez ručne provere i bez oznake „nepouzdana za odluke“
                var r62ApiProverena = R62Nepouzdana(cim) && R62ApiProlaziProveru(cim);
                var r62Procitano = R62Nepouzdana(cim) && !r62ApiProverena ? OznaciR62Necitljivu(cim) : null;
                var k = new Kontekst(cim, dok, u, p);
                var rl = new RezultatLista
                {
                    Dokument = dok, Cim = cim, KpRezim = k.Kp, KpPrvi = k.KpPrvi,
                    Oznaka = listovi.Count - kopijaOd.Count == 1 ? dok.Fajl : dok.Fajl + (dok.Cim.Count > 1 || listovi.Count(x => x.d.Fajl == dok.Fajl) > 1 ? " – list " + cim.RedniBroj : "") ,
                };
                var brKopija = kopijaOd.Count(x => ReferenceEquals(x.Value, cim));
                if (brKopija > 0) rl.Oznaka += " (+" + brKopija + " " + (brKopija == 1 ? "kopija" : "kopije") + ")";
                if (brKopija > 0) rl.IstiListKopija = brKopija + 1;

                // Obrazac nije prepoznat (ili poravnanje nije pouzdano): rubrike se ne proveravaju nasumično – ručna provera.
                if (!string.IsNullOrEmpty(cim.NeprepoznatObrazac))
                {
                    var tekst = p.Sistemska("obrazac_nije_prepoznat", u.Engleski, "Tovarni list nije pročitan – {opis}.").Replace("{opis}", cim.NeprepoznatObrazac);
                    rl.Nalazi.Add(new Nalaz { Pravilo = "OBRAZAC", Rubrika = "–", Tezina = Tezina.Upozorenje, TezinaPravila = Tezina.Upozorenje, Tekst = tekst, Uputstvo = tekst, Kljuc = "obrazac" });
                    // G12 (informativni ispis) zavisi samo od zaglavlja – javlja se i kada obrazac nije prepoznat.
                    if (p.PoId.TryGetValue("G12", out var g12) && Provere.JeInformativniIspis(p, cim))
                        rl.Nalazi.Add(Napravi(g12, new Pogodak("–", "g12"), u.Engleski, cim));
                    rl.ZaRucnuProveru = true;
                    rez.Listovi.Add(rl);
                    continue;
                }

                // v3.1 (3.0.6 tačka 2.3): pošiljka bez Srbije u prevoznom putu – nije KP pošiljka: pravila se ne primenjuju, samo INTERNO napomena
                // v3.3.3 (H, Lukavac02 str. 1: r7 „SRB: KP 3212 … KP 044/2026“ i r13 „Kelebia Gr./Subotica-Brasina Gr.“ na originalu, a OCR ih nije pročitao):
                // sken kome OCR nije pročitao Srbiju u putu nije „nije KP“ kada je drugi list istog fajla KP pošiljka – proverava se kao KP, uz INTERNO i ručnu proveru
                // v3.3.10 (V12, #142, UID 3080): domaći tovarni list K501 je uvek KP pošiljka – NIJE-KP / KP-NESIGURNO se na njega ne primenjuju
                var k501List = K501Provera.JeK501(cim);
                var kpDrugiList = !k501List && dok.Izvor == "ocr" && (cim.KpUPrimerku || listovi.Any(x => !ReferenceEquals(x.c, cim) && x.d.Fajl == dok.Fajl && !kopijaOd.ContainsKey(x.c) && Provere.KpPosiljka(x.c, u.Dokumenti)));
                if (kpDrugiList && !Provere.KpPosiljka(cim, u.Dokumenti))
                {
                    var tk = u.Engleski ? "Uncertain: OCR did not read Serbia (72 / SRB / KP) in the route of this list, but another list or copy in the same file is a KP consignment – checked as a KP consignment; manual check."
                                        : "Nesigurno: OCR nije pročitao Srbiju (72 / SRB / KP) u prevoznom putu ovog lista, a drugi list ili primerak istog fajla je KP pošiljka – proverava se kao KP pošiljka; ručna provera.";
                    rl.Nalazi.Add(new Nalaz { Pravilo = "KP-NESIGURNO", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tk, Uputstvo = tk, SamoInterno = true, Kljuc = "kp-nesigurno" });
                    rl.ZaRucnuProveru = true;
                }
                else if (!k501List && !Provere.KpPosiljka(cim, u.Dokumenti))
                {
                    var tn = u.Engleski ? "Not a KP consignment: the route (boxes 13, 57, 62, stations, wagon list) does not include Serbia (72 / SRB / KP) – no check, no job."
                                        : "Nije KP pošiljka: prevozni put (r13, r57, r62, stanice, spisak) nema Srbiju (72 / SRB / KP) – bez provere, bez posla.";
                    rl.Nalazi.Add(new Nalaz { Pravilo = "NIJE-KP", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tn, Uputstvo = tn, SamoInterno = true, Kljuc = "nije-kp" });
                    rl.NijeKp = true;
                    rez.Listovi.Add(rl);
                    continue;
                }
                // v3.0.2 (2.2): vrsta dokumenta (CIM / CUV) – X u kućici, naziv obrasca, NHM 9922 / prazna kola, naziv fajla; kada se znaci
                // razilaze – INTERNO „vrsta dokumenta nesigurna“ i bez pravila koja zavise od vrste (R30, KP7-PLATILAC, KP3, KP57)
                var vrsta = Provere.VrstaDokumenta(k);
                if (vrsta.vrsta != null && !vrsta.nesigurna) cim.Obrazac = vrsta.vrsta;
                // v3.3.7 (K27, 1933 / UID 2652: „vrsta nesigurna (CIM/CUV): CUV“, NHM 9922, r21 „EMPTY“ – grupa upisana kao CIM): nesigurna vrsta sa praznim kolima
                // (NHM 9921/9922 i oznaka praznih kola) je CUV – nesigurna vrsta nikad ne upisuje grupu praznih kola kao CIM
                else if (vrsta.nesigurna && Provere.PraznaKolaCuv(cim)) cim.Obrazac = "CUV";
                k.VrstaNesigurna = vrsta.nesigurna;
                if (vrsta.nesigurna)
                {
                    var tv = (u.Engleski ? "Document type uncertain (CIM/CUV): " : "Vrsta dokumenta nesigurna (CIM/CUV): ") + vrsta.opis
                             + (u.Engleski ? " – rules depending on the type (R30, KP7-PLATILAC, KP3, KP57) are not reported; check manually." : " – pravila koja zavise od vrste (R30, KP7-PLATILAC, KP3, KP57) se ne prijavljuju; proveriti ručno.");
                    rl.Nalazi.Add(new Nalaz { Pravilo = "VRSTA-DOKUMENTA", Rubrika = "30", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tv, Uputstvo = tv, SamoInterno = true, Kljuc = "vrsta-nesigurna" });
                }
                try { rl.Pecat = Provere.OpisPecata(k); } catch { }
                // v3.0.4b (6, 72): strana pretamna – pečat i ostale rubrike se ne mogu pouzdano oceniti, ručna provera
                if ((cim.PecatZnak ?? "").StartsWith("strana pretamna", StringComparison.Ordinal))
                {
                    var mera = cim.PecatZnak.Substring("strana pretamna".Length).Trim();   // „(mastilo 0.963)“
                    var tt = u.Engleski ? "Page too dark " + mera.Replace("mastilo", "ink") + " – manual check." : "Strana pretamna " + mera + " – ručna provera.";
                    rl.Nalazi.Add(new Nalaz { Pravilo = "STRANA-TAMNA", Rubrika = "58a", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tt, Uputstvo = tt, SamoInterno = true, Kljuc = "strana-tamna" });
                    rl.ZaRucnuProveru = true;
                }
                // v3.0.2 (4): CIT 18 (prateći dokument za otkačena kola, izdaje ga prevoznik) – ne proverava se kao CIM i ne ide pošiljaocu
                if (Provere.JeCit18(k))
                {
                    var r62t = string.Join(" ", new[] { cim.R62.Zemlja, cim.R62.Stanica, cim.R62.Preduzece, cim.R62.Broj }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    var kola = Provere.BrojKolaLista(k);
                    var tc = "CIT 18 – otkačena kola " + (kola.Length > 0 ? kola : "(broj kola nije pročitan)") + ", pošiljka " + (r62t.Length > 0 ? r62t : "(r62 nije pročitana)")
                             + " – prateći dokument prevoznika, ne proverava se kao CIM i ne ide pošiljaocu.";
                    rl.Nalazi.Add(new Nalaz { Pravilo = "CIT18", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tc, Uputstvo = tc, SamoInterno = true, Kljuc = "cit18" });
                    rl.Cit18 = true;
                    rez.Listovi.Add(rl);
                    continue;
                }
                // v3.3.0 (G1, tačka 4): domaći tovarni list K501 (i ZS-DOMACI iz Word-a) ima svoja pravila (K27, KSRB, K10…K66), ne pravila CIM-a
                if (K501Provera.JeK501(cim))
                {
                    foreach (var n in K501Provera.Proveri(cim, u.Engleski)) Dodaj(rl.Nalazi, n);
                    rez.Listovi.Add(rl);
                    continue;
                }
                foreach (var def in p.Sva)
                {
                    // v3.0.2: pravila koja zavise od vrste dokumenta – ne kada je vrsta nesigurna; za CUV nema platioca ni KP u r13
                    if (k.VrstaNesigurna && Provere.ZavisiOdVrste.Contains(def.Id)) continue;
                    if (cim.Obrazac == "CUV" && Provere.SamoCim.Contains(def.Id)) continue;
                    if (!Provere.Sve.TryGetValue(def.Id, out var fn)) continue;
                    if (def.Json["ne_proverava_se"] != null) continue;   // obrisano pravilo (npr. REC3, REC6, KP6 u v2.8) se ne izvršava
                    // v2.8.4 (9): pravilo za rubriku koju po GLV-CIM popunjava prevoznik (popunjava = „prevoznik“) proverava se i na listu
                    // spoljnog pošiljaoca, ali nalaz ide u INTERNO („popunjava prevoznik (KP pri prijemu)“); bez polja „popunjava“ – kao ranije
                    var prevoznikInterno = !k.Kp && def.Popunjava == "prevoznik";
                    if (!k.Kp && !prevoznikInterno && (Provere.SamoKp.Contains(def.Id) || (def.PopunjavaPrevoznik && !Provere.UvekVazi.Contains(def.Id)))) continue;
                    List<Pogodak> pogodci;
                    try { pogodci = fn(k).ToList(); }
                    catch (Exception ex)
                    {
                        rez.GreskePravila.Add(def.Id + ": " + ex.Message);
                        log?.Upozorenje("Pravilo " + def.Id + " nije izvršeno: " + ex.Message);
                        continue;
                    }
                    foreach (var pg in pogodci)
                    {
                        var n = Napravi(def, pg, u.Engleski, cim);
                        // v2.8.4: težina kod spoljnog pošiljaoca (R62: prazan ili nepotpun r62 je napomena; kod KP tovarnog lista ostaje kao u pravilu)
                        if (!k.Kp && (string)def.Json["severity_spoljni"] is string sv && n.Tezina == Tezina.Greska) n.Tezina = sv;
                        if (prevoznikInterno)
                        {
                            var nap = u.Engleski ? " – filled in by the carrier (KP on acceptance)" : " – popunjava prevoznik (KP pri prijemu)";
                            n.SamoInterno = true; n.Tekst += nap; n.Uputstvo += nap;
                        }
                        try { Dopune.Popuni(n, pg, k); }
                        catch (Exception ex) { log?.Upozorenje("Dopuna za PDF primer (" + def.Id + ") nije određena: " + ex.Message); }
                        Dodaj(rl.Nalazi, n);
                    }
                }

                // v3.3.4 (registar R-E288): kućica r22 samo sa skena (bez API potvrde i bez šifre 7.11) – R22/X5 se ne javljaju, samo INTERNO
                if (cim.Obrazac != "CUV" && Provere.R22SaSkenaNesigurna(k))
                {
                    var t22 = u.Engleski ? "Box 22 (special consignment) looks marked on the scan, but it is not confirmed and box 7 has no code 11 – check manually."
                                         : "r22 (naročita pošiljka) izgleda označena na skenu, a nije potvrđena i u r7 nema šifre 11 – proveriti ručno.";
                    Dodaj(rl.Nalazi, new Nalaz { Pravilo = "KUCICA-SKEN", Rubrika = "22", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t22, Uputstvo = t22, SamoInterno = true, Vrednost = TekstRubrike(cim, "22"), Kljuc = "kucica-sken|22" });
                }

                // v3.0.1 (2.2): „nema dokaza – nema tvrdnje“. Nalaz (greška ili upozorenje) u rubrici čiji je tekst nečitljiv po meri polja
                // (niska pouzdanost OCR-a, malo prepoznatih reči, većina znakova bez smisla) ne ide pošiljaocu – samo INTERNO „rubrika N nečitljiva – ručna provera“.
                NecitljivaPolja(rl, k, u.Engleski);
                // v3.5.0 (M8, R-L564): ručna provera samo zbog nečitljive PRIORITETNE rubrike (odluka 2.12., B4); neprioritetna (r9, r20, r29…) ostaje INTERNO napomena
                if (rl.Nalazi.Any(n => n.SamoInterno && NecitljivaPrioritetna(n.Tekst))) rl.ZaRucnuProveru = true;

                // (bez duplikata: pravilo R62 je već dalo internu napomenu „r62 nečitljiva – proveriti ručno“)
                if (r62Procitano != null && !rl.Nalazi.Any(n => n.Rubrika == "62" && (n.Tekst ?? "").StartsWith("r62 nečitljiva")))
                {
                    var tekst = u.Engleski
                        ? "Box 62 (consignment identification) is not reliably readable (handwritten / OCR " + cim.R62.PouzdanostCifara.ToString("0.00") + ") – not used for decisions (KP consignment note, repetition, file); manual check. Agent read: " + r62Procitano
                        : "r62 nečitljiva – ručna provera: identifikacija pošiljke nije pouzdano pročitana (rukom upisana / OCR " + cim.R62.PouzdanostCifara.ToString("0.00") + ") i ne koristi se za odluke (KP tovarni list, ponavljanje, dosije). Agent je pročitao: " + r62Procitano;
                    Dodaj(rl.Nalazi, new Nalaz { Pravilo = "R62-NECITLJIVA", Rubrika = "62", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tekst, Uputstvo = tekst, SamoInterno = true, Vrednost = r62Procitano, Kljuc = "r62-necitljiva" });
                    rl.ZaRucnuProveru = true;
                }
                if (r62ApiProverena)
                {
                    var t62 = u.Engleski ? "Box 62 read by API and verified (form, check digit, RICS ↔ country) – OCR was unreliable; no manual check (A1)."
                                         : "r62 pročitana preko API-ja i prošla proveru (oblik, kontrolna cifra, RICS ↔ država) – OCR nije bio pouzdan; bez ručne provere (v3.6.0 A1).";
                    Dodaj(rl.Nalazi, new Nalaz { Pravilo = "R62-API", Rubrika = "62", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t62, Uputstvo = t62, SamoInterno = true, Kljuc = "r62-api" });
                }
                // Nečitljive rubrike: upozorenje, ne greška pošiljaoca; dokument ide na ručnu proveru.
                foreach (var r in k.Necitljive.OrderBy(x => x, StringComparer.Ordinal))
                {
                    // v3.0.3 (R30): kućica CIM/CUV koja nije pouzdano pročitana (bled sken, kvačica preko ivice, odsečen vrh strane) nije
                    // razlog da pošiljalac šalje novi dokument – samo INTERNO, bez ručne provere lista
                    // v3.6.0 (A2, odluka korisnika 18.12. 08:24): r58a (pečat ugovornog prevoznika) nepouzdano pročitana na skenu – pečat neutvrđen; nalazi koji zavise
                    // od pečata ostaju upozorenja (Overa.Nesigurno), samo INTERNO, bez ručne provere lista
                    if (r == "58a")
                    {
                        var t58 = u.Engleski ? "Box 58a (carrier's stamp) not reliably readable on the scan – stamp undetermined, stamp-dependent findings stay warnings (A2)."
                                             : "r58a (pečat prevoznika) nije pouzdano pročitana na skenu – pečat neutvrđen, nalazi koji zavise od pečata ostaju upozorenja (v3.6.0 A2).";
                        Dodaj(rl.Nalazi, new Nalaz { Pravilo = "CITLJIVOST", Rubrika = r, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t58, Uputstvo = t58, SamoInterno = true, Vrednost = TekstRubrike(cim, r), Kljuc = "citljivost|" + r });
                        continue;
                    }
                    if (r == "30")
                    {
                        var t30 = u.Engleski ? "Box 30: the CIM/CUV box is not reliably readable on the scan – not used for findings."
                                             : "r30: kućica CIM/CUV nije pouzdano pročitana na skenu – ne koristi se za nalaze.";
                        Dodaj(rl.Nalazi, new Nalaz { Pravilo = "CITLJIVOST", Rubrika = r, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t30, Uputstvo = t30, SamoInterno = true, Vrednost = TekstRubrike(cim, r), Kljuc = "citljivost|" + r });
                        continue;
                    }
                    // v3.3.2 (E4, UID 1698 „Savski Marof nach Ortisoara…pdf“ – PDF sa tekstom): digitalni dokument nije sken – rubrika koju agent nije
                    // razložio iz teksta nije „nečitljiva“ za pošiljaoca; samo INTERNO napomena, list ne ide na ručnu proveru zbog toga
                    if (k.Dok != null && (k.Dok.Izvor == "tekst" || k.Dok.Izvor == "excel" || k.Dok.Izvor == "word"))
                    {
                        var ti = u.Engleski ? "Box " + r + " was not parsed from the PDF text (digital document, not a scan) – check manually if needed."
                                            : "r" + r + " nije razložena iz teksta PDF-a (digitalni dokument, nije sken) – proveriti po potrebi.";
                        Dodaj(rl.Nalazi, new Nalaz { Pravilo = "CITLJIVOST", Rubrika = r, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = ti, Uputstvo = ti, SamoInterno = true, Vrednost = TekstRubrike(cim, r), Kljuc = "citljivost|" + r });
                        continue;
                    }
                    var tekst = p.Sistemska("necitljivo", u.Engleski, "Rubrika {field} nije čitljiva na skenu – pošaljite čitljiviji dokument.").Replace("{field}", r);
                    Dodaj(rl.Nalazi, new Nalaz { Pravilo = "CITLJIVOST", Rubrika = r, Tezina = Tezina.Upozorenje, TezinaPravila = Tezina.Upozorenje, Tekst = tekst, Uputstvo = tekst, Vrednost = TekstRubrike(cim, r), Kljuc = "citljivost|" + r });
                    rl.ZaRucnuProveru = true;
                }
                // v2.8: sken niske pouzdanosti (OCR strane ispod 0,75): ono što je OCR pročitao nije osnova za grešku ni upozorenje
                // o sadržaju – samo interna napomena „r<N> nečitljiva – proveriti ručno“ (sa onim što je agent pročitao); list ide na
                // ručnu proveru i izveštaj je interni (pošiljaocu ništa dok čovek ne pogleda).
                if (k.Ocr && cim.PouzdanostStrane > 0 && cim.PouzdanostStrane < PragSkena)
                {
                    foreach (var n in rl.Nalazi.Where(n => n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje).ToList())
                    {
                        // v3.3.3 (D1, UID 1726 r7 „Frachtzahler fuer ŽS Strecke ist KP UIC 3212“): KP kao platilac za deonicu kroz Srbiju je GREŠKA i na skenu
                        // niske pouzdanosti kada je r7 pročitana preko API-ja ili pouzdano (≥ 0,80) – tekst je jasan, nalaz ide pošiljaocu
                        if (string.Equals(n.Pravilo, "KP7-NIJE-PLATILAC", StringComparison.OrdinalIgnoreCase)
                            && (cim.ApiRubrike.Contains("7") || (cim.R7 != null && cim.R7.Pouzdanost >= 0.80))) continue;
                        var procitano = !string.IsNullOrEmpty(n.Detalj) ? n.Detalj : n.Tekst;
                        n.Tekst = (u.Engleski ? "Box " + n.Rubrika + " is not reliably readable on the scan (OCR " : "Rubrika " + n.Rubrika + " nije pouzdano čitljiva na skenu (OCR ")
                                  + cim.PouzdanostStrane.ToString("0.00") + (u.Engleski ? ") – check manually. Agent read: " : ") – proveriti ručno. Agent je pročitao: ") + procitano;
                        n.Uputstvo = n.Tekst; n.Detalj = ""; n.Primer = ""; n.Dopuna = ""; n.Pogresno = ""; n.DopunaRedovi = null;
                        n.Tezina = Tezina.Info; n.SamoInterno = true;
                        n.Kljuc = "rucno|" + n.Kljuc;
                    }
                    rl.ZaRucnuProveru = true;
                    // v2.8.4 (11.2): nepouzdano pročitane rubrike u JEDNOM redu („Nepouzdano pročitane rubrike (OCR 0,70): 1, 4, 7 … – proveriti
                    // ručno.“), ne kao 19 posebnih redova
                    var rucno = rl.Nalazi.Where(n => (n.Kljuc ?? "").StartsWith("rucno|")).ToList();
                    if (rucno.Count > 0)
                    {
                        rl.Nalazi.RemoveAll(n => (n.Kljuc ?? "").StartsWith("rucno|"));
                        var rubrike = rucno.Select(n => n.Rubrika).Where(x => !string.IsNullOrEmpty(x) && x != "–").Distinct()
                            .OrderBy(x => int.TryParse(Regex.Match(x, @"^\d+").Value, out var b) ? b : 999).ThenBy(x => x, StringComparer.Ordinal).ToList();
                        var tekst = (u.Engleski ? "Unreliably read boxes (OCR " : "Nepouzdano pročitane rubrike (OCR ") + cim.PouzdanostStrane.ToString("0.00") + "): "
                                    + string.Join(", ", rubrike) + (u.Engleski ? " – check manually." : " – proveriti ručno.");
                        rl.Nalazi.Add(new Nalaz { Pravilo = "NEPOUZDANO-OCR", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tekst, Uputstvo = tekst, SamoInterno = true, Kljuc = "nepouzdano-ocr" });
                    }
                }
                // v3.3.4 (E3, UID 1772/1784 – lažna GREŠKA KP7-PLATILAC: platilac je naveden, samo nije pročitan): GREŠKA pošiljaocu zasnovana na rubrici sa
                // skena ide samo kada je rubrika pročitana preko API-ja ili pouzdano (≥ 0,90); inače je samo INTERNO, a list ide na ručnu proveru
                // (arhiva UID 657: i strana ispod praga skena – r9 „19 H“ 0,82 dala je GREŠKU X9/X20 – važi za svaku OCR stranu)
                // (i nalazi „takođe“ ispod drugog nalaza iste rubrike – posle spajanja po rubrici mogu ponovo izaći kao posebna GREŠKA; zato se primenjuje i posle spajanja)
                void E3()
                {
                if (k.Ocr)
                    foreach (var n in rl.Nalazi.Concat(rl.Nalazi.SelectMany(x => x.Takodje ?? new List<Nalaz>())).Where(n => n.Tezina == Tezina.Greska && !n.SamoInterno).ToList())
                    {
                        var rid = Regex.Match(n.Rubrika ?? "", @"^\d+[a-z]?").Value;
                        // v3.5.0 (D3.4): sporna rubrika (OCR i API se razlikuju, oba prolaze proveru – ili nijedan) – GREŠKA pošiljaocu samo uz pravilo 1 ili 2
                        var sporna = cim.SporneRubrike.Contains(rid);
                        if (rid.Length == 0 || (cim.ApiRubrike.Contains(rid) && !sporna)) continue;
                        var rub = RubrikaLista(cim, rid);
                        if (rub == null || (rub.Status == StatusRubrike.Prazno && !sporna) || (rub.Pouzdanost >= 0.90 && !sporna)) continue;
                        if (string.Equals(n.Pravilo, "KP7-NIJE-PLATILAC", StringComparison.OrdinalIgnoreCase) && rub.Pouzdanost >= 0.80 && !sporna) continue;
                        var procitano = !string.IsNullOrEmpty(n.Detalj) ? n.Detalj : n.Tekst;
                        n.Tekst = sporna
                            ? (u.Engleski ? "Box " + rid + ": OCR and API readings differ – check manually. Agent read: " : "Rubrika " + rid + ": OCR i API se razlikuju – proveriti ručno. Agent je pročitao: ") + procitano
                            : (u.Engleski ? "Box " + rid + " is not reliably read on the scan (" : "Rubrika " + rid + " nije pouzdano pročitana na skenu (")
                                  + rub.Pouzdanost.ToString("0.00") + (u.Engleski ? ", not confirmed by API) – check manually. Agent read: " : ", API je nije potvrdio) – proveriti ručno. Agent je pročitao: ") + procitano;
                        n.Uputstvo = n.Tekst; n.Detalj = ""; n.Primer = ""; n.Dopuna = ""; n.Pogresno = ""; n.DopunaRedovi = null;
                        n.Tezina = Tezina.Info; n.SamoInterno = true;
                        // v3.5.0 (R-L572): GREŠKA na nepouzdanoj neprioritetnoj rubrici ostaje INTERNO, bez ručne provere lista (B4); sporna (D3.4) i prioritetna – ručna provera
                        if (sporna || (Citanje.LokalniCitac.PrioritetneRubrike.Contains(rid) && !BezRucneProvere.Contains(rid))) rl.ZaRucnuProveru = true;
                    }
                }
                E3();
                rl.Nalazi = SpojiPoRubrici(rl.Nalazi);
                E3();
                // v3.1 (3.0.6 tačka 3.8): isti list u više kopija – nalazi su prijavljeni jednom
                if (rl.IstiListKopija > 1)
                {
                    var tk = u.Engleski ? "The same consignment note in " + rl.IstiListKopija + " copies – findings are reported once."
                                        : "Isti list u " + rl.IstiListKopija + " kopij" + (rl.IstiListKopija <= 4 ? "e" : "a") + " – nalazi su prijavljeni jednom.";
                    rl.Nalazi.Add(new Nalaz { Pravilo = "KOPIJE", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tk, Uputstvo = tk, SamoInterno = true, Kljuc = "kopije" });
                }
                // v2.9.2 (1): ponuda nije proverena (baza nedostupna) – pošiljaocu ništa dok se platilac ne proveri
                if (rl.Nalazi.Any(x => x.Kljuc == "ponuda-baza")) rl.ZaRucnuProveru = true;
                // v2.9.2 (3.5): kontrola pre slanja – svaka reč koju PDF primer dopisuje mora biti iz dokumenta, X šablon ili iz rečnika
                // primera; inače se dopuna ne upisuje, a izveštaj ide samo INTERNO (ručna provera)
                foreach (var n in rl.Nalazi.Where(x => !x.SamoInterno && !string.IsNullOrEmpty(x.Dopuna)).ToList())
                {
                    List<string> strane;
                    try { strane = Dopune.NepoznateReci(n, k); }
                    catch (Exception ex) { log?.Upozorenje("Kontrola dopune (" + n.Pravilo + ") nije izvršena: " + ex.Message); continue; }
                    if (strane.Count == 0) continue;
                    var tekst = "PDF primer: dopuna u r" + n.Rubrika + " „" + n.Dopuna + "“ sadrži reči kojih nema u dokumentu ni u rečniku primera ("
                                + string.Join(", ", strane) + ") – nije upisana; ručna provera pre odgovora pošiljaocu.";
                    log?.Upozorenje(tekst);
                    n.Dopuna = ""; n.Pogresno = ""; n.DopunaRedovi = null; n.DopunaPoPoljima = null; n.DopunaSigurna = false;
                    rl.Nalazi.Add(new Nalaz { Pravilo = "PRIMER-KONTROLA", Rubrika = n.Rubrika, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tekst, Uputstvo = tekst, SamoInterno = true, Kljuc = "primer-kontrola|" + n.Rubrika + "|" + n.Pravilo });
                    rl.ZaRucnuProveru = true;
                }
                // v3.0.1 (2.3): samoprovera pre slanja – svaka greška/upozorenje za pošiljaoca mora imati pouzdan dokaz; inače list ide na ručnu proveru
                foreach (var bd in BezDokaza(rl))
                {
                    rez.BezDokaza.Add(rl.Oznaka + ": " + bd.Pravilo + " r" + bd.Rubrika);
                    rl.ZaRucnuProveru = true;
                }
                rez.Listovi.Add(rl);
            }
            return rez;
        }

        /// <summary>Rubrike čiji nalazi ne zavise od teksta polja (oznake X, opšti nalazi).</summary>
        private static readonly HashSet<string> BezMereTeksta = new HashSet<string>(StringComparer.Ordinal) { "–", "30", "22", "23", "62" };
        private static readonly HashSet<string> BezMerePravila = new HashSet<string>(StringComparer.Ordinal) { "CITLJIVOST", "OBRAZAC", "R62-NECITLJIVA", "NECITLJIVO-POLJE", "PRIMER-KONTROLA" };

        /// <summary>Mera čitljivosti rubrike sa lista (null ako rubrika ne postoji).</summary>
        internal static Citljivost.Mera MeraRubrike(CimList c, string rubrika, bool sken)
        {
            var r = RubrikaLista(c, rubrika);
            return r == null ? null : Citljivost.Izmeri(r, sken);
        }

        /// <summary>v3.0.1 (2.2): nalazi u nečitljivim poljima → jedna INTERNO napomena po rubrici („r7 nečitljiva – ručna provera“).</summary>
        internal static void NecitljivaPolja(RezultatLista rl, Kontekst k, bool en)
        {
            foreach (var g in rl.Nalazi.Where(n => !n.SamoInterno && (n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje)
                                                   && !BezMereTeksta.Contains(n.Rubrika ?? "–") && !BezMerePravila.Contains(n.Pravilo)).GroupBy(n => n.Rubrika).ToList())
            {
                var m = MeraRubrike(rl.Cim, g.Key, k.Ocr);
                if (m == null || !m.Necitljivo) continue;
                var pravila = string.Join(", ", g.Select(n => n.Pravilo).Distinct());
                foreach (var n in g) rl.Nalazi.Remove(n);
                var tekst = en
                    ? "Box " + g.Key + " unreadable – manual check: " + pravila + " is not reported to the sender (" + m.Razlog() + "; " + m.Opis() + "). Agent read: " + TekstRubrike(rl.Cim, g.Key)
                    : "r" + g.Key + " nečitljiva – ručna provera: " + pravila + " se ne prijavljuje pošiljaocu (" + m.Razlog() + "; " + m.Opis() + "). Agent je pročitao: " + TekstRubrike(rl.Cim, g.Key);
                Dodaj(rl.Nalazi, new Nalaz { Pravilo = "NECITLJIVO-POLJE", Rubrika = g.Key, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = tekst, Uputstvo = tekst, SamoInterno = true,
                                             Vrednost = TekstRubrike(rl.Cim, g.Key), Kljuc = "necitljivo-polje|" + g.Key });
                // v3.5.0 (R-L572 – R-L564 nije delovala jer se ručna provera postavljala ovde): samo prioritetna rubrika (B4) šalje list na ručnu proveru
                if (Citanje.LokalniCitac.PrioritetneRubrike.Contains(g.Key ?? "") && !BezRucneProvere.Contains(g.Key ?? "")) rl.ZaRucnuProveru = true;
            }
        }

        /// <summary>v3.0.1 (2.3): nalazi za pošiljaoca (greška/upozorenje, ne interno) čiji dokaz nije pouzdan (nečitljiva rubrika, prazan dokaz).</summary>
        internal static List<Nalaz> BezDokaza(RezultatLista rl)
        {
            var rez = new List<Nalaz>();
            if (rl?.Cim == null) return rez;
            var sken = rl.Dokument?.Izvor == "ocr";
            foreach (var n in rl.Nalazi.Where(n => !n.SamoInterno && (n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje)))
            {
                if (BezMereTeksta.Contains(n.Rubrika ?? "–") || BezMerePravila.Contains(n.Pravilo)) continue;
                var r = RubrikaLista(rl.Cim, n.Rubrika);
                if (r == null) continue;
                if (!Citljivost.DokazPouzdan(r.Status, r.Tekst, Citljivost.Izmeri(r, sken))) rez.Add(n);
            }
            return rez;
        }

        /// <summary>Prag pouzdanosti r62 na skenu: ispod njega (rukom upisana, kućice spornog čitanja) r62 ne određuje ništa.</summary>
        public const double PragR62 = 0.85;

        /// <summary>
        /// v2.8.4: r62 na skenu čije cifre nisu pouzdano pročitane (najmanja pouzdanost grupe cifara ispod <see cref="PragR62"/>,
        /// sporno čitanje, ili već nečitljiva) – ne koristi se za odluke. Šum oko cifara („+ gs“) ne čini r62 nepouzdanom.
        /// </summary>
        /// <summary>v3.5.0 (R-L564): interna napomena „rN nečitljiva – ručna provera“ za prioritetnu rubriku (r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62, r58a).</summary>
        internal static bool NecitljivaPrioritetna(string tekst)
        {
            var m = System.Text.RegularExpressions.Regex.Match(tekst ?? "", @"^(?:r(\d+[a-z]?) nečitljiva – ručna provera|(?:r|Box )(\d+[a-z]?) unreadable – manual check)");
            if (!m.Success) return false;
            var id = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return Citanje.LokalniCitac.PrioritetneRubrike.Contains(id) && !BezRucneProvere.Contains(id);
        }

        /// <summary>v3.6.0 (A2): prioritetne rubrike čija nečitljivost ne šalje list na ručnu proveru (r58a – pečat neutvrđen, samo INTERNO).</summary>
        internal static readonly HashSet<string> BezRucneProvere = new HashSet<string>(StringComparer.Ordinal) { "58a" };

        /// <summary>v3.5.0 (R-L562): r62 daje pun ključ lista (zemlja, stanica, preduzeće, broj).</summary>
        internal static bool PunaR62(CimList c) => Ponavljanja.KljucLista(c)?.StartsWith("r62:", StringComparison.Ordinal) == true;

        /// <summary>v3.5.0 (R-L562): r62 ne može da razlikuje dva lista iste mase – nepouzdana, ili pročitana sa skena, a nepotpuna (bez punog ključa).</summary>
        internal static bool SlabaR62ZaKopiju(CimList c) => R62Nepouzdana(c) || (c != null && c.PouzdanostStrane > 0 && c.R62 != null && c.R62.Popunjena && !PunaR62(c));

        /// <summary>v3.5.0 (R-L567): rang lista pri izboru glavnog među kopijama istih masa – 3 puna r62, 1 nepotpuna pouzdana, 0 nepouzdana.</summary>
        internal static int RangGlavnogLista(CimList c) => (SlabaR62ZaKopiju(c) ? 0 : 2) + (R62Nepouzdana(c) ? 0 : 1);

        internal static bool R62Nepouzdana(CimList c) =>
            c != null && c.PouzdanostStrane > 0 && c.R62 != null && c.R62.Popunjena
            && (c.R62.Status == StatusRubrike.Necitljivo || c.R62.NepouzdanoCitanje || c.R62.PouzdanostCifara < PragR62 || (c.R62.NesigurniDelovi?.Count ?? 0) > 0);

        /// <summary>
        /// v3.6.0 (A1): r62 je pročitana preko API-ja i prolazi proveru – zemlja (UIC), stanica 5 + kontrolna cifra (Luhn), preduzeće 4 cifre čija RICS država
        /// odgovara zemlji (1.1.3), broj otpravljanja 5–6 cifara; bez nesigurnih delova i bez spora OCR/API (D3.4).
        /// </summary>
        internal static bool R62ApiProlaziProveru(CimList c)
        {
            var r = c?.R62;
            if (r == null || !c.ApiRubrike.Contains("62") || c.SporneRubrike.Contains("62") || (r.NesigurniDelovi?.Count ?? 0) > 0) return false;
            string D(string x) => Regex.Replace(x ?? "", @"\D", "");
            var z = D(r.Zemlja); var st = D(r.Stanica); var pr = D(r.Preduzece); var br = D(r.Broj);
            if (z.Length != 2 || st.Length != 6 || pr.Length != 4 || br.Length < 5 || br.Length > 6) return false;
            if (!Baza.PosaoIzDokumenata.R62Ispravna(r)) return false;
            var drP = RicsKodovi.DrzavaPreduzeca(pr); var drZ = RicsKodovi.DrzavaUic(z);
            return drP != null && drZ != null && string.Equals(drP, drZ, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Označava r62 kao nečitljivu (status; tekst ostaje za internu napomenu) i vraća ono što je agent pročitao.</summary>
        internal static string OznaciR62Necitljivu(CimList c)
        {
            var r = c.R62;
            var procitano = string.Join(" / ", new[] { r.Zemlja, r.Stanica, r.Preduzece, r.Broj }.Select(x => string.IsNullOrWhiteSpace(x) ? "?" : x.Trim()));
            if (procitano.Replace("?", "").Replace("/", "").Trim().Length == 0) procitano = Regex.Replace(r.Tekst ?? "", @"\s+", " ").Trim();
            // samo za odluke (status i prikaz ostaju; postojeća pravila r62 rade kao ranije)
            r.NepouzdanaZaOdluke = true;
            return procitano;
        }

        /// <summary>
        /// r58a (ugovorni prevoznik) koja približno odgovara poznatim podacima KP (naziv, UIC 3212, adresa – i kada je pečat
        /// pokvario OCR): rubrika je ispravna i dobija tačne podatke KP.
        /// </summary>
        internal static void PoznatiPodaciKp(CimList c, PraviloKp kp)
        {
            var r = c.R58a;
            if (r == null || string.IsNullOrWhiteSpace(r.Tekst) || !kp.JePoznatKp(r.Tekst)) return;
            // Pouzdano pročitana rubrika (šifra 3212 i jasno drugi naziv) se ne prepisuje – KP2 mora da prijavi pogrešan naziv.
            if (r.Status == StatusRubrike.Popunjeno && kp.JeKpSifra(r.Sifra) && r.Pouzdanost >= 0.8
                && !string.IsNullOrWhiteSpace(r.Naziv) && !kp.JeKpNaziv(r.Naziv) && !kp.JePoznatKp(r.Naziv)) return;
            r.Sifra = kp.Uic; r.Naziv = kp.Naziv; r.Adresa = kp.Adresa; r.Potpis = true;
            r.Status = StatusRubrike.Popunjeno; r.Pouzdanost = Math.Max(r.Pouzdanost, 0.9);
            r.Tekst = kp.Uic + " " + kp.Naziv + ", " + kp.Adresa;
        }

        /// <summary>
        /// Jedan nalaz = jedan red (v2.7.1): spajaju se samo pogoci ISTOG pravila u istoj rubrici i iste težine (npr. dve NHM šifre);
        /// različita pravila iste rubrike su posebni redovi. Opšti nalazi (bez rubrike) i preporuke se ne ponavljaju.
        /// </summary>
        internal static List<Nalaz> SpojiPoRubrici(List<Nalaz> nalazi)
        {
            var rez = new List<Nalaz>();
            foreach (var n in nalazi)
            {
                var prvi = n.Rubrika == "–" || n.Tezina == Tezina.Preporuka || n.Tezina == Tezina.Info
                    ? rez.FirstOrDefault(x => x.Tezina == n.Tezina && x.Tekst == n.Tekst)
                    : rez.FirstOrDefault(x => x.Rubrika == n.Rubrika && x.Tezina == n.Tezina && x.Pravilo == n.Pravilo && n.Pravilo != "CITLJIVOST");
                if (prvi == null) { rez.Add(n); continue; }
                if (prvi.Tekst == n.Tekst) continue;
                var dodatak = !string.IsNullOrEmpty(n.Detalj) ? n.Detalj : n.Uputstvo;
                if (!string.IsNullOrEmpty(dodatak) && !(prvi.Detalj ?? "").Contains(dodatak) && !(prvi.Uputstvo ?? "").Contains(dodatak))
                {
                    prvi.Detalj = string.IsNullOrEmpty(prvi.Detalj) ? dodatak : prvi.Detalj.TrimEnd() + (Regex.IsMatch(prvi.Detalj, @"[.!?)]$") ? " " : "; ") + dodatak;
                    prvi.Tekst = prvi.Uputstvo + " " + prvi.Detalj;
                }
                // dopuna za PDF primer: spajaju se različite dopune istog pravila u istoj rubrici
                if (string.IsNullOrEmpty(prvi.Dopuna)) { prvi.Dopuna = n.Dopuna ?? ""; prvi.Pogresno = n.Pogresno ?? ""; prvi.DopunaSigurna = n.DopunaSigurna; }
                else if (!string.IsNullOrEmpty(n.Dopuna) && prvi.Dopuna.IndexOf(n.Dopuna, StringComparison.OrdinalIgnoreCase) < 0) prvi.Dopuna += ", " + n.Dopuna;
                // svaki spojeni nalaz zadržava svoj primer ispravnog upisa
                if (string.IsNullOrEmpty(prvi.Primer)) prvi.Primer = n.Primer ?? "";
                else if (!string.IsNullOrEmpty(n.Primer) && prvi.Primer.IndexOf(n.Primer, StringComparison.OrdinalIgnoreCase) < 0) prvi.Primer += " / " + n.Primer;
                prvi.Takodje.Add(n);
                prvi.Takodje.AddRange(n.Takodje);
            }
            return rez;
        }

        /// <summary>
        /// v3.8.0 (C3, S8): završni prolaz posle svih koraka obrade (Motor, dosije, CIT 7, broj kola, API) – jedan red po
        /// (pravilo, rubrika, list, primalac). Isti problem iz više koraka ili više dokumenata (dve carinske isprave van r9, tri broja kola,
        /// šest napomena API-ja) je jedan red sa spojenim detaljima; težina reda je najveća u grupi, pa isti list nikad nema isto pravilo
        /// u istoj rubrici sa dve težine. Red za pošiljaoca i interni red istog pravila ostaju posebni (interni je dopuna, ne ide pošiljaocu).
        /// </summary>
        internal static List<Nalaz> Dedupliciraj(List<Nalaz> nalazi)
        {
            var rez = new List<Nalaz>();
            foreach (var n in nalazi ?? new List<Nalaz>())
            {
                // v3.8.4 (B7): zahtev za SDS je jedan red po robi (UN + NHM)
                if ((n.Pravilo ?? "").StartsWith("SDS-", StringComparison.Ordinal)) { if (!rez.Any(x => x.Pravilo == n.Pravilo && x.Tekst == n.Tekst)) rez.Add(n); continue; }
                var prvi = rez.FirstOrDefault(x => x.Pravilo == n.Pravilo && x.Rubrika == n.Rubrika && x.SamoInterno == n.SamoInterno);
                if (prvi == null) { rez.Add(n); continue; }
                if (Tezina.Red(n.Tezina) > Tezina.Red(prvi.Tezina)) prvi.Tezina = n.Tezina;
                prvi.Ublazeno = prvi.Ublazeno && n.Ublazeno;
                // ključ „ponuda-baza“ (ponuda nije proverena – mail se ponavlja) ne sme da nestane u spojenom redu
                if (n.Kljuc == "ponuda-baza") prvi.Kljuc = n.Kljuc;
                var dodatak = DodatakNalaza(n);
                if (dodatak.Length > 0 && (prvi.Tekst ?? "").IndexOf(dodatak, StringComparison.Ordinal) < 0)
                {
                    string Spoj(string a) => string.IsNullOrEmpty(a) ? dodatak : a.TrimEnd() + (Regex.IsMatch(a.TrimEnd(), @"[.!?)“""]$") ? " " : "; ") + dodatak;
                    if (string.IsNullOrEmpty(prvi.Uputstvo)) { prvi.Tekst = Spoj(prvi.Tekst); if (!string.IsNullOrEmpty(prvi.Detalj)) prvi.Detalj = Spoj(prvi.Detalj); }
                    else { prvi.Detalj = Spoj(prvi.Detalj); prvi.Tekst = prvi.Uputstvo + " " + prvi.Detalj; }
                }
                if (string.IsNullOrEmpty(prvi.Dopuna)) { prvi.Dopuna = n.Dopuna ?? ""; prvi.Pogresno = n.Pogresno ?? ""; prvi.DopunaSigurna = n.DopunaSigurna; }
                else if (!string.IsNullOrEmpty(n.Dopuna) && prvi.Dopuna.IndexOf(n.Dopuna, StringComparison.OrdinalIgnoreCase) < 0) prvi.Dopuna += ", " + n.Dopuna;
                if (string.IsNullOrEmpty(prvi.Primer)) prvi.Primer = n.Primer ?? "";
                else if (!string.IsNullOrEmpty(n.Primer) && prvi.Primer.IndexOf(n.Primer, StringComparison.OrdinalIgnoreCase) < 0) prvi.Primer += " / " + n.Primer;
                prvi.Takodje.Add(n);
                prvi.Takodje.AddRange(n.Takodje ?? new List<Nalaz>());
            }
            return rez;
        }

        /// <summary>Šta nalaz dodaje uz prvi red istog pravila: konkretan detalj, ili tekst bez opšteg uputstva (koje je isto).</summary>
        private static string DodatakNalaza(Nalaz n)
        {
            if (!string.IsNullOrWhiteSpace(n.Detalj)) return n.Detalj.Trim();
            var t = (n.Tekst ?? "").Trim();
            var u = (n.Uputstvo ?? "").Trim();
            if (u.Length > 0 && t.StartsWith(u, StringComparison.Ordinal)) return t.Substring(u.Length).Trim();
            return t;
        }

        /// <summary>v3.8.0 (C3): završni prolaz nad svim listovima provere.</summary>
        internal static void Dedupliciraj(RezultatProvere r)
        {
            if (r?.Listovi == null) return;
            foreach (var l in r.Listovi) l.Nalazi = Dedupliciraj(l.Nalazi);
        }

        /// <summary>Pravila sa težinom (koja nešto proveravaju) za koja nema implementacije. Fakultativne rubrike bez težine se ne broje.</summary>
        public static List<string> NijeImplementirano(PravilaSkup p) =>
            p.Sva.Where(d => d.Json["severity"] != null && !Provere.Sve.ContainsKey(d.Id)).Select(d => d.Id).ToList();

        /// <summary>Tekst rubrike sa lista ("16" → R16, "58a" → R58a), skraćen za tabelu.</summary>
        internal static Rubrika RubrikaLista(CimList c, string rubrika)
        {
            if (c == null || string.IsNullOrEmpty(rubrika) || !Regex.IsMatch(rubrika, @"^\d+[a-z]?$")) return null;
            return typeof(CimList).GetProperty("R" + rubrika)?.GetValue(c) as Rubrika;
        }

        internal static string TekstRubrike(CimList c, string rubrika)
        {
            var r = RubrikaLista(c, rubrika);
            if (r == null) return "";
            if (r.Status == StatusRubrike.Necitljivo) return "nečitljivo";
            if (r.Status == StatusRubrike.Oznake) { var o = Regex.Replace(r.Tekst ?? "", @"\s*\n\s*", " / ").Trim(); return o.Length > 140 ? o.Substring(0, 137) + "…" : o; }
            if (!r.Popunjena) return "";
            var t = Regex.Replace(r.Tekst ?? "", @"\s*\n\s*", " / ");
            t = Regex.Replace(t, @"\s{2,}", " ").Trim();
            // v3.3.4 (registar R-E063): ćirilično „КР“ (OCR čita latinično KP ćirilicom, i mešano „КP“/„KР“) se u prikazu upisane vrednosti
            // dopunjuje latinicom – „КР (KP)“; latinično „KP“ ostaje kako je
            t = Regex.Replace(t, @"(?<![\p{L}\d])(?:К[РP]|KР)(?![\p{L}\d])(?!\s*\(KP\))", m => m.Value + " (KP)");
            return t.Length > 140 ? t.Substring(0, 137) + "…" : t;
        }

        private Nalaz Napravi(PraviloDef def, Pogodak pg, bool en, CimList cim = null)
        {
            var v = new Dictionary<string, string>(pg.V);
            if (!v.ContainsKey("field")) v["field"] = pg.Rubrika;
            var uputstvo = Regex.Replace(pg.Poruka ?? def.Poruka(en), @"\{(\w+)\}", m => v.TryGetValue(m.Groups[1].Value, out var x) ? x : m.Value);
            // Upisane su samo oznake obrasca bez vrednosti („Tara: … Netto: …“): konkretan opis umesto „rubrika je prazna“.
            var dodatak = pg.Dodatak;
            if (RubrikaLista(cim, pg.Rubrika)?.Status == StatusRubrike.Oznake && (string.IsNullOrEmpty(dodatak) || Regex.IsMatch(dodatak, @"^\s*\(?(rubrika je prazna|(the )?box is empty)", RegexOptions.IgnoreCase)))
                dodatak = en ? "Only the form labels are entered, without values." : "Upisane su samo oznake, bez vrednosti.";
            var tekst = uputstvo + (string.IsNullOrEmpty(dodatak) ? "" : " " + dodatak);
            return new Nalaz
            {
                Pravilo = def.Id, Rubrika = pg.Rubrika, Tezina = pg.Tezina ?? def.Tezina, TezinaPravila = pg.Tezina ?? def.Tezina, Tekst = tekst,
                Uputstvo = uputstvo, Detalj = dodatak ?? "",
                Vrednost = TekstRubrike(cim, pg.Rubrika),
                Primer = !string.IsNullOrEmpty(pg.Predlog) ? pg.Predlog : (en ? (string)def.Json["primer_en"] : null) ?? (string)def.Json["primer"] ?? "",
                Kljuc = pg.Kljuc ?? def.Id + "|" + pg.Rubrika + "|" + tekst,
                // v3.8.0 (C1): primalac iz tabele pravila (KP7-INFO, R49, R50, REC1, REC8 – samo INTERNO)
                SamoInterno = pg.SamoInterno || (bool?)def.Json["samo_interno"] == true || TabelaPravila.SamoInterno(def.Id),
                Ublazeno = pg.Ublazeno,
            };
        }

        /// <summary>Preklapanje: isti ključ = isti problem. Prikazuje se prvo pojavljivanje, ostala kao referenca; težina je najveća u grupi.</summary>
        internal static void Dodaj(List<Nalaz> lista, Nalaz n)
        {
            var prvi = lista.FirstOrDefault(x => x.Kljuc == n.Kljuc);
            if (prvi == null) { lista.Add(n); return; }
            if (prvi.Pravilo == n.Pravilo && prvi.Tekst == n.Tekst) return;
            prvi.Takodje.Add(n);
            if (Tezina.Red(n.Tezina) > Tezina.Red(prvi.Tezina)) prvi.Tezina = n.Tezina;
        }
    }

    /// <summary>Podaci za jedan list: sam list + ostali dokumenti iz istog maila.</summary>
    internal sealed class Kontekst
    {
        public readonly CimList C;
        public readonly Dokument Dok;
        public readonly UlazProvere U;
        public readonly PravilaSkup P;
        public readonly bool Kp;
        /// <summary>v3.3.14 (A2): list pre overe (bez r62) gde je KP prvi prevoznik u Srbiji – KP tovarni list.</summary>
        public readonly bool KpPrvi;
        public readonly List<Dokument> Svi;
        public readonly List<(Dokument dok, SpisakKola s)> Spiskovi;
        /// <summary>v2.8.4 (8): i prateći dokumenti iz dosijea pošiljke – SAMO za priloženost (X26/X27 „naveden u r9, a nije priložen“, X22, R18-SPISAK).</summary>
        public readonly List<Dokument> SviSaDosijeom;
        public readonly List<(Dokument dok, SpisakKola s)> SpiskoviSaDosijeom;
        public IEnumerable<Dokument> TipSaDosijeom(string tip) => SviSaDosijeom.Where(d => d.Tip == tip);
        public readonly SortedSet<string> Necitljive = new SortedSet<string>(StringComparer.Ordinal);

        public Kontekst(CimList c, Dokument dok, UlazProvere u, PravilaSkup p)
        {
            C = c; Dok = dok; U = u; P = p;
            SviSaDosijeom = u.Dokumenti;
            Svi = u.Dokumenti.Where(d => !d.IzDosijea).ToList();
            Spiskovi = Svi.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak.Select(s => (d, s))).ToList();
            SpiskoviSaDosijeom = SviSaDosijeom.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak.Select(s => (d, s))).ToList();
            // Više tovarnih listova u istom mailu: spisak iz drugog fajla sa drugim brojem otpravljanja pripada drugoj pošiljci.
            if (Svi.Where(d => TipDokumenta.JeTovarniList(d.Tip)).Sum(d => d.Cim.Count) > 1)
            {
                string Broj(Identifikacija r) => System.Text.RegularExpressions.Regex.Replace(r?.Broj ?? "", @"\D", "");
                var moj = Broj(c.R62);
                Spiskovi = Spiskovi.Where(x => x.dok.Fajl == dok?.Fajl || moj.Length == 0 || Broj(x.s.R62).Length == 0 || Broj(x.s.R62) == moj).ToList();
                // v3.3.4 (registar R-E277, 027: CUV ex256 i spisak „… train no. ex263 ….xlsx“ u istom mailu): dokument drugog voza ne pripada ovom listu
                Spiskovi = Spiskovi.Where(x => !DrugiVoz(x.dok)).ToList();
                ViseListova = true;
            }
            switch ((u.RezimKp ?? "auto").ToLowerInvariant())
            {
                case "kp": Kp = true; break;
                case "spoljni": Kp = false; break;
                // v2.8.4: nečitljiva r62 (rukom upisana na skenu) ne određuje KP tovarni list
                default: Kp = u.InterniPosiljalac || (!c.R62.NepouzdanaZaOdluke && p.Kp.JeKpSifra(c.R62.Preduzece)); break;
            }
            // v3.3.14 (A2, UID 3784 / 3807 – nacrt CIM 26G750): list pre overe (r62 prazna) na kome je KP prvi prevoznik u Srbiji je KP tovarni list
            // izričit režim („spoljni“ / „kp“) ima prednost: KP prvi prevoznik se računa samo u režimu auto
            // v3.4.0 (A1 – O1, odluka korisnika 16.12.): A2 vraćen – list pre overe sa KP kao prvim prevoznikom NIJE KP tovarni list;
            // izveštaj ide pošiljaocu (UID 3784 – R62 GREŠKA), a interno ostaje samo list sa r62 KP-a (UID 3807). Provere.KpPrviPrevoznik ostaje za kasniju odluku.
            KpPrvi = false;
        }

        /// <summary>
        /// Rubrika je pročitana dovoljno pouzdano za proveru. Ako je nečitljiva ili ispod praga pouzdanosti, beleži se
        /// upozorenje o čitljivosti i pravilo se za tu rubriku ne primenjuje.
        /// </summary>
        public bool Citljivo(Rubrika r, string broj)
        {
            if (r == null) return false;
            if (r.Status == StatusRubrike.Necitljivo || (r.Popunjena && r.Pouzdanost < U.Prag))
            {
                Necitljive.Add(broj);
                return false;
            }
            return true;
        }

        /// <summary>List je pročitan OCR-om (sken) – oznake X i cifre po kućicama se ne vide pouzdano.</summary>
        public bool Ocr => Dok?.Izvor == "ocr";

        /// <summary>v3.0.2 (2.2): znaci za vrstu dokumenta (CIM/CUV) se razilaze – pravila koja zavise od vrste se ne prijavljuju.</summary>
        public bool VrstaNesigurna;

        public IEnumerable<Dokument> Tip(string tip) => Svi.Where(d => d.Tip == tip);

        /// <summary>v3.3.4 (registar R-E277): u mailu je više tovarnih listova – priloženost se gleda po listu (dokumenti drugog voza se ne računaju).</summary>
        public bool ViseListova;

        // broj voza iz naziva fajla / teksta: „train no. ex256“, „Train no: 264F“, „voz 263“, „Zug Nr. 256“
        private static readonly System.Text.RegularExpressions.Regex VozRx = new System.Text.RegularExpressions.Regex(
            @"(?i)(?<![\p{L}])(?:train|voz|vlak|zug|tren|vonat)\s*(?:nr|no|br|broj|number|nummer|n°)?\s*[.:]?\s*(?:ex\s*)?(\d{3,6})(?!\d)", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string Voz(string t) { var m = VozRx.Match(t ?? ""); return m.Success ? m.Groups[1].Value : ""; }

        /// <summary>Broj voza ovog lista: iz naziva fajla lista, r8, r15 (prazno ako nije naveden).</summary>
        public string VozLista =>
            new[] { Voz(System.IO.Path.GetFileName((Dok?.Fajl ?? "").Split('/').Last())), Voz(C?.R8?.Tekst), Voz(C?.R15?.Tekst), Prilozi.ExcelCitac.BrojVozaIzReference(C?.R8?.Tekst ?? "") }
                .FirstOrDefault(x => x.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(x, @"^(19|20)\d{2}$")) ?? "";

        /// <summary>
        /// v3.3.4 (registar R-E277): dokument (drugi fajl) izričito navodi drugi broj voza od ovog lista – pripada drugom listu istog maila. Bez broja voza
        /// (na listu ili na dokumentu) dokument ostaje zajednički.
        /// </summary>
        public bool DrugiVoz(Dokument d)
        {
            if (d == null || Dok == null || d.Fajl == Dok.Fajl) return false;
            var moj = VozLista;
            if (moj.Length == 0) return false;
            var njegovi = new[] { Voz(System.IO.Path.GetFileName((d.Fajl ?? "").Split('/').Last())) }.Concat(d.Spisak.Select(s => s.BrojVoza ?? ""))
                .Where(x => x.Length > 0).Distinct().ToList();
            return njegovi.Count > 0 && !njegovi.Contains(moj);
        }
    }
}
