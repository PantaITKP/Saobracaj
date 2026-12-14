using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using ContextMenuStrip = Saobracaj.Lokalizacija.PrevedeniMeni;

namespace Saobracaj.Planiranje.Forme
{
    // Gantogram osoblja kao editor smena (ZADATAK_TURNUS_GANTOGRAM.md, 6.2): pomeranje, razvlačenje, kopija, nova smena,
    // zamena (prebacivanje na drugog radnika) i ukidanje upisuju RUCNO smene preko SmeneRepo; periodi stanice (premeštaj, teren)
    // preko OsobljeStanicaRepo. Ispod svake grupe (matična stanica × MŠ / PM) je red pokrivenosti; rupa otvara predlog zamene.
    // Ctrl+Z / Ctrl+Y vraćaju i ponavljaju poslednju izmenu (pre upisa se čuvaju pogođeni redovi).
    internal sealed partial class frmOPGanttTaskova
    {
        private const string UlogaMs = "MŠ", UlogaPm = "PM";
        private static readonly Color BojaPremestaj = ColorTranslator.FromHtml("#2E6DA4");
        private static readonly Color BojaTeren = ColorTranslator.FromHtml("#4E7D3A");
        private static readonly Color BojaRupe = ColorTranslator.FromHtml("#C62828");

        // Trake koje se uređuju i šta predstavljaju (pravi se iznova pri svakom prikazu).
        private readonly Dictionary<GanttTraka, SmenaOsobe> smenaTrake = new Dictionary<GanttTraka, SmenaOsobe>();
        private readonly Dictionary<GanttTraka, PeriodStanice> periodTrake = new Dictionary<GanttTraka, PeriodStanice>();
        private readonly Dictionary<GanttTraka, Rupa> rupe = new Dictionary<GanttTraka, Rupa>();
        // Stanice reda po danima prikaza (filter „Matična stanica“ obuhvata osobu ako je bilo koji dan u izabranoj stanici).
        private readonly Dictionary<int, HashSet<string>> staniceReda = new Dictionary<int, HashSet<string>>();

        private DodatnoOsoblje dodatno;
        private readonly Stack<Izmena> ponisti = new Stack<Izmena>();
        private readonly Stack<Izmena> ponovi = new Stack<Izmena>();
        private DataTable sveStanice;

        // Nepopunjeno radno mesto u redu pokrivenosti.
        private sealed class Rupa
        {
            internal int StanicaID;
            internal string Uloga;
            internal DateTime Od, Do;
        }

        // Podaci gantograma osoblja pored konteksta: rok lekarskog, parametri i matična stanica na dan (OP_fMaticnaPeriod).
        private sealed class DodatnoOsoblje
        {
            internal Dictionary<int, DateTime> LekarskiDo;
            internal List<ParametarRed> MinOdmor;
            internal List<ParametarRed> MinPokrivenost;
            internal Dictionary<(int DeSifra, DateTime Datum), int> Maticna;
        }

        // Jedna izmena za poništavanje: pogođeni redovi OP_Smena i/ili periodi stanice po osobi, kakvi su bili pre upisa.
        private sealed class Izmena
        {
            internal string Opis;
            internal StanjeSmena Smene;
            internal Dictionary<int, List<PeriodStanice>> Periodi;
        }

        private static DodatnoOsoblje UcitajDodatno(DateTime od, DateTime doDatuma)
        {
            return new DodatnoOsoblje
            {
                LekarskiDo = OsobljeRepo.IstekLekarskih(),
                MinOdmor = ParametriRepo.ZaKljuc("TURNUS_MIN_ODMOR_H"),
                MinPokrivenost = ParametriRepo.ZaKljuc("TURNUS_POKRIVENOST_MIN"),
                Maticna = OsobljeStanicaRepo.MaticnaZaPeriod(od.AddDays(-1), doDatuma)
            };
        }

        private void PrimeniDodatno(DodatnoOsoblje d)
        {
            dodatno = d;
            if (osoblje == null || d == null) return;
            foreach (OsobaPlan o in osoblje.Osobe)
            {
                DateTime istek;
                o.LekarskiDo = d.LekarskiDo.TryGetValue(o.DeSifra, out istek) ? istek : (DateTime?)null;
            }
        }

