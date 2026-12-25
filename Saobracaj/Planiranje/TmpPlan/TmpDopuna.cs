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
                z.MasaOpis = moc.Opis(s, m, z.MasaT ?? 0);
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
                    ZadatakPlana g1 = plan.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Krajnji && q.Poslovi.Any(j => j.JobID == x.JobID && j.Grupa == 1)).OrderByDescending(q => q.Dolazak).FirstOrDefault();
                    if (g1 != null && (z.Polazak - g1.Dolazak).TotalMinutes < 2 * u.Parametri.ManevraMin) z.Upozorenja.Add("Postavka i izvlačenje (2 × " + u.Parametri.ManevraMin + " min) ne staju između dolaska u " + g1.Dolazak.ToString("dd.MM. HH:mm") + " i polaska – proveriti da li su kola spremna.");
                }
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
        internal static void Manevre(PlanTmp plan, UlazPlana u, TmpMreza mreza)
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
                    plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = "manevra", JobID = x.JobID, Grupa = x.Grupa, Opis = (dolazak ? "Postavka" : "Izvlačenje") + " na „" + x.UtovarnoMesto + "“ (" + mreza.Naziv(st) + "): nema slobodne dizel lokomotive u krugu od " + u.Parametri.ManevraKrugKm.ToString("0") + " km." });
                    continue;
                }
                if (najKm > 0)
                {
                    PutVoza r = mreza.Rezi(plan.ZaLok(naj.ID).Select(z => (int?)z.DoID).LastOrDefault() ?? naj.StanicaID.Value, st, KlasaVoza.Za(naj.Serija));
                    if (r == null) continue;
                    ZadatakPlana rez = Rezi(r, najOd.AddMinutes(-r.Trajanje.Minuta), naj.ID);
                    DateTime slob = plan.ZaLok(naj.ID).Select(z => z.SlobodnaOd(naj.ID)).DefaultIfEmpty(plan.Od).Max();
                    if (rez.Polazak < slob) { rez.Polazak = slob; rez.Dolazak = slob.AddMinutes(r.Trajanje.Minuta); }
                    if (rez.Dolazak > najOd) najOd = rez.Dolazak;
                    if (najOd.AddMinutes(min) > rok) continue;
                    plan.Zadaci.Add(rez);
                    Zadatak(rez, plan, u, mreza, null);
                }
                var m = new ZadatakPlana
                {
                    Vrsta = VrstaZadatka.Manevra, OdID = st, DoID = st, Polazak = najOd, Dolazak = najOd.AddMinutes(min), Predlog = true, ManevraOpis = OpisManevre(dolazak ? "postavku" : "izvlačenje", x),
                    Trajanje = new TrajanjeVoznje { Minuta = min, Nivo = 5, Opis = "parametar MANEVRA_MIN" }
                };
                m.Upozorenja.Add("Predlog manevre: proveriti vreme i industrijski kolosek.");
                m.Lokomotive.Add(new LokNaZadatku { LokomotivaID = naj.ID, Uloga = UlogaLok.Vucna });
                m.Poslovi.Add(TmpAlgoritam.NaZadatku(x));
                plan.Zadaci.Add(m);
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
                    Stajanje(nova, l.ID, gde, od, z.Polazak, p);
                    gde = z.DoID;
                    od = z.SlobodnaOd(l.ID);
                }
                Stajanje(nova, l.ID, gde, od, plan.Do, p);
            }
            plan.Zadaci = plan.Zadaci.Concat(nova).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
        }

        private static void Stajanje(List<ZadatakPlana> nova, int lok, int st, DateTime od, DateTime doV, TmpParametri p)
        {
            double h = (doV - od).TotalHours;
            if (h < 0.25) return;
            nova.Add(new ZadatakPlana { Vrsta = h >= p.RaspremaOdH ? VrstaZadatka.Rasprema : VrstaZadatka.Cekanje, OdID = st, DoID = st, Polazak = od, Dolazak = doV, Lokomotive = { new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna } } });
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

        // Posle ručne izmene: reži vožnje koje je pravio program se prave ponovo, a vremena se računaju iz redosleda zadataka i kola.
        internal static void Preracunaj(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpVucnaMoc moc)
        {
            TmpPomeranje.Spoji(plan, mreza);
            // Reži vožnje se prave ponovo, a razlog zašto nema voza ostaje uz onu koja kreće iz iste stanice.
            ILookup<string, string> zasto = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).SelectMany(z => z.Lokomotive, (z, l) => new { K = l.LokomotivaID + "|" + z.OdID, R = z.Upozorenja.FirstOrDefault(x => x.StartsWith(ZastoRezi)) }).Where(x => x.R != null).ToLookup(x => x.K, x => x.R);
            plan.Zadaci.RemoveAll(z => !z.Fiksan && (z.Stajanje || (z.Vrsta == VrstaZadatka.Rezi && z.OdID != z.DoID)));
            var ostalo = plan.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.RB).ToList();
            var gde = new Dictionary<int, int>();
            var slobodna = new Dictionary<int, DateTime>();
            foreach (LokomotivaPlana l in plan.Lokomotive.Where(q => q.StanicaID.HasValue)) { gde[l.ID] = l.StanicaID.Value; slobodna[l.ID] = plan.Od; }
            var kola = new Dictionary<string, DateTime>();
            var gotovi = new List<ZadatakPlana>();
            while (ostalo.Count > 0)
            {
                // Zadatak može kad su svi raniji zadaci njegovih lokomotiva i kola gotovi; kad se međusobno čekaju, ide najraniji.
                ZadatakPlana z = ostalo.FirstOrDefault(q => !ostalo.TakeWhile(x => x != q).Any(x => x.Lokomotive.Any(a => q.Uloga(a.LokomotivaID) != null) || x.Poslovi.Any(a => q.Poslovi.Any(b => b.JobID == a.JobID)))) ?? ostalo[0];
                ostalo.Remove(z);
                bool drziVreme = z.Fiksan || z.Vrsta == VrstaZadatka.Manevra;
                DateTime od = drziVreme && z.Polazak > plan.Od ? z.Polazak : plan.Od;
                foreach (int l in z.Lokomotive.Select(q => q.LokomotivaID).Where(gde.ContainsKey).ToList())
                {
                    DateTime t = slobodna[l];
                    LokomotivaPlana lok = plan.Lok(l);
                    if (gde[l] != z.OdID && lok.Serija != null)
                    {
                        KlasaVoza kl = KlasaVoza.Za(lok.Serija);
                        PutVoza r = mreza.Rezi(gde[l], z.OdID, kl);
                        if (r == null) r = mreza.Rezi(gde[l], z.OdID, kl = new KlasaVoza());
                        if (r != null)
                        {
                            DateTime polazak = t;
                            PutVoza bezZatvora = mreza.UzZatvore(r, kl, true, null, null, ref polazak, null);
                            if (bezZatvora != null) { r = bezZatvora; t = polazak; }
                            ZadatakPlana rez = Rezi(r, t, l);
                            string razlog = zasto[l + "|" + gde[l]].FirstOrDefault();
                            if (razlog != null) rez.Upozorenja.Add(razlog);
                            Zadatak(rez, plan, u, mreza, moc);
                            gotovi.Add(rez);
                            t = rez.Dolazak;
                        }
                    }
                    if (t > od) od = t;
                }
                foreach (JobNaZadatku j in z.Poslovi.Where(q => z.Vrsta == VrstaZadatka.Prevoz))
                {
                    PrevozPosla x = u.Prevozi.FirstOrDefault(q => q.Kljuc == j.Kljuc);
                    DateTime sp;
                    if (kola.TryGetValue(j.Kljuc + "/" + j.Deo, out sp)) { z.KolaOd = sp; if (sp > od) od = sp; }
                    else if (x != null && x.CekaGrupu1 && kola.TryGetValue(j.JobID + "/1/kraj", out sp)) { z.KolaOd = TmpPomeranje.SpremnoPosleDolaska(x, sp, u.Parametri); DateTime najranije = z.Fiksan ? sp : z.KolaOd.Value; if (najranije > od) od = najranije; }
                    else if (x != null && !z.Fiksan)
                    {
                        DateTime prvi = plan.Od.AddMinutes(u.Parametri.PripremaNaPocetkuMin);
                        z.KolaOd = x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > prvi ? x.RaspolozivOd.Value : prvi;
                        if (z.KolaOd.Value > od) od = z.KolaOd.Value;
                    }
                }
                int min = z.Trajanje != null && z.Voznja ? z.Trajanje.Minuta : z.TrajanjeMin;
                z.Polazak = od;
                z.Dolazak = od.AddMinutes(min);
                if (z.Trajanje != null && z.ZatvorMin > 0) { TrajanjeVoznje s = z.Trajanje; z.Trajanje = new TrajanjeVoznje { Minuta = min - z.ZatvorMin, Nivo = s.Nivo, Uzoraka = s.Uzoraka, Izbaceno = s.Izbaceno, Opis = s.Opis, Racunato = s.Racunato }; }
                // Pomeren voz ne sme da uđe u zatvor pruge: čeka njegov kraj. Ručni zadatak ostaje, a provera prijavljuje kršenje.
                mreza.Zatvor(z, !z.Fiksan);
                foreach (LokNaZadatku l in z.Lokomotive) { gde[l.LokomotivaID] = z.DoID; slobodna[l.LokomotivaID] = z.SlobodnaOd(l.LokomotivaID); }
                foreach (JobNaZadatku j in z.Poslovi.Where(q => z.Vrsta == VrstaZadatka.Prevoz)) { kola[j.Kljuc + "/" + j.Deo] = z.Dolazak; if (z.Krajnji) kola[j.Kljuc + "/kraj"] = z.Dolazak; }
                gotovi.Add(z);
            }
            plan.Zadaci = gotovi.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
            foreach (ZadatakPlana z in plan.Zadaci) Zadatak(z, plan, u, mreza, moc);
            Stajanja(plan, u.Parametri);
            plan.Numerisi();
            Prebroj(plan, u);
        }

        internal static bool Prevezen(PlanTmp plan, PrevozPosla x)
        {
            var njegovi = plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.DoID == x.DoID).SelectMany(z => z.Poslovi).Where(j => j.Kljuc == x.Kljuc).ToList();
            return njegovi.Count > 0 && njegovi.Select(j => j.Deo).Distinct().Count() >= njegovi.Max(j => j.Delova);
        }

        // Mere i spisak neisplaniranog posle izmene.
        internal static void Prebroj(PlanTmp plan, UlazPlana u)
        {
            var stari = plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Neisplaniran).ToList();
            plan.Problemi.RemoveAll(q => q.Vrsta == VrstaProblema.Neisplaniran);
            foreach (PrevozPosla x in u.Prevozi.Where(q => !Prevezen(plan, q)))
            {
                ProblemPlana s = stari.FirstOrDefault(q => q.JobID == x.JobID && q.Grupa == x.Grupa);
                if (s == null || u.Izuzet(x)) s = new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, JobID = x.JobID, Grupa = x.Grupa, Razlog = RazlogNeisplaniranog.Izostavljen, Opis = "Korisnik je izostavio posao ili uklonio zadatak." };
                plan.Problemi.Add(s);
            }
            MerePlana m = plan.Mere;
            m.Prevoza = u.Prevozi.Count;
            m.Isplanirano = u.Prevozi.Count(x => Prevezen(plan, x));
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
