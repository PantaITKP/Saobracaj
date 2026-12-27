using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Podaci iz dijaloga „Dodaj / izmeni task“.
    internal sealed class UnosZadatka
    {
        internal int? RB;                   // null = nov zadatak
        internal string Vrsta = VrstaZadatka.Prevoz;
        internal string Prevoz;             // PrevozPosla.Kljuc; null kad zadatak nema posao
        internal int? LokomotivaID;
        internal int? DrugaID;
        internal int? PreveziSeID;
        internal int OdID;
        internal int DoID;
        internal DateTime Polazak;
        internal int? TrajanjeMin;          // null = računa program
        internal string ManevraOpis;
        internal int? MasinovodjaID;        // null = predlaže program
    }

    // Šta izmena ostavlja za sobom: razlog odbijanja ili izuzeci koji sprečavaju da se uklonjeno vrati.
    internal sealed class IshodIzmene
    {
        internal string Greska;
        internal int? ZadatakRB;
        internal List<IzuzetakPlana> Izuzeci = new List<IzuzetakPlana>();

        internal static IshodIzmene Odbijeno(string razlog) { return new IshodIzmene { Greska = razlog }; }
    }

    // Ručne izmene plana, bez baze i ekrana. Izmena radi na kopiji plana; posle nje forma zove TmpPlaner.Preracunaj.
    // Kršenje pravila se prikazuje u „Problemi“, a odbija se samo ista lokomotiva ili osoba na dva mesta.
    internal sealed class TmpIzmene
    {
        private readonly TmpPlaner planer;
        private UlazPlana U { get { return planer.Ulaz; } }

        internal TmpIzmene(TmpPlaner p) { planer = p; }

        internal IshodIzmene Upisi(PlanTmp plan, UnosZadatka n)
        {
            ZadatakPlana stari = plan.Zadatak(n.RB);
            if (n.RB.HasValue && stari == null) return IshodIzmene.Odbijeno("Zadatak više ne postoji u planu.");
            if (!n.LokomotivaID.HasValue) return IshodIzmene.Odbijeno("Izabrati lokomotivu.");
            var ids = new[] { n.LokomotivaID, n.DrugaID, n.PreveziSeID }.Where(x => x.HasValue).Select(x => x.Value).ToList();
            if (ids.Distinct().Count() != ids.Count) return IshodIzmene.Odbijeno("Ista lokomotiva je izabrana dva puta.");
            if (ids.Any(x => plan.Lok(x) == null)) return IshodIzmene.Odbijeno("Lokomotiva nije u spisku plana.");
            LokomotivaPlana van = U.Lokomotive.FirstOrDefault(l => l.Iskljucena && ids.Contains(l.ID));
            if (van != null) return IshodIzmene.Odbijeno(van.Oznaka + " je isključena iz plana. Prvo je vratiti u plan.");
            LokomotivaPlana bez = ids.Select(plan.Lok).FirstOrDefault(l => !l.StanicaID.HasValue);
            if (bez != null) return IshodIzmene.Odbijeno(bez.Oznaka + " nema poznatu poziciju. Prvo upisati trenutnu stanicu lokomotive.");
            PrevozPosla x0 = n.Prevoz == null ? null : U.Prevozi.FirstOrDefault(q => q.Kljuc == n.Prevoz);
            if (n.Vrsta == VrstaZadatka.Prevoz && x0 == null && stari == null) return IshodIzmene.Odbijeno("Izabrati posao koji se prevozi.");

            var vucne = new[] { n.LokomotivaID, n.DrugaID }.Where(x => x.HasValue).Select(x => plan.Lok(x.Value)).ToList();
            string greska;
            ZadatakPlana z = TmpDopuna.Novi(n.Vrsta, x0, vucne, n.OdID, n.DoID, n.Polazak < plan.Od ? plan.Od : n.Polazak, U, planer.Mreza, planer.Moc, out greska);
            if (z == null) return IshodIzmene.Odbijeno(greska);
            if (stari != null)
            {
                // Deo podeljenog voza i posao koji više nije u spisku zadržavaju podatke iz plana.
                bool istiPosao = stari.Poslovi.Count > 0 && (x0 == null ? n.Prevoz == null || stari.Poslovi[0].Kljuc == n.Prevoz : stari.Poslovi.Any(j => j.Kljuc == x0.Kljuc));
                if (istiPosao && stari.Vrsta == n.Vrsta)
                {
                    z.Poslovi = new List<JobNaZadatku>(stari.Poslovi);
                    if (z.Vrsta == VrstaZadatka.Prevoz) { z.MasaT = stari.MasaT; z.PauzaMin = stari.DoID == z.DoID ? stari.PauzaMin : z.PauzaMin; z.Krajnji = stari.DoID == z.DoID ? stari.Krajnji : z.Krajnji; }
                }
                z.RB = stari.RB;
                z.Zakljucan = stari.Zakljucan;
                // Zadatak iz nalepljenog teksta ostaje vezan za svoju rečenicu i za put koji u njoj piše.
                z.TekstRB = stari.TekstRB;
                z.NaPoziv = stari.NaPoziv;
                z.Najranije = z.Polazak < stari.Najranije ? null : stari.Najranije;
                if (stari.TekstRB.HasValue && stari.ViaID.HasValue && stari.Vrsta == z.Vrsta && stari.OdID == z.OdID && stari.DoID == z.DoID)
                {
                    z.ViaID = stari.ViaID; z.Km = stari.Km; z.KmNajkrace = stari.KmNajkrace; z.Deonice = stari.Deonice; z.Delovi = stari.Delovi; z.Trajanje = stari.Trajanje;
                    z.Dolazak = z.Polazak.AddMinutes(z.TrajanjeMin);
                }
                plan.Zadaci.Remove(stari);
            }
            else
            {
                plan.Numerisi();
                z.RB = plan.Zadaci.Count == 0 ? 1 : plan.Zadaci.Max(q => q.RB) + 1;
            }
            if (n.PreveziSeID.HasValue)
            {
                LokomotivaPlana v = plan.Lok(n.PreveziSeID.Value);
                z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = v.ID, Uloga = UlogaLok.PreveziSe });
                if (z.Vrsta == VrstaZadatka.Prevoz) z.MasaT = z.Poslovi.Sum(j => j.BrutoT ?? 0) + (v.Serija == null ? 0 : v.Serija.MasaT ?? 0);
            }
            if (n.TrajanjeMin.HasValue && n.TrajanjeMin.Value > 0 && n.TrajanjeMin.Value != z.TrajanjeMin)
            {
                z.Trajanje = new TrajanjeVoznje { Minuta = n.TrajanjeMin.Value, Nivo = 5, Opis = "upisao korisnik" };
                z.Dolazak = z.Polazak.AddMinutes(n.TrajanjeMin.Value);
            }
            if (z.TekstRB.HasValue) CekajuIza(plan, stari, z);
            if (z.Vrsta == VrstaZadatka.Manevra) z.ManevraOpis = string.IsNullOrWhiteSpace(n.ManevraOpis) ? "manevru" : n.ManevraOpis.Trim();
            plan.Zadaci.Add(z);

            plan.Osoblje.RemoveAll(o => o.ZadatakRB == z.RB && o.Izvor == IzvorOsobe.Rucno && o.Uloga == PonudaOsoblja.UlogaMasinovodja);
            if (n.MasinovodjaID.HasValue)
            {
                greska = TmpOsoblje.NaDvaMesta(plan, z, n.MasinovodjaID.Value, null);
                // Ko je na tom mestu po predlogu programa sme da se pomeri; ručno postavljen ostaje gde jeste.
                if (greska != null && plan.Osoblje.Any(o => o.DeSifra == n.MasinovodjaID && o.Izvor == IzvorOsobe.Rucno && o.ZadatakRB != z.RB && o.Od < z.Dolazak && o.Do > z.Polazak)) return IshodIzmene.Odbijeno(greska);
                RadnikTmp r = U.Osoblje == null ? null : U.Osoblje.Radnici.FirstOrDefault(q => q.Osoba.DeSifra == n.MasinovodjaID.Value);
                if (r == null) return IshodIzmene.Odbijeno("Izabrani mašinovođa nije u spisku raspoloživih.");
                plan.Osoblje.Add(new MestoOsoblja { ZadatakRB = z.RB, LokomotivaID = n.LokomotivaID, Uloga = PonudaOsoblja.UlogaMasinovodja, DeSifra = r.Osoba.DeSifra, Osoba = r.Osoba.Naziv, OJStanicaID = r.OJ, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, Izvor = IzvorOsobe.Rucno });
            }
            return new IshodIzmene { ZadatakRB = z.RB };
        }

        // Redosled iz teksta je zaključan: kad se zadatak pomeri kasnije, zadaci istih lokomotiva i istih kola iza njega čekaju, umesto da ga preskoče.
        private static void CekajuIza(PlanTmp plan, ZadatakPlana stari, ZadatakPlana novi)
        {
            if (novi.Polazak <= stari.Polazak) return;
            var gotovi = new List<ZadatakPlana> { novi };
            foreach (ZadatakPlana q in plan.Zadaci.Where(x => x.TekstRB.HasValue && !x.Fiksan && x.Polazak >= stari.Polazak).OrderBy(x => x.Polazak).ThenBy(x => x.Dolazak))
            {
                List<ZadatakPlana> pre = gotovi.Where(g => g.Lokomotive.Any(l => q.Uloga(l.LokomotivaID) != null) || g.Poslovi.Any(j => q.Poslovi.Any(w => w.Kljuc == j.Kljuc))).ToList();
                if (pre.Count == 0) continue;
                DateTime od = pre.Max(g => g.Dolazak);
                if (q.Polazak < od) { int t = q.TrajanjeMin; q.Polazak = od; q.Dolazak = od.AddMinutes(t); }
                gotovi.Add(q);
            }
        }

        // Prevlačenje na gantogramu: novo vreme i, po želji, druga lokomotiva umesto one iz čijeg je reda traka.
        internal IshodIzmene Pomeri(PlanTmp plan, int rb, int saLok, int? naLok, DateTime od, int? trajanje = null)
        {
            ZadatakPlana z = plan.Zadatak(rb);
            if (z == null) return IshodIzmene.Odbijeno("Zadatak više ne postoji u planu.");
            string uloga = z.Uloga(saLok);
            if (naLok.HasValue && z.Uloga(naLok.Value) != null) return IshodIzmene.Odbijeno(plan.Lok(naLok.Value).Oznaka + " je već na ovom zadatku.");
            MestoOsoblja rucni = plan.Osoblje.FirstOrDefault(o => o.ZadatakRB == rb && o.Izvor == IzvorOsobe.Rucno && o.Uloga == PonudaOsoblja.UlogaMasinovodja);
            UnosZadatka n = Unos(z);
            n.MasinovodjaID = rucni == null ? null : rucni.DeSifra;
            n.Polazak = od;
            if (naLok.HasValue)
            {
                if (uloga == UlogaLok.Vucna) n.LokomotivaID = naLok;
                else if (uloga == UlogaLok.Druga) n.DrugaID = naLok;
                else n.PreveziSeID = naLok;
            }
            else n.TrajanjeMin = trajanje ?? z.TrajanjeMin;
            return Upisi(plan, n);
        }

        internal static UnosZadatka Unos(ZadatakPlana z)
        {
            Func<string, int?> lok = u => z.Lokomotive.Where(l => l.Uloga == u).Select(l => (int?)l.LokomotivaID).FirstOrDefault();
            return new UnosZadatka
            {
                RB = z.RB, Vrsta = z.Vrsta, Prevoz = z.Poslovi.Select(j => j.Kljuc).FirstOrDefault(), LokomotivaID = lok(UlogaLok.Vucna), DrugaID = lok(UlogaLok.Druga), PreveziSeID = lok(UlogaLok.PreveziSe),
                OdID = z.OdID, DoID = z.DoID, Polazak = z.Polazak, ManevraOpis = z.ManevraOpis
            };
        }

        internal IshodIzmene Ukloni(PlanTmp plan, int rb)
        {
            ZadatakPlana z = plan.Zadatak(rb);
            if (z == null) return IshodIzmene.Odbijeno("Zadatak više ne postoji u planu.");
            if (z.Vrsta == VrstaZadatka.Rezi && !z.Fiksan) return IshodIzmene.Odbijeno("Reži vožnja sledi iz redosleda zadataka lokomotive. Ukloniti ili pomeriti zadatak zbog kog lokomotiva ide reži.");
            if (z.Stajanje && !z.Fiksan) return IshodIzmene.Odbijeno("Stajanje sledi iz redosleda zadataka i ne uklanja se posebno.");
            var r = new IshodIzmene();
            plan.Zadaci.Remove(z);
            plan.Osoblje.RemoveAll(o => o.ZadatakRB == rb);
            if (z.Vrsta == VrstaZadatka.Prevoz || z.Vrsta == VrstaZadatka.Manevra)
                foreach (JobNaZadatku j in z.Poslovi) r.Izuzeci.Add(new IzuzetakPlana { Vrsta = z.Vrsta == VrstaZadatka.Manevra ? "MANEVRA" : "ZADATAK", Izvor = j.Izvor, JobID = j.JobID, Grupa = j.Grupa });
            return r;
        }

        // Izostavljen posao: svi njegovi zadaci izlaze iz plana i ne vraćaju se dok ga korisnik ne vrati.
        internal IshodIzmene Izostavi(PlanTmp plan, int job, int grupa, string izvor = IzvorPlana.Cim)
        {
            var r = new IshodIzmene();
            var rb = new HashSet<int>();
            foreach (ZadatakPlana z in plan.Zadaci.Where(q => q.Poslovi.Any(j => j.JobID == job && j.Izvor == izvor && j.Grupa == grupa)).ToList())
            {
                if (z.Poslovi.Count > 1) { z.Poslovi.RemoveAll(j => j.JobID == job && j.Izvor == izvor && j.Grupa == grupa); z.MasaT = z.Poslovi.Sum(j => j.BrutoT ?? 0); continue; }
                rb.Add(z.RB);
                plan.Zadaci.Remove(z);
            }
            plan.Osoblje.RemoveAll(o => rb.Contains(o.ZadatakRB));
            r.Izuzeci.Add(new IzuzetakPlana { Vrsta = "POSAO", Izvor = izvor, JobID = job, Grupa = grupa });
            return r;
        }

        private ZadatakPlana PreSmene(PlanTmp plan, ZadatakPlana z)
        {
            if (z == null || !z.Voznja || !z.Vucna.HasValue) return null;
            ZadatakPlana pre = plan.ZaLok(z.Vucna.Value).LastOrDefault(q => q != z && q.Voznja && q.Dolazak <= z.Polazak);
            int? a = Masinovodja(plan, pre), b = Masinovodja(plan, z);
            return pre != null && pre.DoID == z.OdID && pre.Vucna == z.Vucna && a.HasValue && b.HasValue && a != b ? pre : null;
        }

        private static int? Masinovodja(PlanTmp plan, ZadatakPlana z)
        {
            return z == null ? null : plan.Osoblje.Where(o => o.ZadatakRB == z.RB && o.LokomotivaID == z.Vucna && o.Uloga == PonudaOsoblja.UlogaMasinovodja && !o.Nedostaje).Select(o => o.DeSifra).FirstOrDefault();
        }

        // Stanice u kojima bi smena na početku zadatka rb mogla da bude: usputne stanice oba dela puta, sa vremenom prolaska. Prazno = tu nema smene.
        internal List<KeyValuePair<int, DateTime>> MestaSmene(PlanTmp plan, int rb)
        {
            ZadatakPlana z = plan.Zadatak(rb), pre = PreSmene(plan, z);
            if (pre == null) return new List<KeyValuePair<int, DateTime>>();
            List<KeyValuePair<int, DateTime>> a = pre.Prolasci(), b = z.Prolasci();
            return a.Skip(1).Take(a.Count - 2).Concat(new[] { new KeyValuePair<int, DateTime>(z.OdID, pre.Dolazak) }).Concat(b.Skip(1).Take(b.Count - 2))
                .Where(q => q.Key == z.OdID || U.MestaSmene.Count == 0 || U.MestaSmene.Contains(q.Key)).ToList();
        }

        // Smena se seli u drugu stanicu na putu: stari vozi do nje, novi od nje. Oba dela puta postaju ručna.
        internal IshodIzmene MestoSmene(PlanTmp plan, int rb, int stanica)
        {
            ZadatakPlana z = plan.Zadatak(rb), pre = PreSmene(plan, z);
            if (pre == null) return IshodIzmene.Odbijeno("Na početku ovog zadatka nema smene mašinovođa.");
            List<KeyValuePair<int, DateTime>> mesta = MestaSmene(plan, rb).Where(q => q.Key == stanica).ToList();
            if (mesta.Count == 0) return IshodIzmene.Odbijeno("Izabrana stanica nije na putu ovog voza ili u njoj nema smene.");
            if (stanica == z.OdID) return new IshodIzmene { ZadatakRB = rb };
            int stari = Masinovodja(plan, pre).Value, novi = Masinovodja(plan, z).Value;
            DateTime t = mesta[0].Value;
            Func<UnosZadatka, int, IshodIzmene> upisi = (n, ko) => { n.MasinovodjaID = ko; return Upisi(plan, n); };
            UnosZadatka a = Unos(pre), b = Unos(z);
            // Isti posao na oba dela: samo se pomera granica. Različit posao: deli se zadatak na kom je nova stanica.
            if (pre.Vrsta == z.Vrsta && pre.Poslovi.Select(j => j.Kljuc + "/" + j.Deo).SequenceEqual(z.Poslovi.Select(j => j.Kljuc + "/" + j.Deo)))
            {
                a.DoID = b.OdID = stanica;
                b.Polazak = t.AddMinutes(U.Parametri.PrimopredajaMin);
                IshodIzmene r = upisi(a, stari);
                return r.Greska != null ? r : upisi(b, novi);
            }
            bool uDrugom = t >= z.Polazak;
            UnosZadatka deljen = uDrugom ? b : a, ostatak = Unos(uDrugom ? z : pre);
            ostatak.RB = null;
            ostatak.OdID = stanica;
            ostatak.Polazak = t.AddMinutes(U.Parametri.PrimopredajaMin);
            deljen.DoID = stanica;
            IshodIzmene i = upisi(deljen, stari);
            if (i.Greska != null) return i;
            i = upisi(ostatak, novi);
            return i.Greska != null || uDrugom ? i : upisi(b, novi);
        }

        internal IshodIzmene Zakljucaj(PlanTmp plan, int rb, bool zakljucan)
        {
            ZadatakPlana z = plan.Zadatak(rb);
            if (z == null) return IshodIzmene.Odbijeno("Zadatak više ne postoji u planu.");
            z.Zakljucan = zakljucan;
            return new IshodIzmene { ZadatakRB = rb };
        }

        // Zaključani i ručni zadaci koji ulaze u novu verziju: samo oni koji još traju ili tek počinju, a posao im nije izostavljen.
        internal static List<ZadatakPlana> Fiksni(PlanTmp stari, UlazPlana u)
        {
            if (stari == null) return new List<ZadatakPlana>();
            // Isključena lokomotiva oslobađa svoje zaključane i ručne zadatke, a poslovi se vraćaju u raspored.
            var lok = new HashSet<int>(u.Lokomotive.Where(l => l.StanicaID.HasValue && l.Serija != null && !l.Iskljucena).Select(l => l.ID));
            Func<ZadatakPlana, bool> imaLok = z => z.Lokomotive.All(l => lok.Contains(l.LokomotivaID));
            // Voz može da bude podeljen zbog smene posade, lokomotive ili mase: uz zaključan deo ostaju i ostali, inače kola ne bi stigla do njega.
            var vozovi = new HashSet<string>(stari.Zadaci.Where(z => z.Fiksan && z.Vrsta == VrstaZadatka.Prevoz && z.Dolazak > u.Sada && imaLok(z)).SelectMany(z => z.Poslovi).Select(j => j.Kljuc));
            var fiksni = stari.Zadaci.Where(z => (z.Fiksan || (z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => vozovi.Contains(j.Kljuc)))) && z.Dolazak > u.Sada && imaLok(z)
                && !z.Poslovi.Any(j => u.Izuzeci.Any(x => x.JobID == j.JobID && x.Izvor == j.Izvor && (x.Grupa == 0 || x.Grupa == j.Grupa) && (x.Vrsta == "POSAO" || (x.Vrsta == "MANEVRA") == (z.Vrsta == VrstaZadatka.Manevra)))))
                .Select(z =>
                {
                    ZadatakPlana k = z.Kopija();
                    k.Zakljucan |= !k.Rucno;
                    k.RucnoOsoblje = stari.Osoblje.Where(o => o.ZadatakRB == z.RB && o.Izvor == IzvorOsobe.Rucno).Select(o => o.Kopija()).ToList();
                    return k;
                }).ToList();
            var njihove = new HashSet<int>(fiksni.SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID));
            u.VecKrenuli(stari, njihove.Contains);
            return fiksni;
        }
    }
}
