using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Izveštaj: stavke ponuda iz Larga (OP_vPonudaLargo) od zadatog datuma, sa cenom unetom u Largu i cenom po našem cenovniku.
    // Samo čitanje. Pretpostavke obračuna (ispisane u koloni „Napomena“ svakog reda):
    //  - ruta se čita iz naziva artikla (FaktureRuta), pa usluge i neprepoznati nazivi nemaju izračunatu cenu;
    //  - smer je iz načina isporuke ponude (PonNacinDobave: 5 puno, 6 prazno, 7 prazno/puno, 8 puno/prazno, 9 prazno/prazno, 10 puno/puno);
    //    bez njega 2 stanice = jedan pravac puno, 3 stanice = dva pravca puno-prazno (kao ponude 9467 i 9480);
    //  - km su komercijalni (DIUM) kad postoje, inače mrežni; cenovnik je najnoviji, Jeftina roba osim kad je NHM tarifni razred 2 (RID);
    //  - masa je količina u tonama iz stavke; kad je 0, masa iz Teksta 3 ponude („bruto težina … t“) ako je tamo tačno jedna;
    //    prazno u jednom pravcu se računa po 1600 t (PONUDA_MASA_PRAZNO_T), pa mu masa ne treba;
    //  - razlika se računa samo za EUR; na dnu je rezime po partneru.
    internal static class IzvestajLargoRepo
    {
        private sealed class ZaglavljeLarga
        {
            internal int? NacinDobave;
            internal string Tekst3;
        }

        // „bruto težina 1000 t“, „Bruto težina: 1200 t, 1,400 t, 1,600 t“: brojevi sa „t“ u 160 znakova posle reči „bruto“.
        private static readonly System.Text.RegularExpressions.Regex MasaIzTeksta =
            new System.Text.RegularExpressions.Regex(@"(\d{1,3}(?:[.,]\d{3})+|\d+)\s*t\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        internal static List<int> MaseIzTeksta(string tekst)
        {
            var mase = new List<int>();
            if (string.IsNullOrEmpty(tekst)) return mase;
            int i = tekst.IndexOf("bruto", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return mase;
            string deo = tekst.Substring(i, Math.Min(160, tekst.Length - i));
            foreach (System.Text.RegularExpressions.Match m in MasaIzTeksta.Matches(deo))
            {
                int v;
                if (int.TryParse(m.Groups[1].Value.Replace(".", "").Replace(",", ""), out v) && v > 0 && v < 10000 && !mase.Contains(v)) mase.Add(v);
            }
            return mase;
        }

        // Vuča voza preko granice (artikli „RCH VUČA VOZA SUBOTICA-SEGED“, „RCH TRACTION OF TRAIN …“) je usluga, ne relacija iz cenovnika.
        private static bool JeVuca(string naziv)
        {
            string n = (naziv ?? "").Trim().ToUpperInvariant();
            return n.StartsWith("RCH ") || n.Contains("VUČA VOZA") || n.Contains("VUCA VOZA") || n.Contains("TRACTION");
        }

        // Naziv sa dodatnim tekstom posle relacije („ŠID GR-ZEMUN 1 garnitura“, „…-DIMITROVGRAD GR osovinsko opterećenje 18t/os“):
        // reči sa kraja se skidaju (najviše 5) dok ruta ne bude cela. Ne skida se deo koji počinje sa „GR“ („ŠID GR“ bez njega je
        // druga stanica) ni deo u kome je naziv stanice („GR-BEOGRAD“): to bi promenilo relaciju, a ne skinulo opis.
        private static RutaArtikla Ruta(string relacija, Dictionary<string, List<StanicaPonude>> recnik, List<string> napomene)
        {
            RutaArtikla r = FaktureRuta.Razlozi(relacija, recnik);
            if (r.Cela || string.IsNullOrWhiteSpace(relacija)) return r;
            string[] reci = relacija.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int k = 1; k <= 5 && k < reci.Length; k++)
            {
                string[] skinuto = reci.Skip(reci.Length - k).ToArray();
                if (skinuto[0].ToUpperInvariant().StartsWith("GR")) continue;
                if (skinuto.SelectMany(x => x.Split('-')).Any(x => x.Length > 0 && recnik.ContainsKey(StationNames.Normalize(x)))) continue;
                RutaArtikla kraca = FaktureRuta.Razlozi(string.Join(" ", reci.Take(reci.Length - k)), recnik);
                if (!kraca.Cela) continue;
                napomene.Add("zanemaren dodatni tekst u nazivu: „" + string.Join(" ", reci.Skip(reci.Length - k)) + "“");
                return kraca;
            }
            return r;
        }

        // Slučaj iz načina isporuke; null kad način ne opisuje smer (kamion, železnica bez smera, prazno polje).
        private static SlucajPrevoza? SlucajIzNacina(int? nacin)
        {
            switch (nacin)
            {
                case 5: return SlucajPrevoza.JedanPravacPuno;
                case 6: return SlucajPrevoza.JedanPravacPrazno;
                case 7:
                case 8: return SlucajPrevoza.DvaPravcaPunoPrazno;
                case 9: return SlucajPrevoza.DvaPravcaPraznoPrazno;
                case 10: return SlucajPrevoza.DvaPravcaPunoPuno;
                default: return null;
            }
        }

        // Šifarnici i parametri obračuna, učitani jednom za ceo izveštaj (ponude i porudžbenice).
        internal sealed class KontekstObracuna
        {
            internal readonly PodaciObracuna Obr;
            internal readonly Dictionary<string, List<StanicaPonude>> Recnik;
            internal readonly List<KeyValuePair<string, bool?>> NhmRid = new List<KeyValuePair<string, bool?>>();

            internal KontekstObracuna()
            {
                SifarniciPonude sif = PonudeRepo.Sifarnici();
                Obr = PonudeRepo.Obracun(DateTime.Today);
                Recnik = FaktureRuta.Recnik(sif.Stanice);
                foreach (DataRow n in sif.NHM.Rows)
                    if (!n.IsNull("Broj")) NhmRid.Add(new KeyValuePair<string, bool?>(Convert.ToString(n["Broj"]).Trim(), n.IsNull("RID") ? (bool?)null : Convert.ToBoolean(n["RID"])));
            }

            // Ruta iz naziva artikla; vuča voza (RCH) nije ruta. Deo naziva koji nije tačno jedna stanica (skraćenica „DIMITROVG. GR“,
            // više stanica istog imena „PANCEVO“) zamenjuje se najbližom stanicom po nazivu (korisnik 30.11.2026); zamena piše u napomeni.
            internal RutaArtikla Ruta(string relacija, List<string> napomene)
            {
                if (JeVuca(relacija)) return new RutaArtikla();
                var prve = new List<string>();
                RutaArtikla r = IzvestajLargoRepo.Ruta(relacija, Recnik, prve);
                if (r.Cela || r.Nepoznato.Count == 0) { napomene.AddRange(prve); return r; }
                // Naziv odsečen na 35 znakova, a poslednji deo je početak dužeg naziva („…-BEOGRAD“): uzima se stanica tog dela.
                if (r.Nepoznato.Count == 1 && r.Nepoznato[0].Contains("…") && r.Stanice.Count >= 1)
                {
                    string osnova = r.Nepoznato[0].Substring(0, r.Nepoznato[0].IndexOf('…'));
                    StanicaPonude kraj = Najbliza(StationNames.Normalize(osnova));
                    if (kraj == null) { napomene.AddRange(prve); return r; }
                    var dopunjena = new RutaArtikla();
                    dopunjena.Stanice.AddRange(r.Stanice);
                    dopunjena.Stanice.Add(kraj);
                    napomene.AddRange(prve);
                    napomene.Add("naziv je možda odsečen, poslednja stanica „" + osnova + "“ uzeta kao " + kraj.Naziv);
                    return dopunjena;
                }
                var zamene = new Dictionary<string, List<StanicaPonude>>(Recnik);
                var opis = new List<string>();
                foreach (string deo in r.Nepoznato)
                {
                    StanicaPonude s = deo.Contains("…") ? null : Najbliza(StationNames.Normalize(deo));
                    if (s == null) { napomene.AddRange(prve); return r; }
                    zamene[StationNames.Normalize(deo)] = new List<StanicaPonude> { s };
                    opis.Add("„" + deo + "“ → " + s.Naziv);
                }
                var druge = new List<string>();
                RutaArtikla r2 = IzvestajLargoRepo.Ruta(relacija, zamene, druge);
                if (!r2.Cela) { napomene.AddRange(prve); return r; }
                napomene.AddRange(druge);
                napomene.Add("stanica nije prepoznata tačno, uzeta najbliža po nazivu: " + string.Join(", ", opis));
                return r2;
            }

            // Najbliža stanica po nazivu: među stanicama istog imena ona čiji je naziv najsličniji („PANCEVO“ → Pančevo …);
            // inače skraćenica (svaka reč je početak reči naziva: „dimitrovg gr“ → „dimitrovgrad gr“), pa najmanja razlika u slovima
            // (najviše petina dužine). Bez pogotka null.
            private StanicaPonude Najbliza(string kljuc)
            {
                if (kljuc.Length < 3) return null;
                List<StanicaPonude> isto;
                if (Recnik.TryGetValue(kljuc, out isto) && isto.Count > 0)
                    return isto.OrderBy(s => Razlika(kljuc, StationNames.Normalize(s.Naziv))).ThenBy(s => s.Naziv.Length).ThenBy(s => s.ID).First();
                string[] reci = kljuc.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var jedne = Recnik.Where(kv => kv.Value.Count == 1).ToList();
                List<KeyValuePair<string, List<StanicaPonude>>> skracenice = jedne.Where(kv =>
                {
                    string[] rk = kv.Key.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    return rk.Length == reci.Length && rk.Zip(reci, (a, b) => a.StartsWith(b, StringComparison.Ordinal)).All(x => x);
                }).ToList();
                if (skracenice.Count > 0)
                    return skracenice.OrderBy(kv => Razlika(kljuc, kv.Key)).ThenBy(kv => kv.Key.Length).First().Value[0];
                // Naziv je početak naziva više stanica („pancevo“ → Pančevo glavna, varoš, strelište…): glavna, inače najkraći naziv.
                List<KeyValuePair<string, List<StanicaPonude>>> pocetak = jedne.Where(kv => kv.Key.StartsWith(kljuc + " ", StringComparison.Ordinal)).ToList();
                if (pocetak.Count > 0)
                    return pocetak.OrderBy(kv => kv.Key.EndsWith(" glavna", StringComparison.Ordinal) ? 0 : 1).ThenBy(kv => kv.Key.Length).First().Value[0];
                // Stanica u Crnoj Gori: naša mreža i cenovnik idu do granice, najbliža je Vrbnica gr.
                List<StanicaPonude> vrbnica;
                if (CrnaGora.Contains(kljuc) && Recnik.TryGetValue("vrbnica gr", out vrbnica) && vrbnica.Count == 1) return vrbnica[0];
                int granica = Math.Max(1, kljuc.Length / 5);
                KeyValuePair<string, List<StanicaPonude>> naj = jedne.Select(kv => new { kv, d = Razlika(kljuc, kv.Key) })
                    .Where(x => x.d <= granica).OrderBy(x => x.d).ThenBy(x => x.kv.Key.Length).Select(x => x.kv).FirstOrDefault();
                return naj.Key == null ? null : naj.Value[0];
            }

            private static readonly HashSet<string> CrnaGora = new HashSet<string> { "luka bar", "bar", "podgorica", "bijelo polje", "kolasin", "niksic", "mojkovac" };

            // Broj slova koja treba promeniti, dodati ili izbaciti (Levenštajn).
            private static int Razlika(string a, string b)
            {
                var d = new int[b.Length + 1];
                for (int j = 0; j <= b.Length; j++) d[j] = j;
                for (int i = 1; i <= a.Length; i++)
                {
                    int prethodni = d[0];
                    d[0] = i;
                    for (int j = 1; j <= b.Length; j++)
                    {
                        int t = d[j];
                        d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prethodni + (a[i - 1] == b[j - 1] ? 0 : 1));
                        prethodni = t;
                    }
                }
                return d[b.Length];
            }
        }

        // Rezultat obračuna jedne stavke; Cena je null kad se ne može izračunati (razlog je u napomenama).
        internal sealed class ObracunStavke
        {
            internal decimal? Masa, Km, Koeficijent, Cena;
            internal string Osnova, SlucajTekst;
        }

        // Parovi A-B / B-A u istom dokumentu (po dve stanice, ista masa ili bez mase): stavka → (1 = prvi pravac, 2 = povratak; druga stavka para).
        internal static Dictionary<T, Tuple<int, T>> Parovi<T>(IEnumerable<T> stavke, Func<T, int> dokument, Func<T, int> rb, Func<T, RutaArtikla> ruta, Func<T, decimal?> masa)
            where T : class
        {
            var parovi = new Dictionary<T, Tuple<int, T>>();
            foreach (IGrouping<int, T> g in stavke.GroupBy(dokument))
            {
                List<T> dve = g.Where(r => ruta(r).Cela && ruta(r).Stanice.Count == 2).OrderBy(rb).ToList();
                foreach (T a in dve)
                {
                    if (parovi.ContainsKey(a)) continue;
                    decimal ma = masa(a) ?? 0;
                    T b = dve.FirstOrDefault(x => !x.Equals(a) && !parovi.ContainsKey(x)
                        && ruta(x).Stanice[0].ID == ruta(a).Stanice[1].ID && ruta(x).Stanice[1].ID == ruta(a).Stanice[0].ID
                        && (ma <= 0 || (masa(x) ?? 0) <= 0 || (masa(x) ?? 0) == ma));
                    if (b == null) continue;
                    parovi[a] = Tuple.Create(1, b);
                    parovi[b] = Tuple.Create(2, a);
                }
            }
            return parovi;
        }

        // Cena jedne stavke po cenovniku. nacin: način isporuke (5–10 daje smer); tekst3: tekst dokumenta za masu kad je stavka nema;
        // deoPara: 0 bez para, 1 prvi pravac, 2 povratak; masaPara: masa druge stavke para. Napomene se dopisuju u listu.
        internal static ObracunStavke Obracunaj(KontekstObracuna k, string relacija, RutaArtikla ruta, decimal? masa, int? nacin, string tekst3,
            string nhm, DateTime datum, int deoPara, decimal? masaPara, List<string> napomene)
        {
            PodaciObracuna obr = k.Obr;
            var rez = new ObracunStavke();
            bool vuca = JeVuca(relacija);
            // Slučaj: iz načina isporuke, a bez njega po broju stanica (pretpostavka, piše se u napomeni).
            SlucajPrevoza? izNacina = SlucajIzNacina(nacin);
            SlucajPrevoza slucaj = izNacina ?? CenovnikObracun.Slucaj(ruta.Stanice.Count == 3, true, false);
            // Razdvojena stavka (deo para A-B / B-A) sa dva pravca: puno-puno je jedan pravac puno (2/3 po pravcu),
            // puno-prazno i prazno-puno su delovi 2/3 i 1/3 (pun pravac je prvi kod načina 8, drugi kod načina 7).
            bool razdvojen = deoPara != 0 && (nacin == 7 || nacin == 8 || nacin == 10);
            bool deoPun = false;
            if (razdvojen)
            {
                if (nacin == 10) { slucaj = SlucajPrevoza.JedanPravacPuno; razdvojen = false; napomene.Add("puno-puno odvojeno po pravcima: 2/3 po pravcu"); }
                else
                {
                    deoPun = nacin == 8 ? deoPara == 1 : deoPara == 2;
                    decimal mp = masaPara ?? 0;
                    if ((!masa.HasValue || masa.Value <= 0) && mp > 0) { masa = mp; napomene.Add("masa iz druge stavke para"); }
                }
            }
            bool prazanJedan = slucaj == SlucajPrevoza.JedanPravacPrazno;
            // Masa 0 u stavci: iz teksta dokumenta, ako je tamo tačno jedna masa.
            if (ruta.Cela && (!masa.HasValue || masa.Value <= 0) && !prazanJedan)
            {
                List<int> iz = MaseIzTeksta(tekst3);
                if (iz.Count == 1) { masa = iz[0]; napomene.Add("masa iz teksta ponude"); }
                else if (iz.Count > 1) napomene.Add("u tekstu ponude više masa (" + string.Join(", ", iz) + " t), stavka nema svoju");
            }
            rez.Masa = masa;

            if (vuca) napomene.Add("usluga vuče voza (RCH), nije relacija iz cenovnika");
            else if (!ruta.Cela) napomene.Add(ruta.Stanice.Count == 0 && ruta.Nepoznato.Count == 0 ? "nije ruta (usluga)" : "ruta nije prepoznata: " + ruta.Opis);
            else if (ruta.Stanice.Count > 3) napomene.Add("više od 3 stanice u nazivu");
            else if (slucaj == SlucajPrevoza.DvaPravcaPraznoPrazno) napomene.Add("način isporuke prazno/prazno: cene nema");
            else if (!prazanJedan && (!masa.HasValue || masa.Value <= 0)) napomene.Add("stavka nema masu (t)");
            else
            {
                FaktureRuta.Km(ruta, obr.Mreza, obr.Kom);
                bool kom = ruta.KmKom.HasValue;
                rez.Km = kom ? ruta.KmKom : ruta.KmMreza;
                rez.Osnova = kom ? PonudaStavkaOP.OsnovKomercijalni : PonudaStavkaOP.OsnovMrezni;
                if (!kom) napomene.Add("nema komercijalnog km, uzet mrežni");
                bool dvaPravca = slucaj != SlucajPrevoza.JedanPravacPuno && slucaj != SlucajPrevoza.JedanPravacPrazno;
                if (!izNacina.HasValue) napomene.Add("smer pretpostavljen (način isporuke ne kaže puno/prazno)");
                else if (!razdvojen && deoPara == 0 && dvaPravca != (ruta.Stanice.Count == 3))
                    napomene.Add(dvaPravca ? "način isporuke kaže dva pravca, a naziv ima dve stanice: računato tamo i nazad" : "način isporuke kaže jedan pravac, a naziv ima tri stanice: računat prvi pravac");
                rez.SlucajTekst = razdvojen
                    ? CenovnikObracun.OpisSlucaja(SlucajPrevoza.DvaPravcaPunoPrazno) + ", razdvojeno: " + (deoPara == 1 ? "prvi pravac " : "povratak ") + (deoPun ? "puno" : "prazno")
                    : CenovnikObracun.OpisSlucaja(slucaj);

                bool jeRid = false;
                string cifre = new string((nhm ?? "").Where(char.IsDigit).ToArray());
                KeyValuePair<string, bool?> pogodak = cifre.Length >= 4
                    ? k.NhmRid.FirstOrDefault(x => x.Key.StartsWith(cifre, StringComparison.Ordinal) || cifre.StartsWith(x.Key, StringComparison.Ordinal))
                    : default(KeyValuePair<string, bool?>);
                // Nepoznat broj kraći od 8 cifara („10“, „72“) dopunjava se nulama do 8 (korisnik 30.11.2026): „10“ → „10000000“.
                if (pogodak.Key == null && cifre.Length > 0 && cifre.Length < 8)
                {
                    string dopunjen = cifre.PadRight(8, '0');
                    pogodak = k.NhmRid.FirstOrDefault(x => x.Key == dopunjen);
                    if (pogodak.Key != null)
                    {
                        napomene.Add("NHM " + cifre + " dopunjen nulama: " + dopunjen);
                        // Red poglavlja u tmpNHM nema tarifni razred: važi razred podpozicija kad je svima isti.
                        if (!pogodak.Value.HasValue)
                        {
                            List<bool> razredi = k.NhmRid.Where(x => x.Value.HasValue && x.Key.StartsWith(cifre, StringComparison.Ordinal)).Select(x => x.Value.Value).Distinct().ToList();
                            if (razredi.Count == 1)
                            {
                                pogodak = new KeyValuePair<string, bool?>(dopunjen, razredi[0]);
                                napomene.Add("tarifni razred iz podpozicija (" + (razredi[0] ? "RID" : "nije RID") + ")");
                            }
                            else if (razredi.Count > 1) napomene.Add("podpozicije NHM " + cifre + " imaju i RID i ne-RID");
                        }
                    }
                }
                if (pogodak.Key == null) napomene.Add("NHM nepoznat, cenovnik Jeftina roba");
                else if (!pogodak.Value.HasValue) napomene.Add("NHM bez tarifnog razreda, cenovnik Jeftina roba");
                else jeRid = pogodak.Value.Value;

                // Prazno u jednom pravcu: cena za 1600 t (parametar), bez obzira na masu.
                int? masaZaCenu = prazanJedan ? obr.MasaPrazno(datum) : (int?)null;
                int masaT = masa.HasValue && masa.Value > 0 ? (int)Math.Ceiling(masa.Value) : 0;
                ObracunCene o;
                if (razdvojen)
                {
                    // Delovi puno-prazno iste mase: pun 2/3, prazan 1/3 koeficijenta puno-prazno; prazan deo je cela cena minus pun.
                    CenovnikPodaci cen = obr.Cenovnik(jeRid);
                    string osn = rez.Osnova;
                    decimal? kmZaCenu = rez.Km;
                    Func<decimal?, string, ObracunCene> obracun = (kf, opis) =>
                        CenovnikObracun.IzracunajPoOsnovi(osn, kmZaCenu, null, masaT, cen, SlucajPrevoza.DvaPravcaPunoPrazno, kf, null, opis);
                    ObracunCene[] delovi = CenovnikObracun.Razdvoji(obracun, obr.Koeficijent(SlucajPrevoza.DvaPravcaPunoPrazno, datum),
                        obr.KoeficijentDela(true, datum), obr.KoeficijentDela(false, datum), nacin == 8);
                    o = delovi[deoPara - 1];
                }
                else o = CenovnikObracun.IzracunajPoOsnovi(rez.Osnova, rez.Km, null, masaT, obr.Cenovnik(jeRid), slucaj, obr.Koeficijent(slucaj, datum), masaZaCenu);
                rez.Koeficijent = o.Koeficijent.HasValue ? Math.Round(o.Koeficijent.Value, 4) : (decimal?)null;
                if (o.Cena.HasValue) rez.Cena = o.Cena; else napomene.Add(o.Greska ?? "cena nije izračunata");
                napomene.AddRange(o.Upozorenja);
                if (prazanJedan) napomene.Add("prazno: cena za " + masaZaCenu + " t");
                if (jeRid) napomene.Add("RID");
            }
            return rez;
        }

        internal static DataTable Napravi(DateTime od)
        {
            var k = new KontekstObracuna();

            DataTable stavke;
            var zaglavlja = new Dictionary<int, ZaglavljeLarga>();
            using (var c = Db.Open())
            {
                stavke = Db.Table(c, null,
                    "SELECT PonStPon, Datum, Partner, RB, ArtikalSifra, Relacija, Masa, Cena, Valuta, NHM FROM planiranje.OP_vPonudaLargo WHERE Datum >= @od ORDER BY PonStPon, RB",
                    "@od", od.Date);
                // Način isporuke i Tekst 3 ponude (samo čitanje dbo.Ponudba); bez kolona ostaje pretpostavka po broju stanica.
                List<int> brojevi = stavke.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["PonStPon"])).Distinct().ToList();
                if (brojevi.Count > 0)
                    foreach (DataRow z in Db.Table(c, null,
                        "IF COL_LENGTH(N'dbo.Ponudba', N'PonNacinDobave') IS NOT NULL AND COL_LENGTH(N'dbo.Ponudba', N'PonOpomba3') IS NOT NULL " +
                        "SELECT PonStPon, PonNacinDobave, CAST(PonOpomba3 AS nvarchar(4000)) AS Tekst3 FROM dbo.Ponudba WHERE PonStPon IN (" + string.Join(",", brojevi) + ") " +
                        "ELSE SELECT CAST(NULL AS int) AS PonStPon, CAST(NULL AS int) AS PonNacinDobave, CAST(NULL AS nvarchar(4000)) AS Tekst3 WHERE 1 = 0").Rows)
                        zaglavlja[Convert.ToInt32(z["PonStPon"])] = new ZaglavljeLarga
                        {
                            NacinDobave = z.IsNull("PonNacinDobave") ? (int?)null : Convert.ToInt32(z["PonNacinDobave"]),
                            Tekst3 = z.IsNull("Tekst3") ? null : Convert.ToString(z["Tekst3"])
                        };
            }

            var t = new DataTable("Izvestaj");
            t.Columns.Add("Ponuda", typeof(int));
            t.Columns.Add("Datum", typeof(DateTime));
            t.Columns.Add("Platilac", typeof(string));
            t.Columns.Add("Stavka", typeof(int));
            t.Columns.Add("Artikal", typeof(string));
            t.Columns.Add("Relacija", typeof(string));
            t.Columns.Add("NHM", typeof(string));
            t.Columns.Add("Masa t", typeof(decimal));
            t.Columns.Add("Km", typeof(decimal));
            t.Columns.Add("Osnova km", typeof(string));
            t.Columns.Add("Slučaj", typeof(string));
            t.Columns.Add("Koef.", typeof(decimal));
            t.Columns.Add("Cena uneta", typeof(decimal));
            t.Columns.Add("Valuta", typeof(string));
            t.Columns.Add("Cena izračunata", typeof(decimal));
            t.Columns.Add("Razlika", typeof(decimal));
            t.Columns.Add("Razlika %", typeof(decimal));
            t.Columns.Add("Napomena", typeof(string));

            // Ruta svake stavke unapred, da bi se prepoznale razdvojene stavke: u ponudi sa dva pravca dve stavke iste ponude
            // sa rutom A-B i B-A (po dve stanice) su dva dela jednog prevoza (pun 2/3, prazan 1/3; puno-puno 2/3 po pravcu).
            var rute = new Dictionary<DataRow, RutaArtikla>();
            var napomeneRute = new Dictionary<DataRow, List<string>>();
            foreach (DataRow s in stavke.Rows)
            {
                var n = new List<string>();
                rute[s] = k.Ruta(Tekst(s, "Relacija"), n);
                napomeneRute[s] = n;
            }
            Dictionary<DataRow, Tuple<int, DataRow>> parovi = Parovi(stavke.Rows.Cast<DataRow>(), r => Convert.ToInt32(r["PonStPon"]),
                r => Convert.ToInt32(r["RB"]), r => rute[r], r => Dec(r, "Masa"));

            foreach (DataRow s in stavke.Rows)
            {
                var napomene = new List<string>(napomeneRute[s]);
                string relacija = Tekst(s, "Relacija");
                decimal? uneta = Dec(s, "Cena");
                string valuta = Tekst(s, "Valuta"), nhm = Tekst(s, "NHM");

                int brojPonude = Convert.ToInt32(s["PonStPon"]);
                ZaglavljeLarga zag;
                zaglavlja.TryGetValue(brojPonude, out zag);
                DateTime datum = Convert.ToDateTime(s["Datum"]);
                Tuple<int, DataRow> par;
                parovi.TryGetValue(s, out par);

                ObracunStavke o = Obracunaj(k, relacija, rute[s], Dec(s, "Masa"), zag == null ? null : zag.NacinDobave, zag == null ? null : zag.Tekst3,
                    nhm, datum, par == null ? 0 : par.Item1, par == null ? null : Dec(par.Item2, "Masa"), napomene);
                decimal? izracunata = o.Cena;

                decimal? razlika = null, procenat = null;
                if (uneta.HasValue && izracunata.HasValue)
                {
                    if (!string.Equals(valuta, "EUR", StringComparison.OrdinalIgnoreCase)) napomene.Add("valuta nije EUR, razlika se ne računa");
                    else
                    {
                        razlika = uneta.Value - izracunata.Value;
                        if (izracunata.Value != 0) procenat = Math.Round(razlika.Value / izracunata.Value * 100m, 1);
                    }
                }

                t.Rows.Add(brojPonude, datum, Tekst(s, "Partner"), Convert.ToInt32(s["RB"]), Tekst(s, "ArtikalSifra"), relacija, nhm,
                    (object)o.Masa ?? DBNull.Value, (object)o.Km ?? DBNull.Value, Osnova(o.Osnova),
                    (object)o.SlucajTekst ?? DBNull.Value, (object)o.Koeficijent ?? DBNull.Value, (object)uneta ?? DBNull.Value, valuta, (object)izracunata ?? DBNull.Value,
                    (object)razlika ?? DBNull.Value, (object)procenat ?? DBNull.Value, string.Join("; ", napomene));
            }
            DodajRezime(t);
            return t;
        }

        // Rezime na dnu: ukupno, koliko ima izračunatu cenu i koliko je uporedivo (EUR), pa po partneru prosečna i najveća razlika.
        // Redovi rezimea nemaju broj ponude; Platilac je „REZIME“ ili partner, objašnjenje je u Napomeni.
        private static void DodajRezime(DataTable t)
        {
            List<DataRow> stavke = t.Rows.Cast<DataRow>().ToList();
            Func<DataRow, string, decimal?> dec = (r, k) => r.IsNull(k) ? (decimal?)null : Convert.ToDecimal(r[k]);
            List<DataRow> uporedive = stavke.Where(r => !r.IsNull("Razlika")).ToList();
            int saCenom = stavke.Count(r => !r.IsNull("Cena izračunata"));
            t.Rows.Add(DBNull.Value, DBNull.Value, "REZIME", stavke.Count, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                "stavki: " + stavke.Count + "; sa izračunatom cenom: " + saCenom + "; uporedivo (EUR): " + uporedive.Count
                + "; ponuda: " + stavke.Select(r => r["Ponuda"]).Distinct().Count());
            foreach (var g in uporedive.GroupBy(r => Convert.ToString(r["Platilac"])).OrderByDescending(x => x.Count()).ThenBy(x => x.Key))
            {
                decimal prosek = Math.Round(g.Average(r => dec(r, "Razlika").Value), 0);
                List<decimal> procenti = g.Where(r => !r.IsNull("Razlika %")).Select(r => dec(r, "Razlika %").Value).ToList();
                object prosekPct = procenti.Count > 0 ? (object)Math.Round(procenti.Average(), 1) : DBNull.Value;
                DataRow najveca = g.OrderByDescending(r => Math.Abs(dec(r, "Razlika").Value)).First();
                t.Rows.Add(DBNull.Value, DBNull.Value, g.Key, g.Count(), DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                    DBNull.Value, DBNull.Value, "EUR", DBNull.Value, prosek, prosekPct,
                    "rezime partnera: " + g.Count() + " uporedivih stavki; prosečna razlika " + prosek.ToString("N0") + " EUR"
                    + (prosekPct == DBNull.Value ? "" : " (" + ((decimal)prosekPct).ToString("0.0") + "%)")
                    + "; najveća " + dec(najveca, "Razlika").Value.ToString("N0") + " EUR u ponudi " + najveca["Ponuda"] + "/" + najveca["Stavka"]);
            }
        }

        // CSV za Excel: UTF-8 sa BOM, separator „;“, decimalni zarez.
        internal static void UpisiCsv(DataTable t, string putanja)
        {
            CultureInfo sr;
            try { sr = new CultureInfo("sr-Latn-RS"); } catch (CultureNotFoundException) { sr = new CultureInfo("hr-HR"); }
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", t.Columns.Cast<DataColumn>().Select(c => Navodnici(c.ColumnName))));
            foreach (DataRow r in t.Rows)
                sb.AppendLine(string.Join(";", t.Columns.Cast<DataColumn>().Select(c =>
                {
                    object v = r[c];
                    if (v == DBNull.Value) return "";
                    if (v is DateTime) return ((DateTime)v).ToString("dd.MM.yyyy");
                    if (v is decimal) return ((decimal)v).ToString("0.##", sr);
                    if (v is int) return ((int)v).ToString(CultureInfo.InvariantCulture);
                    return Navodnici(Convert.ToString(v));
                })));
            File.WriteAllText(putanja, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Navodnici(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        }

        internal static object Osnova(string osnova)
        {
            return osnova == null ? (object)DBNull.Value : (osnova == PonudaStavkaOP.OsnovKomercijalni ? "komercijalni" : "mrežni");
        }

        private static string Tekst(DataRow r, string k)
        {
            return r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k]).Trim() : "";
        }

        private static decimal? Dec(DataRow r, string k)
        {
            return r.Table.Columns.Contains(k) && !r.IsNull(k) ? (decimal?)Convert.ToDecimal(r[k]) : null;
        }
    }
}
