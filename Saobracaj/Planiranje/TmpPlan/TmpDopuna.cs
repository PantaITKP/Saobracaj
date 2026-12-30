using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Ono što se na zadatke dodaje posle rasporeda: opis mase, upozorenja, predlozi manevre, stajanja, i preračun posle ručne izmene.
    internal static class TmpDopuna
    {
        internal const string ZastoRezi = "Zašto reži: ", BezEtd = "ETD nije upisan – proveriti da li su kola spremna";

        internal static void Zadatak(ZadatakPlana z, PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpVucnaMoc moc)
        {
            z.Upozorenja.RemoveAll(x => !x.StartsWith("Lokomotiva po GPS-u") && !x.StartsWith(ZastoRezi));
            DateTime t = z.Polazak;
            decimal km = z.Deonice.Sum(d => d.Km), pre = 0;
            List<KeyValuePair<int, DateTime>> pr = z.Prolasci();
            // Delovi puta su u kešu zajednički za sve vožnje istim putem, a željeni polazak je samo ove vožnje.
            z.Delovi = z.Delovi.Select(d => new DeoPuta { OdID = d.OdID, DoID = d.DoID, Km = d.Km, TrasaID = d.TrasaID, TrasaBroj = d.TrasaBroj }).ToList();
            foreach (DeoPuta d in z.Delovi)
            {
                KeyValuePair<int, DateTime> prolaz = pr.FirstOrDefault(q => q.Key == d.OdID);
                d.ZeljeniPolazak = prolaz.Key == d.OdID ? prolaz.Value : km > 0 ? t.AddMinutes((double)(pre / km) * z.TrajanjeMin) : t;
                pre += d.Km;
            }
            if (z.Voznja && z.Trajanje != null && z.Trajanje.Nivo == 5 && z.OdID != z.DoID) z.Upozorenja.Add("Trajanje je procenjeno: " + z.Trajanje.Opis + ".");
            foreach (string x in mreza.UpozorenjaZatvora(z)) if (!z.Upozorenja.Contains(x)) z.Upozorenja.Add(x);
            // Zadatak je posle pomeranja mogao da dobije još kasniji polazak.
            if (z.ZatvorOpis != null) z.ZatvorOpis = Regex.Replace(z.ZatvorOpis, @"(" + TmpMreza.PocetakPomeranja + @".*? na )(\d\d\.\d\d\. )?\d\d:\d\d", q => q.Groups[1].Value + z.Polazak.ToString(q.Groups[2].Success ? "dd.MM. HH:mm" : "HH:mm"));
            if (z.Vrsta != VrstaZadatka.Prevoz) return;
            var vucne = z.Vucne.Select(plan.Lok).Where(l => l != null && l.Serija != null).ToList();
            if (vucne.Count > 0)
            {
                List<SerijaLok> s = vucne.Select(l => l.Serija).ToList();
                MasaNaRuti m = moc.Dozvoljena(s, z.Deonice, z.MasaT ?? 0);
                z.MasaOpis = z.MasaT.HasValue ? moc.Opis(s, m, z.MasaT.Value) : "Masa nije proverena." + (m.DozvoljenaT > 0 ? " Na ovom putu je dozvoljeno " + m.DozvoljenaT.Value.ToString("0") + " t." : "");
                foreach (string x in m.Upozorenja) if (!z.Upozorenja.Contains(x)) z.Upozorenja.Add(x);
                // Serija bez tablice vuče ravnopravno, a poredi se sa serijom 185 na istom putu.
                SerijaLok uzor = m.BezTablice ? u.Lokomotive.Select(l => l.Serija).FirstOrDefault(q => q != null && q.ImaTablicu && (q.Oznaka ?? "").StartsWith("185")) : null;
                decimal? najvise = uzor == null ? null : moc.Dozvoljena(Enumerable.Repeat(uzor, vucne.Count).ToList(), z.Deonice).DozvoljenaT;
                if (najvise.HasValue && z.MasaT > najvise.Value) z.Upozorenja.Add("PAŽNJA, masa: voz ima " + z.MasaT.Value.ToString("0") + " t, a serija " + uzor.Oznaka + " na ovom putu sme najviše " + najvise.Value.ToString("0") + " t. Proveriti pre polaska.");
            }
            foreach (PrevozPosla x in z.Poslovi.Select(j => u.Prevozi.FirstOrDefault(q => q.Kljuc == j.Kljuc)).Where(q => q != null))
            {
                OsovinskoKola(z, x, mreza);
                if (x.Grupa == 2 && !x.ETD.HasValue && z.OdID == x.OdID) z.Upozorenja.Add(BezEtd + ".");
                if (x.Grupa == 2 && !x.ETD.HasValue && x.Utovar && z.OdID == x.OdID)
                {
                    ZadatakPlana g1 = plan.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Krajnji && q.Poslovi.Any(j => j.JobID == x.JobID && j.Izvor == x.Izvor && j.Grupa == 1)).OrderByDescending(q => q.Dolazak).FirstOrDefault();
                    if (g1 != null && (z.Polazak - g1.Dolazak).TotalMinutes < 2 * u.Parametri.ManevraMin) z.Upozorenja.Add("Postavka i izvlačenje (2 × " + u.Parametri.ManevraMin + " min) ne staju između dolaska u " + g1.Dolazak.ToString("dd.MM. HH:mm") + " i polaska – proveriti da li su kola spremna.");
                }
                if (x.Rok.HasValue && z.DoID == x.DoID && z.Dolazak > x.Rok.Value) z.Upozorenja.Add("Predviđena predaja je " + x.Rok.Value.ToString("dd.MM. HH:mm") + ", a po planu voz stiže " + z.Dolazak.ToString("dd.MM. HH:mm") + ".");
                foreach (string n in x.Napomene) if (!z.Upozorenja.Contains(n)) z.Upozorenja.Add(n);
            }
        }

        private static void OsovinskoKola(ZadatakPlana z, PrevozPosla x, TmpMreza mreza)
        {
            var kola = x.Kola.Where(k => k.Osovina.HasValue && k.Osovina.Value > 0 && k.Bruto > 0).ToList();
            if (kola.Count == 0) return;
            KolaTeretnice naj = kola.OrderByDescending(k => k.Bruto / k.Osovina.Value).First();
            decimal po = naj.Bruto / naj.Osovina.Value;
            DeonicaRute d = z.Deonice.FirstOrDefault(q => TmpMreza.DozvoljenoOsovinsko(mreza.Veza(q.VezaID)) < po);
            if (d != null)
                z.Upozorenja.Add("Kola " + naj.Broj + ": " + po.ToString("0.0") + " t po osovini, a na deonici " + mreza.Naziv(d.OdID) + " – " + mreza.Naziv(d.DoID) + " dozvoljeno je " + TmpMreza.DozvoljenoOsovinsko(mreza.Veza(d.VezaID)).Value.ToString("0.#") + " t.");
        }

        // Predlozi postavke i izvlačenja za poslove sa utovarnim mestom; dizel lokomotiva sa dovoljno dugim slobodnim vremenom.
        internal static void Manevre(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpPosada posada)
        {
            int min = u.Parametri.ManevraMin;
            foreach (PrevozPosla x in TmpSpisak.Poredak(u.Prevozi).Where(q => !string.IsNullOrWhiteSpace(q.UtovarnoMesto)))
            {
                if (u.Izuzet(x, "MANEVRA") || plan.Zadaci.Any(z => z.Vrsta == VrstaZadatka.Manevra && z.Poslovi.Any(j => j.Kljuc == x.Kljuc))) continue;
                var njeni = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).OrderBy(z => z.Polazak).ToList();
                if (njeni.Count == 0) continue;
                bool dolazak = x.Grupa == 1;
                int st = dolazak ? njeni.Last().DoID : njeni.First().OdID;
                DateTime od = dolazak ? njeni.Max(z => z.Dolazak) : plan.Od, rok = dolazak ? plan.Do : njeni.First().Polazak;
                KlasaVoza dizel = new KlasaVoza();
                LokomotivaPlana naj = null;
                DateTime najOd = DateTime.MaxValue;
                decimal najKm = decimal.MaxValue;
                foreach (LokomotivaPlana l in plan.Lokomotive.Where(q => q.UPlanu && q.StanicaID.HasValue && q.Serija != null && !q.Serija.Elektro).OrderBy(q => q.Broj))
                {
                    int gde = l.StanicaID.Value;
                    DateTime slobodna = plan.Od;
                    List<ZadatakPlana> z = plan.ZaLok(l.ID).ToList();
                    for (int i = 0; i <= z.Count; i++)
                    {
                        DateTime doV = i < z.Count ? z[i].Polazak : DateTime.MaxValue;
                        decimal? km = mreza.Km(gde, st, dizel);
                        // Dalja lokomotiva samo kad posle toga nema posla: inače bi morala da se vrati.
                        if (km == 0 || (i == z.Count && km <= u.Parametri.ManevraKrugKm))
                        {
                            DateTime p = slobodna.AddMinutes(km == 0 ? 0 : (double)km.Value / (double)u.Parametri.BrzinaRezi * 60);
                            if (p < od) p = od;
                            if (p.AddMinutes(min) <= doV && p.AddMinutes(min) <= rok && !l.Zauzece.Any(q => q.Od < p.AddMinutes(min) && q.Do > p) && (km < najKm || (km == najKm && p < najOd))) { naj = l; najOd = p; najKm = km.Value; }
                        }
                        if (i < z.Count) { gde = z[i].DoID; slobodna = z[i].SlobodnaOd(l.ID); }
                    }
                }
                if (naj == null)
                {
                    plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = "manevra", Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa, Opis = (dolazak ? "Postavka" : "Izvlačenje") + " na „" + x.UtovarnoMesto + "“ (" + mreza.Naziv(st) + "): nema slobodne dizel lokomotive u krugu od " + u.Parametri.ManevraKrugKm.ToString("0") + " km." });
                    continue;
                }
                ZadatakPlana rez = null;
                if (najKm > 0)
                {
                    PutVoza r = mreza.Rezi(plan.ZaLok(naj.ID).Select(z => (int?)z.DoID).LastOrDefault() ?? naj.StanicaID.Value, st, KlasaVoza.Za(naj.Serija));
                    if (r == null) continue;
                    rez = Rezi(r, najOd.AddMinutes(-r.Trajanje.Minuta), naj.ID);
                    DateTime slob = plan.ZaLok(naj.ID).Select(z => z.SlobodnaOd(naj.ID)).DefaultIfEmpty(plan.Od).Max();
                    if (rez.Polazak < slob) { rez.Polazak = slob; rez.Dolazak = slob.AddMinutes(r.Trajanje.Minuta); }
                    if (rez.Dolazak > najOd) najOd = rez.Dolazak;
                    if (najOd.AddMinutes(min) > rok) continue;
                }
                var m = new ZadatakPlana
                {
                    Vrsta = VrstaZadatka.Manevra, OdID = st, DoID = st, Polazak = najOd, Dolazak = najOd.AddMinutes(min), Predlog = true, ManevraOpis = OpisManevre(dolazak ? "postavku" : "izvlačenje", x),
                    Trajanje = new TrajanjeVoznje { Minuta = min, Nivo = 5, Opis = "parametar MANEVRA_MIN" }
                };
                m.Upozorenja.Add("Predlog manevre: proveriti vreme i industrijski kolosek.");
                m.Lokomotive.Add(new LokNaZadatku { LokomotivaID = naj.ID, Uloga = UlogaLok.Vucna });
                m.Poslovi.Add(TmpAlgoritam.NaZadatku(x));
                var novi = rez == null ? new List<ZadatakPlana> { m } : new List<ZadatakPlana> { rez, m };
                // Lokomotiva ne kreće bez mašinovođe: bez njega se manevra ne predlaže.
                if (posada != null && !posada.Dodaj(plan.Zadaci, novi, naj.ID))
                {
                    plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = "manevra", Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa, LokomotivaID = naj.ID, Opis = (dolazak ? "Postavka" : "Izvlačenje") + " na „" + x.UtovarnoMesto + "“ (" + mreza.Naziv(st) + "): najbliža dizel lokomotiva je " + naj.Oznaka + ", ali za nju u " + najOd.ToString("dd.MM. HH:mm") + " nema mašinovođe." });
                    continue;
                }
                plan.Zadaci.AddRange(novi);
                if (rez != null) Zadatak(rez, plan, u, mreza, null);
            }
            plan.Zadaci = plan.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
        }

        // „postavku 14 Ea tov. (ID 9226) na IK „Naziv““ / „izvlačenje … sa IK „Naziv““.
        internal static string OpisManevre(string radnja, PrevozPosla x, string kolosek = null)
        {
            string ik = (kolosek ?? x.UtovarnoMesto ?? "").Trim();
            foreach (string pre in new[] { "Industrijski kolosek", "Ind. kolosek", "Ind.Kolosek", "ind.kol.", "ind. kol.", "IK" })
                if (ik.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) { ik = ik.Substring(pre.Length).Trim(' ', '„', '“', '"'); break; }
            return radnja + " " + TmpTekst.OpisKola(new[] { TmpAlgoritam.NaZadatku(x) }) + (ik.Length == 0 ? "" : (radnja.StartsWith("izvl") ? " sa" : " na") + " IK „" + ik + "“");
        }

        internal static ZadatakPlana Rezi(PutVoza r, DateTime od, int lok)
        {
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Rezi, OdID = r.OdID, DoID = r.DoID, Polazak = od, Dolazak = od.AddMinutes(r.Trajanje.Minuta), Km = r.Km, KmNajkrace = r.KmNajkrace, ViaID = r.ViaID,
                Deonice = r.Deonice, Delovi = r.Delovi, Trajanje = r.Trajanje, Lokomotive = { new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna } }
            };
            z.Zatvor(r.Zatvor);
            return z;
        }

        // Lokomotiva bez zadatka je raspremljena; kraća praznina je čekanje.
        internal static void Stajanja(PlanTmp plan, TmpParametri p)
        {
            plan.Zadaci.RemoveAll(z => z.Stajanje && !z.Fiksan);
            var nova = new List<ZadatakPlana>();
            foreach (LokomotivaPlana l in plan.Lokomotive.Where(q => q.UPlanu && q.StanicaID.HasValue))
            {
                int gde = l.StanicaID.Value;
                DateTime od = plan.Od;
                foreach (ZadatakPlana z in plan.ZaLok(l.ID).ToList())
                {
                    Stajanje(nova, l.ID, gde, od, z.Polazak, p, z.TekstRB.HasValue && (z.Najranije.HasValue || z.NaPoziv));
                    gde = z.DoID;
                    od = z.SlobodnaOd(l.ID);
                }
                Stajanje(nova, l.ID, gde, od, plan.Do, p, plan.Operatika != null && plan.Operatika.Rasprema.ContainsKey(l.ID));
            }
            plan.Zadaci = plan.Zadaci.Concat(nova).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
        }

        private static void Stajanje(List<ZadatakPlana> nova, int lok, int st, DateTime od, DateTime doV, TmpParametri p, bool rasprema = false)
        {
            double h = (doV - od).TotalHours;
            if (h < 0.25) return;
            nova.Add(new ZadatakPlana { Vrsta = rasprema || h >= p.RaspremaOdH ? VrstaZadatka.Rasprema : VrstaZadatka.Cekanje, OdID = st, DoID = st, Polazak = od, Dolazak = doV, Lokomotive = { new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna } } });
        }

        // Ručni zadatak: ruta, masa i trajanje kao u algoritmu. Kad električna nema put pod mrežom, uzima se obična ruta, a provera javlja kršenje.
        internal static ZadatakPlana Novi(string vrsta, PrevozPosla x, IList<LokomotivaPlana> loks, int od, int doS, DateTime polazak, UlazPlana u, TmpMreza mreza, TmpVucnaMoc moc, out string greska)
        {
            greska = null;
            var z = new ZadatakPlana { Vrsta = vrsta, OdID = od, DoID = doS, Polazak = polazak, Rucno = true };
            for (int i = 0; i < loks.Count; i++) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = loks[i].ID, Uloga = i == 0 ? UlogaLok.Vucna : UlogaLok.Druga });
            if (x != null) z.Poslovi.Add(TmpAlgoritam.NaZadatku(x));
            if (vrsta != VrstaZadatka.Prevoz && vrsta != VrstaZadatka.Rezi)
            {
                z.DoID = od;
                z.Trajanje = new TrajanjeVoznje { Minuta = u.Parametri.ManevraMin, Nivo = 5, Opis = "parametar" };
                z.Dolazak = polazak.AddMinutes(z.Trajanje.Minuta);
                return z;
            }
            if (od == doS) { greska = "Početna i krajnja stanica su iste."; return null; }
            KlasaVoza kl = loks.Count == 0 ? new KlasaVoza() : KlasaVoza.Za(loks.Select(l => l.Serija).ToArray());
            PutVoza put = null;
            foreach (KlasaVoza k in new[] { kl, new KlasaVoza() })
            {
                put = vrsta == VrstaZadatka.Rezi ? mreza.Rezi(od, doS, k) : mreza.Voz(od, doS, k, x == null ? null : x.BrutoT, x == null ? null : x.DuzinaM).FirstOrDefault();
                if (put != null) break;
            }
            if (put == null) { greska = "Između " + mreza.Naziv(od) + " i " + mreza.Naziv(doS) + " nema puta po mreži."; return null; }
            MasaNaRuti m = vrsta != VrstaZadatka.Prevoz || x == null || !x.BrutoT.HasValue || loks.Count == 0 || loks.Any(l => l.Serija == null) ? null : moc.Dozvoljena(loks.Select(l => l.Serija).ToList(), put.Deonice, x.BrutoT);
            // Pretežak voz (dozvoljena ručna izmena) zadržava trajanje po Vmax-u, a provera javlja kršenje mase.
            if (m != null) { z.DozvoljenaT = m.DozvoljenaT; if (m.Moze(x.BrutoT.Value)) put = mreza.ZaMasu(put, m.Minuta); }
            z.Dolazak = polazak.AddMinutes(put.Trajanje.Minuta);
            z.Km = put.Km;
            z.KmNajkrace = put.KmNajkrace;
            z.ViaID = put.ViaID;
            z.Deonice = put.Deonice;
            z.Delovi = put.Delovi;
            z.Trajanje = put.Trajanje;
            mreza.Zatvor(z, false);
            if (vrsta == VrstaZadatka.Prevoz && x != null)
            {
                z.MasaT = x.BrutoT;
                z.Krajnji = doS == x.DoID;
                z.PauzaMin = z.Krajnji ? u.Parametri.PauzaMin : 0;
                z.DuzinaM = x.DuzinaM.HasValue ? x.DuzinaM + loks.Sum(l => l.Serija == null ? 0 : l.Serija.DuzinaM ?? 0) : null;
            }
            return z;
        }

        // Broj mesta vučnih lokomotiva u vožnji koja nemaju mašinovođu.
        // Vozovi koji u ovom rasporedu ne bi bili isplanirani: nemaju mašinovođu na celom putu ili stižu posle granice perioda.
        internal static int NeisplaniranihVozova(PlanTmp plan, UlazPlana u, DateTime granica)
        {
            return u.Prevozi.Count(x => !(Prevezen(plan, x) && Pokriven(plan, x, u)) || plan.Zadaci.Any(z => z.Vrsta == VrstaZadatka.Prevoz && z.Dolazak > granica && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)));
        }

        internal static int BezMasinovodje(List<ZadatakPlana> zadaci) { return zadaci.Where(z => z.Voznja).Sum(z => z.Lokomotive.Count(l => l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue)); }

        // Posle ručne izmene: reži vožnje koje je pravio program se prave ponovo, a vremena se računaju iz redosleda zadataka, kola i mašinovođa.
        internal static void Preracunaj(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpVucnaMoc moc, TmpLjudi ljudi, Func<ZadatakPlana, DateTime, ZadatakPlana> voznjaIzTeksta = null)
        {
            // Ručno izabrani ljudi idu uz svoj zadatak: tako ostaju na njemu i kad se redni brojevi promene.
            foreach (var g in plan.Osoblje.Where(m => m.Izvor == IzvorOsobe.Rucno).GroupBy(m => m.ZadatakRB))
            {
                ZadatakPlana q = plan.Zadatak(g.Key);
                if (q != null) q.RucnoOsoblje = (q.RucnoOsoblje ?? new List<MestoOsoblja>()).Concat(g).ToList();
            }
            plan.Osoblje.RemoveAll(m => m.Izvor == IzvorOsobe.Rucno);
            Func<int, JobNaZadatku, string> kljuc = (l, j) => l + "|" + (j == null ? "" : j.Kljuc + "/" + j.Deo);
            var imali = new Dictionary<string, List<int>>();
            foreach (MestoOsoblja m in plan.Osoblje.Where(q => q.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja && q.DeSifra.HasValue && q.LokomotivaID.HasValue).OrderBy(q => q.Od))
            {
                ZadatakPlana q = plan.Zadatak(m.ZadatakRB);
                if (q == null) continue;
                string k = kljuc(m.LokomotivaID.Value, q.Poslovi.FirstOrDefault());
                List<int> v;
                if (!imali.TryGetValue(k, out v)) imali[k] = v = new List<int>();
                if (!v.Contains(m.DeSifra.Value)) v.Add(m.DeSifra.Value);
            }
            TmpPomeranje.Spoji(plan, mreza);
            // Reži vožnje se prave ponovo, a razlog zašto nema voza ostaje uz onu koja kreće iz iste stanice.
            ILookup<string, string> zasto = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).SelectMany(z => z.Lokomotive, (z, l) => new { K = l.LokomotivaID + "|" + z.OdID, R = z.Upozorenja.FirstOrDefault(x => x.StartsWith(ZastoRezi)) }).Where(x => x.R != null).ToLookup(x => x.K, x => x.R);
            // Reži iz teksta ostaje svoj zadatak, osim kad sledeći zadatak odmah nastavlja: tada za oba traži mašinovođu zajedno, a rečenica ostaje uz vožnju.
            var recenice = new Dictionary<string, int>();
            foreach (ZadatakPlana z in plan.Zadaci.Where(q => q.TekstRB.HasValue && q.Vrsta == VrstaZadatka.Rezi && !q.Fiksan && UzSledeci(plan, q))) recenice[z.Lokomotive[0].LokomotivaID + "|" + z.OdID + "|" + z.DoID] = z.TekstRB.Value;
            plan.Zadaci.RemoveAll(z => !z.Fiksan && (z.Stajanje || (z.Vrsta == VrstaZadatka.Rezi && z.OdID != z.DoID && (!z.TekstRB.HasValue || UzSledeci(plan, z)))));
            var ostalo = plan.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.RB).ToList();
            var gde = new Dictionary<int, int>();
            var slobodna = new Dictionary<int, DateTime>();
            foreach (LokomotivaPlana l in plan.Lokomotive.Where(q => q.StanicaID.HasValue)) { gde[l.ID] = l.StanicaID.Value; slobodna[l.ID] = plan.Od; }
            var kola = new Dictionary<string, DateTime>();
            var gotovi = new List<ZadatakPlana>();
            TmpPosada posada = u.Osoblje == null ? null : new TmpPosada(u, mreza, ljudi, plan.Lokomotive);
            StanjePosade s = posada == null ? null : posada.Pocetno();
            if (posada != null)
            {
                posada.SledeciFiksni = i => ostalo.Where(z => z.Fiksan && z.Uloga(plan.Lokomotive[i].ID) != null).Select(z => (DateTime?)z.Polazak).FirstOrDefault();
                foreach (ZadatakPlana z in ostalo.Where(q => q.RucnoOsoblje != null)) foreach (MestoOsoblja m in z.RucnoOsoblje.Where(q => q.DeSifra.HasValue)) posada.Rezervisi(m.DeSifra.Value, z.Dolazak);
            }
            while (ostalo.Count > 0)
            {
                // Zadatak može kad su svi raniji zadaci njegovih lokomotiva i kola gotovi; kad se međusobno čekaju, ide najraniji.
                ZadatakPlana z = ostalo.FirstOrDefault(q => !ostalo.TakeWhile(x => x != q).Any(x => x.Lokomotive.Any(a => q.Uloga(a.LokomotivaID) != null) || x.Poslovi.Any(a => q.Poslovi.Any(b => b.JobID == a.JobID && b.Izvor == a.Izvor)))) ?? ostalo[0];
                ostalo.Remove(z);
                bool drziVreme = z.Fiksan || (z.Vrsta == VrstaZadatka.Manevra && !z.TekstRB.HasValue);
                DateTime od = drziVreme && z.Polazak > plan.Od ? z.Polazak : plan.Od;
                if (z.Najranije > od && !z.Fiksan) od = z.Najranije.Value;
                // U tekstu isti voz može da se deli ili da ga preuzme druga lokomotiva: kola se traže u stanici iz koje zadatak kreće.
                foreach (JobNaZadatku j in z.Poslovi.Where(q => z.TekstRB.HasValue && z.Vrsta == VrstaZadatka.Manevra && !z.Fiksan))
                {
                    DateTime sp;
                    if (kola.TryGetValue(j.Kljuc + "@" + z.OdID, out sp) && sp > od) od = sp;
                }
                foreach (JobNaZadatku j in z.Poslovi.Where(q => z.Vrsta == VrstaZadatka.Prevoz))
                {
                    PrevozPosla x = u.Prevozi.FirstOrDefault(q => q.Kljuc == j.Kljuc);
                    DateTime sp;
                    if ((z.TekstRB.HasValue && j.Delova > 1 && kola.TryGetValue(j.Kljuc + "/" + j.Deo + "@" + z.OdID, out sp)) || kola.TryGetValue(z.TekstRB.HasValue ? j.Kljuc + "@" + z.OdID : j.Kljuc + "/" + j.Deo, out sp)) { z.KolaOd = sp; if (sp > od) od = sp; }
                    else if (x != null && x.CekaGrupu1 && kola.TryGetValue(j.Posao + "/1/kraj", out sp)) { z.KolaOd = TmpPomeranje.SpremnoPosleDolaska(x, sp, u.Parametri); DateTime najranije = z.Fiksan ? sp : z.KolaOd.Value; if (najranije > od) od = najranije; }
                    else if (x != null && !z.Fiksan)
                    {
                        DateTime prvi = plan.Od.AddMinutes(u.Parametri.PripremaNaPocetkuMin);
                        z.KolaOd = x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > prvi ? x.RaspolozivOd.Value : prvi;
                        if (z.KolaOd.Value > od) od = z.KolaOd.Value;
                    }
                }
                // Nov plan iz teksta: čeka se najviše toliko da i ostali zadaci tih lokomotiva stanu u period; posle toga zadatak ostaje na svom mestu bez mašinovođe.
                double ostaje = voznjaIzTeksta == null ? 0 : ostalo.Where(q => q.Lokomotive.Any(a => z.Uloga(a.LokomotivaID) != null)).Sum(q => q.TrajanjeMin + q.PauzaMin) / 60.0 + z.TrajanjeMin / 60.0;
                Func<DateTime, double> ceka = t => voznjaIzTeksta == null ? Math.Max(u.Parametri.MaxCekanjeH, (plan.Do - t).TotalHours) : Math.Max(Math.Min(u.Parametri.MaxCekanjeH, (plan.Do - t).TotalHours - z.TrajanjeMin / 60.0), Math.Max(0, (plan.Do - t).TotalHours - ostaje));
                var prilazi = new List<Noga>();
                foreach (int l in z.Lokomotive.OrderBy(q => q.Uloga == UlogaLok.PreveziSe ? 0 : 1).Select(q => q.LokomotivaID).Where(gde.ContainsKey).ToList())
                {
                    LokomotivaPlana lok = plan.Lok(l);
                    PutVoza r = null;
                    KlasaVoza kl = new KlasaVoza();
                    if (gde[l] != z.OdID && lok.Serija != null)
                    {
                        r = mreza.Rezi(gde[l], z.OdID, kl = KlasaVoza.Za(lok.Serija));
                        if (r == null) r = mreza.Rezi(gde[l], z.OdID, kl = new KlasaVoza());
                    }
                    if (r == null) { if (slobodna[l] > od) od = slobodna[l]; continue; }
                    string razlog = zasto[l + "|" + gde[l]].FirstOrDefault();
                    // Zadatak ostaje u planu, pa lokomotiva čeka svog mašinovođu do kraja perioda umesto da krene bez njega.
                    var n = new Noga
                    {
                        Loks = new[] { plan.Lokomotive.FindIndex(q => q.ID == l) }, Najranije = slobodna[l], CekaH = ceka(slobodna[l]), Napravi = t =>
                        {
                            PutVoza put = mreza.UzZatvore(r, kl, true, null, null, ref t, null) ?? r;
                            ZadatakPlana rez = Rezi(put, t, l);
                            if (razlog != null) rez.Upozorenja.Add(razlog);
                            int rb;
                            if (recenice.TryGetValue(l + "|" + rez.OdID + "|" + rez.DoID, out rb)) rez.TekstRB = rb;
                            return new List<ZadatakPlana> { rez };
                        }
                    };
                    n.Procena = n.Napravi(n.Najranije);
                    prilazi.Add(n);
                }
                int min = z.Trajanje != null && z.Voznja ? z.Trajanje.Minuta : z.TrajanjeMin;
                Func<DateTime, List<ZadatakPlana>> napravi = t =>
                {
                    ZadatakPlana k = z.Plitka();
                    if (z.Zadrzan) return new List<ZadatakPlana> { k };
                    if (voznjaIzTeksta != null && z.TekstRB.HasValue && z.Voznja) return new List<ZadatakPlana> { voznjaIzTeksta(z, t) };
                    k.Polazak = t;
                    k.Dolazak = t.AddMinutes(min);
                    if (k.Trajanje != null && k.ZatvorMin > 0) { TrajanjeVoznje w = k.Trajanje; k.Trajanje = new TrajanjeVoznje { Minuta = min - k.ZatvorMin, Nivo = w.Nivo, Uzoraka = w.Uzoraka, Izbaceno = w.Izbaceno, Opis = w.Opis, Racunato = w.Racunato }; }
                    // Pomeren voz ne sme da uđe u zatvor pruge: čeka njegov kraj. Ručni zadatak ostaje, a provera prijavljuje kršenje.
                    mreza.Zatvor(k, !z.Fiksan);
                    return new List<ZadatakPlana> { k };
                };
                var novi = new List<ZadatakPlana>();
                List<int> vucne = z.Vucne.Where(gde.ContainsKey).ToList();
                int[] zelje = vucne.Select(l => kljuc(l, z.Poslovi.FirstOrDefault())).Where(imali.ContainsKey).SelectMany(k => imali[k]).Distinct().ToArray();
                Action<Noga> prilaz = n =>
                {
                    TmpPosada.Ishod i = posada == null ? null : posada.Pokrij(new List<Noga> { n }, s, zelje);
                    if (i != null) s = i.S; else if (posada != null) foreach (ZadatakPlana q in n.Procena) posada.Upisi(s, q, q.Lokomotive[0], -1);
                    novi.AddRange(i == null ? n.Procena : i.Zadaci);
                };
                bool zajedno = posada != null && !drziVreme && (z.RucnoOsoblje == null || z.RucnoOsoblje.Count == 0) && vucne.Count > 0 && vucne.Count == z.Vucne.Count();
                foreach (Noga n in prilazi.Where(q => !zajedno || !vucne.Contains(plan.Lokomotive[q.Loks[0]].ID)).ToList())
                {
                    prilaz(n);
                    prilazi.Remove(n);
                    if (novi[novi.Count - 1].Dolazak > od) od = novi[novi.Count - 1].Dolazak;
                }
                if (zajedno)
                {
                    DateTime stigle = prilazi.SelectMany(q => q.Procena).Select(q => q.Dolazak).Concat(new[] { od }).Max();
                    var voz = new Noga { Loks = vucne.Select(l => plan.Lokomotive.FindIndex(q => q.ID == l)).ToArray(), Najranije = od, CekaH = ceka(od), Napravi = napravi, Procena = napravi(stigle) };
                    TmpPosada.Ishod i = posada.Pokrij(prilazi.Concat(new[] { voz }).ToList(), s, zelje);
                    if (i == null)
                    {
                        foreach (Noga n in prilazi) { prilaz(n); if (novi[novi.Count - 1].Dolazak > od) od = novi[novi.Count - 1].Dolazak; }
                        voz.Najranije = od;
                        voz.Procena = napravi(od);
                        i = posada.Pokrij(new List<Noga> { voz }, s, zelje);
                    }
                    if (i != null) { s = i.S; novi.AddRange(i.Zadaci); }
                    else { foreach (LokNaZadatku l in voz.Procena[0].Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe)) posada.Upisi(s, voz.Procena[0], l, -1); novi.AddRange(voz.Procena); }
                }
                else
                {
                    ZadatakPlana k = napravi(od)[0];
                    if (posada == null || !(k.Voznja || k.Vrsta == VrstaZadatka.Manevra) || vucne.Count != z.Vucne.Count()) novi.Add(k);
                    else novi.AddRange(posada.PokrijFiksan(k, ref s, zelje));
                }
                foreach (ZadatakPlana q in novi)
                    foreach (LokNaZadatku l in q.Lokomotive)
                    {
                        gde[l.LokomotivaID] = q.DoID;
                        slobodna[l.LokomotivaID] = q.SlobodnaOd(l.LokomotivaID);
                        int i = plan.Lokomotive.FindIndex(w => w.ID == l.LokomotivaID);
                        if (s != null && i >= 0) s.Slobodna[i] = slobodna[l.LokomotivaID];
                    }
                ZadatakPlana kraj = novi[novi.Count - 1];
                foreach (JobNaZadatku j in kraj.Poslovi.Where(q => kraj.Vrsta == VrstaZadatka.Prevoz)) { kola[j.Kljuc + "/" + j.Deo] = kraj.Dolazak; if (kraj.Krajnji) kola[j.Kljuc + "/kraj"] = kraj.Dolazak; }
                if (kraj.TekstRB.HasValue) foreach (JobNaZadatku j in kraj.Poslovi) { kola[j.Kljuc + "@" + kraj.DoID] = kraj.Kraj; kola[j.Kljuc + "/" + j.Deo + "@" + kraj.DoID] = kraj.Kraj; }
                gotovi.AddRange(novi);
            }
            plan.Zadaci = gotovi.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
            foreach (ZadatakPlana z in plan.Zadaci) Zadatak(z, plan, u, mreza, moc);
            Stajanja(plan, u.Parametri);
            plan.Numerisi();
            Prebroj(plan, u);
        }

        private static bool UzSledeci(PlanTmp plan, ZadatakPlana rezi)
        {
            int lok = rezi.Lokomotive[0].LokomotivaID;
            List<ZadatakPlana> l = plan.ZaLok(lok).Where(z => !z.Stajanje).ToList();
            int i = l.IndexOf(rezi);
            ZadatakPlana pre = i > 0 ? l[i - 1] : null, posle = i + 1 < l.Count ? l[i + 1] : null;
            LokomotivaPlana x = plan.Lok(lok);
            return rezi.Lokomotive.Count == 1 && rezi.OdID != rezi.DoID && rezi.ViaID == null && !rezi.Najranije.HasValue && (pre != null ? pre.DoID : x == null ? null : x.StanicaID) == rezi.OdID && posle != null && posle.OdID == rezi.DoID && posle.Vrsta != VrstaZadatka.Rezi && !posle.Najranije.HasValue && !posle.NaPoziv;
        }

        // Spojevi bez položenog znanja: napomena na zadatku i upozorenje u spisku problema (nije kršenje).
        internal static void Spojevi(PlanTmp plan, TmpMreza mreza)
        {
            plan.Problemi.RemoveAll(x => x.Razlog == SpojBezZnanja);
            foreach (var g in plan.Spojevi.GroupBy(x => new { x.ZadatakRB, x.DeSifra }))
            {
                ZadatakPlana z = plan.Zadatak(g.Key.ZadatakRB);
                if (z == null) continue;
                z.Upozorenja.Add(g.First().Osoba + " – " + OpisSpojeva(g, mreza.Naziv) + ".");
                plan.Problemi.Add(new ProblemPlana
                {
                    Vrsta = VrstaProblema.Upozorenje, Razlog = SpojBezZnanja, ZadatakRB = z.RB, LokomotivaID = g.First().LokomotivaID, Izvor = z.Poslovi.Select(j => j.Izvor).FirstOrDefault(), JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(), Grupa = z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(),
                    Opis = g.First().Osoba + " vozi " + OpisSpojeva(g, mreza.Naziv) + ". Prugu pre i posle toga zna."
                });
            }
        }

        internal const string SpojBezZnanja = "spoj bez znanja";

        // „bez položenog: Beograd Centar – Rakovica, 6 km“; uzastopni delovi raznih pruga su jedan spoj.
        internal static string OpisSpojeva(IEnumerable<SpojPlana> spojevi, Func<int, string> naziv)
        {
            var l = new List<SpojPlana>();
            foreach (SpojPlana s in spojevi)
                if (l.Count > 0 && l[l.Count - 1].DoID == s.OdID) { SpojPlana n = l[l.Count - 1].Kopija(); n.DoID = s.DoID; n.Km += s.Km; l[l.Count - 1] = n; }
                else l.Add(s);
            return "bez položenog: " + string.Join("; ", l.Select(s => naziv(s.OdID) + " – " + naziv(s.DoID) + ", " + s.Km.ToString("0.#") + " km"));
        }

        internal static bool Prevezen(PlanTmp plan, PrevozPosla x)
        {
            var njegovi = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.DoID == x.DoID).SelectMany(z => z.Poslovi).Where(j => j.Kljuc == x.Kljuc).ToList();
            return njegovi.Count > 0 && njegovi.Select(j => j.Deo).Distinct().Count() >= njegovi.Max(j => j.Delova);
        }

        // Mašinovođa na celom putu, za svaku vučnu lokomotivu.
        private static bool Pokriven(PlanTmp plan, PrevozPosla x, UlazPlana u)
        {
            return u.Osoblje == null || plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).SelectMany(z => z.Lokomotive).All(l => !BezVozaca(l));
        }

        private static bool BezVozaca(LokNaZadatku l) { return l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue; }

        // Mere i spisak neisplaniranog posle izmene. Voz bez mašinovođe na celom putu nije isplaniran, i kad ima svoje mesto u planu.
        internal static void Prebroj(PlanTmp plan, UlazPlana u)
        {
            var stari = plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Neisplaniran).ToList();
            plan.Problemi.RemoveAll(q => q.Vrsta == VrstaProblema.Neisplaniran);
            foreach (PrevozPosla x in u.Prevozi)
            {
                bool prevezen = Prevezen(plan, x);
                if (prevezen && Pokriven(plan, x, u)) continue;
                ProblemPlana s = stari.FirstOrDefault(q => q.JobID == x.JobID && q.Izvor == x.Izvor && q.Grupa == x.Grupa);
                if (prevezen)
                {
                    List<ZadatakPlana> njegovi = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).ToList();
                    ZadatakPlana prvi = njegovi[0], bez = njegovi.First(z => z.Lokomotive.Any(BezVozaca));
                    int lok = bez.Lokomotive.First(BezVozaca).LokomotivaID;
                    MestoOsoblja fali = plan.Osoblje.FirstOrDefault(w => w.ZadatakRB == bez.RB && w.LokomotivaID == lok && w.Nedostaje && w.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja);
                    s = new ProblemPlana
                    {
                        Vrsta = VrstaProblema.Neisplaniran, Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa, Razlog = RazlogNeisplaniranog.CekaMasinovodju, LokomotivaID = lok, ZadatakRB = bez.RB,
                        Opis = "Predložena lokomotiva " + plan.Lok(lok).Oznaka + ". Kola su spremna od " + (prvi.KolaOd ?? prvi.Polazak).ToString("dd.MM. HH:mm") + ". Nema mašinovođe od st. " + u.Kontekst.Naziv(bez.OdID) + " u " + bez.Polazak.ToString("dd.MM. HH:mm") + (fali == null ? "" : ": " + fali.Razlog) + "."
                    };
                }
                else if (s == null || s.ZadatakRB.HasValue || u.Izuzet(x)) s = new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa, Razlog = RazlogNeisplaniranog.Izostavljen, Opis = "Korisnik je izostavio posao ili uklonio zadatak." };
                plan.Problemi.Add(s);
            }
            MerePlana m = plan.Mere;
            m.Prevoza = u.Prevozi.Count;
            m.Isplanirano = u.Prevozi.Count(x => Prevezen(plan, x) && Pokriven(plan, x, u));
            m.CekaMasinovodju = plan.Problemi.Count(q => q.Vrsta == VrstaProblema.Neisplaniran && q.Razlog == RazlogNeisplaniranog.CekaMasinovodju);
            m.Smenjivanja = TmpSmene.Smenjivanja(plan.Zadaci);
            m.ReziKm = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).Sum(z => z.Km);
            m.VozKm = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Sum(z => z.Km);
            m.Lokomotiva = plan.Zadaci.Where(z => z.Voznja).SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID).Distinct().Count();
            m.KasnjenjeH = 0;
            foreach (PrevozPosla x in u.Prevozi.Where(q => q.Merodavno.HasValue && Prevezen(plan, q)))
            {
                DateTime pol = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).Min(z => z.Polazak), osnova = x.Merodavno.Value > plan.Od ? x.Merodavno.Value : plan.Od;
                m.KasnjenjeH += Math.Max(0, (pol - osnova).TotalHours);
            }
            m.Nepopunjeno = plan.Osoblje.Count(o => o.Nedostaje);
        }
    }
}
