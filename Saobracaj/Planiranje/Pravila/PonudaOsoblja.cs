using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    internal sealed class OsobaPlan
    {
        internal int DeSifra;
        internal string Naziv;
        internal string Telefon;
        internal string Email;
        internal bool Masinovodja;
        internal bool Pregledac;
        internal bool Manevrista;
        internal bool Vozovodja;
        internal bool MasinovodjaManevra;
        // Dorada 2: Aktivan (OP_OsobljePlan) je jedini uslov „u planiranju“; UPlaniranju se više ne čita.
        internal bool Aktivan;
        internal int? MaticnaID;
        // Teren: dok je radnik na terenu, polazi iz stanice na terenu; matična stanica se ne menja.
        internal bool Teren;
        internal int? TerenID;
        internal int? PolaznaID { get { return Teren && TerenID.HasValue ? TerenID : MaticnaID; } }
        // Pravilo 8.14: premeštaj i teren po periodu (OP_OsobljeStanica, OP_053); prazno bez perioda ili na bazi bez OP_053.
        internal List<PeriodStanice> Periodi = new List<PeriodStanice>();

        // Period koji pokriva dan (kasniji početak ima prednost, kao OP_fMaticnaNaDan).
        internal PeriodStanice PeriodNa(DateTime dan)
        {
            return Periodi.Where(p => p.Pokriva(dan)).OrderByDescending(p => p.Od).ThenByDescending(p => p.ID).FirstOrDefault();
        }

        // Matična stanica na dan: period (premeštaj ili teren), inače stalna matična.
        internal int? MaticnaNa(DateTime dan)
        {
            PeriodStanice p = PeriodNa(dan);
            return p != null ? p.StanicaID : MaticnaID;
        }

        // Polazna stanica na dan (blizina, prevoz, „Samo domicilna“): matična na dan; stari Teren važi samo dok radnik
        // nema nijedan TEREN period (pre prenosa iz OP_053).
        internal int? PolaznaNa(DateTime dan)
        {
            PeriodStanice p = PeriodNa(dan);
            if (p != null) return p.StanicaID;
            return StariTeren ? TerenID : MaticnaID;
        }

        internal bool StariTeren { get { return Teren && TerenID.HasValue && !Periodi.Any(x => x.Vrsta == "TEREN"); } }
        internal string Turnus;
        internal bool Auto;
        internal bool SamoDomicilna;
        // OP_075 (odluka 11.12.2026): raspored po smenama ga raspoređuje samo kao pregledača kola.
        internal bool SamoPregled;
        // Za oznaku na gantogramu osoblja (MŠ-A-Z-I-Š); ponuda ih ne proverava.
        internal bool Pomocnik;
        internal bool Lekarski;
        internal bool PeriodicniIspit;
        internal bool Skolovanje;
        // Datum isteka najnovijeg lekarskog pregleda (dbo.ZdravPreg), kad je poznat; gantogram osoblja proverava po datumu smene.
        internal DateTime? LekarskiDo;

        // Važeći lekarski na dan: čekiran Lekarski, a ako je rok poznat, dan nije posle isteka (važi i na dan isteka).
        internal bool VaziLekarski(DateTime dan)
        {
            return Lekarski && (!LekarskiDo.HasValue || dan.Date <= LekarskiDo.Value.Date);
        }
    }

    // Jedan period iz planiranje.OP_OsobljeStanica: premeštaj (PREMESTAJ) ili teren (TEREN) od–do.
    internal sealed class PeriodStanice
    {
        internal int ID;
        internal int DeSifra;
        internal int StanicaID;
        internal DateTime Od;
        // Prazno = do daljeg.
        internal DateTime? Do;
        internal string Vrsta;
        internal string Napomena;

        internal bool Pokriva(DateTime dan) { return Od <= dan.Date && (!Do.HasValue || Do.Value >= dan.Date); }
    }

    internal sealed class KvalifikacijaOsobe
    {
        internal int DeSifra;
        internal string Vrsta;
        internal int? LokomotivaID;
        internal int? SerijaID;
        internal int? PrugaID;
        // Deo pruge koji radnik zna (ID stanica); prazno = cela pruga (stari redovi pre OP_042).
        internal int? OdStanicaID;
        internal int? DoStanicaID;
        internal DateTime? VaziDo;
    }

    // Deonica puta posla na jednoj pruzi (od stanice do stanice).
    internal sealed class DeonicaTermina
    {
        internal int PrugaID;
        internal int OdID;
        internal int DoID;
    }

    internal sealed class SmenaOsobe
    {
        internal int DeSifra;
        internal DateTime Datum;
        internal string Vrsta;
        internal DateTime? Od;
        internal DateTime? Do;
        internal int? LokacijaPosleID;
        // TURNUS ili RUCNO; ručna izmena sa gantograma ima razlog, a zamena i radnika umesto koga radi (OP_053).
        internal string Izvor;
        internal string Razlog;
        internal int? UmestoDeSifra;
    }

    internal sealed class OdsustvoOsobe
    {
        internal int DeSifra;
        internal string Vrsta;
        internal DateTime Od;
        internal DateTime Do;
    }

    internal sealed class ZadatakOsobe
    {
        internal int ID;
        internal int PosaoID;
        internal int DeSifra;
        internal string Uloga;
        internal string Status;
        internal int? StanicaID;
        internal DateTime Od;
        internal DateTime Do;
        internal int? PredajaStanicaID;
        internal string BrojNajave;
        internal string Osoba;
        internal string Telefon;
        internal string Email;
        internal byte[] RowVer;
        internal int? TaskID;
        internal int? TaskOsobljeID;
        internal bool Aktivan { get { return Status == "POSLAT" || Status == "PRIHVACEN"; } }
        // Isti „posao“ za ponudu: task, a za zadatak bez taska posao najave (task ima negativan ključ).
        internal int Kljuc { get { return TaskID.HasValue ? -TaskID.Value : PosaoID; } }
    }

    internal sealed class OsobljeKontekst
    {
        internal PlanKontekst Plan;
        internal List<OsobaPlan> Osobe = new List<OsobaPlan>();
        internal List<KvalifikacijaOsobe> Kvalifikacije = new List<KvalifikacijaOsobe>();
        internal List<SmenaOsobe> Smene = new List<SmenaOsobe>();
        internal List<OdsustvoOsobe> Odsustva = new List<OdsustvoOsobe>();
        internal List<ZadatakOsobe> Zadaci = new List<ZadatakOsobe>();
        // Oznake pruga za ocene („Bez pruge M1 …“).
        internal Dictionary<int, string> NaziviPruga = new Dictionary<int, string>();
    }

    internal sealed class TerminPosla
    {
        internal int PosaoID;
        internal string BrojNajave;
        internal DateTime Prijem;
        internal DateTime Polazak;
        internal DateTime Dolazak;
        internal DateTime Predaja;
        internal int? PrijemID;
        internal int? PredajaID;
        internal List<int> Lokomotive = new List<int>();
        // Dorada 2: deonice puta (pruga, od, do) umesto samo liste pruga – radnik mora znati deo pruge kojim posao ide.
        internal List<DeonicaTermina> Deonice = new List<DeonicaTermina>();

        internal void DodajDeonicu(int? pruga, int od, int doId)
        {
            if (!pruga.HasValue || od == doId) return;
            if (Deonice.Any(d => d.PrugaID == pruga.Value && d.OdID == od && d.DoID == doId)) return;
            Deonice.Add(new DeonicaTermina { PrugaID = pruga.Value, OdID = od, DoID = doId });
        }
        // Termin taska: zadaci se vezuju za task, pa drugi task iste najave ne smeta.
        internal int? TaskID;
        internal int Kljuc { get { return TaskID.HasValue ? -TaskID.Value : PosaoID; } }
    }

    internal sealed class KandidatOsoba
    {
        internal OsobaPlan Osoba;
        internal string Uloga;
        internal string Lokacija;
        // Poznaje seriju svake lokomotive posla (OP_029).
        internal bool? ImaSeriju;
        internal bool? ImaPrugu;
        internal string Zauzetost;
        internal string Ocena;
        internal bool Prolazi;
        internal int MinutaDoLokacije;
        // Put do stanice: osoba je slobodna i ide na teren.
        internal bool NaPutu;
        internal int? LokacijaID;
        // Osoba sa AUTO koja ide na isti teren, sa iste lokacije.
        internal KandidatOsoba Partner;
        // Vozač za osobu bez AUTO koja nije na lokaciji.
        internal KandidatOsoba Prevoz;
        // Početak zadatka kad je raniji od uobičajenog: vožnja para ili zadatak vozača.
        internal DateTime? TerminOd;
        internal DateTime? TerminDo;
        internal int? StanicaID;
        internal string Napomena;
        // Ostalo radno mesto taska za koje je osoba ponuđena (OP_TaskOsoblje.ID).
        internal int? MestoID;
        // Pravilo 8.18: pregledač ili vozovođa već ima posao u toj stanici i smeni – bira se pre ostalih.
        internal bool IstaSmena;
    }

    // Pravilo 8.9.
    internal static class PonudaOsoblja
    {
        internal const string UlogaMasinovodja = "MASINOVODJA";
        internal const string UlogaPrijem = "PREGLEDAC_PRIJEM";
        internal const string UlogaPredaja = "PREGLEDAC_PREDAJA";
        internal const string UlogaPrevozMasinovodje = "PREVOZ_MASINOVODJA";
        internal const string UlogaPrevozPrijem = "PREVOZ_PRIJEM";
        internal const string UlogaPrevozPredaja = "PREVOZ_PREDAJA";
        // Ostala radna mesta taska (OP_027).
        internal const string UlogaManevrista = "MANEVRISTA";
        internal const string UlogaVozovodja = "VOZOVODJA";
        internal const string UlogaMasinovodjaManevra = "MASINOVODJA_MANEVRA";
        internal const string UlogaOstalo = "OSTALO";
        // OP_054: nudi se osobama sa oznakom Pomoćnik mašinovođe.
        internal const string UlogaPomocnik = "POMOCNIK_MASINOVODJE";

        // Samo mašinovođa i pregledači imaju par i vozača iz osoblja (dorada 12).
        internal static bool ImaPrevoz(string uloga)
        {
            return uloga == UlogaMasinovodja || uloga == UlogaPrijem || uloga == UlogaPredaja;
        }

        internal static bool OstaloMesto(string uloga)
        {
            return uloga == UlogaManevrista || uloga == UlogaVozovodja || uloga == UlogaMasinovodjaManevra || uloga == UlogaOstalo || uloga == UlogaPomocnik;
        }

        // Mesto iz liste „Ostala radna mesta“: ostale uloge i mašinovođa dodatne lokomotive (OP_054, pravilo 8.15).
        internal static bool OstaloMesto(TaskOsoba m)
        {
            return OstaloMesto(m.Uloga) || m.LokomotivaID.HasValue;
        }

        // Mašinovođa dodatne lokomotive (potisak): ponuda kao za ostalo mesto (stanica i vreme mesta, ko nije u stanici dolazi sam
        // sa AUTO), uz poznavanje serije te lokomotive i pruga taska, kao kod mašinovođe vučne.
        internal static List<KandidatOsoba> ZaMasinovodjuLokomotive(OsobljeKontekst k, TerminPosla t, TaskOsoba m)
        {
            int lokomotiva = m.LokomotivaID.Value;
            int? serija = SerijaLokomotive(k, lokomotiva);
            List<KandidatOsoba> lista = ZaMesto(k, t, UlogaMasinovodja, m.StanicaID, m.Od, m.Do, m.ID);
            foreach (KandidatOsoba c in lista)
            {
                List<string> bezPruge = BezPruge(k, c.Osoba.DeSifra, t, m.Od);
                c.ImaSeriju = serija.HasValue && Kvalifikovan(k, c.Osoba.DeSifra, "SERIJA", serija.Value, m.Od);
                c.ImaPrugu = bezPruge.Count == 0;
                if (!c.Prolazi) continue;
                string greska = !serija.HasValue ? "Lokomotiva bez serije: " + BrojLokomotive(k, lokomotiva)
                    : c.ImaSeriju != true ? "Bez serije " + OznakaSerije(k, serija.Value)
                    : bezPruge.Count > 0 ? "Bez pruge " + string.Join(", ", bezPruge) : null;
                if (greska == null) continue;
                c.Prolazi = false;
                c.Ocena = greska;
            }
            return lista.OrderBy(x => x.Prolazi ? 0 : 1).ThenBy(x => x.MinutaDoLokacije).ThenBy(x => x.Osoba.Naziv).ToList();
        }

        private static bool ImaUlogu(OsobaPlan o, string uloga)
        {
            switch (uloga)
            {
                case UlogaManevrista: return o.Manevrista;
                case UlogaVozovodja: return o.Vozovodja;
                case UlogaMasinovodjaManevra: return o.MasinovodjaManevra;
                case UlogaPomocnik: return o.Pomocnik;
                case UlogaMasinovodja: return o.Masinovodja;
                default: return true;
            }
        }

        // Ostalo radno mesto taska: osoba sa tom ulogom (za „Ostali“ svako iz planiranja), sa smenom od–do,
        // bez odsustva i drugog zadatka. Ko nije u stanici dolazi sam sa AUTO; vozač iz osoblja se za ova mesta ne traži.
        internal static List<KandidatOsoba> ZaMesto(OsobljeKontekst k, TerminPosla t, string uloga, int stanica, DateTime od, DateTime doVreme, int? mestoId = null)
        {
            decimal brzina = k.Plan.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", od, null, null, null, 50);
            Dictionary<int, decimal> dist = k.Plan.Graf.Rastojanja(stanica);
            var lista = new List<KandidatOsoba>();
            foreach (OsobaPlan o in k.Osobe.Where(x => x.Aktivan && ImaUlogu(x, uloga)))
            {
                string izvor;
                int? lok = Lokacija(k, o, od, out izvor);
                var c = new KandidatOsoba { Osoba = o, Uloga = uloga, Lokacija = k.Plan.Naziv(lok) + " (" + izvor + ")", Zauzetost = "Slobodan", LokacijaID = lok };
                decimal km;
                int minuta = lok.HasValue && lok != stanica && dist.TryGetValue(lok.Value, out km) ? MinutaZaKm(km, brzina) : 0;
                DateTime slobodanOd = od.AddMinutes(-minuta);
                string odsustvo = Odsustvo(k, o.DeSifra, slobodanOd, doVreme);
                // Drugo radno mesto istog taska u isto vreme je takođe zauzetost.
                ZadatakOsobe drugi = Preklapanje(k, o.DeSifra, t.Kljuc, slobodanOd, doVreme, 0, uloga, stanica)
                    ?? k.Zadaci.FirstOrDefault(z => z.DeSifra == o.DeSifra && z.Kljuc == t.Kljuc && Zauzima(z, uloga) && z.Od < doVreme && z.Do > slobodanOd && (!mestoId.HasValue || z.TaskOsobljeID != mestoId)
                        && !DeliSmenu(k, z, uloga, stanica, slobodanOd, doVreme));
                bool odbio = k.Zadaci.Any(z => z.DeSifra == o.DeSifra && z.Kljuc == t.Kljuc && z.Uloga == uloga && z.Status == "ODBIJEN");
                c.MinutaDoLokacije = minuta;
                c.IstaSmena = IstaSmena(k, o.DeSifra, uloga, stanica, od, doVreme, t.Kljuc);
                if (odbio) c.Ocena = "Odbio zadatak";
                else if (odsustvo != null) { c.Ocena = "Nedostupan"; c.Zauzetost = odsustvo; }
                else if (drugi != null) { c.Ocena = "Zauzet"; c.Zauzetost = Termin(drugi); }
                else if (!k.Smene.Any(s => s.DeSifra == o.DeSifra && Pokriva(s, slobodanOd, doVreme))) { c.Ocena = "Nedostupan"; c.Zauzetost = "Nema smenu u terminu"; }
                else if (!lok.HasValue) c.Ocena = "Lokacija nije poznata";
                else if (lok == stanica || (c.IstaSmena && IstaIliSusedna(k.Plan, lok, stanica))) { c.Ocena = c.IstaSmena ? "Preporučen · ista smena, " + (lok == stanica ? "ista" : "susedna") + " stanica" : "Preporučen"; c.Prolazi = true; }
                else if (o.Auto) { c.Ocena = Dolazi(minuta); c.Prolazi = true; c.TerminOd = slobodanOd; c.NaPutu = true; }
                else c.Ocena = Dolazi(minuta) + ", nema AUTO";
                lista.Add(c);
            }
            return lista.OrderBy(x => x.Prolazi ? 0 : 1).ThenBy(x => x.IstaSmena && x.Prolazi ? 0 : 1).ThenBy(x => x.MinutaDoLokacije).ThenBy(x => x.Osoba.Naziv).ToList();
        }

        // Svaka uloga ima svoju ulogu prevoza, jer na jednom poslu može da se vozi više osoba.
        internal static string UlogaPrevoza(string uloga)
        {
            return uloga == UlogaMasinovodja ? UlogaPrevozMasinovodje : uloga == UlogaPrijem ? UlogaPrevozPrijem : UlogaPrevozPredaja;
        }

        internal static bool JePrevoz(string uloga)
        {
            return uloga == UlogaPrevozMasinovodje || uloga == UlogaPrevozPrijem || uloga == UlogaPrevozPredaja;
        }

        internal static string UlogaPutnika(string prevoz)
        {
            return prevoz == UlogaPrevozMasinovodje ? UlogaMasinovodja : prevoz == UlogaPrevozPrijem ? UlogaPrijem : UlogaPredaja;
        }

        private static int MinutaZaKm(decimal km, decimal brzina)
        {
            return brzina > 0 ? (int)Math.Ceiling(km / brzina * 60) : 0;
        }

        // Za raspored po smenama (SmeneOsoblja): osoba ima smenu u terminu i nema odsustvo; razlog kad nije raspoloživa.
        internal static string Neraspoloziv(OsobljeKontekst k, int osoba, DateTime od, DateTime doVreme)
        {
            string odsustvo = Odsustvo(k, osoba, od, doVreme);
            if (odsustvo != null) return odsustvo;
            return k.Smene.Any(s => s.DeSifra == osoba && Pokriva(s, od, doVreme)) ? null : "Nema smenu u terminu";
        }

        // Za raspored po smenama: aktivan zadatak druge najave u terminu (osim pregleda i vozovođe u istoj ili susednoj stanici, pravilo 8.18).
        internal static string ZauzetDrugim(OsobljeKontekst k, int osoba, ICollection<int> taskovi, string uloga, int stanica, DateTime od, DateTime doVreme)
        {
            ZadatakOsobe z = k.Zadaci.FirstOrDefault(x => x.DeSifra == osoba && x.Aktivan && !(x.TaskID.HasValue && taskovi.Contains(x.TaskID.Value))
                && x.Od < doVreme && x.Do > od && !DeliSmenu(k, x, uloga, stanica, od, doVreme));
            return z == null ? null : Termin(z);
        }

        // Za raspored po smenama: mašinovođa zna seriju svake lokomotive i deonice svih vozova smene. Null kad zna sve, inače razlog.
        internal static string NeznaVoz(OsobljeKontekst k, int osoba, IEnumerable<int> lokomotive, TerminPosla t, DateTime datum)
        {
            foreach (int l in lokomotive.Distinct())
            {
                int? serija = SerijaLokomotive(k, l);
                if (!serija.HasValue) return "Lokomotiva bez serije: " + BrojLokomotive(k, l);
                if (!Kvalifikovan(k, osoba, "SERIJA", serija.Value, datum)) return "Bez serije " + OznakaSerije(k, serija.Value);
            }
            List<string> bezPruge = BezPruge(k, osoba, t, datum);
            return bezPruge.Count > 0 ? "Bez pruge " + string.Join(", ", bezPruge) : null;
        }

        private static bool Slobodan(OsobljeKontekst k, int osoba, int posao, DateTime od, DateTime doVreme)
        {
            return Odsustvo(k, osoba, od, doVreme) == null && Preklapanje(k, osoba, posao, od, doVreme, 0) == null
                && k.Smene.Any(s => s.DeSifra == osoba && Pokriva(s, od, doVreme));
        }

        // Najbliži slobodan iz osoblja sa AUTO (mašinovođa, pregledač, vozovođa, manevrista): dolazi do putnika, pa ga vozi do cilja. Rastojanje je po mreži.
        private static KandidatOsoba NadjiPrevoz(OsobljeKontekst k, OsobaPlan putnik, int lokacijaPutnika, int cilj, DateTime dolazak, int posao, string uloga, decimal brzina, OsobaPlan drugiPutnik = null)
        {
            decimal doCilja;
            if (!k.Plan.Graf.Rastojanja(cilj).TryGetValue(lokacijaPutnika, out doCilja)) return null;
            Dictionary<int, decimal> doPutnika = k.Plan.Graf.Rastojanja(lokacijaPutnika);
            string ulogaPrevoza = UlogaPrevoza(uloga);
            KandidatOsoba najbolji = null;
            foreach (OsobaPlan v in k.Osobe.Where(x => x.Auto && (x.Masinovodja || x.Pregledac || x.Vozovodja || x.Manevrista) && x.Aktivan && x.DeSifra != putnik.DeSifra && (drugiPutnik == null || x.DeSifra != drugiPutnik.DeSifra)))
            {
                string izvor;
                int? lokacija = Lokacija(k, v, dolazak, out izvor);
                decimal km;
                if (!lokacija.HasValue || !doPutnika.TryGetValue(lokacija.Value, out km)) continue;
                int minuta = Math.Max(1, MinutaZaKm(km + doCilja, brzina));
                DateTime od = dolazak.AddMinutes(-minuta);
                if (najbolji != null && minuta >= najbolji.MinutaDoLokacije) continue;
                if (k.Zadaci.Any(z => z.DeSifra == v.DeSifra && z.Kljuc == posao && z.Uloga == ulogaPrevoza && z.Status == "ODBIJEN")) continue;
                if (!Slobodan(k, v.DeSifra, posao, od, dolazak)) continue;
                najbolji = new KandidatOsoba
                {
                    Osoba = v,
                    Uloga = ulogaPrevoza,
                    Prolazi = true,
                    MinutaDoLokacije = minuta,
                    TerminOd = od,
                    TerminDo = dolazak,
                    StanicaID = cilj,
                    Napomena = "Prevoz: " + putnik.Naziv + (drugiPutnik != null ? " i " + drugiPutnik.Naziv : "") + " od " + k.Plan.Naziv(lokacijaPutnika) + " do " + k.Plan.Naziv(cilj) + ", dolazak " + dolazak.ToString("dd.MM. HH:mm") + "."
                };
            }
            return najbolji;
        }

        // Ko nije na lokaciji: sa AUTO ide sam, a bez AUTO mu treba vozač.
        private static void OceniPut(OsobljeKontekst k, KandidatOsoba c, int? lokacija, int? cilj, DateTime dolazak, int posao, decimal brzina, int minuta)
        {
            c.MinutaDoLokacije = minuta;
            c.NaPutu = true;
            c.LokacijaID = lokacija;
            string dolaziZa = "Nije na lokaciji" + (minuta > 0 ? " (+ " + (minuta / 60) + " h " + (minuta % 60) + " min)" : "");
            if (c.Osoba.Auto)
            {
                c.Prolazi = true;
                c.Ocena = dolaziZa;
                return;
            }
            c.Prevoz = lokacija.HasValue && cilj.HasValue ? NadjiPrevoz(k, c.Osoba, lokacija.Value, cilj.Value, dolazak, posao, c.Uloga, brzina) : null;
            c.Prolazi = c.Prevoz != null;
            c.Ocena = c.Prevoz != null ? dolaziZa + ", prevoz: " + c.Prevoz.Osoba.Naziv : "Nema AUTO, nema ko da ga preveze";
        }

        private static string Dolazi(int minuta)
        {
            return "Nije na lokaciji" + (minuta > 0 ? " (+ " + (minuta / 60) + " h " + (minuta % 60) + " min)" : "");
        }

        // Mašinovođa i pregledač za prijem idu u istu stanicu: oboje moraju stići do prijema.
        private static bool MoguZajedno(OsobljeKontekst k, TerminPosla t, KandidatOsoba a, KandidatOsoba b)
        {
            if (!a.NaPutu || !b.NaPutu || !a.LokacijaID.HasValue || a.LokacijaID != b.LokacijaID || a.Osoba.DeSifra == b.Osoba.DeSifra) return false;
            DateTime od = t.Prijem.AddMinutes(-Math.Max(a.MinutaDoLokacije, b.MinutaDoLokacije));
            return Slobodan(k, a.Osoba.DeSifra, t.Kljuc, od, t.Prijem) && Slobodan(k, b.Osoba.DeSifra, t.Kljuc, od, t.Prijem);
        }

        // Ko nema AUTO prvo traži par sa AUTO; vozač iz osoblja ostaje rezerva. Par ide ispred onih kojima treba vozač.
        internal static void Upari(OsobljeKontekst k, TerminPosla t, List<KandidatOsoba> masinovodje, List<KandidatOsoba> zaPrijem)
        {
            UpariListu(k, t, masinovodje, zaPrijem);
            UpariListu(k, t, zaPrijem, masinovodje);
            foreach (List<KandidatOsoba> l in new[] { masinovodje, zaPrijem })
            {
                List<KandidatOsoba> poredak = l.OrderBy(x => x.Prolazi ? 0 : 1).ThenBy(x => x.Prevoz != null && x.Partner == null ? 1 : 0).ThenBy(x => x.MinutaDoLokacije).ThenBy(x => x.Osoba.Naziv).ToList();
                l.Clear();
                l.AddRange(poredak);
            }
        }

        private static void UpariListu(OsobljeKontekst k, TerminPosla t, List<KandidatOsoba> lista, List<KandidatOsoba> drugi)
        {
            foreach (KandidatOsoba c in lista.Where(x => x.NaPutu && !x.Osoba.Auto))
            {
                c.Partner = drugi.Where(x => x.Osoba.Auto && MoguZajedno(k, t, c, x)).OrderBy(x => x.Osoba.Naziv).FirstOrDefault();
                if (c.Partner == null) continue;
                c.Prolazi = true;
                c.Ocena = Dolazi(c.MinutaDoLokacije) + ", ide sa: " + c.Partner.Osoba.Naziv;
            }
        }

        // Vozači za izabrani par. Ako jedno od dvoje ima AUTO, vozač ne treba; ako nema niko, isti vozač vozi oboje.
        internal static List<KandidatOsoba> Prevozi(OsobljeKontekst k, TerminPosla t, KandidatOsoba m, KandidatOsoba p, List<string> greske)
        {
            var vozaci = new List<KandidatOsoba>();
            foreach (KandidatOsoba c in new[] { m, p }.Where(x => x != null)) { c.TerminOd = null; c.Napomena = null; }
            if (m != null && p != null && MoguZajedno(k, t, m, p))
            {
                DateTime od = t.Prijem.AddMinutes(-Math.Max(m.MinutaDoLokacije, p.MinutaDoLokacije));
                if (m.Osoba.Auto || p.Osoba.Auto)
                {
                    KandidatOsoba vozi = m.Osoba.Auto ? m : p, sedi = m.Osoba.Auto ? p : m;
                    vozi.Napomena = "Vozi: " + sedi.Osoba.Naziv + ".";
                    sedi.Napomena = "Putuje sa: " + vozi.Osoba.Naziv + ".";
                    vozi.TerminOd = od;
                    sedi.TerminOd = od;
                    return vozaci;
                }
                decimal brzina = k.Plan.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", t.Prijem, null, null, null, 50);
                KandidatOsoba zajednicki = NadjiPrevoz(k, m.Osoba, m.LokacijaID.Value, t.PrijemID.Value, t.Prijem, t.Kljuc, UlogaMasinovodja, brzina, p.Osoba);
                if (zajednicki != null) vozaci.Add(zajednicki);
                else greske.Add("Niko ne može da preveze: " + m.Osoba.Naziv + " i " + p.Osoba.Naziv + ".");
                return vozaci;
            }
            foreach (KandidatOsoba c in new[] { m, p }.Where(x => x != null && x.NaPutu && !x.Osoba.Auto))
            {
                if (c.Prevoz != null) vozaci.Add(c.Prevoz);
                else greske.Add(c.Osoba.Naziv + " nema AUTO. Izaberite " + (c.Uloga == UlogaMasinovodja ? "pregledača" : "mašinovođu") + " sa AUTO koji ide sa iste lokacije.");
            }
            return vozaci;
        }

        private static bool Pokriva(SmenaOsobe s, DateTime od, DateTime doVreme)
        {
            return s.Od.HasValue && s.Do.HasValue && s.Vrsta != "SLOBODAN" && s.Od.Value <= od && s.Do.Value >= doVreme;
        }

        private static string Odsustvo(OsobljeKontekst k, int osoba, DateTime od, DateTime doVreme)
        {
            OdsustvoOsobe o = k.Odsustva.FirstOrDefault(x => x.DeSifra == osoba && x.Od.Date <= doVreme.Date && x.Do.Date >= od.Date);
            return o == null ? null : Vrsta(o.Vrsta);
        }

        private static string Vrsta(string v)
        {
            switch (v)
            {
                case "BOLOVANJE": return "Bolovanje";
                case "GODISNJI": return "Godišnji";
                case "SLOBODAN": return "Slobodan";
                default: return "Odsustvo";
            }
        }

        // Pravilo 8.18: mašinovođa ne vozi dve lokomotive u isto vreme, pa mu i predlog (PREDLOZEN) mašinovođe zauzima termin.
        // Pregledač i vozovođa u istoj stanici i istoj smeni mogu imati poslove koji se preklapaju (DeliSmenu).
        private static ZadatakOsobe Preklapanje(OsobljeKontekst k, int osoba, int posao, DateTime od, DateTime doVreme, decimal odmorH, string uloga = null, int? stanica = null)
        {
            return k.Zadaci.FirstOrDefault(z => z.DeSifra == osoba && z.Kljuc != posao && Zauzima(z, uloga) && z.Od < doVreme.AddHours((double)odmorH) && z.Do > od.AddHours(-(double)odmorH)
                && !DeliSmenu(k, z, uloga, stanica, od, doVreme));
        }

        private static bool Zauzima(ZadatakOsobe z, string uloga)
        {
            return z.Aktivan || (uloga == UlogaMasinovodja && z.Uloga == UlogaMasinovodja && z.Status == "PREDLOZEN");
        }

        // Uloge koje u istoj stanici i smeni mogu raditi više poslova odjednom (pregled kola, vozovođa).
        internal static bool DeliSmenuUloga(string uloga)
        {
            return uloga == UlogaPrijem || uloga == UlogaPredaja || uloga == UlogaVozovodja;
        }

        // Susedna stanica (pravilo 8.18): do ovoliko km mrežom; tu pregledača i vozovođu radi ista osoba kao u istoj stanici.
        internal const decimal SusednaStanicaKm = 15;

        // Ista ili susedna stanica (mrežom do SusednaStanicaKm).
        internal static bool IstaIliSusedna(PlanKontekst plan, int? a, int? b)
        {
            if (!a.HasValue || !b.HasValue) return false;
            if (a == b) return true;
            decimal km;
            return plan != null && plan.Graf.Rastojanja(a.Value).TryGetValue(b.Value, out km) && km <= SusednaStanicaKm;
        }

        // Zadatak z iste osobe je u istoj ili susednoj stanici i istoj smeni kao novo mesto (uloga, stanica, od–do), a obe uloge dele smenu.
        private static bool DeliSmenu(OsobljeKontekst k, ZadatakOsobe z, string uloga, int? stanica, DateTime od, DateTime doVreme)
        {
            if (!DeliSmenuUloga(uloga) || !DeliSmenuUloga(z.Uloga) || !IstaIliSusedna(k.Plan, z.StanicaID, stanica)) return false;
            DateTime a = z.Od < od ? z.Od : od, b = z.Do > doVreme ? z.Do : doVreme;
            return k.Smene.Any(s => s.DeSifra == z.DeSifra && Pokriva(s, a, b));
        }

        // Osoba već ima (ili joj je predložen) posao iste vrste u toj stanici i smeni: bira se ona, pre ostalih.
        private static bool IstaSmena(OsobljeKontekst k, int osoba, string uloga, int? stanica, DateTime od, DateTime doVreme, int posao)
        {
            return k.Zadaci.Any(z => z.DeSifra == osoba && z.Kljuc != posao && (z.Aktivan || z.Status == "PREDLOZEN") && DeliSmenu(k, z, uloga, stanica, od, doVreme));
        }

        // Istekao VaziDo se ne računa (važi i na sam dan isteka).
        private static bool Vazi(KvalifikacijaOsobe q, DateTime datum)
        {
            return !q.VaziDo.HasValue || q.VaziDo.Value.Date >= datum.Date;
        }

        private static bool Kvalifikovan(OsobljeKontekst k, int osoba, string vrsta, int vrednost, DateTime datum)
        {
            return k.Kvalifikacije.Any(q => q.DeSifra == osoba && q.Vrsta == vrsta && (vrsta == "SERIJA" ? q.SerijaID == vrednost : vrsta == "LOKOMOTIVA" ? q.LokomotivaID == vrednost : q.PrugaID == vrednost)
                && Vazi(q, datum));
        }

        // Deo pruge (dorada 2): deonica je pokrivena ako su RB obe njene stanice unutar Od–Do radnika na toj pruzi
        // (Od = Do pokriva samo tu stanicu, pa nijednu deonicu). Znanje bez Od/Do je cela pruga.
        // Deonica čija stanica nije mesto pruge (RB nepoznat – npr. veza iz naziva) se ne može proveriti po delu:
        // tada je pokriva samo znanje cele pruge (Od–Do od prvog do poslednjeg mesta).
        internal static bool PoznajeDeonicu(PlanKontekst plan, IEnumerable<KvalifikacijaOsobe> znanja, DeonicaTermina d, DateTime datum)
        {
            if (plan.PrugeBezZnanja.Contains(d.PrugaID)) return true;
            int x1, x2;
            bool rbDeonice = ParDeonice(plan.RBoviNaPruzi(d.PrugaID, d.OdID), plan.RBoviNaPruzi(d.PrugaID, d.DoID), out x1, out x2);
            foreach (KvalifikacijaOsobe q in znanja.Where(x => x.Vrsta == "PRUGA" && x.PrugaID == d.PrugaID && Vazi(x, datum)))
            {
                if (!q.OdStanicaID.HasValue || !q.DoStanicaID.HasValue) return true;
                int min, max;
                if (!OpsegRadnika(plan.RBoviNaPruzi(d.PrugaID, q.OdStanicaID.Value), plan.RBoviNaPruzi(d.PrugaID, q.DoStanicaID.Value), q.OdStanicaID == q.DoStanicaID, out min, out max)) continue;
                if (!rbDeonice)
                {
                    List<int> rb = plan.MestaPruga.Where(m => m.PrugaID == d.PrugaID).Select(m => m.RB).ToList();
                    if (rb.Count > 0 && min <= rb.Min() && max >= rb.Max()) return true;
                    continue;
                }
                if (x1 >= min && x1 <= max && x2 >= min && x2 <= max) return true;
            }
            return false;
        }

        // RB deonice A–B kad je stanica više puta na pruzi: par susednih RB (najmanja razlika). Isto pravilo kao model.py (_par_deonice).
        internal static bool ParDeonice(IList<int> rbA, IList<int> rbB, out int a, out int b)
        {
            a = b = 0;
            bool ima = false;
            foreach (int x in rbA)
                foreach (int y in rbB)
                    if (!ima || Math.Abs(x - y) < Math.Abs(a - b)) { a = x; b = y; ima = true; }
            return ima;
        }

        // Od–Do radnika kad je stanica više puta na pruzi: par RB koji daje najširi opseg. Od = Do pokriva samo tu stanicu
        // (jedan RB, pa nijednu deonicu). Isto pravilo kao model.py (_opseg_radnika).
        internal static bool OpsegRadnika(IList<int> rbOd, IList<int> rbDo, bool istaStanica, out int min, out int max)
        {
            min = max = 0;
            if (rbOd.Count == 0 || rbDo.Count == 0) return false;
            if (istaStanica) { min = max = rbOd[0]; return true; }
            bool ima = false;
            foreach (int x in rbOd)
                foreach (int y in rbDo)
                    if (!ima || Math.Abs(x - y) > max - min) { min = Math.Min(x, y); max = Math.Max(x, y); ima = true; }
            return true;
        }

        // Nepoznate deonice po pruzi: „M1“ kad radnik ne zna prugu, „M1 (Resnik – Mala Krsna)“ kad ne zna samo deo.
        private static List<string> BezPruge(OsobljeKontekst k, int osoba, TerminPosla t, DateTime datum)
        {
            List<KvalifikacijaOsobe> znanja = k.Kvalifikacije.Where(q => q.DeSifra == osoba && q.Vrsta == "PRUGA").ToList();
            var opis = new List<string>();
            foreach (IGrouping<int, DeonicaTermina> g in t.Deonice.Where(d => !PoznajeDeonicu(k.Plan, znanja, d, datum)).GroupBy(d => d.PrugaID))
            {
                string pruga;
                if (!k.NaziviPruga.TryGetValue(g.Key, out pruga)) pruga = g.Key.ToString();
                bool znaDeo = znanja.Any(q => q.PrugaID == g.Key && Vazi(q, datum));
                opis.Add(znaDeo ? pruga + " (" + k.Plan.Naziv(g.First().OdID) + " – " + k.Plan.Naziv(g.Last().DoID) + ")" : pruga);
            }
            return opis;
        }

        // Stanica predaje poslednjeg zadatka, zatim lokacija posle smene, zatim polazna stanica na taj dan
        // (premeštaj ili teren po periodu, pravilo 8.14; inače matična).
        private static int? Lokacija(OsobljeKontekst k, OsobaPlan o, DateTime trenutak, out string izvor)
        {
            ZadatakOsobe z = k.Zadaci.Where(x => x.DeSifra == o.DeSifra && x.Aktivan && x.Uloga == UlogaMasinovodja && x.Do <= trenutak).OrderByDescending(x => x.Do).FirstOrDefault();
            if (z?.PredajaStanicaID != null) { izvor = "posle smene"; return z.PredajaStanicaID; }
            SmenaOsobe s = k.Smene.Where(x => x.DeSifra == o.DeSifra && x.LokacijaPosleID.HasValue && x.Datum < trenutak.Date).OrderByDescending(x => x.Datum).FirstOrDefault();
            if (s != null) { izvor = "posle smene"; return s.LokacijaPosleID; }
            PeriodStanice p = o.PeriodNa(trenutak);
            izvor = p != null ? (p.Vrsta == "TEREN" ? "teren" : "premeštaj") : o.StariTeren ? "teren" : "matična";
            return o.PolaznaNa(trenutak);
        }

        private static string Termin(ZadatakOsobe z)
        {
            return (z.TaskID.HasValue ? "Task " + z.TaskID + " (najava " + z.BrojNajave + ")" : "Najava " + z.BrojNajave) + " " + z.Od.ToString("dd.MM. HH:mm") + "–" + z.Do.ToString("HH:mm");
        }

        internal static List<KandidatOsoba> Masinovodje(OsobljeKontekst k, TerminPosla t)
        {
            decimal maxRad = k.Plan.Parametar("MAX_RAD_H", t.Polazak, null, null, null, 12);
            decimal odmor = k.Plan.Parametar("ODMOR_POSLE_SMENE_H", t.Polazak, null, null, null, 12);
            decimal brzina = k.Plan.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", t.Polazak, null, null, null, 50);
            Dictionary<int, decimal> dist = t.PrijemID.HasValue ? k.Plan.Graf.Rastojanja(t.PrijemID.Value) : new Dictionary<int, decimal>();
            var lista = new List<KandidatOsoba>();
            foreach (OsobaPlan o in k.Osobe.Where(x => x.Masinovodja && x.Aktivan))
            {
                string izvor;
                int? lok = Lokacija(k, o, t.Polazak, out izvor);
                var c = new KandidatOsoba { Osoba = o, Uloga = UlogaMasinovodja, Lokacija = k.Plan.Naziv(lok) + " (" + izvor + ")", Zauzetost = "Slobodan" };
                // Mašinovođa poznaje seriju svake lokomotive; lokomotiva bez serije se ne može proveriti.
                List<int> lokBezSerije = t.Lokomotive.Where(l => !SerijaLokomotive(k, l).HasValue).ToList();
                List<int> bezSerije = t.Lokomotive.Select(l => SerijaLokomotive(k, l)).Where(s => s.HasValue).Select(s => s.Value).Distinct()
                    .Where(s => !Kvalifikovan(k, o.DeSifra, "SERIJA", s, t.Polazak)).ToList();
                List<string> bezPruge = BezPruge(k, o.DeSifra, t, t.Polazak);
                c.ImaSeriju = bezSerije.Count == 0 && lokBezSerije.Count == 0;
                c.ImaPrugu = bezPruge.Count == 0;

                string odsustvo = Odsustvo(k, o.DeSifra, t.Polazak, t.Predaja);
                ZadatakOsobe drugi = Preklapanje(k, o.DeSifra, t.Kljuc, t.Polazak, t.Predaja, odmor, UlogaMasinovodja, t.PrijemID);
                bool odbio = k.Zadaci.Any(z => z.DeSifra == o.DeSifra && z.Kljuc == t.Kljuc && z.Uloga == UlogaMasinovodja && z.Status == "ODBIJEN");
                bool smena = k.Smene.Any(s => s.DeSifra == o.DeSifra && Pokriva(s, t.Polazak, t.Predaja));
                bool predugo = (decimal)(t.Predaja - t.Polazak).TotalHours > maxRad;

                if (odbio) c.Ocena = "Odbio zadatak";
                else if (odsustvo != null) { c.Ocena = "Nedostupan"; c.Zauzetost = odsustvo; }
                else if (drugi != null) { c.Ocena = "Zauzet"; c.Zauzetost = Termin(drugi); }
                else if (!smena) { c.Ocena = "Nedostupan"; c.Zauzetost = "Nema smenu u terminu"; }
                else if (predugo) { c.Ocena = "Nedostupan"; c.Zauzetost = "Posao je duži od " + maxRad + " h"; }
                else if (bezSerije.Count > 0) c.Ocena = "Bez serije " + string.Join(", ", bezSerije.Select(s => OznakaSerije(k, s)));
                else if (lokBezSerije.Count > 0) c.Ocena = "Lokomotiva bez serije: " + string.Join(", ", lokBezSerije.Select(l => BrojLokomotive(k, l)));
                else if (bezPruge.Count > 0) c.Ocena = "Bez pruge " + string.Join(", ", bezPruge);
                else
                {
                    if (lok == t.PrijemID) { c.Prolazi = true; c.Ocena = "Preporučen"; }
                    else
                    {
                        decimal km;
                        int min = lok.HasValue && dist.TryGetValue(lok.Value, out km) ? MinutaZaKm(km, brzina) : 0;
                        OceniPut(k, c, lok, t.PrijemID, t.Polazak, t.Kljuc, brzina, min);
                    }
                }
                lista.Add(c);
            }
            return lista.OrderBy(x => x.Prolazi ? 0 : 1).ThenBy(x => x.MinutaDoLokacije).ThenBy(x => x.Osoba.Naziv).ToList();
        }

        internal static List<KandidatOsoba> Pregledaci(OsobljeKontekst k, TerminPosla t, string uloga)
        {
            bool prijem = uloga == UlogaPrijem;
            int? stanica = prijem ? t.PrijemID : t.PredajaID;
            int obrada = (int)k.Plan.Parametar(prijem ? "OBRADA_PRIJEM_MIN" : "OBRADA_PREDAJA_MIN", t.Prijem, stanica, null, null, 60);
            DateTime vreme = prijem ? t.Prijem : t.Dolazak;
            DateTime od = vreme.AddMinutes(-obrada), doVreme = vreme.AddMinutes(obrada);
            var lista = new List<KandidatOsoba>();
            if (!stanica.HasValue) return lista;
            decimal brzina = k.Plan.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", vreme, null, null, null, 50);
            Dictionary<int, decimal> dist = k.Plan.Graf.Rastojanja(stanica.Value);
            // Samo domicilna: pregledač radi samo u svojoj polaznoj stanici na taj dan (dok je premešten ili na terenu – ta stanica).
            foreach (OsobaPlan o in k.Osobe.Where(x => (x.Pregledac || x.Manevrista) && x.Aktivan && (!x.SamoDomicilna || x.PolaznaNa(vreme) == stanica)))
            {
                string izvor;
                int? lok = Lokacija(k, o, vreme, out izvor);
                var c = new KandidatOsoba { Osoba = o, Uloga = uloga, Lokacija = k.Plan.Naziv(lok) + " (" + izvor + ")", Zauzetost = "Slobodan" };
                decimal km;
                int minuta = lok.HasValue && lok != stanica && dist.TryGetValue(lok.Value, out km) ? MinutaZaKm(km, brzina) : 0;
                DateTime slobodanOd = vreme.AddMinutes(-minuta);
                string odsustvo = Odsustvo(k, o.DeSifra, od < slobodanOd ? od : slobodanOd, doVreme);
                ZadatakOsobe drugi = Preklapanje(k, o.DeSifra, t.Kljuc, slobodanOd, vreme.AddMinutes(obrada), 0, uloga, stanica);
                bool odbio = k.Zadaci.Any(z => z.DeSifra == o.DeSifra && z.Kljuc == t.Kljuc && z.Uloga == uloga && z.Status == "ODBIJEN");
                c.IstaSmena = IstaSmena(k, o.DeSifra, uloga, stanica, od, doVreme, t.Kljuc);
                if (odbio) c.Ocena = "Odbio zadatak";
                else if (odsustvo != null) { c.Ocena = "Nedostupan"; c.Zauzetost = odsustvo; }
                else if (drugi != null) { c.Ocena = "Zauzet"; c.Zauzetost = Termin(drugi); }
                else if (!k.Smene.Any(s => s.DeSifra == o.DeSifra && Pokriva(s, od < slobodanOd ? od : slobodanOd, doVreme))) { c.Ocena = "Nedostupan"; c.Zauzetost = "Nema smenu u terminu"; }
                else if (!lok.HasValue) c.Ocena = "Lokacija nije poznata";
                else if (lok == stanica || (c.IstaSmena && IstaIliSusedna(k.Plan, lok, stanica))) { c.Ocena = c.IstaSmena ? "Preporučen · ista smena, " + (lok == stanica ? "ista" : "susedna") + " stanica" : "Preporučen"; c.Prolazi = true; }
                else OceniPut(k, c, lok, stanica, vreme, t.Kljuc, brzina, minuta);
                lista.Add(c);
            }
            return lista.OrderBy(x => x.Prolazi ? 0 : 1).ThenBy(x => x.IstaSmena && x.Prolazi ? 0 : 1).ThenBy(x => x.MinutaDoLokacije).ThenBy(x => x.Osoba.Naziv).ToList();
        }

        private static int? SerijaLokomotive(OsobljeKontekst k, int lokomotiva)
        {
            return k.Plan.Lokomotive.Where(l => l.ID == lokomotiva).Select(l => l.SerijaID).FirstOrDefault();
        }

        private static string OznakaSerije(OsobljeKontekst k, int serija)
        {
            return k.Plan.Lokomotive.Where(l => l.SerijaID == serija).Select(l => l.Serija).FirstOrDefault() ?? serija.ToString();
        }

        private static string BrojLokomotive(OsobljeKontekst k, int lokomotiva)
        {
            return k.Plan.Lokomotive.Where(l => l.ID == lokomotiva).Select(l => l.Broj).FirstOrDefault() ?? lokomotiva.ToString();
        }

        internal static TerminPosla Termin(PlanKontekst k, RezultatPosla r)
        {
            var t = new TerminPosla { PosaoID = r.Posao.ID, BrojNajave = r.Posao.BrojNajave, Prijem = r.Posao.Prijem, Polazak = r.Polazak, Dolazak = r.Dolazak, Predaja = r.Predaja, PrijemID = r.Posao.PrijemID, PredajaID = r.Posao.PredajaID };
            foreach (ZauzetostLok z in k.Kalendar.Where(x => x.PosaoID == r.Posao.ID && x.Vrsta == "POSAO"))
                if (!t.Lokomotive.Contains(z.LokomotivaID)) t.Lokomotive.Add(z.LokomotivaID);
            foreach (DeonicaRute d in r.Ruta) t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
            return t;
        }

        // Pravilo 8.7, deo koji se odnosi na osoblje.
        internal static List<Nalaz> Nalazi(OsobljeKontekst k, IEnumerable<RezultatPosla> rezultati)
        {
            var nalazi = new List<Nalaz>();
            foreach (RezultatPosla r in rezultati)
            {
                if (!k.Plan.Kalendar.Any(z => z.PosaoID == r.Posao.ID && z.Vrsta == "POSAO") || r.Posao.Faza >= 5) continue;
                List<ZadatakOsobe> zadaci = k.Zadaci.Where(z => z.PosaoID == r.Posao.ID && z.Uloga == UlogaMasinovodja && z.Aktivan).ToList();
                TerminPosla termin = Termin(k.Plan, r);
                List<KandidatOsoba> ponuda = Masinovodje(k, termin);
                Upari(k, termin, ponuda, Pregledaci(k, termin, UlogaPrijem));
                if (zadaci.Count == 0 && !ponuda.Any(c => c.Prolazi))
                    nalazi.Add(new Nalaz(NivoNalaza.Konflikt, "Nema mašinovođe sa kvalifikacijom", "Najava " + r.Posao.BrojNajave + " u terminu " + r.Polazak.ToString("dd.MM. HH:mm") + " – " + r.Predaja.ToString("HH:mm") + ".", r.Posao.ID));
                decimal rezerva = k.Plan.Parametar("REZERVA_PRE_POLASKA_MIN", r.Polazak, null, null, null, 30);
                if (k.Plan.Sada >= r.Polazak.AddMinutes(-(double)rezerva) && k.Zadaci.Any(z => z.PosaoID == r.Posao.ID && z.Status == "POSLAT"))
                    nalazi.Add(new Nalaz(NivoNalaza.Upozorenje, "Zadatak nije prihvaćen", "Najava " + r.Posao.BrojNajave + ": polazak je " + r.Polazak.ToString("dd.MM. HH:mm") + ".", r.Posao.ID));
            }
            return nalazi;
        }
    }
}
