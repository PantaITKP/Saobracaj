using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Modeli
{
    internal static class StatusTaska
    {
        internal const string Otvoren = "OTVOREN";
        internal const string Lansiran = "LANSIRAN";
        internal const string Zavrsen = "ZAVRSEN";
        internal const string Storniran = "STORNIRAN";

        internal static string Naziv(string s)
        {
            switch (s)
            {
                case Otvoren: return "Otvoren";
                case Lansiran: return "Lansiran";
                case Zavrsen: return "Završen";
                case Storniran: return "Storniran";
                default: return s;
            }
        }
    }

    internal static class NastanakTaska
    {
        internal const string Ruta = "RUTA";
        internal const string SplitRute = "SPLIT_RUTE";
        internal const string SplitBruto = "SPLIT_BRUTO";
        internal const string Spajanje = "SPAJANJE";
        // OP_061: rezi vožnja lokomotive do polazne stanice taska (pravilo 8.17).
        internal const string Rezija = "REZI";

        internal static string Naziv(string s)
        {
            switch (s)
            {
                case Ruta: return "Izbor rute";
                case SplitRute: return "Split rute";
                case SplitBruto: return "Split bruto";
                case Spajanje: return "Spajanje";
                case Rezija: return "Rezi vožnja";
                default: return s;
            }
        }
    }

    // Stanica rute taska; Km je od početka taska, a pruga i trasa važe za deonicu koja se završava ovde.
    internal sealed class TaskStanica
    {
        internal int StanicaID;
        internal decimal Km;
        internal int? PrugaID;
        internal int? TrasaID;
    }

    // Deo najave koji task vozi i gde je task na ruti te najave.
    internal sealed class TaskNajavaDeo
    {
        internal int NajavaID;
        internal int? PosaoID;
        internal string BrojNajave;
        internal decimal KmOd;
        internal decimal KmDo;
        internal int RBDela = 1;
        internal decimal BrutoT;
        internal int BrojKola;
        // Iz OP_vTaskNajava, samo za prikaz redosleda.
        internal int? DeoRute;
        internal int? DelovaBruto;

        internal TaskNajavaDeo Kopija()
        {
            var k = (TaskNajavaDeo)MemberwiseClone();
            k.DeoRute = null;
            k.DelovaBruto = null;
            return k;
        }
    }

    internal sealed class TaskLokomotiva
    {
        internal const string Vucna = "VUCNA";
        internal const string Potisak = "POTISAK";

        internal int LokomotivaID;
        internal string Broj;
        internal string Uloga = Vucna;
    }

    // Radno mesto taska (OP_TaskOsoblje): ko treba, u kojoj stanici i kada; osoba se bira u Ponudi osoblja.
    internal sealed class TaskOsoba
    {
        internal int ID;
        internal int TaskID;
        internal string Uloga;
        internal int StanicaID;
        internal DateTime Od;
        internal DateTime Do;
        internal string Napomena;
        // OP_054: AUTO (po pravilima vrste taska ili po lokomotivi) ili RUCNO; ručna izmena automatskog mesta ga čini ručnim.
        internal string Izvor = IzvorRucno;
        // Mašinovođa dodatne lokomotive taska (potisak): mesto prati tu lokomotivu.
        internal int? LokomotivaID;
        internal byte[] RowVer;
        // Aktivan zadatak (POSLAT/PRIHVACEN) ili poslednji, za prikaz.
        internal string Osoba;
        internal string StatusZadatka;

        internal const string IzvorAuto = "AUTO";
        internal const string IzvorRucno = "RUCNO";

        // Redosled u izboru radnog mesta na ekranu Taskovi.
        internal static readonly string[] Uloge = { "MASINOVODJA", "POMOCNIK_MASINOVODJE", "PREGLEDAC_PRIJEM", "PREGLEDAC_PREDAJA", "MANEVRISTA", "VOZOVODJA", "MASINOVODJA_MANEVRA", "OSTALO" };

        internal static string NazivUloge(string u)
        {
            switch (u)
            {
                case "MASINOVODJA": return "Mašinovođa";
                case "POMOCNIK_MASINOVODJE": return "Pomoćnik mašinovođe";
                case "PREGLEDAC_PRIJEM": return "Pregledač, prijem";
                case "PREGLEDAC_PREDAJA": return "Pregledač, predaja";
                case "MANEVRISTA": return "Manevrista";
                case "VOZOVODJA": return "Vozovođa";
                case "MASINOVODJA_MANEVRA": return "Mašinovođa na manevri";
                case "OSTALO": return "Ostali";
                default: return u;
            }
        }
    }

    internal sealed class TaskOP
    {
        internal int ID;
        internal decimal Km;
        internal decimal BrutoT;
        internal int BrojKola;
        internal decimal? DuzinaM;
        internal string TipKola;
        internal DateTime? ETD;
        internal DateTime? ATD;
        internal DateTime? ETA;
        internal DateTime? ATA;
        internal string Status = StatusTaska.Otvoren;
        internal string Nastanak = NastanakTaska.Ruta;
        internal string OpisRute;
        internal string Napomena;
        // Aktivan za planiranje (OP_045): neaktivan task se vidi, ali ne ulazi u gantograme ni u Ponudu osoblja,
        // ne lansira se i ne dobija lokomotive ni osoblje. Dok skripta nije puštena, svaki task je aktivan.
        internal bool AktivanPlan = true;
        // OP_054: vrsta taska (OP_TaskVrsta; prazno = predlog iz stanica) i kada je task popunjen radnim mestima po pravilima.
        internal string VrstaTaska;
        internal DateTime? OsobljePopunjeno;
        internal byte[] RowVer;
        internal List<TaskStanica> Stanice = new List<TaskStanica>();
        internal List<TaskNajavaDeo> Najave = new List<TaskNajavaDeo>();
        internal List<TaskLokomotiva> Lokomotive = new List<TaskLokomotiva>();
        internal List<TaskOsoba> Osoblje = new List<TaskOsoba>();

        internal int OdID { get { return Stanice[0].StanicaID; } }
        internal int DoID { get { return Stanice[Stanice.Count - 1].StanicaID; } }
        internal bool Otvoren { get { return Status == StatusTaska.Otvoren; } }

        // Vreme potrebno da se task izvrši: obrada (3 h) + vožnja po pruzi (OP_024).
        internal int? TrajanjeMin;
        // OP_060: ukupno kašnjenje u vožnji (minuta); ETA = polazak + trajanje + kašnjenje (pravilo 8.16).
        internal int KasnjenjeMin;
        // OP_060: čekanje u stanici posle dolaska prethodnog taska pravca (minuta); ETD = dolazak prethodnog + čekanje (pravilo 8.16).
        internal int CekanjeMin;

        // Zauzetost lokomotiva: od stvarnog polaska (inače planiranog) do stvarnog dolaska;
        // dok ga nema, do kasnijeg od ETA i polaska + trajanje taska.
        internal DateTime? Od { get { return ATD ?? ETD; } }
        internal DateTime? Do
        {
            get
            {
                if (ATA.HasValue) return ATA;
                DateTime? kraj = Od.HasValue && TrajanjeMin.HasValue ? Od.Value.AddMinutes(TrajanjeMin.Value) : (DateTime?)null;
                if (!ETA.HasValue) return kraj;
                return kraj.HasValue && kraj.Value > ETA.Value ? kraj : ETA;
            }
        }

        internal string OznakaNajava { get { return string.Join(", ", Najave.Select(n => n.BrojNajave)); } }

        // OP_061: task zbog koga je ovaj task rezi vožnja (lokomotiva dolazi u njegovu polaznu stanicu).
        internal int? RezijaZaTaskID;
        internal bool Rezija { get { return Nastanak == NastanakTaska.Rezija; } }
    }

    // Rezi vožnja za upis: REZI task (sa lokomotivom, rutom i vremenima) i odakle je poznata stanica lokomotive.
    internal sealed class RezijskaVoznjaOP
    {
        internal TaskOP Task;
        internal int ZbogTaskID;
        internal int LokomotivaID;
        internal string IzvorLokacije;
        // Ruta sa trasama, za zahtev za ad hoc trasu posle upisa.
        internal Pravila.KombinacijaTrasa Ruta;
    }
}
