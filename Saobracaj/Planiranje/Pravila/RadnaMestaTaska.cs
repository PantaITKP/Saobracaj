using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Vrsta taska (OP_TaskVrsta): vuča vozova se predlaže iz stanica, ostale bira korisnik.
    internal sealed class VrstaTaskaOP
    {
        internal string Sifra;
        internal string Naziv;
        internal string Grupa;
        internal int RB;
    }

    // Jedan red OP_TaskVrstaOsoblje: radno mesto koje vrsta taska traži, gde rad počinje i kada.
    internal sealed class PraviloMesta
    {
        internal string VrstaTaska;
        internal string Uloga;
        internal int Broj = 1;
        internal string Stanica = RadnaMestaTaska.Polazna;
        internal string Termin = RadnaMestaTaska.Voznja;
        internal int TrajanjeMin = 60;
        // Prazno: uvek; "E" ili "D": samo kad je vučna lokomotiva taska te vuče.
        internal string Pogon;
        internal int RB;
        internal string Napomena;
    }

    // Sve što predlog radnih mesta traži: vrste, pravila, granične stanice i vuča lokomotiva (E/D).
    internal sealed class PravilaOsoblja
    {
        internal List<VrstaTaskaOP> Vrste = new List<VrstaTaskaOP>();
        internal List<PraviloMesta> Pravila = new List<PraviloMesta>();
        internal HashSet<int> Granicne = new HashSet<int>();
        internal Dictionary<int, string> PogonLokomotive = new Dictionary<int, string>();

        internal string NazivVrste(string sifra)
        {
            VrstaTaskaOP v = Vrste.FirstOrDefault(x => x.Sifra == sifra);
            return v != null ? v.Naziv : sifra;
        }

        // Vuča vučne lokomotive taska (E/D), ili null kad task nema vučnu ili joj serija nema vuču.
        internal string PogonVucne(TaskOP t)
        {
            TaskLokomotiva l = t.Lokomotive.FirstOrDefault(x => x.Uloga == TaskLokomotiva.Vucna);
            string p;
            return l != null && PogonLokomotive.TryGetValue(l.LokomotivaID, out p) ? p : null;
        }
    }

    // Predlog radnog mesta u dijalogu „Popuni radna mesta“: mesto, da li ga task već ima i da li se dodaje.
    internal sealed class PredlogMesta
    {
        internal TaskOsoba Mesto;
        internal bool Postoji;
        internal bool Ukljuceno;
        internal string Stanje;
        // Mesto sa uslovom vuče (pomoćnik): pri prvom popunjavanju je moglo da bude preskočeno, pa se ne smatra uklonjenim.
        internal bool Uslovno;
    }

    // Automatska radna mesta taska (pravilo 8.15): po vrsti taska iz tabele pravila, plus mašinovođa za svaku dodatnu lokomotivu.
    // Predlog samo dodaje: postojeća mesta se ne menjaju, a ranije uklonjena se ne vraćaju sama.
    internal static class RadnaMestaTaska
    {
        internal const string Tranzit = "TRANZIT";
        internal const string PrijemGr = "PRIJEM_GR";
        internal const string PrijemUn = "PRIJEM_UN";
        internal const string PredajaGr = "PREDAJA_GR";

        internal const string Polazna = "POLAZNA";
        internal const string Krajnja = "KRAJNJA";

        internal const string PrePolaska = "PRE_POLASKA";
        internal const string Voznja = "VOZNJA";
        internal const string PosleDolaska = "POSLE_DOLASKA";
        internal const string TrajanjeTaska = "TRAJANJE_TASKA";

        // Vuča vozova po polaznoj i krajnjoj stanici (oznaka „Granična“ u šifarniku stanica).
        internal static string PredlogVrste(TaskOP t, ICollection<int> granicne)
        {
            if (t.Stanice.Count < 2) return null;
            bool od = granicne.Contains(t.OdID), @do = granicne.Contains(t.DoID);
            return od && @do ? Tranzit : od ? PrijemGr : @do ? PredajaGr : PrijemUn;
        }

        // Sačuvana vrsta, a bez nje predlog iz stanica.
        internal static string Vrsta(TaskOP t, PravilaOsoblja p)
        {
            return t.VrstaTaska ?? PredlogVrste(t, p.Granicne);
        }

        // Stanica i vreme radnog mesta po pravilu; bez polaska taska nema predloga.
        internal static bool Postavi(TaskOP t, PraviloMesta p, TaskOsoba m)
        {
            if (!t.Od.HasValue) return false;
            DateTime polazak = t.Od.Value, dolazak = t.ETA ?? t.Do ?? polazak, kraj = t.Do ?? polazak.AddHours(1);
            m.StanicaID = p.Stanica == Krajnja ? t.DoID : t.OdID;
            switch (p.Termin)
            {
                case PrePolaska: m.Od = polazak.AddMinutes(-p.TrajanjeMin); m.Do = polazak; break;
                case PosleDolaska: m.Od = dolazak; m.Do = dolazak.AddMinutes(p.TrajanjeMin); break;
                default: m.Od = polazak; m.Do = kraj > polazak ? kraj : polazak.AddMinutes(p.TrajanjeMin); break;
            }
            return true;
        }

        // Mašinovođa dodatne lokomotive: polazna stanica, vožnja.
        internal static TaskOsoba MasinovodjaLokomotive(TaskOP t, TaskLokomotiva l)
        {
            var m = new TaskOsoba
            {
                TaskID = t.ID,
                Uloga = PonudaOsoblja.UlogaMasinovodja,
                Izvor = TaskOsoba.IzvorAuto,
                LokomotivaID = l.LokomotivaID,
                Napomena = "Lok " + l.Broj + (l.Uloga == TaskLokomotiva.Potisak ? " – potisak" : "")
            };
            Postavi(t, new PraviloMesta { Termin = Voznja }, m);
            return m;
        }

        // Pravilo 8.20: u stanici je potreban samo jedan manevrista. Manevrista drugog taska u istoj stanici pokriva i ovaj task
        // kad oba posla staju u jednu smenu (od najranijeg početka do najkasnijeg kraja najviše SmenaManevristeH sati),
        // npr. kraj jednog taska i polazak sledeće lokomotive iz te stanice.
        internal const int SmenaManevristeH = 12;

        internal sealed class ManevristaUStanici
        {
            internal int TaskID;
            internal int StanicaID;
            internal DateTime Od;
            internal DateTime Do;
        }

        // Manevristi koje taskovi već imaju (storniran task se ne računa).
        internal static List<ManevristaUStanici> Manevristi(IEnumerable<TaskOP> taskovi)
        {
            return taskovi.Where(t => t.Status != StatusTaska.Storniran)
                .SelectMany(t => t.Osoblje.Where(o => o.Uloga == PonudaOsoblja.UlogaManevrista)
                    .Select(o => new ManevristaUStanici { TaskID = t.ID, StanicaID = o.StanicaID, Od = o.Od, Do = o.Do })).ToList();
        }

        // Lista radnih mesta za task po pravilima vrste, sa oznakom šta task već ima; mesta koja task nema su uključena,
        // osim kad je task već popunjen po istoj vrsti (tada su ranije uklonjena). preskoceno: zašto neko mesto nije predloženo.
        // manevristi: manevristi drugih taskova (pravilo 8.20); uključeni manevristi ovog taska se dodaju u listu, za sledeći task iste serije.
        internal static List<PredlogMesta> Predlog(TaskOP t, string vrsta, PravilaOsoblja p, List<string> preskoceno, List<ManevristaUStanici> manevristi = null)
        {
            var lista = new List<PredlogMesta>();
            if (!t.Od.HasValue) { preskoceno.Add("Task " + t.ID + " nema ETD, pa nema ni vremena radnih mesta."); return lista; }
            string pogon = p.PogonVucne(t);
            foreach (PraviloMesta r in p.Pravila.Where(x => x.VrstaTaska == vrsta).OrderBy(x => x.RB))
            {
                if (r.Pogon != null && pogon != r.Pogon)
                {
                    if (pogon == null)
                        preskoceno.Add("Task " + t.ID + ": " + TaskOsoba.NazivUloge(r.Uloga) + " – task nema vučnu lokomotivu sa poznatom vučom (uslov: "
                            + (r.Pogon == "D" ? "dizel" : "električna") + ").");
                    continue;
                }
                for (int i = 0; i < r.Broj; i++)
                {
                    var m = new TaskOsoba { TaskID = t.ID, Uloga = r.Uloga, Napomena = r.Napomena, Izvor = TaskOsoba.IzvorAuto };
                    Postavi(t, r, m);
                    lista.Add(new PredlogMesta { Mesto = m, Uslovno = r.Pogon != null });
                }
            }
            // Mašinovođa za svaku lokomotivu osim vučne.
            foreach (TaskLokomotiva l in t.Lokomotive.Where(x => x.Uloga != TaskLokomotiva.Vucna))
                lista.Add(new PredlogMesta { Mesto = MasinovodjaLokomotive(t, l) });

            // Pravilo 8.20: jedan manevrista po stanici – mesta iste stanice se spajaju (najraniji početak, najkasniji kraj).
            foreach (IGrouping<int, PredlogMesta> g in lista.Where(x => x.Mesto.Uloga == PonudaOsoblja.UlogaManevrista).GroupBy(x => x.Mesto.StanicaID).Where(g => g.Count() > 1).ToList())
            {
                PredlogMesta prvi = g.First();
                prvi.Mesto.Od = g.Min(x => x.Mesto.Od);
                prvi.Mesto.Do = g.Max(x => x.Mesto.Do);
                prvi.Uslovno = g.All(x => x.Uslovno);
                foreach (PredlogMesta x in g.Skip(1)) lista.Remove(x);
            }

            OznaciPostojeca(t, lista);
            bool popunjenIsto = t.OsobljePopunjeno.HasValue && t.VrstaTaska == vrsta;
            foreach (PredlogMesta x in lista)
            {
                bool uklonjeno = popunjenIsto && !x.Uslovno;
                x.Ukljuceno = !x.Postoji && !uklonjeno;
                x.Stanje = x.Postoji ? "već postoji" : uklonjeno ? "uklonjeno ranije" : "novo";
            }

            // Manevrista drugog taska u istoj stanici i istoj smeni pokriva i ovaj task.
            if (manevristi != null)
            {
                foreach (PredlogMesta x in lista.Where(x => x.Ukljuceno && x.Mesto.Uloga == PonudaOsoblja.UlogaManevrista))
                {
                    TaskOsoba m = x.Mesto;
                    ManevristaUStanici d = manevristi.FirstOrDefault(z => z.TaskID != t.ID && z.StanicaID == m.StanicaID
                        && ((z.Do > m.Do ? z.Do : m.Do) - (z.Od < m.Od ? z.Od : m.Od)).TotalHours <= SmenaManevristeH);
                    if (d == null) continue;
                    x.Ukljuceno = false;
                    x.Stanje = "manevrista je na tasku " + d.TaskID;
                    preskoceno.Add("Task " + t.ID + ": manevrista u toj stanici je već na tasku " + d.TaskID + " (jedan manevrista po stanici).");
                }
                foreach (PredlogMesta x in lista.Where(x => (x.Ukljuceno || x.Postoji) && x.Mesto.Uloga == PonudaOsoblja.UlogaManevrista))
                    manevristi.Add(new ManevristaUStanici { TaskID = t.ID, StanicaID = x.Mesto.StanicaID, Od = x.Mesto.Od, Do = x.Mesto.Do });
            }
            return lista;
        }

        // Postojeće mesto pokriva predlog iste uloge: prvo sa istom napomenom, pa bilo koje preostalo.
        // Mašinovođa lokomotive se poredi samo po lokomotivi.
        private static void OznaciPostojeca(TaskOP t, List<PredlogMesta> lista)
        {
            var slobodna = t.Osoblje.Where(o => !o.LokomotivaID.HasValue).ToList();
            foreach (PredlogMesta x in lista.Where(x => x.Mesto.LokomotivaID.HasValue))
                x.Postoji = t.Osoblje.Any(o => o.LokomotivaID == x.Mesto.LokomotivaID);
            foreach (bool istaNapomena in new[] { true, false })
                foreach (PredlogMesta x in lista.Where(x => !x.Postoji && !x.Mesto.LokomotivaID.HasValue))
                {
                    TaskOsoba o = slobodna.FirstOrDefault(s => s.Uloga == x.Mesto.Uloga && (!istaNapomena || Tekst(s.Napomena) == Tekst(x.Mesto.Napomena)));
                    if (o == null) continue;
                    slobodna.Remove(o);
                    x.Postoji = true;
                }
        }

        private static string Tekst(string s)
        {
            return (s ?? "").Trim().ToLowerInvariant();
        }

        // Predlog stanice i vremena za ručno dodato mesto: prvo pravilo te uloge za vrstu taska, a bez njega isto kao ranije
        // (prijem i manevra sat pre polaska, predaja sat posle dolaska u krajnjoj, ostali vožnja).
        internal static void PredlogZaUlogu(TaskOP t, TaskOsoba m, PravilaOsoblja p)
        {
            string vrsta = p == null ? null : Vrsta(t, p);
            PraviloMesta r = p?.Pravila.Where(x => x.VrstaTaska == vrsta && x.Uloga == m.Uloga).OrderBy(x => x.RB).FirstOrDefault();
            if (r == null)
            {
                switch (m.Uloga)
                {
                    case PonudaOsoblja.UlogaPrijem:
                    case PonudaOsoblja.UlogaManevrista:
                    case PonudaOsoblja.UlogaMasinovodjaManevra:
                        r = new PraviloMesta { Termin = PrePolaska }; break;
                    case PonudaOsoblja.UlogaPredaja:
                        r = new PraviloMesta { Stanica = Krajnja, Termin = PosleDolaska }; break;
                    default:
                        r = new PraviloMesta { Termin = Voznja }; break;
                }
            }
            if (!Postavi(t, r, m))
            {
                // Task bez polaska: sada, u polaznoj stanici.
                m.StanicaID = r.Stanica == Krajnja ? t.DoID : t.OdID;
                m.Od = DateTime.Now;
                m.Do = m.Od.AddHours(1);
            }
        }
    }
}