        private void PoveziUredjivanje()
        {
            gantt.UrediSmene = true;
            gantt.IzmenjenaTraka += IzmenjenaTraka;
            gantt.NovaTraka += (red, od, doVreme) => NovaSmena(red, od, doVreme, "Ručno dodata na gantogramu");
            gantt.ObrisaneTrake += ObrisaneTrake;
            gantt.DesniKlikTraka += DesniKlikTraka;
            gantt.DesniKlikPrazno += DesniKlikPrazno;
            gantt.KlikTraka += t => { Rupa r; if (rupe.TryGetValue(t, out r)) PredloziZamenu(r.StanicaID, r.Uloga, r.Od, r.Do, null); };
            gantt.ProveraVucenja = ProveraVucenja;
            gantt.NazivReda = d => Osoba(d)?.Naziv ?? "#" + d;
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Z) { e.Handled = true; var _ = Vrati(ponisti, ponovi); }
                else if (e.Control && e.KeyCode == Keys.Y) { e.Handled = true; var _ = Vrati(ponovi, ponisti); }
            };
        }

        private OsobaPlan Osoba(int deSifra) { return osoblje?.Osobe.FirstOrDefault(o => o.DeSifra == deSifra); }

        private decimal MinOdmorH(DateTime dan)
        {
            return dodatno == null ? 12 : ParametriPravila.Nadji(dodatno.MinOdmor, dan, null, null, null) ?? 12;
        }

        private int MinPokrivenost(DateTime dan, int stanica)
        {
            return dodatno == null ? 1 : (int)(ParametriPravila.Nadji(dodatno.MinPokrivenost, dan, stanica, null, null) ?? 1);
        }

        // Matična stanica na dan (pravilo 8.14): OP_fMaticnaPeriod, a za dane van učitanog perioda periodi iz konteksta.
        private int? MaticnaNa(OsobaPlan o, DateTime dan)
        {
            int s;
            if (dodatno != null && dodatno.Maticna.TryGetValue((o.DeSifra, dan.Date), out s)) return s;
            return o.MaticnaNa(dan);
        }

        private bool Ukinuta(SmenaOsobe s)
        {
            return s.Vrsta != "SLOBODAN" && osoblje.Odsustva.Any(o => o.DeSifra == s.DeSifra && o.Od.Date <= s.Datum.Date && o.Do.Date >= s.Datum.Date);
        }

        // Smene koje su rad (dnevna ili noćna sa vremenom, bez ukinutih zbog odsustva).
        private IEnumerable<SmenaOsobe> RadneSmene(int deSifra)
        {
            return osoblje.Smene.Where(s => s.DeSifra == deSifra && s.Vrsta != "SLOBODAN" && s.Od.HasValue && s.Do.HasValue && !Ukinuta(s));
        }

        // Tvrda pravila (upis se odbija): odsustvo, lekarski i periodični ispit, preklapanje sa drugom smenom iste osobe.
        // Smena osim (izmena same sebe) i red na danu početka (prepisuje se) ne smetaju.
        private string TvrdaPravila(int deSifra, DateTime od, DateTime doVreme, SmenaOsobe osim)
        {
            OsobaPlan o = Osoba(deSifra);
            if (o == null) return "Radnik nije u planiranju.";
            // Prevlačenje preko više dana pravi predugu smenu; smena traje najviše 24 h.
            if ((doVreme - od).TotalHours > 24) return "Smena traje " + Sati(doVreme - od) + " h, a najviše je 24 h.";
            OdsustvoOsobe ods = osoblje.Odsustva.FirstOrDefault(x => x.DeSifra == deSifra && x.Od.Date <= doVreme.AddTicks(-1).Date && x.Do.Date >= od.Date);
            if (ods != null) return o.Naziv + " je odsutan (" + NazivOdsustva(ods.Vrsta).ToLowerInvariant() + " " + ods.Od.ToString("dd.MM.") + " – " + ods.Do.ToString("dd.MM.") + ").";
            if (!o.VaziLekarski(od)) return o.Naziv + " nema važeći lekarski pregled" + (o.LekarskiDo.HasValue ? " (istekao " + o.LekarskiDo.Value.ToString("dd.MM.yyyy") + ")" : "") + ".";
            if (!o.PeriodicniIspit) return o.Naziv + " nema položen periodični ispit.";
            SmenaOsobe druga = RadneSmene(deSifra).FirstOrDefault(s => s != osim && s.Datum.Date != od.Date && s.Od < doVreme && s.Do > od);
            if (druga != null) return "Preklapa se sa smenom " + Vreme(druga.Od.Value) + " – " + Vreme(druga.Do.Value) + ".";
            return null;
        }

        // Meko pravilo: odmor pre i posle smene kraći od TURNUS_MIN_ODMOR_H.
        private string KratakOdmor(int deSifra, DateTime od, DateTime doVreme, SmenaOsobe osim)
        {
            decimal min = MinOdmorH(od);
            List<SmenaOsobe> ostale = RadneSmene(deSifra).Where(s => s != osim && s.Datum.Date != od.Date).ToList();
            SmenaOsobe pre = ostale.Where(s => s.Do <= od).OrderByDescending(s => s.Do).FirstOrDefault();
            SmenaOsobe posle = ostale.Where(s => s.Od >= doVreme).OrderBy(s => s.Od).FirstOrDefault();
            var l = new List<string>();
            if (pre != null && (decimal)(od - pre.Do.Value).TotalHours < min) l.Add("odmor posle smene " + Vreme(pre.Od.Value) + " je " + Sati(od - pre.Do.Value) + " h");
            if (posle != null && (decimal)(posle.Od.Value - doVreme).TotalHours < min) l.Add("odmor do smene " + Vreme(posle.Od.Value) + " je " + Sati(posle.Od.Value - doVreme) + " h");
            return l.Count == 0 ? null : "Kratak odmor (najmanje " + min.ToString("0.#") + " h): " + string.Join(", ", l) + ".";
        }

        private static string Sati(TimeSpan t) { return t.TotalHours.ToString("0.#"); }

        private string ProveraVucenja(GanttTraka t, int? red, DateTime od, DateTime doVreme)
        {
            if (t != null && periodTrake.ContainsKey(t)) return red.HasValue && red != t.RedKljuc ? "Period se ne premešta na drugog radnika." : null;
            SmenaOsobe s = null;
            if (t != null) smenaTrake.TryGetValue(t, out s);
            int? osoba = red ?? t?.RedKljuc;
            if (!osoba.HasValue) return null;
            bool kopija = (ModifierKeys & Keys.Control) != 0;
            SmenaOsobe osim = s != null && s.DeSifra == osoba.Value && !kopija ? s : null;
            return TvrdaPravila(osoba.Value, od, doVreme, osim) ?? KratakOdmor(osoba.Value, od, doVreme, osim);
        }

        // ---------- Trake i redovi ----------

        // Smene, ukinute smene (smena iz turnusa koja počinje u odsustvu) i provere smena za prikaz.
        private void TrakeSmena(DateTime od, DateTime doDatuma, List<GanttTraka> trake)
        {
            smenaTrake.Clear();
            periodTrake.Clear();
            rupe.Clear();
            foreach (SmenaOsobe s in osoblje.Smene.Where(x => x.Vrsta != "SLOBODAN" && x.Od.HasValue && x.Do.HasValue && x.Do > od && x.Od < doDatuma))
            {
                bool ukinuta = Ukinuta(s);
                string vrsta = s.Vrsta.ToLowerInvariant();
                var opis = new List<string> { (ukinuta ? "Ukinuta smena (odsustvo): " : "Smena ") + vrsta, Vreme(s.Od.Value) + " – " + Vreme(s.Do.Value) + " · " + (s.Izvor == SmeneRepo.Rucno ? "ručno" : "iz turnusa") };
                if (!string.IsNullOrEmpty(s.Razlog)) opis.Add(s.Razlog);
                if (s.UmestoDeSifra.HasValue) opis.Add("Umesto: " + (Osoba(s.UmestoDeSifra.Value)?.Naziv ?? "#" + s.UmestoDeSifra));
                if (s.LokacijaPosleID.HasValue) opis.Add("Posle smene: " + Naziv(s.LokacijaPosleID.Value));
                var t = new GanttTraka
                {
                    RedKljuc = s.DeSifra, Od = s.Od.Value, Do = s.Do.Value, Vrsta = ukinuta ? VrstaTrake.Ukinuta : VrstaTrake.Dostupnost,
                    // Kratko (vrsta i vreme), da se vidi i u dnevnom prikazu gde je smena od 12 h uska.
                    Tekst = (ukinuta ? "✕ " : "") + (s.Vrsta == "NOCNA" ? "N " : "D ") + s.Od.Value.ToString("HH") + "–" + s.Do.Value.ToString("HH")
                        + (s.Izvor == SmeneRepo.Rucno ? " R" : ""), Izvor = s.Izvor == SmeneRepo.Rucno ? "R" : "T",
                    Pomerljiva = true, Razvlacljiva = true
                };
                if (!ukinuta)
                {
                    string greska = TvrdaPravila(s.DeSifra, s.Od.Value, s.Do.Value, s) ?? KratakOdmor(s.DeSifra, s.Od.Value, s.Do.Value, s);
                    if (greska != null) { t.Konflikt = true; opis.Add("⚠ " + greska); }
                }
                t.Opis = string.Join("\n", opis);
                smenaTrake[t] = s;
                trake.Add(t);
            }
            // Periodi stanice (premeštaj, teren) kao svetla pozadina reda; Shift pri vučenju lepi na ceo dan.
            foreach (OsobaPlan o in osoblje.Osobe)
                foreach (PeriodStanice p in o.Periodi.Where(x => x.Od < doDatuma && (!x.Do.HasValue || x.Do.Value >= od)))
                {
                    string tekst = Naziv(p.StanicaID) + (p.Vrsta == OsobljeStanicaRepo.Teren ? " (teren)" : " (premeštaj)");
                    var t = new GanttTraka
                    {
                        RedKljuc = o.DeSifra, Od = p.Od, Do = p.Do.HasValue ? p.Do.Value.AddDays(1) : doDatuma.AddYears(10), Vrsta = VrstaTrake.Period, Tekst = tekst,
                        Boja = p.Vrsta == OsobljeStanicaRepo.Teren ? BojaTeren : BojaPremestaj, Pomerljiva = true, Razvlacljiva = true,
                        Opis = (p.Vrsta == OsobljeStanicaRepo.Teren ? "Teren: " : "Premeštaj: ") + Naziv(p.StanicaID) + "\n" + p.Od.ToString("dd.MM.yyyy") + " – " + (p.Do.HasValue ? p.Do.Value.ToString("dd.MM.yyyy") : "do daljeg")
                            + (string.IsNullOrEmpty(p.Napomena) ? "" : "\n" + p.Napomena) + "\nShift pri vučenju: ceo dan."
                    };
                    periodTrake[t] = p;
                    trake.Add(t);
                }
        }

        // Kolona „Matična stanica“: stanica na prvi dan, a ako se u periodu menja, npr. „Zrenjanin → Ruma od 15.12.“.
        private string MaticnaKolona(OsobaPlan o, DateTime od, DateTime doDatuma)
        {
            var stanice = new HashSet<string>();
            var tekst = new List<string>();
            int? prethodna = null;
            for (DateTime d = od.Date; d < doDatuma; d = d.AddDays(1))
            {
                int? s = MaticnaNa(o, d);
                string naziv = s.HasValue ? Naziv(s.Value) : "";
                stanice.Add(naziv.Length == 0 ? FilterKolone.Prazno : naziv);
                if (d == od.Date) tekst.Add(naziv);
                else if (s != prethodna) tekst.Add("→ " + (naziv.Length == 0 ? "bez stanice" : naziv) + " od " + d.ToString("dd.MM."));
                prethodna = s;
            }
            staniceReda[o.DeSifra] = stanice;
            return string.Join(" ", tekst).Trim();
        }

        private static string GrupaUloge(OsobaPlan o) { return o.Masinovodja ? UlogaMs : o.Pomocnik ? UlogaPm : null; }

        // Oznaka ispod imena po delovima: Z (lekarski) i I (periodični ispit) koji fale su crveni.
        private List<KeyValuePair<string, bool>> OznakaDelovi(OsobaPlan o, DateTime dan)
        {
            var u = new List<string>();
            if (o.Masinovodja) u.Add("MŠ");
            if (o.Pregledac) u.Add("PK");
            if (o.Vozovodja) u.Add("VZ");
            if (o.Manevrista) u.Add("MN");
            if (o.Pomocnik) u.Add("PM");
            if (o.MasinovodjaManevra) u.Add("MM");
            var l = new List<KeyValuePair<string, bool>> { new KeyValuePair<string, bool>((u.Count == 0 ? "bez uloge" : string.Join("/", u)) + (o.Auto ? "-A" : "") + "-", false) };
            l.Add(new KeyValuePair<string, bool>("Z", !o.VaziLekarski(dan)));
            l.Add(new KeyValuePair<string, bool>("-", false));
            l.Add(new KeyValuePair<string, bool>("I", !o.PeriodicniIspit));
            if (o.Skolovanje) l.Add(new KeyValuePair<string, bool>("-Š", false));
            return l;
        }

        // Redovi pokrivenosti: za svaku grupu (matična stanica na prvi dan × MŠ / PM) iz prikazanih redova, broj dnevnih (pokrivaju 12:00)
        // i noćnih (pokrivaju 23:00) po danu, po matičnoj stanici na taj dan. Ispod minimuma (TURNUS_POKRIVENOST_MIN, podrazumevano 1)
        // je traka „Nepopunjeno radno mesto“; klik na nju otvara predlog zamene. Red ide ispod poslednjeg reda grupe.
        private void RedoviPokrivenosti(DateTime od, DateTime doDatuma, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            var grupe = new List<Tuple<int, string>>();
            foreach (GanttRed r in redovi.Where(x => x.Kljuc.HasValue && !x.Zbirni))
            {
                OsobaPlan o = Osoba(r.Kljuc.Value);
                string g = o == null ? null : GrupaUloge(o);
                int? s = o == null ? null : MaticnaNa(o, od);
                if (g == null || !s.HasValue) continue;
                var k = Tuple.Create(s.Value, g);
                if (!grupe.Contains(k)) grupe.Add(k);
            }
            int kljuc = -1000;
            foreach (Tuple<int, string> g in grupe)
            {
                var red = new GanttRed { Kljuc = --kljuc, Naslov = "Pokrivenost " + g.Item2, Podnaslov = Naziv(g.Item1), Zbirni = true };
                for (DateTime d = od.Date; d < doDatuma; d = d.AddDays(1))
                {
                    DateTime dan = d;
                    List<OsobaPlan> grupa = osoblje.Osobe.Where(o => o.Aktivan && GrupaUloge(o) == g.Item2 && MaticnaNa(o, dan) == g.Item1).ToList();
                    int dnevnih = grupa.Count(o => RadneSmene(o.DeSifra).Any(s => s.Vrsta == "DNEVNA" && s.Od <= dan.AddHours(12) && s.Do > dan.AddHours(12)));
                    int nocnih = grupa.Count(o => RadneSmene(o.DeSifra).Any(s => s.Vrsta == "NOCNA" && s.Od <= dan.AddHours(23) && s.Do > dan.AddHours(23)));
                    int min = MinPokrivenost(dan, g.Item1);
                    DodajPokrivenost(trake, red, g, dan.AddHours(7), dan.AddHours(19), "D", dnevnih, min);
                    DodajPokrivenost(trake, red, g, dan.AddHours(19), dan.AddDays(1).AddHours(7), "N", nocnih, min);
                }
                // Ispod poslednjeg reda grupe; kad je drugi poredak, na kraj.
                int poslednji = redovi.FindLastIndex(x => x.Kljuc.HasValue && !x.Zbirni && Osoba(x.Kljuc.Value) is OsobaPlan o && GrupaUloge(o) == g.Item2 && MaticnaNa(o, od) == g.Item1);
                if (sortKolona == -2 && poslednji >= 0) redovi.Insert(poslednji + 1, red);
                else redovi.Add(red);
            }
        }

        private void DodajPokrivenost(List<GanttTraka> trake, GanttRed red, Tuple<int, string> g, DateTime od, DateTime doVreme, string oznaka, int broj, int min)
        {
            string smena = oznaka == "D" ? "dnevna" : "noćna";
            if (broj >= min)
            {
                trake.Add(new GanttTraka { RedKljuc = red.Kljuc, Od = od, Do = doVreme, Vrsta = VrstaTrake.Oznaka, Tekst = oznaka + " " + broj, Opis = g.Item2 + " " + Naziv(g.Item1) + ": " + smena + " " + Vreme(od) + " – " + broj + " (najmanje " + min + ")" });
                return;
            }
            var t = new GanttTraka
            {
                RedKljuc = red.Kljuc, Od = od, Do = doVreme, Vrsta = VrstaTrake.BezLokomotive, Boja = BojaRupe, Tekst = "Nepopunjeno " + oznaka + " " + broj + "/" + min,
                Opis = "Nepopunjeno radno mesto: " + g.Item2 + " " + Naziv(g.Item1) + ", " + smena + " " + Vreme(od) + " – " + Vreme(doVreme) + "\nIma " + broj + ", treba " + min + ". Klik: predlog zamene."
            };
            rupe[t] = new Rupa { StanicaID = g.Item1, Uloga = g.Item2, Od = od, Do = doVreme };
            trake.Add(t);
        }

        // ---------- Upis ----------

        private async Task Upisi(Func<Izmena> radnja)
        {
            Izmena izmena = null;
            try { izmena = radnja(); }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
            if (izmena != null)
            {
                ponisti.Push(izmena);
                ponovi.Clear();
            }
            await OsveziOsoblje();
        }

        // Upis smene; postojeću ručnu smenu na novom danu prepisuje tek posle potvrde.
        private StanjeSmena SaPotvrdom(Func<bool, StanjeSmena> upis)
        {
            try { return upis(false); }
            catch (RucnaSmenaPostojiException ex)
            {
                return EkranOP.Potvrdi(this, ex.Message) ? upis(true) : null;
            }
        }

        private bool Proveri(int deSifra, DateTime od, DateTime doVreme, SmenaOsobe osim)
        {
            string greska = TvrdaPravila(deSifra, od, doVreme, osim);
            if (greska != null) { EkranOP.Poruka(this, "Upis nije moguć: " + greska); return false; }
            // Jedna smena po danu početka: smena iz turnusa tog dana se prepisuje (ručnu prepisuje SmeneRepo tek posle pitanja).
            SmenaOsobe istogDana = RadneSmene(deSifra).FirstOrDefault(s => s != osim && s.Datum.Date == od.Date && s.Izvor != SmeneRepo.Rucno);
            if (istogDana != null && osim == null && !EkranOP.Potvrdi(this, Osoba(deSifra).Naziv + " već ima smenu iz turnusa " + Vreme(istogDana.Od.Value) + " – " + istogDana.Do.Value.ToString("HH:mm")
                + ". Nova smena je zamenjuje (jedna smena po danu početka). Nastaviti?")) return false;
            string odmor = KratakOdmor(deSifra, od, doVreme, osim);
            return odmor == null || EkranOP.Potvrdi(this, odmor + "\n\nUpisati ipak? Smena ostaje označena.");
        }

        private void IzmenjenaTraka(GanttTraka t, int? noviRed, DateTime od, DateTime doVreme, bool kopija)
        {
            PeriodStanice p;
            if (periodTrake.TryGetValue(t, out p)) { IzmeniPeriod(p, t, noviRed, od, doVreme); return; }
            SmenaOsobe s;
            if (!smenaTrake.TryGetValue(t, out s)) return;
            int osoba = noviRed ?? s.DeSifra;
            if (Osoba(osoba) == null) { EkranOP.Poruka(this, "Smena se može prebaciti samo na radnika u planiranju."); return; }
            if (!Proveri(osoba, od, doVreme, osoba == s.DeSifra && !kopija ? s : null)) return;
            string stari = Osoba(s.DeSifra)?.Naziv ?? "#" + s.DeSifra, novi = Osoba(osoba)?.Naziv ?? "#" + osoba;
            string razlog = kopija ? "Kopija smene " + Vreme(s.Od.Value) : osoba == s.DeSifra ? "Pomereno sa " + Vreme(s.Od.Value) + " – " + s.Do.Value.ToString("HH:mm") : null;
            var _ = Upisi(() =>
            {
                StanjeSmena st = SaPotvrdom(prepisi => SmeneRepo.Izmeni(s.DeSifra, s.Datum, osoba, od, doVreme, kopija, razlog, prepisi, stari, novi));
                return st == null ? null : new Izmena { Opis = st.Opis, Smene = st };
            });
        }

        private void NovaSmena(int osoba, DateTime od, DateTime doVreme, string razlog)
        {
            if (Osoba(osoba) == null) { EkranOP.Poruka(this, "Smena se može dodati samo radniku u planiranju."); return; }
            if (!Proveri(osoba, od, doVreme, null)) return;
            string ime = Osoba(osoba).Naziv;
            var _ = Upisi(() =>
            {
                StanjeSmena st = SaPotvrdom(prepisi => SmeneRepo.Nova(osoba, od, doVreme, razlog, null, prepisi, ime));
                return st == null ? null : new Izmena { Opis = st.Opis, Smene = st };
            });
        }

        // Pomeranje ili razvlačenje perioda stanice: lepi se na cele dane; period bez kraja ostaje bez kraja kad se samo pomera.
        private void IzmeniPeriod(PeriodStanice p, GanttTraka t, int? noviRed, DateTime od, DateTime doVreme)
        {
            if (noviRed.HasValue && noviRed != p.DeSifra) { EkranOP.Poruka(this, "Period stanice se ne premešta na drugog radnika. Dodajte ga tom radniku desnim klikom na prazno."); return; }
            DateTime novoOd = od.AddHours(12).Date;
            bool samoPomeren = Math.Abs(((doVreme - od) - (t.Do - t.Od)).TotalMinutes) < 1;
            DateTime? novoDo = !p.Do.HasValue && samoPomeren ? (DateTime?)null : doVreme.AddHours(12).Date.AddDays(-1);
            if (novoDo.HasValue && novoDo < novoOd) novoDo = novoOd;
            var _ = Upisi(() =>
            {
                List<PeriodStanice> pre = OsobljeStanicaRepo.Stanje(p.DeSifra);
                OsobljeStanicaRepo.Izmeni(p.ID, novoOd, novoDo);
                return new Izmena { Opis = "Izmena perioda stanice", Periodi = new Dictionary<int, List<PeriodStanice>> { { p.DeSifra, pre } } };
            });
        }

        private void ObrisaneTrake(IList<GanttTraka> lista)
        {
            List<SmenaOsobe> smene = lista.Where(smenaTrake.ContainsKey).Select(t => smenaTrake[t]).ToList();
            List<PeriodStanice> periodi = lista.Where(periodTrake.ContainsKey).Select(t => periodTrake[t]).ToList();
            if (smene.Count == 0 && periodi.Count == 0) return;
            if (periodi.Count > 0 && !EkranOP.Potvrdi(this, "Obrisati " + (periodi.Count == 1 ? "period stanice" : periodi.Count + " perioda stanice") + "?")) return;
            if (smene.Count > 1 && !EkranOP.Potvrdi(this, "Ukinuti " + smene.Count + " smena?")) return;
            var _ = Upisi(() =>
            {
                var izmena = new Izmena { Opis = "Brisanje" };
                if (smene.Count > 0) izmena.Smene = SmeneRepo.Ukini(smene.Select(s => (s.DeSifra, s.Datum)).ToList(), "Ukinuta na gantogramu");
                if (periodi.Count > 0)
                {
                    izmena.Periodi = new Dictionary<int, List<PeriodStanice>>();
                    foreach (int d in periodi.Select(p => p.DeSifra).Distinct()) izmena.Periodi[d] = OsobljeStanicaRepo.Stanje(d);
                    foreach (PeriodStanice p in periodi) OsobljeStanicaRepo.Obrisi(p.ID);
                }
                return izmena;
            });
        }

        // Ctrl+Z (iz ponisti u ponovi) i Ctrl+Y (obrnuto): vraća se sačuvano stanje, a trenutno ide na drugi stek.
        private async Task Vrati(Stack<Izmena> iz, Stack<Izmena> u)
        {
            if (iz.Count == 0) { lblStanje.Text = "Nema izmene za " + (iz == ponisti ? "poništavanje." : "ponavljanje."); return; }
            Izmena i = iz.Pop();
            try
            {
                var suprotno = new Izmena { Opis = i.Opis };
                if (i.Smene != null) suprotno.Smene = SmeneRepo.Vrati(i.Smene);
                if (i.Periodi != null)
                {
                    suprotno.Periodi = new Dictionary<int, List<PeriodStanice>>();
                    foreach (KeyValuePair<int, List<PeriodStanice>> p in i.Periodi)
                    {
                        suprotno.Periodi[p.Key] = OsobljeStanicaRepo.Stanje(p.Key);
                        OsobljeStanicaRepo.Vrati(p.Key, p.Value);
                    }
                }
                u.Push(suprotno);
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
            await OsveziOsoblje();
            lblStanje.Text = (iz == ponisti ? "Poništeno: " : "Ponovljeno: ") + i.Opis + " · " + lblStanje.Text;
        }

        // Posle upisa: samo osoblje (smene, odsustva, periodi) i matična na dan; plan i taskovi ostaju.
        private async Task OsveziOsoblje()
        {
            if (kontekst == null) return;
            DateTime od = Od, doDatuma = Do;
            PlanKontekst k = kontekst;
            await EkranOP.Ucitaj(this, () => new { O = ZadatakRepo.Kontekst(k, od, doDatuma), D = UcitajDodatno(od, doDatuma) }, d =>
            {
                osoblje = d.O;
                PrimeniDodatno(d.D);
                Prikazi();
            });
        }

        // ---------- Meniji ----------

        private void DesniKlikTraka(GanttTraka t, Point tacka)
        {
            var meni = new ContextMenuStrip();
            SmenaOsobe s;
            PeriodStanice p;
            Rupa r;
            if (smenaTrake.TryGetValue(t, out s))
            {
                meni.Items.Add("Ukini", null, (a, b) => ObrisaneTrake(gantt.Izabrane.Count > 0 ? gantt.Izabrane : new List<GanttTraka> { t }));
                meni.Items.Add("Vrati na turnus", null, (a, b) =>
                {
                    var _ = Upisi(() => { StanjeSmena st = SmeneRepo.VratiNaTurnus(s.DeSifra, s.Datum); return new Izmena { Opis = st.Opis, Smene = st }; });
                }).Enabled = s.Izvor == SmeneRepo.Rucno;
                meni.Items.Add("Predloži zamenu…", null, (a, b) =>
                {
                    OsobaPlan o = Osoba(s.DeSifra);
                    int? stanica = o == null ? null : MaticnaNa(o, s.Datum);
                    if (!stanica.HasValue) { EkranOP.Poruka(this, "Radnik nema matičnu stanicu na taj dan."); return; }
                    PredloziZamenu(stanica.Value, GrupaUloge(o) ?? UlogaMs, s.Od.Value, s.Do.Value, s);
                });
            }
            else if (periodTrake.TryGetValue(t, out p))
                meni.Items.Add("Obriši period", null, (a, b) => ObrisaneTrake(new List<GanttTraka> { t }));
            else if (rupe.TryGetValue(t, out r))
                meni.Items.Add("Predloži zamenu…", null, (a, b) => PredloziZamenu(r.StanicaID, r.Uloga, r.Od, r.Do, null));
            if (meni.Items.Count == 0) { meni.Dispose(); return; }
            meni.Closed += (a, b) => BeginInvoke((Action)meni.Dispose);
            meni.Show(gantt, tacka);
        }

        private void DesniKlikPrazno(int osoba, DateTime vreme, Point ekran)
        {
            DateTime dan = vreme.Date;
            var meni = new ContextMenuStrip();
            meni.Items.Add("Dodaj dnevnu 07–19 (" + dan.ToString("dd.MM.") + ")", null, (a, b) => NovaSmena(osoba, dan.AddHours(7), dan.AddHours(19), "Ručno dodata na gantogramu"));
            meni.Items.Add("Dodaj noćnu 19–07 (" + dan.ToString("dd.MM.") + ")", null, (a, b) => NovaSmena(osoba, dan.AddHours(19), dan.AddDays(1).AddHours(7), "Ručno dodata na gantogramu"));
            meni.Items.Add(new ToolStripSeparator());
            meni.Items.Add("Premesti u stanicu od–do…", null, (a, b) => { var _ = PremestiUStanicu(osoba, dan); }).Enabled = OsobljeStanicaRepo.Postoji;
            meni.Closed += (a, b) => BeginInvoke((Action)meni.Dispose);
            meni.Show(ekran);
        }

        private async Task PremestiUStanicu(int osoba, DateTime dan)
        {
            if (sveStanice == null) await EkranOP.Ucitaj(this, () => StaniceRepo.ZaIzborSrb(), t => sveStanice = t);
            if (sveStanice == null) return;
            int stanica;
            DateTime od;
            DateTime? doDatuma;
            string vrsta, napomena;
            using (var d = new MaliDijalog("Premeštaj u stanicu · " + (Osoba(osoba)?.Naziv ?? "#" + osoba)))
            {
                ComboBox s = d.Izbor("Stanica");
                s.DropDownStyle = ComboBoxStyle.DropDown;
                s.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                s.AutoCompleteSource = AutoCompleteSource.ListItems;
                s.DisplayMember = "Naziv";
                s.ValueMember = "ID";
                s.DataSource = sveStanice.Copy();
                s.SelectedIndex = -1;
                DateTimePicker dOd = d.Datum("Od", dan);
                DateTimePicker dDo = d.Datum("Do", dan.AddDays(6));
                CheckBox bezKraja = d.Cekiranje("Do daljeg (bez kraja)");
                ComboBox v = d.Izbor("Vrsta", "Premeštaj", "Teren");
                TextBox n = d.Tekst("Napomena");
                if (!d.Prikazi(this)) return;
                if (s.SelectedValue == null || s.SelectedIndex < 0) { EkranOP.Poruka(this, "Izaberite stanicu sa spiska."); return; }
                stanica = Convert.ToInt32(s.SelectedValue);
                od = dOd.Value.Date;
                doDatuma = bezKraja.Checked ? (DateTime?)null : dDo.Value.Date;
                vrsta = v.SelectedIndex == 1 ? OsobljeStanicaRepo.Teren : OsobljeStanicaRepo.Premestaj;
                napomena = n.Text.Trim().Length == 0 ? null : n.Text.Trim();
            }
            if (doDatuma < od) { EkranOP.Poruka(this, "Kraj perioda ne može biti pre početka."); return; }
            await Upisi(() =>
            {
                List<PeriodStanice> pre = OsobljeStanicaRepo.Stanje(osoba);
                OsobljeStanicaRepo.Dodaj(osoba, stanica, od, doDatuma, vrsta, napomena);
                return new Izmena { Opis = "Premeštaj u stanicu", Periodi = new Dictionary<int, List<PeriodStanice>> { { osoba, pre } } };
            });
        }

        // Predlog zamene: radnici iste stanice na taj dan (matična na dan) sa tom ulogom (i dvojnom, npr. MŠ/PM za PM), sa važećim
        // lekarskim i periodičnim ispitom, bez odsustva, bez smene koja se preklapa i sa dovoljno odmora; od najmanje sati u mesecu.
        // Izbor za rupu upisuje novu RUCNO smenu (Razlog „Zamena“), a za postojeću smenu je prebacuje na izabranog (zamena).
        private void PredloziZamenu(int stanica, string uloga, DateTime od, DateTime doVreme, SmenaOsobe umesto)
        {
            Dictionary<int, double> sati = null;
            if (!EkranOP.Izvrsi(this, () => sati = SmeneRepo.SatiUMesecu(od))) return;
            var kandidati = osoblje.Osobe
                .Where(o => o.Aktivan && (umesto == null || o.DeSifra != umesto.DeSifra) && (uloga == UlogaMs ? o.Masinovodja : o.Pomocnik) && MaticnaNa(o, od) == stanica)
                // Smena koja počinje istog dana bi se prepisala (jedna smena po danu početka), pa takav radnik nije slobodan.
                .Where(o => !RadneSmene(o.DeSifra).Any(s => s.Datum.Date == od.Date))
                .Where(o => TvrdaPravila(o.DeSifra, od, doVreme, null) == null && KratakOdmor(o.DeSifra, od, doVreme, null) == null)
                .Select(o => new { O = o, Sati = sati.ContainsKey(o.DeSifra) ? sati[o.DeSifra] : 0 })
                .OrderBy(x => x.Sati).ThenBy(x => x.O.Naziv).ToList();
            string slot = uloga + " " + Naziv(stanica) + ", " + Vreme(od) + " – " + Vreme(doVreme);
            if (kandidati.Count == 0) { EkranOP.Poruka(this, "Nema slobodnog radnika za zamenu: " + slot + ".\nUslovi: ista stanica na taj dan, uloga, važeći lekarski i periodični ispit, bez odsustva, bez preklapanja i sa dovoljno odmora."); return; }
            int izabran;
            using (var d = new MaliDijalog("Predlog zamene"))
            {
                d.Natpis(slot + (umesto != null ? "\nUmesto: " + (Osoba(umesto.DeSifra)?.Naziv ?? "") : "") + "\nPo broju sati u mesecu, od najmanjeg.");
                ComboBox c = d.Izbor("Radnik", kandidati.Select(x => x.O.Naziv + " · " + x.Sati.ToString("0.#") + " h" + (x.O.Auto ? " · ima auto" : "")).ToArray());
                if (!d.Prikazi(this) || c.SelectedIndex < 0) return;
                izabran = kandidati[c.SelectedIndex].O.DeSifra;
            }
            string ime = Osoba(izabran).Naziv;
            var _ = Upisi(() =>
            {
                StanjeSmena st = umesto != null
                    ? SaPotvrdom(prepisi => SmeneRepo.Izmeni(umesto.DeSifra, umesto.Datum, izabran, od, doVreme, false, "Zamena", prepisi, Osoba(umesto.DeSifra)?.Naziv, ime))
                    : SaPotvrdom(prepisi => SmeneRepo.Nova(izabran, od, doVreme, "Zamena", null, prepisi, ime));
                return st == null ? null : new Izmena { Opis = "Zamena: " + ime, Smene = st };
            });
        }
    }
}
