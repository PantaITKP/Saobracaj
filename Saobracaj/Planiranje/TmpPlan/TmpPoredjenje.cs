using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Najava ili lokomotiva iz teksta plana, onako kako ulazi u poređenje.
    internal sealed class StavkaPoredjenja
    {
        internal int ID;                    // broj najave ili lokomotiva
        internal string Naziv, Opis;
        internal bool Ulazi = true;         // kvačica u pregledu; izbačeno ide iz oba plana
        internal bool Moze = true;          // predata najava ne može da se vrati
        internal string Razlog;             // zašto ne ulazi ili na šta treba paziti
        internal bool Dodato;               // nije u tekstu, korisnik ju je dodao
    }

    internal sealed class ManevraPoredjenja
    {
        internal ZadatakTeksta Tekst;
        internal string Opis;
        internal int StanicaID, LokTeksta;
        internal int? LokPrograma;
        internal bool Posle;                // tek kad voz stigne; u plan programa se dodaje posle računa
        internal string Napomena;
    }

    // Od pročitanog teksta do dva ulaza sa istim najavama, lokomotivama i podacima. Raspored iz teksta ide samo u ulaz čoveka:
    // u ulaz programa ulazi šta se vozi, odakle i dokle, a ne ko i kojim redom.
    internal sealed class TmpPoredjenje
    {
        internal const double PeriodH = 24;
        internal const string NijeUTekstu = "nije u poređenju";
        private const decimal IstoMestoKm = 15;

        internal readonly PregledOperatike Pregled;
        internal readonly List<IspravkaTeksta> Ispravke;
        internal readonly List<StavkaPoredjenja> Najave = new List<StavkaPoredjenja>(), Lokomotive = new List<StavkaPoredjenja>();
        internal readonly List<ManevraPoredjenja> Manevre = new List<ManevraPoredjenja>();
        internal readonly List<string> Odluke = new List<string>();
        internal readonly List<int> Dodate = new List<int>();
        // Broj najave voza u programu (prva najava kompozicije i deo puta) → sve najave koje idu zajedno.
        private readonly Dictionary<string, List<JobNaZadatku>> sastavi = new Dictionary<string, List<JobNaZadatku>>();
        private readonly UlazPlana osnova;
        private readonly TmpMreza mreza;

        internal UlazPlana Covek { get; private set; }
        internal UlazPlana Program { get; private set; }
        internal DateTime Sada { get { return osnova.Sada; } }
        internal DateTime Kraj { get { return osnova.Sada.AddHours(PeriodH); } }

        internal TmpPoredjenje(PregledOperatike pregled, IEnumerable<IspravkaTeksta> ispravke, UlazPlana ulaz)
        {
            Pregled = pregled;
            Ispravke = (ispravke ?? new IspravkaTeksta[0]).ToList();
            osnova = ulaz;
            mreza = new TmpMreza(ulaz.Kontekst, ulaz.Trase, ulaz.Vremena, ulaz.Parametri);
            Izdvoji();
        }

        private string St(int? id) { return id.HasValue ? osnova.Kontekst.Naziv(id.Value) : "?"; }
        private string Lok(int id) { LokomotivaPlana l = osnova.Lokomotive.FirstOrDefault(x => x.ID == id); return l == null ? "lok. " + id : l.Oznaka; }
        private static string Vozovi(ZadatakTeksta z) { return string.Join(" + ", z.Vozovi.Select(v => v.Naziv)); }
        internal static bool Zavrsena(NajavaTmp n) { return n.StvarnaPredaja.HasValue || n.Status == 7 || n.Status == 8 || n.Status == 9; }
        private bool Blizu(int? a, int? b)
        {
            if (!a.HasValue || !b.HasValue) return false;
            decimal? km = a == b ? 0 : mreza.Km(a.Value, b.Value);
            return km.HasValue && km <= IstoMestoKm;
        }

        // ---------- šta je u tekstu ----------

        private void Izdvoji()
        {
            foreach (int id in Pregled.Red.Keys.OrderBy(Lok))
            {
                LokomotivaPlana l = osnova.Lokomotive.First(x => x.ID == id);
                Lokomotive.Add(new StavkaPoredjenja { ID = id, Naziv = l.Oznaka, Opis = St(l.StanicaID) + ", " + l.OpisPozicije(), Razlog = l.Iskljucena ? l.Razlog + "; u poređenju se koristi u oba plana" : l.UPlanu ? l.Upozorenje : l.Razlog });
            }
            // Isti ID posle uputne stanice iz najave: to više nije taj voz, a koji je, iz teksta se ne zna.
            foreach (VozTeksta v in Pregled.Vozovi.Where(q => q.Najava != null).ToList())
            {
                PrevozPosla x = TmpNajave.Jedan(v.Najava, osnova.StaniceNajava, Sada, osnova.Parametri);
                bool stigao = false;
                foreach (ZadatakTeksta z in Voznje(v).ToList())
                {
                    if (stigao && !Blizu(z.DoID, x.DoID)) Izbaci(z, "voz je po najavi već na cilju (" + St(x.DoID) + "), a tekst sa istim brojem ide dalje do st. " + St(z.DoID) + "; verovatno pogrešan ID");
                    else if (Blizu(z.DoID, x.DoID)) stigao = true;
                }
            }
            foreach (ZadatakTeksta z in Pregled.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Any(v => v.Najava == null)).ToList()) Izbaci(z, "voz nema ID, pa nema ni mase ni drugih podataka");
            foreach (ZadatakTeksta z in Pregled.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Manevra && !Radnja(q.Manevra)).ToList()) Izbaci(z, "to je objašnjenje, a ne posebna manevra");
            foreach (VozTeksta v in Pregled.Vozovi.Where(q => q.Najava != null))
            {
                NajavaTmp n = v.Najava;
                List<ZadatakTeksta> l = Voznje(v).ToList();
                if (l.Count == 0) continue;
                var s = new StavkaPoredjenja { ID = n.ID, Naziv = v.Naziv, Opis = St(l[0].OdID) + " – " + St(l[l.Count - 1].DoID) + ", " + l[0].Kola.Select(k => k.Broj + " " + k.Serija).FirstOrDefault() + ", " + (n.StatusOpis ?? "").Trim() };
                if (Zavrsena(n)) { s.Ulazi = s.Moze = false; s.Razlog = n.Status == 8 ? "najava je otkazana" : "najava je predata" + (n.StvarnaPredaja.HasValue ? " " + n.StvarnaPredaja.Value.ToString("dd.MM. HH:mm") : ""); }
                else
                {
                    int? cilj = TmpNajave.Jedan(n, osnova.StaniceNajava, Sada, osnova.Parametri).DoID;
                    if (!ImaMasu(l[0], v)) { s.Ulazi = false; s.Razlog = "masa nije poznata, pa ne može da se proveri ko sme da vuče; ulazi kad se masa upiše"; }
                    else if (!Blizu(cilj, l[l.Count - 1].DoID)) s.Razlog = "u tekstu ide do st. " + St(l[l.Count - 1].DoID) + ", a uputna u najavi je " + St(cilj);
                }
                Najave.Add(s);
            }
        }

        private static bool ImaMasu(ZadatakTeksta z, VozTeksta v) { decimal? t; return z.Masa != null && (z.Masa.T.HasValue || (z.Masa.Po.TryGetValue(v, out t) && t.HasValue)); }

        // Kvačice i dodate stavke iz prethodnog čitanja istog teksta.
        internal void Preuzmi(TmpPoredjenje staro)
        {
            foreach (var par in new[] { new { Nove = Najave, Stare = staro.Najave }, new { Nove = Lokomotive, Stare = staro.Lokomotive } })
                foreach (StavkaPoredjenja s in par.Stare)
                {
                    StavkaPoredjenja n = par.Nove.FirstOrDefault(q => q.ID == s.ID);
                    if (n == null) { if (s.Dodato) par.Nove.Add(s); }
                    else if (n.Moze) n.Ulazi = s.Ulazi;
                }
        }

        // null = dodata; inače zašto ne može.
        internal string DodajNajavu(int id)
        {
            if (Najave.Any(q => q.ID == id)) return "Najava " + id + " je već u spisku.";
            NajavaTmp n = osnova.Najave.FirstOrDefault(q => q.ID == id);
            if (n == null) return "Najava " + id + " nije među najavama za ovaj period.";
            if (Zavrsena(n)) return "Najava " + id + " je predata ili otkazana.";
            PrevozPosla x = TmpNajave.Jedan(n, osnova.StaniceNajava, Sada, osnova.Parametri);
            if (!x.OdID.HasValue || !x.DoID.HasValue || !x.BrutoT.HasValue) return "Najava " + id + " nema " + (!x.BrutoT.HasValue ? "masu" : "otpravnu ili uputnu stanicu u mreži") + ".";
            Najave.Add(new StavkaPoredjenja { ID = id, Naziv = "ID " + x.Broj, Opis = St(x.OdID) + " – " + St(x.DoID) + ", " + x.BrojKola + " " + x.Serija, Razlog = "nije u tekstu; ulazi samo u plan programa", Dodato = true });
            return null;
        }

        internal void DodajLokomotivu(int id)
        {
            LokomotivaPlana l = osnova.Lokomotive.First(q => q.ID == id);
            if (Lokomotive.All(q => q.ID != id)) Lokomotive.Add(new StavkaPoredjenja { ID = id, Naziv = l.Oznaka, Opis = St(l.StanicaID) + ", " + l.OpisPozicije(), Razlog = "nije u tekstu; koristi je samo program", Dodato = true });
        }

        private static bool Radnja(string m)
        {
            string s = (m ?? "").ToLowerInvariant();
            return new[] { "postav", "izvla", "izmen", "manevr", "sastav", "rastav", "dostav" }.Any(s.Contains);
        }

        private IEnumerable<ZadatakTeksta> Voznje(VozTeksta v) { return Pregled.Redom.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Vozovi.Contains(v)); }

        // Zadatak ne ulazi ni u jedan plan. Reži iz stanice u koju bi on doveo lokomotivu, i manevra bez najave u njoj, idu sa njim.
        private void Izbaci(ZadatakTeksta z, string zasto)
        {
            if (!Pregled.Zadaci.Contains(z)) return;
            Odluke.Add("#" + z.RB + " „" + z.Izvor.Tekst.Trim() + "“ (" + string.Join(" + ", z.Lokomotive.Select(l => Lok(l.LokomotivaID))) + "): izostavljeno iz oba plana – " + zasto + ".");
            List<ZadatakTeksta> posle = z.Vrsta != VrstaZadatka.Prevoz ? new List<ZadatakTeksta>() : z.Lokomotive.SelectMany(l => Pregled.Red.ContainsKey(l.LokomotivaID) ? Pregled.Red[l.LokomotivaID].SkipWhile(q => q != z).Skip(1).TakeWhile(q => q.Vrsta != VrstaZadatka.Prevoz) : new ZadatakTeksta[0]).ToList();
            Ukloni(z);
            foreach (ZadatakTeksta q in posle.Where(q => q.OdID == z.DoID && ((q.Vrsta == VrstaZadatka.Rezi && q.DoID != q.OdID) || (q.Vrsta == VrstaZadatka.Manevra && q.Vozovi.Count == 0)))) Izbaci(q, "sledi posle izostavljenog zadatka #" + z.RB);
        }

        private void Ukloni(ZadatakTeksta z)
        {
            Pregled.Zadaci.Remove(z);
            Pregled.Redom.Remove(z);
            foreach (List<ZadatakTeksta> l in Pregled.Red.Values) l.Remove(z);
        }

        // ---------- dva ulaza ----------

        internal void Pripremi()
        {
            // Izbačena lokomotiva ili najava ide iz oba plana sa svim svojim zadacima.
            foreach (StavkaPoredjenja s in Najave.Where(q => !q.Ulazi && !q.Dodato))
                foreach (ZadatakTeksta z in Pregled.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Any(v => v.Najava != null && v.Najava.ID == s.ID)).ToList())
                {
                    VozTeksta v = z.Vozovi.First(q => q.Najava != null && q.Najava.ID == s.ID);
                    if (z.Vozovi.Count > 1) { z.Vozovi.Remove(v); if (z.Masa != null && z.Masa.T.HasValue) z.Masa.T -= z.Masa.Po[v] ?? 0; Odluke.Add("#" + z.RB + ": iz voza je izostavljena " + v.Naziv + " (" + (s.Razlog ?? "izbacio korisnik") + ")."); }
                    else Izbaci(z, s.Moze ? "izbacio korisnik" : s.Razlog);
                }
            foreach (StavkaPoredjenja s in Lokomotive.Where(q => !q.Ulazi && !q.Dodato))
                foreach (ZadatakTeksta z in Pregled.Zadaci.Where(q => q.Uloga(s.ID) != null).ToList())
                {
                    if (z.Lokomotive.Count == 1 || (z.Uloga(s.ID) == UlogaLok.Vucna && z.Lokomotive.Count(l => l.Uloga != UlogaLok.PreveziSe) == 1)) { Izbaci(z, "lokomotiva " + s.Naziv + " je izbačena"); continue; }
                    z.Lokomotive.RemoveAll(l => l.LokomotivaID == s.ID);
                    if (z.Lokomotive.All(l => l.Uloga != UlogaLok.Vucna)) z.Lokomotive.First(l => l.Uloga == UlogaLok.Druga).Uloga = UlogaLok.Vucna;
                }
            // Bez reda u tekstu, inače bi plan čoveka izbačenu lokomotivu vratio kao da stoji.
            foreach (StavkaPoredjenja s in Lokomotive.Where(q => !q.Ulazi)) Pregled.Red.Remove(s.ID);
            Covek = osnova.Kopija();
            Covek.Izvor = IzvorPlana.Operatika;
            Covek.Fiksni.Clear(); Covek.FiksneVoznje.Clear(); Covek.Izuzeci.Clear(); Covek.VanPlana.Clear();
            Covek.PostaviPeriod(UlazPlana.NajduziPeriodH);
            Uskladi(Covek);
            Covek.PostaviTekst(Pregled);
            List<PrevozPosla> dodati = Dodate.Concat(Najave.Where(q => q.Dodato && q.Ulazi).Select(q => q.ID)).Distinct().Select(id => osnova.Najave.FirstOrDefault(n => n.ID == id)).Where(n => n != null).Select(n => TmpNajave.Jedan(n, osnova.StaniceNajava, Sada, osnova.Parametri)).ToList();

            Program = osnova.Kopija();
            Program.Izvor = IzvorPlana.Najava;
            Program.Fiksni.Clear(); Program.FiksneVoznje.Clear(); Program.Izuzeci.Clear(); Program.VanPlana.Clear();
            Program.PostaviPeriod(PeriodH);
            Program.VanPlana.Clear();
            Uskladi(Program);
            Program.Prevozi = Prevozi().Concat(dodati).ToList();
            RasporediManevre();
        }

        // Samo lokomotive iz spiska, i to iste u oba plana. Isključenje i zauzetost do kraja perioda ne važe za njih ni u jednom, jer ih je operatika u tekstu rasporedila.
        private void Uskladi(UlazPlana u)
        {
            var spisak = new HashSet<int>(Lokomotive.Where(q => q.Ulazi).Select(q => q.ID));
            foreach (LokomotivaPlana l in u.Lokomotive)
            {
                if (!spisak.Contains(l.ID)) { l.UPlanu = false; l.Iskljucena = false; l.Razlog = NijeUTekstu; continue; }
                if (!l.UPlanu) l.Upozorenje = (l.Upozorenje == null ? "" : l.Upozorenje + " ") + "U bazi: " + l.Razlog + "; za poređenje se koristi.";
                l.UPlanu = true;
                l.Iskljucena = l.ZauzetaCeoPeriod = false;
                l.Razlog = null;
                l.Zauzece = l.Zauzece.Where(q => q.Do < Sada.AddHours(UlazPlana.NajduziPeriodH)).ToList();
                if (l.StanicaID.HasValue) continue;
                List<ZadatakTeksta> red;
                l.StanicaID = Pregled.Red.TryGetValue(l.ID, out red) ? red.Select(z => z.OdID).FirstOrDefault(id => id.HasValue) : null;
                if (!l.StanicaID.HasValue) { l.UPlanu = false; l.Razlog = "pozicija nije poznata"; }
            }
        }

        // Kola krenu odande odakle ih po tekstu vozi prva lokomotiva (voz u putu: gde je sada) i idu do poslednje stanice iz teksta. Kad se usput menja
        // sastav (deo kola ostaje), to su dva prevoza, a drugi čeka prvi.
        private List<PrevozPosla> Prevozi()
        {
            var l = new List<PrevozPosla>();
            var uzeti = new HashSet<ZadatakTeksta>();
            var delovi = new Dictionary<int, int>();
            foreach (ZadatakTeksta z in Pregled.Redom.Where(q => q.Vrsta == VrstaZadatka.Prevoz))
            {
                if (!uzeti.Add(z) || !z.OdID.HasValue || !z.DoID.HasValue || z.Vozovi.Count == 0) continue;
                ZadatakTeksta zadnji = z;
                foreach (ZadatakTeksta q in Pregled.Redom.SkipWhile(q => q != z).Skip(1).Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Any(z.Vozovi.Contains)).ToList())
                {
                    if (!IstiSastav(z, q)) { if (q.Deo == null || z.Deo == null || q.Deo == z.Deo) break; uzeti.Add(q); continue; }
                    uzeti.Add(q);
                    zadnji = q;
                }
                VozTeksta prvi = z.Vozovi[0];
                int id = prvi.Najava.ID, deo;
                delovi.TryGetValue(id, out deo);
                delovi[id] = ++deo;
                if (deo > 2) { Odluke.Add(prvi.Naziv + ": sastav se menja više od jednom, pa program vozi samo do st. " + St(z.OdID) + "."); continue; }
                PrevozPosla x = TmpNajave.Jedan(prvi.Najava, osnova.StaniceNajava, Sada, osnova.Parametri);
                List<PrevozPosla> svi = z.Vozovi.Select(v => v.Prevoz).ToList();
                x.OdID = z.OdID; x.DoID = zadnji.DoID; x.Grupa = deo;
                x.BrutoT = z.Deo == null ? z.Masa.T : prvi.Najava.Bruto;
                x.BrojKola = z.Deo == null ? z.BrojKola ?? svi.Sum(q => q.BrojKola ?? 0) : prvi.Najava.BrojKola;
                decimal odnos = z.Vozovi.Count == 1 && prvi.Najava.BrojKola > 0 && x.BrojKola > 0 ? (decimal)x.BrojKola.Value / prvi.Najava.BrojKola.Value : 1;
                x.DuzinaM = svi.All(q => q.DuzinaM.HasValue) ? svi.Sum(q => q.DuzinaM.Value) * odnos : (decimal?)null;
                List<DateTime> spremna = svi.Where(q => q.RaspolozivOd.HasValue).Select(q => q.RaspolozivOd.Value).ToList(), rok = svi.Where(q => q.Rok.HasValue).Select(q => q.Rok.Value).ToList();
                x.RaspolozivOd = spremna.Count == 0 ? (DateTime?)null : spremna.Max();
                x.Rok = rok.Count == 0 ? (DateTime?)null : rok.Min();
                x.Nedostaje.Clear();
                if (!x.BrutoT.HasValue) x.Nedostaje.Add("masa");
                if (!(x.BrojKola > 0)) x.Nedostaje.Add("broj kola");
                x.Provera = null;       // masa je ista kao u planu čoveka, koji ovu proveru nema
                if (deo == 2) { x.CekaGrupu1 = true; x.ETD = x.RaspolozivOd ?? Sada; x.RaspolozivOd = null; }
                sastavi[x.Kljuc] = z.Vozovi.Select(v => { JobNaZadatku j = TmpAlgoritam.NaZadatku(v.Prevoz); j.Izvor = IzvorPlana.Najava; j.Grupa = 1; j.BrutoT = z.Masa != null && z.Masa.Po.ContainsKey(v) ? z.Masa.Po[v] : v.Prevoz.BrutoT; j.BrojKola = z.Vozovi.Count == 1 ? x.BrojKola : v.Prevoz.BrojKola; if (z.Vozovi.Count == 1 && z.Kola.Count > 0) j.Serija = z.Kola[0].Serija ?? j.Serija; return j; }).ToList();
                l.Add(x);
            }
            TmpNajave.Oznake(l);
            return l;
        }

        private static bool IstiSastav(ZadatakTeksta a, ZadatakTeksta b) { return a.Vozovi.Count == b.Vozovi.Count && a.Vozovi.All(b.Vozovi.Contains) && a.BrojKola == b.BrojKola && a.Deo == b.Deo; }

        // ---------- manevre u planu programa ----------

        // Planer sam ne raspoređuje manevre iz teksta. Zato se svaka unapred daje dizel lokomotivi iz spiska koja je u toj stanici i prva može da je završi sa
        // mašinovođom, bez obzira na to ko je radi po tekstu; kad takve nema, ostaje kod iste lokomotive. Voz čeka kraj manevre, isto kao u planu čoveka.
        private void RasporediManevre()
        {
            Manevre.Clear();
            var posada = Program.Osoblje == null ? null : new TmpPosada(Program, mreza, new TmpLjudi(Program, mreza), Program.Lokomotive);
            StanjePosade stanje = null;
            if (posada != null) { posada.SledeciFiksni = i => null; stanje = posada.Pocetno(); }
            var svi = new List<ZadatakPlana>();
            int min = Program.Parametri.ManevraMin;
            foreach (ZadatakTeksta z in Pregled.Redom.Where(q => q.Vrsta == VrstaZadatka.Manevra && q.OdID.HasValue))
            {
                int st = z.OdID.Value, lokTeksta = z.Lokomotive[0].LokomotivaID;
                string opis = (z.PoPotrebi ? "po potrebi " : "") + z.Manevra;
                var m = new ManevraPoredjenja { Tekst = z, Opis = opis.Length > 300 ? opis.Substring(0, 299) + "…" : opis, StanicaID = st, LokTeksta = lokTeksta };
                Manevre.Add(m);
                List<PrevozPosla> vozovi = Program.Prevozi.Where(x => sastavi.ContainsKey(x.Kljuc) && sastavi[x.Kljuc].Any(j => z.Vozovi.Any(v => v.Najava != null && v.Najava.ID == j.JobID))).ToList();
                if (vozovi.Count > 0 && !vozovi.Any(x => Blizu(x.OdID, st) && !x.CekaGrupu1)) { m.Posle = true; continue; }
                List<ZadatakPlana> naj = null;
                StanjePosade najStanje = null;
                foreach (bool uStanici in new[] { true, false })
                {
                    DateTime najKraj = DateTime.MaxValue;
                    foreach (LokomotivaPlana l in Program.Lokomotive.Where(q => q.UPlanu && q.StanicaID.HasValue && (uStanici ? q.Serija != null && !q.Serija.Elektro : q.ID == lokTeksta)).OrderBy(q => q.ID == lokTeksta ? 0 : 1).ThenBy(q => q.Broj))
                    {
                        ZadatakPlana pre = svi.Where(q => q.Uloga(l.ID) != null).OrderBy(q => q.Polazak).LastOrDefault();
                        int gde = pre == null ? l.StanicaID.Value : pre.DoID, i = Program.Lokomotive.IndexOf(l), lok = l.ID;
                        DateTime od = pre == null ? Sada : pre.Dolazak;
                        PutVoza put = gde == st ? null : mreza.Rezi(gde, st, KlasaVoza.Za(l.Serija)) ?? (uStanici ? null : mreza.Rezi(gde, st, new KlasaVoza()));
                        if (gde != st && (put == null || (uStanici && !Blizu(gde, st)))) continue;
                        DateTime prvi = z.Najranije.HasValue && z.Najranije > od ? z.Najranije.Value : od;
                        double ceka = (Kraj - prvi).TotalHours;
                        if (ceka <= 0) continue;
                        var noge = new List<Noga>();
                        if (put != null) noge.Add(new Noga { Loks = new[] { i }, Najranije = od, CekaH = ceka, Napravi = t => new List<ZadatakPlana> { TmpDopuna.Rezi(put, t, lok) } });
                        noge.Add(new Noga { Loks = new[] { i }, Najranije = prvi, CekaH = ceka, Napravi = t => new List<ZadatakPlana> { Manevra(m, lok, t, min) } });
                        DateTime tek = od;
                        foreach (Noga n in noge) { if (n.Najranije > tek) tek = n.Najranije; n.Procena = n.Napravi(tek); tek = n.Procena[0].Dolazak; }
                        TmpPosada.Ishod ishod = posada == null ? null : posada.Pokrij(noge, stanje, new int[0]);
                        if (posada != null && ishod == null) continue;
                        List<ZadatakPlana> novi = ishod == null ? noge.SelectMany(n => n.Procena).ToList() : ishod.Zadaci;
                        ZadatakPlana kraj = novi.Last();
                        if (kraj.Dolazak >= najKraj || kraj.Dolazak > Kraj || l.Zauzece.Any(q => q.Od < kraj.Dolazak && q.Do > novi[0].Polazak)) continue;
                        naj = novi;
                        najKraj = kraj.Dolazak;
                        najStanje = ishod == null ? null : ishod.S;
                    }
                    if (naj != null) break;
                }
                List<PrevozPosla> cekaju = vozovi.Where(q => Blizu(q.OdID, st) && !q.CekaGrupu1).ToList();
                if (naj == null)
                {
                    m.Napomena = "u 24 h nema mašinovođe ni za jednu dizel lokomotivu u toj stanici, ni za lokomotivu iz teksta" + (cekaju.Count == 0 ? "" : ", pa ni voz ne kreće");
                    foreach (PrevozPosla x in cekaju) { x.RaspolozivOd = Kraj; cekaManevru[x.JobID] = m; }
                    continue;
                }
                if (najStanje != null) { stanje = najStanje; foreach (ZadatakPlana q in naj) stanje.Slobodna[Program.Lokomotive.FindIndex(w => w.ID == q.Lokomotive[0].LokomotivaID)] = q.Dolazak; }
                foreach (ZadatakPlana q in naj) { q.Polazak = PunMinut(q.Polazak); q.Dolazak = PunMinut(q.Dolazak); }
                svi.AddRange(naj);
                ZadatakPlana man = naj[naj.Count - 1];
                m.LokPrograma = man.Lokomotive[0].LokomotivaID;
                // Kola su spremna kad se izvlačenje završi, i kad je predviđeno primanje kasnije: tako važi i za plan iz teksta.
                foreach (PrevozPosla x in cekaju) x.RaspolozivOd = man.Dolazak;
            }
            foreach (ZadatakPlana z in svi) foreach (LokNaZadatku l in z.Lokomotive) l.Vozac = null;
            Program.Fiksni = svi.Where(z => z.Vrsta == VrstaZadatka.Manevra).OrderBy(z => z.Polazak).ToList();
        }

        private static DateTime PunMinut(DateTime t) { long m = TimeSpan.TicksPerMinute; return new DateTime((t.Ticks + m - 1) / m * m, t.Kind); }

        private readonly Dictionary<int, ManevraPoredjenja> cekaManevru = new Dictionary<int, ManevraPoredjenja>();
        // Voz koji program ne vozi samo zato što manevra pre njega nema mašinovođu.
        internal ManevraPoredjenja CekaManevru(int jobID) { ManevraPoredjenja m; return cekaManevru.TryGetValue(jobID, out m) ? m : null; }

        private static ZadatakPlana Manevra(ManevraPoredjenja m, int lok, DateTime od, int min)
        {
            return new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Manevra, OdID = m.StanicaID, DoID = m.StanicaID, Polazak = od, Dolazak = od.AddMinutes(min), Zakljucan = true, ManevraOpis = m.Opis,
                Trajanje = new TrajanjeVoznje { Minuta = min, Nivo = 5, Opis = "parametar MANEVRA_MIN" }, Lokomotive = { new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna } }
            };
        }

        // ---------- računi ----------

        internal PlanTmp RacunajCoveka(double sekundi, Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            Covek.Parametri.Vrednosti["RACUN_MAX_S"] = (decimal)sekundi;
            return new TmpPlaner(Covek).IzTeksta(Pregled, Ispravke, napredak, prekini);
        }

        internal PlanTmp RacunajProgram(double sekundi, Action<int, string> napredak = null, Func<bool> prekini = null) { return Izracunaj(Program, sekundi, napredak, prekini); }

        private PlanTmp Izracunaj(UlazPlana x, double sekundi, Action<int, string> napredak, Func<bool> prekini)
        {
            x.Parametri.Vrednosti["RACUN_MAX_S"] = (decimal)sekundi;
            var planer = new TmpPlaner(x);
            PlanTmp p = planer.Napravi(napredak, prekini);
            Zavrsi(p, planer);
            return p;
        }

        // Provera razloga: isti račun programa, samo što jednu najavu voze lokomotive iz plana čoveka. Ostalo program bira sam.
        // Null = odluka ne može da se zameni (čovek je ne vozi).
        internal PlanTmp RacunajSaOdlukom(RedNajave r, double sekundi, Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            if (!r.Covek.Vozi) return null;
            UlazPlana x = Program.Kopija();
            foreach (ZadatakPlana z in r.Covek.Zadaci)
            {
                PrevozPosla p = x.Prevozi.Where(q => sastavi.ContainsKey(q.Kljuc) && sastavi[q.Kljuc].Any(j => j.JobID == r.Cilj.JobID)).OrderBy(q => q.Grupa).LastOrDefault(q => q.Grupa == 1 || z.Poslovi.Any(j => j.JobID == r.Cilj.JobID && j.BrojKola == q.BrojKola));
                if (p == null) return null;
                ZadatakPlana k = z.Kopija();
                k.Zakljucan = true;
                k.Predlog = k.Nastavak = false;
                k.TekstRB = null;
                k.Poslovi = new List<JobNaZadatku> { TmpAlgoritam.NaZadatku(p) };
                foreach (LokNaZadatku l in k.Lokomotive) l.Vozac = null;
                x.Fiksni.Add(k);
            }
            x.Fiksni = x.Fiksni.OrderBy(z => z.Polazak).ToList();
            var bilo = Manevre.Select(m => new { M = m, m.LokPrograma, m.Napomena }).ToList();
            try { return Izracunaj(x, sekundi, napredak, prekini); }
            finally { foreach (var m in bilo) { m.M.LokPrograma = m.LokPrograma; m.M.Napomena = m.Napomena; } }
        }

        // Samo za uvid: sve najave i sve lokomotive, bez spiska iz teksta. Isključene lokomotive se koriste kao i u poređenju.
        internal PlanTmp RacunajBezOgranicenja(double sekundi, Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            UlazPlana x = osnova.Kopija();
            x.Izvor = IzvorPlana.Najava;
            x.Fiksni.Clear(); x.FiksneVoznje.Clear();
            foreach (LokomotivaPlana l in x.Lokomotive.Where(q => q.Iskljucena)) { l.UPlanu = true; l.Iskljucena = false; l.Razlog = null; }
            x.PostaviPeriod(PeriodH);
            x.Parametri.Vrednosti["RACUN_MAX_S"] = (decimal)sekundi;
            return new TmpPlaner(x).Napravi(napredak, prekini);
        }

        // Vozovi od više najava dobijaju sve svoje brojeve, manevre svoje najave, a manevre posle dolaska se dodaju dizel lokomotivi koja je tada tu.
        private void Zavrsi(PlanTmp p, TmpPlaner planer)
        {
            bool dodato = false;
            foreach (ManevraPoredjenja m in Manevre.Where(q => q.Posle))
            {
                ZadatakPlana voz = p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && Blizu(z.DoID, m.StanicaID) && z.Poslovi.Any(j => m.Tekst.Vozovi.Any(v => v.Najava != null && v.Najava.ID == j.JobID))).OrderBy(z => z.Dolazak).LastOrDefault();
                ZadatakPlana nova = voz == null ? null : Praznina(p, m, voz.Dolazak);
                if (nova == null) { m.Napomena = "nije u planu programa: " + (voz == null ? "voz ne stiže" : "posle dolaska voza u toj stanici nema slobodne dizel lokomotive"); continue; }
                m.LokPrograma = nova.Lokomotive[0].LokomotivaID;
                m.Napomena = null;
                nova.Zakljucan = false;
                p.Zadaci.Add(nova);
                dodato = true;
            }
            if (dodato) { p.Numerisi(); planer.Preracunaj(p); }
            foreach (ZadatakPlana z in p.Zadaci)
            {
                if (z.Vrsta == VrstaZadatka.Prevoz)
                {
                    List<JobNaZadatku> l;
                    JobNaZadatku j = z.Poslovi.FirstOrDefault();
                    if (j == null || !sastavi.TryGetValue(j.Kljuc, out l)) continue;
                    z.Poslovi = l.Select(q => new JobNaZadatku { Izvor = q.Izvor, Oznaka = q.Oznaka, JobID = q.JobID, Grupa = q.Grupa, Deo = j.Deo, Delova = j.Delova, BrojKola = j.Delova > 1 && l.Count == 1 ? j.BrojKola : q.BrojKola, Serija = q.Serija, Tovareno = q.Tovareno, BrutoT = j.Delova > 1 && l.Count == 1 ? j.BrutoT : q.BrutoT, Otisak = q.Otisak }).ToList();
                }
                else if (z.Vrsta == VrstaZadatka.Manevra)
                {
                    ManevraPoredjenja m = Manevre.FirstOrDefault(q => q.Opis == z.ManevraOpis && q.StanicaID == z.OdID);
                    if (m == null) continue;
                    z.Zakljucan = false;
                    if (z.Poslovi.Count == 0) z.Poslovi = m.Tekst.Vozovi.Where(v => v.Najava != null).Select(v => { JobNaZadatku j = TmpAlgoritam.NaZadatku(v.Prevoz); j.Izvor = IzvorPlana.Najava; return j; }).ToList();
                }
            }
        }

        private ZadatakPlana Praznina(PlanTmp p, ManevraPoredjenja m, DateTime od)
        {
            int min = Program.Parametri.ManevraMin;
            ZadatakPlana naj = null;
            foreach (LokomotivaPlana l in p.Lokomotive.Where(q => q.UPlanu && q.StanicaID.HasValue && q.Serija != null && !q.Serija.Elektro))
            {
                int gde = l.StanicaID.Value;
                DateTime slobodna = p.Od;
                foreach (ZadatakPlana z in p.ZaLok(l.ID).Where(q => !q.Stajanje).Concat(new ZadatakPlana[] { null }))
                {
                    DateTime t = slobodna > od ? slobodna : od, doV = z == null ? p.Do : z.Polazak;
                    if (gde == m.StanicaID && t.AddMinutes(min) <= doV && (naj == null || t < naj.Polazak)) naj = Manevra(m, l.ID, t, min);
                    if (z != null) { gde = z.DoID; slobodna = z.SlobodnaOd(l.ID); }
                }
            }
            return naj;
        }

        // Najave koje su u oba plana, sa ciljem: stanicom do koje ih dovodi čovek.
        internal List<CiljNajave> Ciljevi()
        {
            var l = new List<CiljNajave>();
            foreach (VozTeksta v in Pregled.Vozovi.Where(q => q.Najava != null))
            {
                List<ZadatakTeksta> z = Voznje(v).ToList();
                if (z.Count == 0) continue;
                ZadatakTeksta zad = z[z.Count - 1];
                PrevozPosla x = TmpNajave.Jedan(v.Najava, osnova.StaniceNajava, Sada, osnova.Parametri);
                l.Add(new CiljNajave
                {
                    JobID = v.Najava.ID, Naziv = v.Naziv, OdID = z[0].OdID.Value, CiljID = zad.DoID.Value, UputnaID = x.DoID, DrugiCilj = !Blizu(x.DoID, zad.DoID), Rok = x.Rok,
                    KolaOd = v.Prevoz.RaspolozivOd, T = zad.Masa != null && zad.Masa.Po.ContainsKey(v) ? zad.Masa.Po[v] : v.Prevoz.BrutoT, Kola = zad.Vozovi.Count == 1 ? zad.BrojKola ?? v.Prevoz.BrojKola : v.Prevoz.BrojKola
                });
            }
            foreach (PrevozPosla x in Program.Prevozi.Where(q => l.All(w => w.JobID != q.JobID)))
                l.Add(new CiljNajave { JobID = x.JobID, Naziv = "ID " + x.Broj, OdID = x.OdID ?? 0, CiljID = x.DoID ?? 0, UputnaID = x.DoID, Rok = x.Rok, KolaOd = x.RaspolozivOd, T = x.BrutoT, Kola = x.BrojKola });
            return l;
        }
    }

    internal sealed class CiljNajave
    {
        internal int JobID, OdID, CiljID;
        internal int? UputnaID, Kola;
        internal string Naziv;
        internal bool DrugiCilj;            // čovek je ne dovodi do uputne stanice iz najave
        internal DateTime? Rok, KolaOd;
        internal decimal? T;
    }
}
