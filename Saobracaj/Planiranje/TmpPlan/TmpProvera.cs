using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Nezavisna provera plana: ne koristi kod algoritma (TmpAlgoritam, TmpMreza, TmpVucnaMoc, TmpOsoblje), nego svako strogo
    // ograničenje iz 5.3 i 5.4 računa ponovo iz registra pruga, tablica i šifarnika.
    internal static class TmpProvera
    {
        private static readonly TimeSpan Tolerancija = TimeSpan.FromMinutes(1);

        internal static List<ProblemPlana> Proveri(PlanTmp plan, UlazPlana u)
        {
            var l = new List<ProblemPlana>();
            var veze = u.Kontekst.Veze.ToDictionary(v => v.ID);
            Action<ZadatakPlana, int?, string, string> kr = (z, lok, razlog, opis) => l.Add(new ProblemPlana
            {
                Vrsta = VrstaProblema.Krsenje, Razlog = razlog, ZadatakRB = z == null ? (int?)null : z.RB, LokomotivaID = lok ?? (z == null ? null : z.Vucna),
                Izvor = z == null ? null : z.Poslovi.Select(j => j.Izvor).FirstOrDefault(), JobID = z == null ? null : z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(), Grupa = z == null ? null : z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(), Opis = opis
            });
            Func<int, string> st = x => u.Kontekst.Naziv(x);

            foreach (LokomotivaPlana lok in plan.Lokomotive)
            {
                ZadatakPlana njen = !lok.Iskljucena && !u.Lokomotive.Any(x => x.ID == lok.ID && x.Iskljucena) ? null : plan.Zadaci.FirstOrDefault(z => z.Lokomotive.Any(q => q.LokomotivaID == lok.ID));
                if (njen != null) kr(njen, lok.ID, "isključena lokomotiva", lok.Oznaka + " je isključena iz plana, a ima zadatak.");
                ZadatakPlana pre = null;
                foreach (ZadatakPlana z in plan.Zadaci.Where(x => x.Lokomotive.Any(q => q.LokomotivaID == lok.ID)).OrderBy(x => x.Polazak).ThenBy(x => x.Dolazak))
                {
                    if (pre == null)
                    {
                        if (lok.StanicaID.HasValue && z.OdID != lok.StanicaID.Value) kr(z, lok.ID, "lanac stanica", lok.Oznaka + " počinje u st. " + st(z.OdID) + ", a trenutno je u st. " + st(lok.StanicaID.Value) + ".");
                    }
                    else
                    {
                        if (pre.DoID != z.OdID) kr(z, lok.ID, "lanac stanica", lok.Oznaka + " završava u st. " + st(pre.DoID) + ", a sledeći zadatak počinje u st. " + st(z.OdID) + ".");
                        bool vuklo = pre.Lokomotive.Any(q => q.LokomotivaID == lok.ID && q.Uloga != "PREVOZI_SE");
                        DateTime slobodna = pre.Dolazak.AddMinutes(vuklo ? pre.PauzaMin : 0);
                        if (z.Polazak < pre.Dolazak - Tolerancija) kr(z, lok.ID, "na dva mesta", lok.Oznaka + " kreće u " + z.Polazak.ToString("dd.MM. HH:mm") + ", a prethodni zadatak završava u " + pre.Dolazak.ToString("HH:mm") + ".");
                        else if (!z.Stajanje && z.Polazak < slobodna - Tolerancija) kr(z, lok.ID, "pauza", lok.Oznaka + ": između prevoza i sledećeg polaska nema " + pre.PauzaMin + " min pauze.");
                    }
                    if (!z.Stajanje && lok.Zauzece.Any(q => q.Od < z.Dolazak && q.Do > z.Polazak)) kr(z, lok.ID, "zauzeta lokomotiva", lok.Oznaka + " je u to vreme u servisu ili namenski zauzeta.");
                    pre = z;
                }
            }

            foreach (ZadatakPlana z in plan.Zadaci.Where(x => (x.Vrsta == "PREVOZ" || x.Vrsta == "REZI") && x.OdID != x.DoID))
            {
                List<LokomotivaPlana> sve = z.Lokomotive.Select(q => plan.Lokomotive.FirstOrDefault(x => x.ID == q.LokomotivaID)).Where(x => x != null).ToList();
                List<LokomotivaPlana> vucne = z.Lokomotive.Where(q => q.Uloga != "PREVOZI_SE").Select(q => plan.Lokomotive.FirstOrDefault(x => x.ID == q.LokomotivaID)).Where(x => x != null).ToList();
                if (z.Deonice.Count == 0 || z.Deonice[0].OdID != z.OdID || z.Deonice[z.Deonice.Count - 1].DoID != z.DoID || z.Deonice.Skip(1).Where((d, i) => d.OdID != z.Deonice[i].DoID).Any())
                    { kr(z, null, "ruta", "Ruta " + st(z.OdID) + " – " + st(z.DoID) + " nije neprekinuta."); continue; }
                if (vucne.Count == 0) kr(z, null, "bez lokomotive", "Voz " + st(z.OdID) + " – " + st(z.DoID) + " nema vučnu lokomotivu.");
                LokomotivaPlana el = vucne.FirstOrDefault(x => x.Serija != null && x.Serija.Elektro);
                DeonicaRute bezMreze = el == null ? null : z.Deonice.FirstOrDefault(d => veze[d.VezaID].Elektrificirana != true);
                if (bezMreze != null) kr(z, el.ID, "van kontaktne mreže", el.Oznaka + " (električna): deonica " + st(bezMreze.OdID) + " – " + st(bezMreze.DoID) + " nije pod mrežom.");
                foreach (LokomotivaPlana x in sve.Where(q => q.Serija != null && q.Serija.MasaPoOsovini.HasValue))
                {
                    DeonicaRute d = z.Deonice.FirstOrDefault(q => (veze[q.VezaID].OsovinskoT ?? Rutiranje.OsovinskoIzKlase(veze[q.VezaID].Klasa)) < x.Serija.MasaPoOsovini.Value);
                    if (d != null) kr(z, x.ID, "osovinsko opterećenje", x.Oznaka + " ima " + x.Serija.MasaPoOsovini.Value.ToString("0.##") + " t po osovini, više od dozvoljenog na " + st(d.OdID) + " – " + st(d.DoID) + ".");
                }
                decimal ukupno = z.Deonice.Sum(d => d.Km), km = 0;
                var suprotni = new HashSet<int>();
                foreach (DeonicaRute d in z.Deonice)
                {
                    DateTime a = z.Polazak.AddMinutes(ukupno == 0 ? 0 : (z.Dolazak - z.Polazak).TotalMinutes * (double)(km / ukupno));
                    km += d.Km;
                    DateTime b = z.Polazak.AddMinutes(ukupno == 0 ? 0 : (z.Dolazak - z.Polazak).TotalMinutes * (double)(km / ukupno));
                    List<TelegramOP> aktivni = u.Kontekst.Telegrami.Where(q => Aktivan(q, a, b)).ToList();
                    foreach (TelegramOP q in aktivni.Where(q => Zatvor(q, d, veze[d.VezaID], u) == 1)) suprotni.Add(q.ID);
                    TelegramOP t = aktivni.FirstOrDefault(q => Zatvor(q, d, veze[d.VezaID], u) == 2);
                    if (t == null) continue;
                    kr(z, null, "zatvor pruge", "Telegram " + t.Broj + ": " + st(d.OdID) + " – " + st(d.DoID) + " je zatvorena u vreme prolaska (" + a.ToString("dd.MM. HH:mm") + ").");
                    break;
                }
                // Dodatak je jednom po telegramu: ne traži se ponovo na nastavku iste vožnje.
                foreach (ZadatakPlana x in plan.Zadaci.Where(q => q != z && q.Vrsta == z.Vrsta && q.Dolazak <= z.Polazak && q.DoID == z.OdID && (z.Polazak - q.Dolazak).TotalHours <= 3 && (z.Vrsta == "PREVOZ" ? q.Poslovi.Any(j => z.Poslovi.Any(w => w.JobID == j.JobID && w.Izvor == j.Izvor && w.Grupa == j.Grupa && w.Deo == j.Deo)) : false)))
                    foreach (DeonicaRute d in x.Deonice) suprotni.RemoveWhere(id => Zatvor(u.Kontekst.Telegrami.First(q => q.ID == id), d, veze[d.VezaID], u) == 1);
                if (z.ZatvorMin < suprotni.Count * u.Parametri.ZatvorKolosekaMin) kr(z, null, "zatvoren kolosek", "Voz prolazi pored zatvorenog suprotnog koloseka (telegram " + string.Join(", ", u.Kontekst.Telegrami.Where(q => suprotni.Contains(q.ID)).Select(q => q.Broj)) + "), a dodatak od " + u.Parametri.ZatvorKolosekaMin + " min nije uračunat.");
                if (z.Vrsta != "PREVOZ") continue;
                decimal masa = z.Poslovi.Sum(j => j.BrutoT ?? 0) + sve.Except(vucne).Sum(x => x.Serija == null ? 0 : x.Serija.MasaT ?? 0);
                bool provereno = vucne.Count > 0 && vucne.All(x => x.Serija != null && x.Serija.Tablica.Count > 0);
                decimal zbir = provereno ? Dozvoljena(vucne.Select(x => x.Serija).ToList(), z.Deonice, veze, u) : 0;
                if (provereno && masa > zbir + 0.5m) kr(z, null, "masa", "Voz " + masa.ToString("0") + " t, a dozvoljeno je " + zbir.ToString("0") + " t (" + string.Join(" + ", vucne.Select(x => x.Oznaka)) + ").");
                foreach (DeoPuta d in z.Delovi.Where(q => q.TrasaID.HasValue))
                {
                    TrasaZaRutu t = u.Trase.FirstOrDefault(q => q.ID == d.TrasaID.Value);
                    if (t == null) continue;
                    if (t.MaxMasaT.HasValue && masa > t.MaxMasaT.Value) kr(z, null, "masa trase", "Trasa " + t.Broj + " dozvoljava " + t.MaxMasaT.Value.ToString("0") + " t, a voz ima " + masa.ToString("0") + " t.");
                    if (t.MaxDuzinaM.HasValue && z.DuzinaM.HasValue && z.DuzinaM.Value > t.MaxDuzinaM.Value) kr(z, null, "dužina trase", "Trasa " + t.Broj + " dozvoljava " + t.MaxDuzinaM.Value.ToString("0") + " m, a voz ima " + z.DuzinaM.Value.ToString("0") + " m.");
                }
                if (!z.Fiksan && z.PauzaMin < u.Parametri.PauzaMin && z.Poslovi.Any(j => u.Prevozi.Any(q => q.JobID == j.JobID && q.Izvor == j.Izvor && q.Grupa == j.Grupa && q.DoID == z.DoID)))
                    kr(z, null, "pauza", "U krajnjoj stanici " + st(z.DoID) + " upisano je " + z.PauzaMin + " min pauze, a treba " + u.Parametri.PauzaMin + ".");
                foreach (JobNaZadatku j in z.Poslovi)
                {
                    PrevozPosla p = u.Prevozi.FirstOrDefault(q => q.JobID == j.JobID && q.Izvor == j.Izvor && q.Grupa == j.Grupa);
                    ZadatakPlana pre = plan.Zadaci.Where(q => q != z && q.Vrsta == "PREVOZ" && q.Polazak < z.Polazak && (!z.TekstRB.HasValue || q.DoID == z.OdID) && q.Poslovi.Any(x => x.JobID == j.JobID && x.Izvor == j.Izvor && x.Grupa == j.Grupa && x.Deo == j.Deo)).OrderByDescending(q => q.Polazak).FirstOrDefault();
                    int? kola = pre != null ? pre.DoID : p == null ? null : p.OdID;
                    if (kola.HasValue && kola.Value != z.OdID) kr(z, null, z.TekstRB.HasValue ? "kola po tekstu" : "kola nisu u stanici", "ID " + j.Broj + ": kola su u st. " + st(kola.Value) + ", a zadatak kreće iz st. " + st(z.OdID) + ".");
                    if (pre != null && z.Polazak < pre.Dolazak - Tolerancija) kr(z, null, "kola nisu u stanici", "ID " + j.Broj + ": kola stižu u " + pre.Dolazak.ToString("dd.MM. HH:mm") + ", a polazak je u " + z.Polazak.ToString("HH:mm") + ".");
                    if (pre == null && p != null && !z.Fiksan && z.Polazak < plan.Od.AddMinutes(u.Parametri.PripremaNaPocetkuMin) - Tolerancija) kr(z, null, "priprema na početku", "ID " + j.Broj + ": voz polazi u " + z.Polazak.ToString("dd.MM. HH:mm") + ", a pre polaska treba " + u.Parametri.PripremaNaPocetkuMin + " min za pregled i manevru.");
                    if (pre == null && p != null && p.RaspolozivOd.HasValue && z.Polazak < p.RaspolozivOd.Value - Tolerancija) kr(z, null, "kola nisu u stanici", "ID " + j.Broj + ": kola su u stanici od " + p.RaspolozivOd.Value.ToString("dd.MM. HH:mm") + ".");
                    if (j.Grupa == 2)
                    {
                        ZadatakPlana g1 = plan.Zadaci.Where(q => q.Vrsta == "PREVOZ" && q.Poslovi.Any(x => x.JobID == j.JobID && x.Izvor == j.Izvor && x.Grupa == 1)).OrderByDescending(q => q.Dolazak).FirstOrDefault();
                        if (g1 != null && z.Polazak < g1.Dolazak - Tolerancija) kr(z, null, "redosled grupa", "ID " + j.Broj + ": odlazak pre dolaska kola grupom 1.");
                        else if (g1 != null && p != null && !z.Fiksan && pre == null && !p.ETD.HasValue && z.Polazak < g1.Dolazak.AddMinutes(u.Parametri.StajanjeKolaMin) - Tolerancija)
                            kr(z, null, "stajanje kola", "ID " + j.Broj + ": kola stižu u " + g1.Dolazak.ToString("dd.MM. HH:mm") + ", a polaze pre isteka " + u.Parametri.StajanjeKolaMin + " min.");
                    }
                }
            }
            // Deo voza se ne šalje ako svi delovi nisu isplanirani do kraja puta; izuzetak je samo ručna izmena korisnika.
            foreach (PrevozPosla x in u.Prevozi.Where(q => !u.Izuzet(q)))
            {
                var njegovi = plan.Zadaci.Where(z => z.Vrsta == "PREVOZ" && z.Poslovi.Any(j => j.JobID == x.JobID && j.Izvor == x.Izvor && j.Grupa == x.Grupa)).ToList();
                if (njegovi.Count == 0 || njegovi.Any(z => z.Fiksan || z.TekstRB.HasValue)) continue;
                List<JobNaZadatku> stigli = njegovi.Where(z => z.DoID == x.DoID).SelectMany(z => z.Poslovi).Where(j => j.JobID == x.JobID && j.Izvor == x.Izvor && j.Grupa == x.Grupa).ToList();
                int delova = njegovi.SelectMany(z => z.Poslovi).Where(j => j.JobID == x.JobID && j.Izvor == x.Izvor && j.Grupa == x.Grupa).Max(j => j.Delova), ima = stigli.Select(j => j.Deo).Distinct().Count();
                if (ima < delova) kr(njegovi[0], null, "deo voza", "ID " + x.Broj + ": do krajnje stanice je isplanirano " + ima + " od " + delova + " delova voza.");
            }
            Brzina(plan, u, veze, kr, st);
            Osoblje(plan, u, l, st);
            l.AddRange(TmpProveraPrevoza.Proveri(plan, u));
            // Šta je korisnik zadao tekstom ne menja se i ne odbija, nego se prikazuje kao upozorenje iz teksta.
            foreach (ProblemPlana x in l.Where(q => q.Vrsta == VrstaProblema.Krsenje && q.ZadatakRB.HasValue && q.Razlog != null && IzTeksta.Contains(q.Razlog)))
            {
                ZadatakPlana z = plan.Zadatak(x.ZadatakRB);
                if (z != null && z.TekstRB.HasValue) x.Razlog = TmpRasporedTeksta.IzTeksta + x.Razlog;
            }
            return l;
        }

        private static readonly HashSet<string> IzTeksta = new HashSet<string> { "isključena lokomotiva", "zauzeta lokomotiva", "van kontaktne mreže", "osovinsko opterećenje", "zatvor pruge", "masa", "pauza", "kola po tekstu" };

        // Vmax je gornja granica: vožnja (svi njeni delovi zajedno, jer se deli srazmerno km) ne sme da traje kraće od km / Vmax.
        private static void Brzina(PlanTmp plan, UlazPlana u, Dictionary<int, VezaMreze> veze, Action<ZadatakPlana, int?, string, string> kr, Func<int, string> st)
        {
            foreach (var g in plan.Zadaci.Where(z => (z.Vrsta == "PREVOZ" || z.Vrsta == "REZI") && z.OdID != z.DoID && z.Deonice.Count > 0)
                .GroupBy(z => z.Vrsta == "PREVOZ" && z.Poslovi.Count > 0 ? "J" + z.Poslovi[0].Posao + "/" + z.Poslovi[0].Grupa + "/" + z.Poslovi[0].Deo : "L" + z.Vucna))
            {
                if (g.Any(z => z.Fiksan)) continue;
                double treba = 0;
                foreach (ZadatakPlana z in g)
                {
                    decimal vs = z.Lokomotive.Where(q => q.Uloga != "PREVOZI_SE").Select(q => plan.Lokomotive.FirstOrDefault(x => x.ID == q.LokomotivaID)).Where(x => x != null && x.Serija != null && x.Serija.VmaxKmh > 0).Select(x => x.Serija.VmaxKmh.Value).DefaultIfEmpty(999).Min();
                    foreach (DeonicaRute d in z.Deonice)
                    {
                        decimal v = veze[d.VezaID].Vmax.HasValue && veze[d.VezaID].Vmax.Value > 0 ? veze[d.VezaID].Vmax.Value : u.Parametri.BrzinaBezVmax;
                        treba += (double)(d.Km / Math.Min(Math.Min(v, vs), u.Parametri.VmaxTeretnog)) * 60;
                    }
                }
                double ima = g.Sum(z => (z.Dolazak - z.Polazak).TotalMinutes);
                if (ima < treba - 1 - g.Count()) kr(g.First(), null, "brže od Vmax", st(g.First().OdID) + " – " + st(g.Last().DoID) + ": planirano " + ima.ToString("0") + " min, a sa Vmax-om treba najmanje " + treba.ToString("0") + " min.");
            }
        }

        private static void Osoblje(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, Func<int, string> st)
        {
            Primopredaje(plan, u, l, st);
            PrvoRedovni(plan, u, l);
            double produzenje = u.Parametri.ProduzenjeSmeneMin;
            foreach (IGrouping<int, MestoOsoblja> g in plan.Osoblje.Where(x => x.DeSifra.HasValue).GroupBy(x => x.DeSifra.Value))
            {
                MestoOsoblja pre = null;
                foreach (List<MestoOsoblja> poziv in g.Where(x => x.Izvor == IzvorOsobe.Dezurstvo || x.Izvor == IzvorOsobe.NaPoziv).GroupBy(x => x.SmenaOd).Select(q => q.ToList()))
                {
                    MestoOsoblja zadnji = poziv.OrderByDescending(x => x.Do).FirstOrDefault();
                    double vise = zadnji != null && NaVozu(zadnji) ? produzenje - 1 : 0;
                    // Vreme teče od dolaska u stanicu preuzimanja (dorada v6); ko stanuje u toj stanici, ili plan nema prevoz, od preuzimanja.
                    DateTime dosao = poziv.Min(x => x.Od);
                    int prvaStanica = poziv.OrderBy(x => x.Od).First().StanicaOdID;
                    foreach (PutovanjeOsobe q in plan.Putovanja.Where(q => q.DeSifra == g.Key && q.Svrha == "DOLAZAK" && q.Nacin != "NEMA" && q.DoID == prvaStanica && q.Dolazak <= dosao && !g.Any(m => m.Od < dosao && m.Od >= q.Dolazak)).OrderByDescending(q => q.Dolazak).Take(1).ToList())
                        if ((dosao - q.Dolazak).TotalHours < 24) dosao = q.Dolazak;
                    if (poziv.Count > 0 && (zadnji.Do - dosao).TotalMinutes > u.Parametri.MaxRadPozivH * 60 + vise + Tolerancija.TotalMinutes)
                        Dodaj(l, poziv[0], "radno vreme", poziv[0].Osoba + ": od " + (dosao < poziv.Min(x => x.Od) ? "dolaska u st. " + st(prvaStanica) + " " : "") + dosao.ToString("dd.MM. HH:mm") + " do " + poziv.Max(x => x.Do).ToString("dd.MM. HH:mm") + ", duže od " + u.Parametri.MaxRadPozivH.ToString("0") + " h.");
                }
                Odmor(plan, u, l, g.Where(x => x.SmenaOd.HasValue).ToList());
                foreach (MestoOsoblja m in g.OrderBy(x => x.Od).ThenBy(x => x.Do))
                {
                    ZadatakPlana z = plan.Zadaci.FirstOrDefault(x => x.RB == m.ZadatakRB);
                    bool istaLok = pre != null && m.LokomotivaID.HasValue && m.LokomotivaID == pre.LokomotivaID;
                    if (pre == null || m.SmenaOd != pre.SmenaOd) IzOJ(plan, u, l, m, st);
                    else if (!istaLok && m.Od >= pre.Do - Tolerancija && pre.StanicaDoID != m.StanicaOdID && PutH(u, pre.StanicaDoID, m.StanicaOdID, pre.Do, NaVozu(m)) > (m.Od - pre.Do + Tolerancija).TotalHours)
                        Dodaj(l, m, "osoba na dva mesta", m.Osoba + ": u " + pre.Do.ToString("HH:mm") + " je u st. " + st(pre.StanicaDoID) + ", pa ne stiže u st. " + st(m.StanicaOdID) + " do " + m.Od.ToString("dd.MM. HH:mm") + ".");
                    if (pre != null && m.Od < pre.Do - Tolerancija && !istaLok)
                        Dodaj(l, m, "osoba na dva mesta", m.Osoba + ": zadatak u " + m.Od.ToString("dd.MM. HH:mm") + " počinje pre kraja prethodnog (" + pre.Do.ToString("HH:mm") + ").");
                    if (pre == null || m.Do > pre.Do) pre = m;
                    if (m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && m.Od < m.SmenaOd.Value.AddMinutes(NaVozu(m) ? -u.Parametri.SmenaNajranijeMin : 0) - Tolerancija)
                        Dodaj(l, m, "radno vreme", m.Osoba + ": zadatak počinje u " + m.Od.ToString("dd.MM. HH:mm") + ", a smena u " + m.SmenaOd.Value.ToString("HH:mm") + ".");
                    if (u.Osoblje != null && u.Osoblje.Kontekst != null && u.Osoblje.Kontekst.Odsustva.Any(x => x.DeSifra == g.Key && x.Od.Date <= m.Do.Date && x.Do.Date >= m.Od.Date)) Dodaj(l, m, "odsustvo", m.Osoba + " je odsutan.");
                    // Započeta vožnja sme da se završi manje od PRODUZENJE_SMENE_MAX_MIN posle kraja smene; stanično osoblje radi samo u smeni.
                    if (m.SmenaDo.HasValue && m.Do > m.SmenaDo.Value + Tolerancija && !(NaVozu(m) && z != null && z.Voznja && z.Polazak < m.SmenaDo.Value && m.Do <= z.Dolazak + Tolerancija && (m.Do - m.SmenaDo.Value).TotalMinutes < produzenje))
                        Dodaj(l, m, "radno vreme", m.Osoba + ": zadatak traje do " + m.Do.ToString("dd.MM. HH:mm") + ", a smena do " + m.SmenaDo.Value.ToString("HH:mm") + ".");
                    if (m.Uloga != PonudaOsoblja.UlogaMasinovodja || !m.LokomotivaID.HasValue || u.Osoblje == null || u.Osoblje.Kontekst == null) continue;
                    string ne = PonudaOsoblja.NeznaVoz(u.Osoblje.Kontekst, g.Key, new[] { m.LokomotivaID.Value }, new TerminPosla(), m.Od);
                    if (ne != null) Dodaj(l, m, "kvalifikacija", m.Osoba + ": " + ne + ".");
                }
                Znanje(plan, u, l, g.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.LokomotivaID.HasValue).OrderBy(m => m.Od).ToList(), st);
                JednaLokomotiva(plan, u, l, g.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.LokomotivaID.HasValue).OrderBy(m => m.Od).ToList(), st);
            }
            if (u.Osoblje != null) BezMasinovodje(plan, u, l, st);
        }

        // Svaka deonica na putu mora da bude poznata, osim neprekidnog dela do SPOJ_BEZ_ZNANJA_KM između dve poznate na istoj vožnji.
        private static void Znanje(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, List<MestoOsoblja> njegovi, Func<int, string> st)
        {
            if (u.Osoblje == null || u.Osoblje.Kontekst == null) return;
            var voznja = new List<KeyValuePair<MestoOsoblja, DeonicaRute>>();
            ZadatakPlana pre = null;
            MestoOsoblja preM = null;
            Action kraj = () =>
            {
                Func<int, bool> zna = i =>
                {
                    var t = new TerminPosla();
                    DeonicaRute d = voznja[i].Value;
                    t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
                    return PonudaOsoblja.NeznaVoz(u.Osoblje.Kontekst, voznja[i].Key.DeSifra.Value, new[] { voznja[i].Key.LokomotivaID.Value }, t, voznja[i].Key.Od) == null;
                };
                bool[] z = Enumerable.Range(0, voznja.Count).Select(zna).ToArray();
                for (int i = 0; i < z.Length; i++)
                {
                    if (z[i]) continue;
                    int j = i;
                    decimal km = 0;
                    while (j < z.Length && !z[j]) km += voznja[j++].Value.Km;
                    string deo = st(voznja[i].Value.OdID) + " – " + st(voznja[j - 1].Value.DoID) + ", " + km.ToString("0.#") + " km";
                    if (i == 0 || j == z.Length) Dodaj(l, voznja[i].Key, "kvalifikacija", voznja[i].Key.Osoba + " ne zna prugu: " + deo + " (na početku ili kraju puta).");
                    else if (km > u.Parametri.SpojBezZnanjaKm) Dodaj(l, voznja[i].Key, "kvalifikacija", voznja[i].Key.Osoba + " ne zna prugu: " + deo + ", duže od " + u.Parametri.SpojBezZnanjaKm.ToString("0") + " km.");
                    i = j;
                }
                voznja.Clear();
            };
            foreach (MestoOsoblja m in njegovi)
            {
                ZadatakPlana z = plan.Zadaci.FirstOrDefault(x => x.RB == m.ZadatakRB);
                if (z == null) continue;
                bool nastavlja = pre != null && preM.LokomotivaID == m.LokomotivaID && pre.Vrsta == z.Vrsta && pre.DoID == z.OdID && pre.Poslovi.Count == z.Poslovi.Count && pre.Poslovi.All(p => z.Poslovi.Any(q => q.JobID == p.JobID && q.Izvor == p.Izvor && q.Grupa == p.Grupa && q.Deo == p.Deo));
                if (!nastavlja) kraj();
                voznja.AddRange(z.Deonice.Select(d => new KeyValuePair<MestoOsoblja, DeonicaRute>(m, d)));
                pre = z;
                preM = m;
            }
            kraj();
        }

        // U jednoj smeni: nema povratka na lokomotivu sa koje je sišao, a redovni je napušta samo kad na njoj više nema posla ili dalje ne zna prugu.
        private static void JednaLokomotiva(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, List<MestoOsoblja> njegovi, Func<int, string> st)
        {
            foreach (List<MestoOsoblja> s in njegovi.GroupBy(m => m.SmenaOd).Select(g => g.ToList()))
            {
                var bio = new HashSet<int>();
                for (int i = 1; i < s.Count; i++)
                {
                    int stara = s[i - 1].LokomotivaID.Value, nova = s[i].LokomotivaID.Value;
                    // Sišao je i kad je između njegova dva zadatka istu lokomotivu vozio drugi.
                    if (stara == nova && !plan.Osoblje.Any(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.LokomotivaID == nova && m.DeSifra.HasValue && m.DeSifra != s[i].DeSifra && m.Od >= s[i - 1].Do && m.Od < s[i].Od)) continue;
                    bio.Add(stara);
                    if (bio.Contains(nova)) Dodaj(l, s[i], "povratak na lokomotivu", s[i].Osoba + " se u istoj smeni vraća na lokomotivu sa koje je sišao, u st. " + st(s[i].StanicaOdID) + " u " + s[i].Od.ToString("dd.MM. HH:mm") + ".");
                    if (stara == nova || s[i].Izvor != IzvorOsobe.Turnus) continue;
                    ZadatakPlana zadnji = plan.Zadaci.FirstOrDefault(z => z.RB == s[i - 1].ZadatakRB);
                    ZadatakPlana jos = zadnji == null ? null : plan.Zadaci.Where(z => !z.Stajanje && z.RB != zadnji.RB && z.Polazak >= zadnji.Dolazak - Tolerancija && z.Polazak < s[i].SmenaDo && z.Lokomotive.Any(q => q.LokomotivaID == stara && q.Uloga != "PREVOZI_SE") && z.Polazak < s[i].Od - Tolerancija).OrderBy(z => z.Polazak).FirstOrDefault();
                    if (jos == null) continue;
                    // Lokomotivu je pred kraj njegove smene po pravilu preuzela naredna.
                    if (jos.Polazak >= s[i].SmenaDo.Value.AddMinutes(-u.Parametri.SmenaNajranijeMin) - Tolerancija && plan.Osoblje.Any(m => m.ZadatakRB == jos.RB && m.LokomotivaID == stara && m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && Math.Abs((m.SmenaOd.Value - s[i].SmenaDo.Value).TotalMinutes) <= 60)) continue;
                    bool zna = true;
                    if (jos.Deonice.Count > 0 && u.Osoblje != null && u.Osoblje.Kontekst != null)
                    {
                        var t = new TerminPosla();
                        foreach (DeonicaRute d in jos.Deonice) t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
                        zna = PonudaOsoblja.NeznaVoz(u.Osoblje.Kontekst, s[i].DeSifra.Value, new[] { stara }, t, s[i].Od) == null;
                    }
                    double vozi = s.Skip(i).Where(m => m.LokomotivaID != stara).Select(m => plan.Zadaci.FirstOrDefault(z => z.RB == m.ZadatakRB)).Where(z => z != null).Sum(z => (z.Dolazak - z.Polazak).TotalHours);
                    if (zna || vozi < u.Parametri.MinVoznjaPrelazH - 0.02) Dodaj(l, s[i], PrelazakRedovnog, s[i].Osoba + " prelazi na drugu lokomotivu, a njegova u smeni ima još posla (u " + jos.Polazak.ToString("dd.MM. HH:mm") + ").");
                }
            }
        }

        // Lokomotiva se ne kreće bez mašinovođe. Zadatak koji je korisnik upisao ili zaključao ostaje, uz upozorenje, a voz tada nije isplaniran.
        private static void BezMasinovodje(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, Func<int, string> st)
        {
            foreach (ZadatakPlana z in plan.Zadaci.Where(q => q.Vrsta == "PREVOZ" || q.Vrsta == "REZI" || q.Vrsta == "MANEVRA"))
                foreach (LokNaZadatku q in z.Lokomotive.Where(q => q.Uloga != "PREVOZI_SE"))
                {
                    if (plan.Osoblje.Any(m => m.ZadatakRB == z.RB && m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue && (m.LokomotivaID ?? q.LokomotivaID) == q.LokomotivaID)) continue;
                    l.Add(new ProblemPlana
                    {
                        Vrsta = z.Fiksan || plan.Izvor == IzvorPlana.Operatika ? VrstaProblema.Upozorenje : VrstaProblema.Krsenje, Razlog = KretanjeBez, ZadatakRB = z.RB, LokomotivaID = q.LokomotivaID, Izvor = z.Poslovi.Select(j => j.Izvor).FirstOrDefault(), JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(), Grupa = z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(),
                        Opis = "Lokomotiva kreće iz st. " + st(z.OdID) + " u " + z.Polazak.ToString("dd.MM. HH:mm") + " bez mašinovođe."
                    });
                    foreach (JobNaZadatku j in z.Poslovi.Where(j => z.Vrsta == "PREVOZ" && u.Prevozi.Any(x => x.JobID == j.JobID && x.Izvor == j.Izvor && x.Grupa == j.Grupa) && !plan.Problemi.Any(x => x.Vrsta == VrstaProblema.Neisplaniran && x.Izvor == j.Izvor && x.JobID == j.JobID && x.Grupa == j.Grupa)))
                        l.Add(new ProblemPlana { Vrsta = VrstaProblema.Krsenje, Razlog = "voz bez mašinovođe", ZadatakRB = z.RB, LokomotivaID = q.LokomotivaID, Izvor = j.Izvor, JobID = j.JobID, Grupa = j.Grupa, Opis = "Posao " + j.Broj + " se vodi kao isplaniran, a nema mašinovođu na celom putu." });
                }
        }

        internal const string PrelazakRedovnog = "prelazak redovnog";
        internal const string KretanjeBez = "kretanje bez mašinovođe";

        // Između dve smene iste osobe, od kraja poslednje vožnje.
        private static void Odmor(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, List<MestoOsoblja> njegovi)
        {
            if (u.Osoblje == null) return;
            List<MestoOsoblja> pre = null;
            foreach (List<MestoOsoblja> s in njegovi.GroupBy(m => m.SmenaOd).Select(g => g.OrderBy(m => m.Od).ToList()).OrderBy(g => g[0].Od))
            {
                Func<MestoOsoblja, DateTime> radiDo = m => { ZadatakPlana z = plan.Zadaci.FirstOrDefault(q => q.RB == m.ZadatakRB); return m.LokomotivaID.HasValue && z != null && z.Dolazak < m.Do ? z.Dolazak : m.Do; };
                // U pauzi od osam sati ide kući, i u istom dežurstvu (dorada v6). Kad plan ima prevoz, to proverava TmpProveraPrevoza, od dolaska u OJ.
                if (plan.Putovanja.Count == 0)
                {
                    DateTime radio = radiDo(s[0]);
                    foreach (MestoOsoblja m in s.Skip(1))
                    {
                        double pauza = (m.Od - radio + Tolerancija).TotalHours;
                        if ((m.Od - radio).TotalHours >= 8 && pauza < u.Osoblje.OdmorPosleSmeneH) Dodaj(l, m, "odmor", m.Osoba + ": u istoj smeni ima pauzu od " + pauza.ToString("0.#") + " h, a pre sledećeg voza treba " + u.Osoblje.OdmorPosleSmeneH.ToString("0") + " h odmora.");
                        if (radiDo(m) > radio) radio = radiDo(m);
                    }
                }
                if (pre != null)
                {
                    DateTime kraj = pre.Max(radiDo);
                    double h = (s[0].Od - kraj + Tolerancija).TotalHours;
                    if (h < u.Osoblje.OdmorPosleSmeneH) Dodaj(l, s[0], "odmor", s[0].Osoba + ": između smena ima " + h.ToString("0.#") + " h odmora, a treba " + u.Osoblje.OdmorPosleSmeneH.ToString("0") + " h.");
                }
                pre = s;
            }
        }

        private static bool NaVozu(MestoOsoblja m) { return m.Uloga == PonudaOsoblja.UlogaMasinovodja || m.Uloga == PonudaOsoblja.UlogaPomocnik || m.Uloga == PonudaOsoblja.UlogaVozovodja; }

        // Put od stanice do stanice: drumom po matrici, sa primopredajom kad ide na lokomotivu; bez matrice po dužini pruge.
        private static double PutH(UlazPlana u, int od, int doS, DateTime krece, bool naLokomotivu)
        {
            if (od == doS || u.Kontekst.Graf == null) return 0;
            if (u.Putevi != null)
            {
                DateTime t = u.Putevi.Stize(od, doS, krece);
                return t == DateTime.MaxValue ? double.MaxValue : (t - krece).TotalHours + (naLokomotivu ? u.Parametri.PrimopredajaMin / 60.0 : 0);
            }
            decimal km;
            return u.Kontekst.Graf.Rastojanja(od).TryGetValue(doS, out km) ? (double)(km / u.Parametri.BrzinaPutaOsoblja) : double.MaxValue;
        }

        // Prvi zadatak u smeni: od početka smene (dežurni i na poziv od početka plana) do polaska mora da stane put iz OJ.
        private static void IzOJ(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, MestoOsoblja m, Func<int, string> st)
        {
            if (!m.OJStanicaID.HasValue) return;
            // Ko je krenuo još po prethodnom planu (Krenuli) polazi pre početka ovog.
            DateTime pocetak = plan.Od, krenuo;
            if (m.DeSifra.HasValue && u.Krenuli.TryGetValue(m.DeSifra.Value, out krenuo) && krenuo < pocetak) pocetak = krenuo;
            DateTime krece = m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && m.SmenaOd.Value > pocetak ? m.SmenaOd.Value : pocetak;
            // Naredna smena sme da krene pre svog turnusa da smeni redovnog, ali ne preuzima ranije od SMENA_NAJRANIJE_MIN.
            if (krece > pocetak)
            {
                MestoOsoblja pre = plan.Osoblje.Where(q => q.LokomotivaID.HasValue && q.LokomotivaID == m.LokomotivaID && q.Uloga == m.Uloga && q.DeSifra != m.DeSifra && q.Od < m.Od).OrderByDescending(q => q.Od).FirstOrDefault();
                if (pre != null && pre.Izvor == IzvorOsobe.Turnus && pre.SmenaDo.HasValue && Math.Abs((pre.SmenaDo.Value - m.SmenaOd.Value).TotalMinutes) <= 60)
                {
                    if (m.Od < m.SmenaOd.Value.AddMinutes(-u.Parametri.SmenaNajranijeMin) - Tolerancija) Dodaj(l, m, "smena redovnog", m.Osoba + " preuzima u " + m.Od.ToString("dd.MM. HH:mm") + ", ranije od " + u.Parametri.SmenaNajranijeMin.ToString("0") + " min pre početka smene.");
                    krece = pocetak;
                }
            }
            double h = PutH(u, m.OJStanicaID.Value, m.StanicaOdID, krece, NaVozu(m));
            if (h > (m.Od - krece + Tolerancija).TotalHours)
                Dodaj(l, m, "ne stiže iz OJ", m.Osoba + ": iz OJ " + st(m.OJStanicaID.Value) + " ne stiže u st. " + st(m.StanicaOdID) + " do " + m.Od.ToString("dd.MM. HH:mm") + ".");
        }

        internal const string SmenaPreKraja = "smena pre krajnje stanice";

        // Smene posade na lokomotivi: samo u stanici, dok voz stoji, a redovni se redovnim menja tek na kraju svoje smene.
        // Lokomotiva koja je između dva zadatka raspremljena (RASPREMA_OD_H) nema primopredaju.
        private static void Primopredaje(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, Func<int, string> st)
        {
            foreach (var g in plan.Osoblje.Where(m => NaVozu(m) && m.LokomotivaID.HasValue).GroupBy(m => new { m.LokomotivaID, m.Uloga }))
            {
                MestoOsoblja a = null;
                foreach (MestoOsoblja b in g.OrderBy(m => m.Od).ThenBy(m => m.RB))
                {
                    MestoOsoblja pre = a;
                    a = b;
                    if (pre == null || !pre.DeSifra.HasValue || !b.DeSifra.HasValue || pre.DeSifra == b.DeSifra) continue;
                    ZadatakPlana za = plan.Zadaci.FirstOrDefault(z => z.RB == pre.ZadatakRB);
                    DateTime stao = za == null || za.RB == b.ZadatakRB ? pre.Do : za.Dolazak;
                    if ((b.Od - stao).TotalHours >= u.Parametri.RaspremaOdH - Tolerancija.TotalHours) continue;
                    string ko = "U st. " + st(b.StanicaOdID) + " u " + b.Od.ToString("dd.MM. HH:mm") + " silazi " + pre.Osoba + ", preuzima " + b.Osoba;
                    if (u.MestaSmene.Count > 0 && !u.MestaSmene.Contains(b.StanicaOdID)) Dodaj(l, b, "smena van stanice", ko + ", a mesto nije stanica.");
                    if ((b.Od - stao).TotalMinutes < u.Parametri.PrimopredajaMin - 1) Dodaj(l, b, "primopredaja", ko + ", a voz ne stoji " + u.Parametri.PrimopredajaMin + " min.");
                    if (pre.Izvor != IzvorOsobe.Turnus || !pre.SmenaDo.HasValue) continue;
                    // Voz podeljen zbog smene, a ista posada bi u krajnju stanicu stigla najkasnije sat posle kraja turnusa.
                    ZadatakPlana zb = plan.Zadaci.FirstOrDefault(z => z.RB == b.ZadatakRB), kraj = za == null || zb == null || za.RB == zb.RB || !Nastavak(za, zb) ? null : zb;
                    for (ZadatakPlana t = kraj; t != null; t = plan.Zadaci.FirstOrDefault(q => q != t && q.Polazak >= t.Dolazak - Tolerancija && Nastavak(t, q))) kraj = t;
                    if (kraj != null && b.Uloga == PonudaOsoblja.UlogaMasinovodja && !za.Fiksan && !zb.Fiksan && stao + (kraj.Dolazak - zb.Polazak) <= pre.SmenaDo.Value.AddMinutes(u.Parametri.ProduzenjeSmeneMin) - Tolerancija && !NeZnaDalje(plan, u, pre, b))
                        Dodaj(l, b, SmenaPreKraja, ko + ", a ista posada bi u st. " + st(kraj.DoID) + " stigla najkasnije sat posle kraja smene.");
                    if (b.Od >= pre.SmenaDo.Value - Tolerancija) continue;
                    // Naredna smena preuzima do SMENA_NAJRANIJE_MIN pre kraja; ako je prethodni već prešao na drugu lokomotivu, ova je slobodna.
                    bool naredna = b.SmenaDo > pre.SmenaDo.Value.AddHours(1) && b.Od >= pre.SmenaDo.Value.AddMinutes(-u.Parametri.SmenaNajranijeMin) - Tolerancija;
                    bool presao = plan.Osoblje.Any(m => m.DeSifra == pre.DeSifra && m.Uloga == pre.Uloga && m.LokomotivaID.HasValue && m.LokomotivaID != pre.LokomotivaID && m.Od >= stao - Tolerancija && m.Od <= b.Od + Tolerancija);
                    if (b.Izvor == IzvorOsobe.Turnus && !naredna && !presao && !NeZnaDalje(plan, u, pre, b)) Dodaj(l, b, "smena redovnog", ko + ", a smena redovnog traje do " + pre.SmenaDo.Value.ToString("dd.MM. HH:mm") + ".");
                }
            }
        }

        // Ista vožnja podeljena na dva zadatka.
        private static bool Nastavak(ZadatakPlana t, ZadatakPlana q) { return q.Vrsta == t.Vrsta && q.OdID == t.DoID && q.Poslovi.Count > 0 && q.Poslovi.Count == t.Poslovi.Count && t.Poslovi.All(a => q.Poslovi.Any(w => w.JobID == a.JobID && w.Izvor == a.Izvor && w.Grupa == a.Grupa && w.Deo == a.Deo)); }

        // Prethodni ne zna ostatak iste vožnje (i kad je dalje podeljena), pa sme da ga smeni i redovni usred smene.
        private static bool NeZnaDalje(PlanTmp plan, UlazPlana u, MestoOsoblja pre, MestoOsoblja b)
        {
            if (u.Osoblje == null || u.Osoblje.Kontekst == null) return false;
            ZadatakPlana z = plan.Zadaci.FirstOrDefault(q => q.RB == b.ZadatakRB);
            for (int i = 0; z != null && i < 20; i++)
            {
                if (!ZnaZadatak(u, pre.DeSifra.Value, b.LokomotivaID.Value, z, b.Od)) return true;
                ZadatakPlana t = z;
                z = plan.Zadaci.Where(q => q != t && q.Polazak >= t.Dolazak - Tolerancija && Nastavak(t, q)).OrderBy(q => q.Polazak).FirstOrDefault();
            }
            return false;
        }

        private static bool ZnaZadatak(UlazPlana u, int deSifra, int lok, ZadatakPlana z, DateTime dan)
        {
            var t = new TerminPosla();
            foreach (DeonicaRute d in z.Deonice) t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
            return PonudaOsoblja.NeznaVoz(u.Osoblje.Kontekst, deSifra, new[] { lok }, t, dan) == null;
        }

        // Dežurni ili čovek na poziv dobija lokomotivu samo kad je nijedan redovni do najvećeg kruga nije mogao preuzeti: slobodan je cele smene,
        // zna seriju i put, odmoran je, stiže do polaska i smena mu traje do kraja zadatka.
        private static void PrvoRedovni(PlanTmp plan, UlazPlana u, List<ProblemPlana> l)
        {
            if (u.Osoblje == null || u.Osoblje.Kontekst == null || u.Kontekst.Graf == null) return;
            List<MestoOsoblja> svi = plan.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue && m.LokomotivaID.HasValue).OrderBy(m => m.Od).ToList();
            foreach (MestoOsoblja m in svi.Where(m => m.Izvor == IzvorOsobe.Dezurstvo || m.Izvor == IzvorOsobe.NaPoziv))
            {
                MestoOsoblja pre = svi.LastOrDefault(q => q != m && q.LokomotivaID == m.LokomotivaID && q.Od < m.Od);
                ZadatakPlana z = plan.Zadaci.FirstOrDefault(q => q.RB == m.ZadatakRB);
                if (z == null || z.Fiksan || (pre != null && pre.DeSifra == m.DeSifra)) continue;
                if (pre != null && (m.Od - pre.Do).TotalHours < u.Parametri.RaspremaOdH && pre.Izvor == IzvorOsobe.Turnus && m.Od < pre.SmenaDo && !NeZnaDalje(plan, u, pre, m)) continue;
                // Bez vremena za primopredaju preuzima i ono što sledi, pa se gleda ceo taj rad.
                var rad = new List<ZadatakPlana> { z };
                for (ZadatakPlana t = z; t != null;)
                {
                    ZadatakPlana n = plan.Zadaci.Where(q => q != t && !q.Stajanje && q.Polazak >= t.Dolazak - Tolerancija && q.Lokomotive.Any(w => w.LokomotivaID == m.LokomotivaID && w.Uloga != "PREVOZI_SE")).OrderBy(q => q.Polazak).FirstOrDefault();
                    double min = n == null ? 0 : (n.Polazak - t.Dolazak).TotalMinutes;
                    t = n == null || min >= u.Parametri.RaspremaOdH * 60 || (min >= u.Parametri.PrimopredajaMin - 1 && (u.MestaSmene.Count == 0 || u.MestaSmene.Contains(n.OdID))) || rad.Contains(n) ? null : n;
                    if (t != null) rad.Add(t);
                }
                DateTime gotov = rad[rad.Count - 1].Dolazak;
                foreach (RadnikTmp r in u.Osoblje.Radnici.Where(q => q.Redovni && q.OJ.HasValue && q.Osoba.Masinovodja && q.Od <= m.Od && q.Do >= gotov))
                {
                    int sifra = r.Osoba.DeSifra;
                    decimal km = 0;
                    if (u.Putevi != null) { if (!(u.Putevi.Km(r.OJ.Value, z.OdID) <= (double)u.Parametri.Krugovi.Max())) continue; }
                    else if (r.OJ.Value != z.OdID && (!u.Kontekst.Graf.Rastojanja(r.OJ.Value).TryGetValue(z.OdID, out km) || km > u.Parametri.Krugovi.Max())) continue;
                    if (!r.Osoba.Aktivan || !r.Osoba.VaziLekarski(m.Od) || !r.Osoba.PeriodicniIspit || rad.Any(q => !ZnaZadatak(u, sifra, m.LokomotivaID.Value, q, m.Od))) continue;
                    if (u.Osoblje.Kontekst.Odsustva.Any(q => q.DeSifra == sifra && q.Od.Date <= gotov.Date && q.Do.Date >= m.Od.Date)) continue;
                    if (plan.Osoblje.Any(q => q.DeSifra == sifra && q.Od < r.Do.AddHours(u.Osoblje.OdmorPosleSmeneH) && q.Do > r.Od.AddHours(-u.Osoblje.OdmorPosleSmeneH))) continue;
                    DateTime krece = r.Od > plan.Od ? r.Od : plan.Od;
                    if (PutH(u, r.OJ.Value, z.OdID, krece, true) > (m.Od - krece).TotalHours + 1e-6) continue;
                    Dodaj(l, m, "redovni pre na poziv", m.Osoba + " (" + IzvorOsobe.Naziv(m.Izvor) + ") preuzima lokomotivu u " + m.Od.ToString("dd.MM. HH:mm") + ", a mogao je redovni " + r.Osoba.Naziv + ".");
                    break;
                }
            }
        }

        private static void Dodaj(List<ProblemPlana> l, MestoOsoblja m, string razlog, string opis)
        {
            l.Add(new ProblemPlana { Vrsta = VrstaProblema.Krsenje, Razlog = razlog, ZadatakRB = m.ZadatakRB, LokomotivaID = m.LokomotivaID, Opis = opis });
        }

        // Najveća masa koja sme celom rutom: na svakoj deonici mora da postoji brzina iz tablice (od najmanje kolone tog reda) na kojoj je lokomotive vuku.
        private static decimal Dozvoljena(List<SerijaLok> s, IEnumerable<DeonicaRute> ruta, Dictionary<int, VezaMreze> veze, UlazPlana u)
        {
            decimal naj = decimal.MaxValue;
            foreach (DeonicaRute d in ruta)
            {
                VezaMreze v = veze[d.VezaID];
                bool odA = d.OdID == v.A;
                decimal uspon;
                if ((odA ? v.MerodavniUspon : v.MerodavniPad).HasValue) uspon = Math.Max(0, (odA ? v.MerodavniUspon : v.MerodavniPad).Value);
                else
                {
                    var iste = veze.Values.Where(x => v.PrugaID.HasValue && x.PrugaID == v.PrugaID && x.MerodavniUspon.HasValue && x.MerodavniPad.HasValue).ToList();
                    uspon = iste.Count == 0 ? u.Parametri.UsponBezPodatka : Math.Ceiling(iste.Sum(x => (odA ? x.MerodavniUspon.Value : x.MerodavniPad.Value) * Math.Max(x.Km, 0.1m)) / iste.Sum(x => Math.Max(x.Km, 0.1m)));
                }
                // Za brzinu manju od prve kolone Izracunaj vraća prvu kolonu, a to nije dozvola za sporiju vožnju: proveravaju se samo brzine iz reda.
                List<List<decimal>> kolone = s.Select(x => Kolone(x, uspon)).ToList();
                decimal naDeonici = 0;
                if (kolone.All(x => x.Count > 0))
                    foreach (decimal b in kolone.SelectMany(x => x).Distinct().Where(b => kolone.All(x => b >= x.Min())))
                    {
                        List<int?> t = s.Select(x => TabliceOpterecenjaRepo.Izracunaj(x.Tablica, uspon, b)).ToList();
                        if (t.Any(x => !x.HasValue)) continue;
                        decimal zbir = t.Sum(x => x.Value) * (s.Count > 1 ? u.Parametri.FaktorDveLok : 1);
                        if (zbir > naDeonici) naDeonici = zbir;
                    }
                if (naDeonici < naj) naj = naDeonici;
            }
            return naj;
        }

        private static List<decimal> Kolone(SerijaLok s, decimal uspon)
        {
            var red = s.Tablica.Where(x => x.BrzinaKmh.HasValue && x.TipTablice == "7a" && x.UsponPromil == 0 && uspon == 0).ToList();
            if (red.Count == 0)
            {
                var b = s.Tablica.Where(x => x.BrzinaKmh.HasValue && x.TipTablice == "7b" && x.UsponPromil >= uspon).ToList();
                decimal naj = b.Count == 0 ? 0 : b.Min(q => q.UsponPromil);
                red = b.Where(x => x.UsponPromil == naj).ToList();
            }
            return red.Select(x => x.BrzinaKmh.Value).ToList();
        }

        // Telegram koji utiče na vozove, a plan ga ne uzima u obzir: nov, izmenjen ili povučen posle pravljenja plana.
        internal sealed class UticajTelegrama
        {
            internal string Broj;
            internal bool Povucen;
            internal List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
        }

        internal static List<UticajTelegrama> Telegrami(PlanTmp plan, UlazPlana u, IList<TelegramOP> sada, DateTime od)
        {
            var l = new List<UticajTelegrama>();
            Dictionary<int, VezaMreze> veze = u.Kontekst.Veze.ToDictionary(v => v.ID);
            var vec = new HashSet<int>(plan.Problemi.Where(x => x.Vrsta == VrstaProblema.Krsenje && x.Razlog == "zatvor pruge" && x.ZadatakRB.HasValue).Select(x => x.ZadatakRB.Value));
            List<ZadatakPlana> vozovi = plan.Zadaci.Where(z => (z.Vrsta == "PREVOZ" || z.Vrsta == "REZI") && z.OdID != z.DoID && z.Dolazak > od && !vec.Contains(z.RB)).ToList();
            foreach (TelegramOP t in sada)
            {
                var x = new UticajTelegrama { Broj = (t.Broj ?? "").Trim() };
                string oznaka = "(telegram " + x.Broj + ",";
                foreach (ZadatakPlana z in vozovi)
                {
                    List<KeyValuePair<int, DateTime>> p = z.Prolasci();
                    for (int i = 0; i < z.Deonice.Count; i++)
                    {
                        if (p[i + 1].Value <= od || !Aktivan(t, p[i].Value, p[i + 1].Value)) continue;
                        int utice = Zatvor(t, z.Deonice[i], veze[z.Deonice[i].VezaID], u);
                        if (utice == 0 || (utice == 1 && (z.ZatvorOpis ?? "").Contains(oznaka))) continue;
                        x.Zadaci.Add(z);
                        break;
                    }
                }
                if (x.Zadaci.Count > 0) l.Add(x);
            }
            var brojevi = new HashSet<string>(sada.Select(t => (t.Broj ?? "").Trim()));
            foreach (var g in vozovi.Where(z => z.Polazak > od && z.ZatvorOpis != null).SelectMany(z => System.Text.RegularExpressions.Regex.Matches(z.ZatvorOpis, @"\(telegram ([^,]*),").Cast<System.Text.RegularExpressions.Match>().Select(m => new { z, Broj = m.Groups[1].Value })).Where(q => !brojevi.Contains(q.Broj)).GroupBy(q => q.Broj))
                l.Add(new UticajTelegrama { Broj = g.Key, Povucen = true, Zadaci = g.Select(q => q.z).Distinct().ToList() });
            return l;
        }

        // Granica zatvora je na minut, a prolazak na sekundu.
        private static bool Aktivan(TelegramOP t, DateTime a, DateTime b) { return b > a.AddMinutes(1) ? Ruta.JeAktivan(t, a.AddSeconds(30), b.AddSeconds(-30)) : Ruta.JeAktivan(t, a, b); }

        // Telegram na deonici u smeru vožnje: 2 = zatvorena, 1 = prolazi se uz dodatak, 0 = ne utiče na vožnju.
        private static int Zatvor(TelegramOP t, DeonicaRute d, VezaMreze v, UlazPlana u)
        {
            PlanKontekst k = u.Kontekst;
            string kol = (t.Kolosek ?? "").ToLowerInvariant().Trim(' ', '.');
            bool levi = kol.Contains("lev"), desni = kol.Contains("desn"), zatvor = t.Vrsta == "ZATVOR", ceo = kol.StartsWith("svi") || kol.StartsWith("oba") || kol.Contains("prug") || (levi && desni);
            if (kol.StartsWith("skr") || (kol.Length == 0 && !zatvor && (t.Napomena ?? "").IndexOf("zatvor", StringComparison.OrdinalIgnoreCase) < 0)) return 0;
            if (t.OdID.HasValue && t.OdID == t.DoID) return ceo && (d.OdID == t.OdID || d.DoID == t.OdID) ? 2 : 0;
            if (!Ruta.Pokriva(k, t, d)) return 0;
            if (ceo) return 2;
            bool? dva = v.Dvokolosecna;
            if (!dva.HasValue)
            {
                var susedne = k.Veze.Where(q => q.PrugaID.HasValue && q.PrugaID == v.PrugaID && q.Dvokolosecna.HasValue && new[] { v.A, v.B }.Any(s => s == q.A || s == q.B)).Select(q => q.Dvokolosecna.Value).ToList();
                if (susedne.Count > 0 && susedne.All(q => q == susedne[0])) dva = susedne[0];
            }
            if (dva == false) return 2;
            if (dva == null || (!levi && !desni) || !d.PrugaID.HasValue) return 1;
            int? x = k.RBNaPruzi(d.PrugaID.Value, d.OdID), y = k.RBNaPruzi(d.PrugaID.Value, d.DoID);
            if (!x.HasValue || !y.HasValue || x == y) return 1;
            bool vozimDesnim = u.Parametri.DesniKolosekRast ? y > x : y < x;
            return vozimDesnim == desni ? 2 : 1;
        }
    }
}
