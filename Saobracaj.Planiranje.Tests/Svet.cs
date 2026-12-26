using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Mala izmišljena mreža za testove. Stanice su brojevi, a naziv je „S1“, „S2“…
    internal sealed class Svet
    {
        internal static readonly DateTime Sada = new DateTime(2026, 12, 21, 8, 0, 0);
        internal readonly UlazPlana U = new UlazPlana { Sada = Sada, Kontekst = new PlanKontekst { Sada = Sada } };
        private int veza;

        // Priprema na početku plana (60 min) i pauza od 3 h imaju svoje testove; ovde su kratke da vremena budu jednostavna.
        internal Svet() { U.Parametri.Vrednosti["PAUZA_MIN"] = 30; U.Parametri.Vrednosti["RACUN_MAX_S"] = 20; U.Parametri.Vrednosti["PRIPREMA_NA_POCETKU_MIN"] = 0; }

        // Pruga redom kroz stanice; sve deonice iste.
        internal Svet Pruga(int id, bool struja, decimal km, params int[] stanice) { return Pruga(id, struja, km, 5, 60, 22.5m, stanice); }

        internal Svet Pruga(int id, bool struja, decimal km, decimal uspon, int? vmax, decimal osovinsko, params int[] stanice)
        {
            for (int i = 0; i < stanice.Length; i++)
            {
                U.Kontekst.NaziviStanica[stanice[i]] = "S" + stanice[i];
                U.Kontekst.MestaPruga.Add(new MestoPruge { PrugaID = id, StanicaID = stanice[i], RB = i + 1 });
                if (i > 0) U.Kontekst.Veze.Add(new VezaMreze { ID = ++veza, A = stanice[i - 1], B = stanice[i], Km = km, PrugaID = id, Elektrificirana = struja, OsovinskoT = osovinsko, Vmax = vmax, MerodavniUspon = uspon, MerodavniPad = uspon });
            }
            return this;
        }

        internal VezaMreze Veza(int a, int b) { return U.Kontekst.Veze.First(v => (v.A == a && v.B == b) || (v.A == b && v.B == a)); }

        // Tablica: ista masa pri svakoj brzini do 100 km/h, na usponu do 30 ‰.
        internal static SerijaLok Serija(int id, bool elektro, int dozvoljeno, decimal osovinsko = 20)
        {
            var s = new SerijaLok { ID = id, Oznaka = id.ToString(), Elektro = elektro, MasaT = 80, MasaPoOsovini = osovinsko, VmaxKmh = 100, DuzinaM = 20, StatusTablice = "Original" };
            foreach (int v in new[] { 20, 100 }) s.Tablica.Add(new TackaTablice { TipTablice = "7b", UsponPromil = 30, BrzinaKmh = v, OpterecenjeT = dozvoljeno });
            return s;
        }

        internal LokomotivaPlana Lok(int id, SerijaLok s, int? stanica)
        {
            var l = new LokomotivaPlana { ID = id, Broj = id.ToString(), Serija = s, StanicaID = stanica, IzvorPozicije = "GPS" };
            U.Lokomotive.Add(l);
            U.Kontekst.Lokomotive.Add(new LokomotivaOP { ID = id, Broj = id.ToString(), SerijaID = s.ID, Serija = s.Oznaka });
            return l;
        }

        // Prevoz 20 vagona; „pre“ = pre koliko sati su kola stigla.
        internal PrevozPosla Posao(int id, int od, int doS, decimal bruto = 800, double pre = 5, int grupa = 1)
        {
            var p = new PrevozPosla { JobID = id, Grupa = grupa, OdID = od, DoID = doS, BrojKola = 20, Serija = "Ea", Tovareno = true, BrutoT = bruto, DuzinaM = 300, Merodavno = Sada.AddHours(-pre), Kreirano = Sada.AddDays(-1), Stanje = "STIGLA" };
            U.Prevozi.Add(p);
            return p;
        }

        internal void Trasa(int id, string broj, int od, int doS, decimal? masa = null, decimal? duzina = null) { U.Trase.Add(new TrasaZaRutu { ID = id, Broj = broj, OdID = od, DoID = doS, MaxMasaT = masa, MaxDuzinaM = duzina }); }

        internal OsobljeUlaz Osoblje()
        {
            if (U.Osoblje == null) U.Osoblje = new OsobljeUlaz { Kontekst = new OsobljeKontekst { Plan = U.Kontekst } };
            return U.Osoblje;
        }

        // Mašinovođa koji zna sve serije i pruge, osim navedenih.
        internal RadnikTmp Masinovodja(int sifra, int oj, string izvor = "TURNUS", double od = -2, double doH = 10, int? bezSerije = null, int? bezPruge = null)
        {
            OsobljeUlaz o = Osoblje();
            var x = new OsobaPlan { DeSifra = sifra, Naziv = "Radnik " + sifra, Masinovodja = true, Aktivan = true, Lekarski = true, PeriodicniIspit = true, Auto = true, MaticnaID = oj };
            o.Kontekst.Osobe.Add(x);
            foreach (int s in U.Lokomotive.Select(l => l.Serija.ID).Distinct().Where(s => s != bezSerije)) o.Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = sifra, Vrsta = "SERIJA", SerijaID = s });
            foreach (int p in U.Kontekst.MestaPruga.Select(m => m.PrugaID).Distinct().Where(p => p != bezPruge)) o.Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = sifra, Vrsta = "PRUGA", PrugaID = p });
            var r = new RadnikTmp { Osoba = x, OJ = oj, Izvor = izvor, Od = Sada.AddHours(od), Do = Sada.AddHours(doH) };
            if (izvor != "TURNUS") { r.Od = Sada.Date; r.Do = Sada.Date.AddDays(1).AddHours(7); }
            o.Radnici.Add(r);
            return r;
        }

        // Drumska matrica (oba smera) i automobil; „pri dozvoljenoj brzini“, bez faktora i gužve, da vremena budu jednostavna.
        internal Svet Put(int a, int b, double km, double min)
        {
            if (U.Putevi == null)
            {
                U.Parametri.Vrednosti["AUTO_FAKTOR_BRZINE"] = 1;
                U.Parametri.Vrednosti["AUTO_GUZVA_PCT"] = 0;
                U.Putevi = new PuteviAuta(U.Parametri, null);
            }
            U.Putevi.Dodaj(a, b, km, min, 0);
            U.Putevi.Dodaj(b, a, km, min, 0);
            return this;
        }

        internal AutoPlana Auto(int id, int stanica, double slobodanZa = 0)
        {
            var a = new AutoPlana { ID = id, Oznaka = "BG-" + id, StanicaID = stanica, IzvorPozicije = "GPS", SlobodanOd = Sada.AddHours(slobodanZa) };
            U.Automobili.Add(a);
            return a;
        }

        internal TmpPlaner Planer()
        {
            U.Kontekst.Graf = new Graf(U.Kontekst.Veze);
            return new TmpPlaner(U);
        }

        internal PlanTmp Plan() { return Planer().Napravi(); }

        internal static List<ZadatakPlana> Voznje(PlanTmp p, int lok) { return p.ZaLok(lok).Where(z => z.Voznja).ToList(); }
        internal static List<ZadatakPlana> Vozovi(PlanTmp p, int posao) { return p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.JobID == posao)).OrderBy(z => z.Polazak).ToList(); }
        internal static string Krsenja(PlanTmp p) { return string.Join("; ", p.Problemi.Where(x => x.Vrsta == VrstaProblema.Krsenje).Select(x => x.Razlog + ": " + x.Opis)); }
        internal static string Opis(PlanTmp p) { return string.Join("; ", p.Zadaci.Where(z => !z.Stajanje).Select(z => z.Vrsta + " " + z.OdID + "-" + z.DoID + " " + z.Polazak.ToString("dd HH:mm") + "-" + z.Dolazak.ToString("HH:mm") + " lok " + string.Join("+", z.Lokomotive.Select(l => l.LokomotivaID + l.Uloga.Substring(0, 1))) + " ID " + string.Join(",", z.Poslovi.Select(j => j.Kljuc + "d" + j.Deo)))) + " | " + string.Join("; ", p.Problemi.Select(x => x.JobID + " " + x.Razlog + " " + x.Opis)); }
    }
}
