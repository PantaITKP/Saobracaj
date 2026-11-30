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

        internal static DataTable Napravi(DateTime od)
        {
            SifarniciPonude sif = PonudeRepo.Sifarnici();
            PodaciObracuna obr = PonudeRepo.Obracun(DateTime.Today);
            Dictionary<string, List<StanicaPonude>> recnik = FaktureRuta.Recnik(sif.Stanice);
            var nhmRid = new List<KeyValuePair<string, bool?>>();
            foreach (DataRow n in sif.NHM.Rows)
                if (!n.IsNull("Broj")) nhmRid.Add(new KeyValuePair<string, bool?>(Convert.ToString(n["Broj"]).Trim(), n.IsNull("RID") ? (bool?)null : Convert.ToBoolean(n["RID"])));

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
                string rel = Tekst(s, "Relacija");
                rute[s] = JeVuca(rel) ? new RutaArtikla() : Ruta(rel, recnik, n);
                napomeneRute[s] = n;
            }
            var parovi = new Dictionary<DataRow, Tuple<int, DataRow>>();   // stavka → (1 = prvi pravac, 2 = povratak; druga stavka para)
            foreach (IGrouping<int, DataRow> g in stavke.Rows.Cast<DataRow>().GroupBy(r => Convert.ToInt32(r["PonStPon"])))
            {
                List<DataRow> dve = g.Where(r => rute[r].Cela && rute[r].Stanice.Count == 2).OrderBy(r => Convert.ToInt32(r["RB"])).ToList();
                foreach (DataRow a in dve)
                {
                    if (parovi.ContainsKey(a)) continue;
                    decimal ma = Dec(a, "Masa") ?? 0;
                    DataRow b = dve.FirstOrDefault(x => x != a && !parovi.ContainsKey(x)
                        && rute[x].Stanice[0].ID == rute[a].Stanice[1].ID && rute[x].Stanice[1].ID == rute[a].Stanice[0].ID
                        && (ma <= 0 || (Dec(x, "Masa") ?? 0) <= 0 || (Dec(x, "Masa") ?? 0) == ma));
                    if (b == null) continue;
                    parovi[a] = Tuple.Create(1, b);
                    parovi[b] = Tuple.Create(2, a);
                }
            }

            foreach (DataRow s in stavke.Rows)
            {
                var napomene = new List<string>(napomeneRute[s]);
                string relacija = Tekst(s, "Relacija");
                decimal? masa = Dec(s, "Masa"), uneta = Dec(s, "Cena");
                string valuta = Tekst(s, "Valuta"), nhm = Tekst(s, "NHM");
                decimal? km = null, izracunata = null, koeficijent = null;
                string osnova = null, slucajTekst = null;

                int brojPonude = Convert.ToInt32(s["PonStPon"]);
                ZaglavljeLarga zag;
                zaglavlja.TryGetValue(brojPonude, out zag);
                DateTime datum = Convert.ToDateTime(s["Datum"]);

                bool vuca = JeVuca(relacija);
                RutaArtikla ruta = rute[s];
                // Slučaj: iz načina isporuke ponude, a bez njega po broju stanica (pretpostavka, piše se u napomeni).
                SlucajPrevoza? izNacina = SlucajIzNacina(zag == null ? null : zag.NacinDobave);
                SlucajPrevoza slucaj = izNacina ?? CenovnikObracun.Slucaj(ruta.Stanice.Count == 3, true, false);
                // Razdvojena stavka (deo para A-B / B-A) u ponudi sa dva pravca: puno-puno je jedan pravac puno (2/3 po pravcu),
                // puno-prazno i prazno-puno su delovi 2/3 i 1/3 (pun pravac je prvi kod načina 8, drugi kod načina 7).
                Tuple<int, DataRow> par;
                bool razdvojen = parovi.TryGetValue(s, out par) && (zag != null && (zag.NacinDobave == 7 || zag.NacinDobave == 8 || zag.NacinDobave == 10));
                bool deoPun = false;
                if (razdvojen)
                {
                    if (zag.NacinDobave == 10) { slucaj = SlucajPrevoza.JedanPravacPuno; razdvojen = false; napomene.Add("puno-puno odvojeno po pravcima: 2/3 po pravcu"); }
                    else
                    {
                        deoPun = zag.NacinDobave == 8 ? par.Item1 == 1 : par.Item1 == 2;
                        decimal mp = Dec(par.Item2, "Masa") ?? 0;
                        if ((!masa.HasValue || masa.Value <= 0) && mp > 0) { masa = mp; napomene.Add("masa iz druge stavke para"); }
                    }
                }
                bool prazanJedan = slucaj == SlucajPrevoza.JedanPravacPrazno;
                // Masa 0 u stavci: iz Teksta 3 ponude, ako je tamo tačno jedna masa.
                if (ruta.Cela && (!masa.HasValue || masa.Value <= 0) && !prazanJedan)
                {
                    List<int> iz = MaseIzTeksta(zag == null ? null : zag.Tekst3);
                    if (iz.Count == 1) { masa = iz[0]; napomene.Add("masa iz teksta ponude"); }
                    else if (iz.Count > 1) napomene.Add("u tekstu ponude više masa (" + string.Join(", ", iz) + " t), stavka nema svoju");
                }

                if (vuca) napomene.Add("usluga vuče voza (RCH), nije relacija iz cenovnika");
                else if (!ruta.Cela) napomene.Add(ruta.Stanice.Count == 0 && ruta.Nepoznato.Count == 0 ? "nije ruta (usluga)" : "ruta nije prepoznata: " + ruta.Opis);
                else if (ruta.Stanice.Count > 3) napomene.Add("više od 3 stanice u nazivu");
                else if (slucaj == SlucajPrevoza.DvaPravcaPraznoPrazno) napomene.Add("način isporuke prazno/prazno: cene nema");
                else if (!prazanJedan && (!masa.HasValue || masa.Value <= 0)) napomene.Add("stavka nema masu (t)");
                else
                {
                    FaktureRuta.Km(ruta, obr.Mreza, obr.Kom);
                    bool kom = ruta.KmKom.HasValue;
                    km = kom ? ruta.KmKom : ruta.KmMreza;
                    osnova = kom ? PonudaStavkaOP.OsnovKomercijalni : PonudaStavkaOP.OsnovMrezni;
                    if (!kom) napomene.Add("nema komercijalnog km, uzet mrežni");
                    bool dvaPravca = slucaj != SlucajPrevoza.JedanPravacPuno && slucaj != SlucajPrevoza.JedanPravacPrazno;
                    if (!izNacina.HasValue) napomene.Add("smer pretpostavljen (način isporuke ne kaže puno/prazno)");
                    else if (!razdvojen && !parovi.ContainsKey(s) && dvaPravca != (ruta.Stanice.Count == 3))
                        napomene.Add(dvaPravca ? "način isporuke kaže dva pravca, a naziv ima dve stanice: računato tamo i nazad" : "način isporuke kaže jedan pravac, a naziv ima tri stanice: računat prvi pravac");
                    slucajTekst = razdvojen
                        ? CenovnikObracun.OpisSlucaja(SlucajPrevoza.DvaPravcaPunoPrazno) + ", razdvojeno: " + (par.Item1 == 1 ? "prvi pravac " : "povratak ") + (deoPun ? "puno" : "prazno")
                        : CenovnikObracun.OpisSlucaja(slucaj);

                    bool jeRid = false;
                    string cifre = new string(nhm.Where(char.IsDigit).ToArray());
                    KeyValuePair<string, bool?> pogodak = cifre.Length >= 4
                        ? nhmRid.FirstOrDefault(x => x.Key.StartsWith(cifre, StringComparison.Ordinal) || cifre.StartsWith(x.Key, StringComparison.Ordinal))
                        : default(KeyValuePair<string, bool?>);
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
                        string osn = osnova;
                        decimal? kmZaCenu = km;
                        Func<decimal?, string, ObracunCene> obracun = (k, opis) =>
                            CenovnikObracun.IzracunajPoOsnovi(osn, kmZaCenu, null, masaT, cen, SlucajPrevoza.DvaPravcaPunoPrazno, k, null, opis);
                        bool prviPun = zag.NacinDobave == 8;
                        ObracunCene[] delovi = CenovnikObracun.Razdvoji(obracun, obr.Koeficijent(SlucajPrevoza.DvaPravcaPunoPrazno, datum),
                            obr.KoeficijentDela(true, datum), obr.KoeficijentDela(false, datum), prviPun);
                        o = delovi[par.Item1 - 1];
                    }
                    else o = CenovnikObracun.IzracunajPoOsnovi(osnova, km, null, masaT, obr.Cenovnik(jeRid), slucaj, obr.Koeficijent(slucaj, datum), masaZaCenu);
                    koeficijent = o.Koeficijent.HasValue ? Math.Round(o.Koeficijent.Value, 4) : (decimal?)null;
                    if (o.Cena.HasValue) izracunata = o.Cena; else napomene.Add(o.Greska ?? "cena nije izračunata");
                    napomene.AddRange(o.Upozorenja);
                    if (prazanJedan) napomene.Add("prazno: cena za " + masaZaCenu + " t");
                    if (jeRid) napomene.Add("RID");
                }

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
                    (object)masa ?? DBNull.Value, (object)km ?? DBNull.Value, osnova == null ? (object)DBNull.Value : (osnova == PonudaStavkaOP.OsnovKomercijalni ? "komercijalni" : "mrežni"),
                    (object)slucajTekst ?? DBNull.Value, (object)koeficijent ?? DBNull.Value, (object)uneta ?? DBNull.Value, valuta, (object)izracunata ?? DBNull.Value,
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
