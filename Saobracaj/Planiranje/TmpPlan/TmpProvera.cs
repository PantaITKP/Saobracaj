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
            var zatvori = u.Kontekst.Telegrami.Where(Ruta.JeZatvor).ToList();
            Action<ZadatakPlana, int?, string, string> kr = (z, lok, razlog, opis) => l.Add(new ProblemPlana
            {
                Vrsta = VrstaProblema.Krsenje, Razlog = razlog, ZadatakRB = z == null ? (int?)null : z.RB, LokomotivaID = lok ?? (z == null ? null : z.Vucna),
                JobID = z == null ? null : z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(), Grupa = z == null ? null : z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(), Opis = opis
            });
            Func<int, string> st = x => u.Kontekst.Naziv(x);

            foreach (LokomotivaPlana lok in plan.Lokomotive)
            {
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
                foreach (DeonicaRute d in z.Deonice)
                {
                    DateTime a = z.Polazak.AddMinutes(ukupno == 0 ? 0 : (z.Dolazak - z.Polazak).TotalMinutes * (double)(km / ukupno));
                    km += d.Km;
                    DateTime b = z.Polazak.AddMinutes(ukupno == 0 ? 0 : (z.Dolazak - z.Polazak).TotalMinutes * (double)(km / ukupno));
                    TelegramOP t = zatvori.FirstOrDefault(q => Ruta.Pokriva(u.Kontekst, q, d) && Ruta.JeAktivan(q, a, b));
                    if (t == null) continue;
                    kr(z, null, "zatvor pruge", "Telegram " + t.Broj + ": " + st(d.OdID) + " – " + st(d.DoID) + " je zatvorena u vreme prolaska (" + a.ToString("dd.MM. HH:mm") + ").");
                    break;
                }
                if (z.Vrsta != "PREVOZ") continue;
                decimal masa = z.Poslovi.Sum(j => j.BrutoT ?? 0) + sve.Except(vucne).Sum(x => x.Serija == null ? 0 : x.Serija.MasaT ?? 0);
                decimal zbir = 0;
                bool provereno = vucne.Count > 0;
                foreach (LokomotivaPlana x in vucne)
                {
                    decimal? m = x.Serija == null ? null : Dozvoljena(x.Serija, z.Deonice, veze, u);
                    if (m.HasValue) zbir += m.Value; else provereno = false;
                }
                if (vucne.Count > 1) zbir *= u.Parametri.FaktorDveLok;
                if (provereno && masa > zbir + 0.5m) kr(z, null, "masa", "Voz " + masa.ToString("0") + " t, a dozvoljeno je " + zbir.ToString("0") + " t (" + string.Join(" + ", vucne.Select(x => x.Oznaka)) + ").");
                foreach (DeoPuta d in z.Delovi.Where(q => q.TrasaID.HasValue))
                {
                    TrasaZaRutu t = u.Trase.FirstOrDefault(q => q.ID == d.TrasaID.Value);
                    if (t == null) continue;
                    if (t.MaxMasaT.HasValue && masa > t.MaxMasaT.Value) kr(z, null, "masa trase", "Trasa " + t.Broj + " dozvoljava " + t.MaxMasaT.Value.ToString("0") + " t, a voz ima " + masa.ToString("0") + " t.");
                    if (t.MaxDuzinaM.HasValue && z.DuzinaM.HasValue && z.DuzinaM.Value > t.MaxDuzinaM.Value) kr(z, null, "dužina trase", "Trasa " + t.Broj + " dozvoljava " + t.MaxDuzinaM.Value.ToString("0") + " m, a voz ima " + z.DuzinaM.Value.ToString("0") + " m.");
                }
                foreach (JobNaZadatku j in z.Poslovi)
                {
                    PrevozPosla p = u.Prevozi.FirstOrDefault(q => q.JobID == j.JobID && q.Grupa == j.Grupa);
                    ZadatakPlana pre = plan.Zadaci.Where(q => q != z && q.Vrsta == "PREVOZ" && q.Polazak < z.Polazak && q.Poslovi.Any(x => x.JobID == j.JobID && x.Grupa == j.Grupa && x.Deo == j.Deo)).OrderByDescending(q => q.Polazak).FirstOrDefault();
                    int? kola = pre != null ? pre.DoID : p == null ? null : p.OdID;
                    if (kola.HasValue && kola.Value != z.OdID) kr(z, null, "kola nisu u stanici", "ID " + j.JobID + ": kola su u st. " + st(kola.Value) + ", a zadatak kreće iz st. " + st(z.OdID) + ".");
                    if (pre != null && z.Polazak < pre.Dolazak - Tolerancija) kr(z, null, "kola nisu u stanici", "ID " + j.JobID + ": kola stižu u " + pre.Dolazak.ToString("dd.MM. HH:mm") + ", a polazak je u " + z.Polazak.ToString("HH:mm") + ".");
                    if (pre == null && p != null && p.RaspolozivOd.HasValue && z.Polazak < p.RaspolozivOd.Value - Tolerancija) kr(z, null, "kola nisu u stanici", "ID " + j.JobID + ": kola su u stanici od " + p.RaspolozivOd.Value.ToString("dd.MM. HH:mm") + ".");
                    if (j.Grupa == 2)
                    {
                        ZadatakPlana g1 = plan.Zadaci.Where(q => q.Vrsta == "PREVOZ" && q.Poslovi.Any(x => x.JobID == j.JobID && x.Grupa == 1)).OrderByDescending(q => q.Dolazak).FirstOrDefault();
                        if (g1 != null && z.Polazak < g1.Dolazak - Tolerancija) kr(z, null, "redosled grupa", "ID " + j.JobID + ": odlazak pre dolaska kola grupom 1.");
                    }
                }
            }
            Osoblje(plan, u, l, st);
            return l;
        }

        private static void Osoblje(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, Func<int, string> st)
        {
            Primopredaje(plan, u, l, st);
            double produzenje = u.Parametri.ProduzenjeSmeneMin;
            foreach (IGrouping<int, MestoOsoblja> g in plan.Osoblje.Where(x => x.DeSifra.HasValue).GroupBy(x => x.DeSifra.Value))
            {
                MestoOsoblja pre = null;
                List<MestoOsoblja> poziv = g.Where(x => x.Izvor == IzvorOsobe.Dezurstvo || x.Izvor == IzvorOsobe.NaPoziv).ToList();
                MestoOsoblja zadnji = poziv.OrderByDescending(x => x.Do).FirstOrDefault();
                double vise = zadnji != null && NaVozu(zadnji) ? produzenje - 1 : 0;
                if (poziv.Count > 0 && (zadnji.Do - poziv.Min(x => x.Od)).TotalMinutes > u.Parametri.MaxRadPozivH * 60 + vise + Tolerancija.TotalMinutes)
                    Dodaj(l, poziv[0], "radno vreme", poziv[0].Osoba + ": od " + poziv.Min(x => x.Od).ToString("dd.MM. HH:mm") + " do " + poziv.Max(x => x.Do).ToString("dd.MM. HH:mm") + ", duže od " + u.Parametri.MaxRadPozivH.ToString("0") + " h.");
                foreach (MestoOsoblja m in g.OrderBy(x => x.Od).ThenBy(x => x.Do))
                {
                    ZadatakPlana z = plan.Zadaci.FirstOrDefault(x => x.RB == m.ZadatakRB);
                    bool istaLok = pre != null && m.LokomotivaID.HasValue && m.LokomotivaID == pre.LokomotivaID;
                    if (pre == null || m.SmenaOd != pre.SmenaOd) IzOJ(plan, u, l, m, st);
                    else if (!istaLok && m.Od >= pre.Do - Tolerancija && pre.StanicaDoID != m.StanicaOdID && PutH(u, pre.StanicaDoID, m.StanicaOdID) > (m.Od - pre.Do + Tolerancija).TotalHours)
                        Dodaj(l, m, "osoba na dva mesta", m.Osoba + ": u " + pre.Do.ToString("HH:mm") + " je u st. " + st(pre.StanicaDoID) + ", pa ne stiže u st. " + st(m.StanicaOdID) + " do " + m.Od.ToString("dd.MM. HH:mm") + ".");
                    if (pre != null && m.Od < pre.Do - Tolerancija && !istaLok)
                        Dodaj(l, m, "osoba na dva mesta", m.Osoba + ": zadatak u " + m.Od.ToString("dd.MM. HH:mm") + " počinje pre kraja prethodnog (" + pre.Do.ToString("HH:mm") + ").");
                    if (pre == null || m.Do > pre.Do) pre = m;
                    if (u.Osoblje != null && u.Osoblje.Kontekst != null && u.Osoblje.Kontekst.Odsustva.Any(x => x.DeSifra == g.Key && x.Od.Date <= m.Do.Date && x.Do.Date >= m.Od.Date)) Dodaj(l, m, "odsustvo", m.Osoba + " je odsutan.");
                    // Započeta vožnja sme da se završi manje od PRODUZENJE_SMENE_MAX_MIN posle kraja smene; stanično osoblje radi samo u smeni.
                    if (m.SmenaDo.HasValue && m.Do > m.SmenaDo.Value + Tolerancija && !(NaVozu(m) && z != null && z.Voznja && z.Polazak < m.SmenaDo.Value && m.Do <= z.Dolazak + Tolerancija && (m.Do - m.SmenaDo.Value).TotalMinutes < produzenje))
                        Dodaj(l, m, "radno vreme", m.Osoba + ": zadatak traje do " + m.Do.ToString("dd.MM. HH:mm") + ", a smena do " + m.SmenaDo.Value.ToString("HH:mm") + ".");
                    if (m.Uloga != PonudaOsoblja.UlogaMasinovodja || !m.LokomotivaID.HasValue || u.Osoblje == null || u.Osoblje.Kontekst == null) continue;
                    if (z == null) continue;
                    var t = new TerminPosla();
                    bool vozi = m.StanicaOdID == z.OdID;
                    foreach (DeonicaRute d in z.Deonice)
                    {
                        if (d.OdID == m.StanicaOdID) vozi = true;
                        if (vozi) t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
                        if (d.DoID == m.StanicaDoID) vozi = false;
                    }
                    string ne = PonudaOsoblja.NeznaVoz(u.Osoblje.Kontekst, g.Key, new[] { m.LokomotivaID.Value }, t, m.Od);
                    if (ne != null) Dodaj(l, m, "kvalifikacija", m.Osoba + ": " + ne + ".");
                }
            }
        }

        private static bool NaVozu(MestoOsoblja m) { return m.Uloga == PonudaOsoblja.UlogaMasinovodja || m.Uloga == PonudaOsoblja.UlogaPomocnik || m.Uloga == PonudaOsoblja.UlogaVozovodja; }

        private static double PutH(UlazPlana u, int od, int doS)
        {
            if (od == doS || u.Kontekst.Graf == null) return 0;
            decimal km;
            return u.Kontekst.Graf.Rastojanja(od).TryGetValue(doS, out km) ? (double)(km / u.Parametri.BrzinaPutaOsoblja) : double.MaxValue;
        }

        // Prvi zadatak u smeni: od početka smene (dežurni i na poziv od početka plana) do polaska mora da stane put iz OJ.
        private static void IzOJ(PlanTmp plan, UlazPlana u, List<ProblemPlana> l, MestoOsoblja m, Func<int, string> st)
        {
            if (!m.OJStanicaID.HasValue) return;
            DateTime krece = m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && m.SmenaOd.Value > plan.Od ? m.SmenaOd.Value : plan.Od;
            double h = PutH(u, m.OJStanicaID.Value, m.StanicaOdID);
            if (h > (m.Od - krece + Tolerancija).TotalHours)
                Dodaj(l, m, "ne stiže iz OJ", m.Osoba + ": iz OJ " + st(m.OJStanicaID.Value) + " ne stiže u st. " + st(m.StanicaOdID) + " do " + m.Od.ToString("dd.MM. HH:mm") + ".");
        }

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
                    if (pre.Izvor != IzvorOsobe.Turnus || !pre.SmenaDo.HasValue || b.Od >= pre.SmenaDo.Value - Tolerancija) continue;
                    if (b.Izvor == IzvorOsobe.Turnus) Dodaj(l, b, "smena redovnog", ko + ", a smena redovnog traje do " + pre.SmenaDo.Value.ToString("dd.MM. HH:mm") + ".");
                }
            }
        }

        private static void Dodaj(List<ProblemPlana> l, MestoOsoblja m, string razlog, string opis)
        {
            l.Add(new ProblemPlana { Vrsta = VrstaProblema.Krsenje, Razlog = razlog, ZadatakRB = m.ZadatakRB, LokomotivaID = m.LokomotivaID, Opis = opis });
        }

        // Najmanja dozvoljena masa po deonicama; null kad serija nema tablicu.
        private static decimal? Dozvoljena(SerijaLok s, IEnumerable<DeonicaRute> ruta, Dictionary<int, VezaMreze> veze, UlazPlana u)
        {
            if (s.Tablica.Count == 0) return null;
            decimal? naj = null;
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
                decimal brzina = v.Vmax.HasValue && v.Vmax.Value > 0 ? v.Vmax.Value : u.Parametri.BrzinaBezVmax;
                if (s.VmaxKmh.HasValue && s.VmaxKmh.Value > 0 && s.VmaxKmh.Value < brzina) brzina = s.VmaxKmh.Value;
                int? t = TabliceOpterecenjaRepo.Izracunaj(s.Tablica, uspon, brzina);
                if (!t.HasValue)
                    t = s.Tablica.Where(x => x.BrzinaKmh < brzina).Select(x => x.BrzinaKmh.Value).Distinct().OrderByDescending(x => x).Select(x => TabliceOpterecenjaRepo.Izracunaj(s.Tablica, uspon, x)).FirstOrDefault(x => x.HasValue);
                if (!naj.HasValue || (t ?? 0) < naj.Value) naj = t ?? 0;
            }
            return naj;
        }
    }
}
