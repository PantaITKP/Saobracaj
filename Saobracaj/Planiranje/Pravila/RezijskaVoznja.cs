using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Pravilo 8.17 (OP_071): lokomotiva izabrana za task, a nije u njegovoj polaznoj stanici, dolazi sama (rezi vožnja).
    // Ispred taska se umeće task vrste REZI: od stanice lokomotive do polazne stanice taska, sa rutom i trasama, bez najave i tereta.
    // Stiže do polaska taska; kad ne može (lokomotiva se oslobađa kasnije ili je predaleko, a ne kreće pre sadašnjeg trenutka),
    // kreće čim može, a ETD taska se pomera na njen dolazak (TaskRepo.PomeriNaDolazakRezi).
    internal static class RezijskaVoznja
    {
        internal const string Vrsta = "REZI";
        internal const decimal PodrazumevanaBrzinaKmh = 50;

        // Rezi vožnja je potrebna kad je stanica lokomotive poznata i nije polazna stanica taska.
        internal static bool Potrebna(TaskOP t, KandidatTaska c)
        {
            return t != null && c != null && c.StanicaID.HasValue && t.Stanice.Count >= 2 && c.StanicaID.Value != t.OdID;
        }

        // Ruta kao u izboru rute na tasku: alternative između dve stanice, svaka sa najboljom kombinacijom trasa (bez bruta);
        // bira se najkraća, pa ona sa manje km bez trase. Električna lokomotiva traži elektrificiranu rutu, ako postoji.
        internal static KombinacijaTrasa Ruta(PlanKontekst k, int odId, int doId, DateTime polazak, bool elektricna, IList<TrasaZaRutu> trase)
        {
            var z = new ZahtevRute { OdID = odId, DoID = doId, Datum = polazak.Date, Polazak = polazak, BrojAlternativa = 3, Elektricna = elektricna, ObaveznaElektro = elektricna };
            RuteSaZastojima rez = Rutiranje.IzracunajSaZastojima(k, z);
            Rutiranje.ZadrziRazlicite(k, rez, z, 20m, 5);
            return KombinacijeTrasa.SaZastojima(k, rez, z, trase, null)
                .Where(x => x.Ruta.Deonice.Count > 0 && x.Ruta.Deonice[0].OdID == odId && x.Ruta.Deonice[x.Ruta.Deonice.Count - 1].DoID == doId)
                .OrderBy(x => x.Ruta.Km).ThenBy(x => x.KmBezTrase).FirstOrDefault();
        }

        // Trajanje rezi vožnje: samo vožnja brzinom prazne vožnje (BRZINA_PRAZNE_VOZNJE_KMH), bez obrade.
        internal static int TrajanjeMin(decimal km, decimal brzinaKmh)
        {
            return TaskPravila.TrajanjeMin(km, 0, brzinaKmh > 0 ? brzinaKmh : PodrazumevanaBrzinaKmh);
        }

        // REZI task za lokomotivu kandidata: stanice, pruge i trase rute, vremena do polaska taska zbog koga se vozi.
        internal static RezijskaVoznjaOP Napravi(TaskOP zbog, KandidatTaska c, KombinacijaTrasa x, string opisRute, decimal brzinaKmh, DateTime sada)
        {
            if (!Potrebna(zbog, c)) throw new InvalidOperationException("Lokomotiva je već u polaznoj stanici taska.");
            if (!zbog.Od.HasValue) throw new InvalidOperationException("Task " + zbog.ID + " nema ETD, pa ni rezi vožnja nema vreme dolaska.");
            var t = new TaskOP
            {
                Nastanak = NastanakTaska.Rezija,
                VrstaTaska = Vrsta,
                RezijaZaTaskID = zbog.ID,
                AktivanPlan = zbog.AktivanPlan,
                OpisRute = opisRute != null && opisRute.Length > 1000 ? opisRute.Substring(0, 999) + "…" : opisRute,
                Napomena = "Rezi vožnja lokomotive " + c.Lokomotiva.Broj + " za task " + zbog.ID + (string.IsNullOrEmpty(c.IzvorLokacije) ? "" : " (lokacija: " + c.IzvorLokacije + ")") + "."
            };
            t.Stanice.Add(new TaskStanica { StanicaID = x.Ruta.Deonice[0].OdID });
            decimal km = 0;
            int deo = 0;
            foreach (DeonicaRute d in x.Ruta.Deonice)
            {
                km += d.Km;
                int? trasa = deo < x.Delovi.Count && x.Delovi[deo].Trasa != null ? (int?)x.Delovi[deo].Trasa.ID : null;
                t.Stanice.Add(new TaskStanica { StanicaID = d.DoID, Km = km, PrugaID = d.PrugaID, TrasaID = trasa });
                if (deo < x.Delovi.Count && d.DoID == x.Delovi[deo].DoID) deo++;
            }
            t.Km = km;
            t.TrajanjeMin = TrajanjeMin(km, brzinaKmh);
            Vremena(t, zbog.Od.Value, c.SlobodnaOd, sada);
            t.Lokomotive.Add(new TaskLokomotiva { LokomotivaID = c.Lokomotiva.ID, Broj = c.Lokomotiva.Broj, Uloga = TaskLokomotiva.Vucna });
            return new RezijskaVoznjaOP { Task = t, ZbogTaskID = zbog.ID, LokomotivaID = c.Lokomotiva.ID, IzvorLokacije = c.IzvorLokacije, Ruta = x };
        }

        // Dolazak u polazak taska (ETA = polazak, ETD = polazak − trajanje); ne pre nego što se lokomotiva oslobodi
        // i ne pre sadašnjeg trenutka (lokomotiva je sada u stanici sa GPS-a, ručne lokacije ili matične).
        internal static void Vremena(TaskOP rezija, DateTime polazakTaska, DateTime? slobodnaOd, DateTime sada)
        {
            int trajanje = rezija.TrajanjeMin ?? 0;
            DateTime etd = Minut(polazakTaska.AddMinutes(-trajanje));
            DateTime najranije = slobodnaOd.HasValue && slobodnaOd.Value > sada ? slobodnaOd.Value : sada;
            if (najranije > etd) etd = Minut(najranije);
            rezija.ETD = etd;
            rezija.ETA = etd.AddMinutes(trajanje);
        }

        // Koliko minuta lokomotiva kasni na polazak taska (0 = stiže na vreme).
        internal static int KasniMin(TaskOP rezija, DateTime polazakTaska)
        {
            DateTime? dolazak = rezija.ATA ?? rezija.ETA;
            return dolazak.HasValue && dolazak.Value > polazakTaska ? (int)Math.Ceiling((dolazak.Value - polazakTaska).TotalMinutes) : 0;
        }

        private static DateTime Minut(DateTime v)
        {
            return new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);
        }
    }
}
