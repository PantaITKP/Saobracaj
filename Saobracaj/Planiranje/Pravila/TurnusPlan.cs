using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Dan plana turnusa koji generator izračuna iz stavki (OP_TurnusPlanDan bez statusa i uloge).
    internal sealed class GenerisanDan
    {
        internal int StavkaRB;          // 1…N
        internal int PraviloDanID;
        internal char Tip;              // D/N/S/K/O posle izbora (podrazumevane) varijante
        internal DateTime? Od;
        internal DateTime? Do;
        internal string Odsustvo;       // OP_064: GO/SD/LP/BO/OS/IL/IP, OP_068: SL (krsna slava) – radnik taj dan ne radi (pozicija u ciklusu ostaje)
    }

    // Odsustvo radnika (planiranje.OP_vOdsustvoPlan, OP_064): ručni unos (PLANIRANJE) ili kadrovska evidencija (BOLOVANJE, DOPUST).
    internal sealed class OdsustvoRadnika
    {
        internal string Izvor;          // PLANIRANJE / BOLOVANJE / DOPUST / ZAHTEV / SLAVA (OP_068)
        internal int IzvorID;
        internal int DeSifra;
        internal string Kod;            // GO, SD, LP, BO, OS, SL
        internal DateTime Od;
        internal DateTime Do;
        internal TimeSpan? OdVreme;     // samo lekarski pregled jednog dana
        internal TimeSpan? DoVreme;
        internal string Napomena;
        internal bool Izmenljiv;        // samo PLANIRANJE se menja iz aplikacije
        internal int? RazlogID;
        // OP_065: false = zahtevano (godišnji StatusGodmora 1, zahtev sa mobilnog Status 0) – vidi se u planu i na Osoblju, ali ne blokira smenu.
        internal bool Potvrdjeno = true;
        internal DateTime? DatumZahteva;

        internal bool CeoDan { get { return !OdVreme.HasValue || !DoVreme.HasValue; } }
        internal bool Pokriva(DateTime dan) { return dan.Date >= Od.Date && dan.Date <= Do.Date; }
    }

    // 023: zahtev za odsustvo koji čeka odluku – samo prikaz u planu (plan i smena ostaju). Izvor ZAHTEV = dbo.EvidencijaZahteva, status 0
    // (mobilni / web); DOPUST = kadrovska evidencija (DopustStavke, StatusGodmora 1).
    internal sealed class ZahtevNaCekanju
    {
        internal string Izvor;
        internal int ID;                    // EvidencijaZahteva.ID ili DopustStavke.ID
        internal int DeSifra;
        internal string Kod;                // GO / SD / OS
        internal DateTime Od, Do;
        internal DateTime? Poslato;
        internal string Napomena;
        internal string NadredjeniNaziv;    // Delavci.DeOdobrava
        internal bool MogaOdluka;           // prijavljeni korisnik je nadređeni

        internal bool Mobilni { get { return Izvor == "ZAHTEV"; } }
        // „Do“ pre „Od“ (greška pri unosu): zahtev se vidi samo na prvom danu, uz upozorenje.
        internal bool NeispravanPeriod { get { return Do.Date < Od.Date; } }
        internal bool Pokriva(DateTime dan) { return dan.Date >= Od.Date && dan.Date <= (NeispravanPeriod ? Od.Date : Do.Date); }

        internal string Period
        {
            get
            {
                return Od.Date == Do.Date ? Od.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture)
                    : Od.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture) + " – " + Do.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture);
            }
        }

        internal string KoOdlucuje { get { return "Čeka odluku nadređenog: " + (string.IsNullOrWhiteSpace(NadredjeniNaziv) ? "nije upisan (Delavci.DeOdobrava)" : NadredjeniNaziv); } }

        // Tooltip dana.
        internal string Opis
        {
            get
            {
                return "ZAHTEV ČEKA ODLUKU: " + (TurnusPlan.NazivOdsustva(Kod) ?? Kod) + " " + Period + (Mobilni ? " (zahtev #" + ID + ")" : " (kadrovska evidencija, stavka #" + ID + ")") +
                       (NeispravanPeriod ? "\nNEISPRAVAN PERIOD: „do“ je pre „od“ – prikazan je samo prvi dan; zaposleni treba da pošalje nov zahtev." : "") +
                       (Poslato.HasValue ? "\nPoslato: " + Poslato.Value.ToString("dd.MM.yyyy. HH:mm", CultureInfo.InvariantCulture) : "") +
                       (string.IsNullOrWhiteSpace(Napomena) ? "" : "\nNapomena zaposlenog: „" + Napomena.Trim() + "“") +
                       "\n" + KoOdlucuje + "\nPlan i smena se ne menjaju dok zahtev čeka.";
            }
        }

        // Zahtevi koji pokrivaju dan, najnoviji prvi. Isti zahtev koji je već i u kadrovskoj (DOPUST) prikazuje se jednom, kao mobilni.
        internal static List<ZahtevNaCekanju> NaDan(IEnumerable<ZahtevNaCekanju> zahtevi, DateTime dan)
        {
            if (zahtevi == null) return new List<ZahtevNaCekanju>();
            List<ZahtevNaCekanju> l = zahtevi.Where(z => z.Pokriva(dan)).OrderByDescending(z => z.Poslato ?? z.Od).ThenByDescending(z => z.ID).ToList();
            return l.Any(z => z.Mobilni) ? l.Where(z => z.Mobilni).ToList() : l;
        }
    }

    // Mesečni minimum smena za jedan kalendarski mesec (TurnusPlan.MinimumZaMesec).
    internal sealed class MinimumMeseca
    {
        internal int Minimum;           // posle srazmernog smanjenja
        internal int PraviloSmena;      // BrojSmena mesečnog pravila = minimum za ceo mesec
        internal int DanaUMesecu;
        internal int DanaPlana;         // dani plana radnika u mesecu (i kod kuće)
        internal int DanaOdsustva;      // dani odsustva koji smanjuju minimum (u planu)
        internal bool Umanjen { get { return DanaPlana - DanaOdsustva < DanaUMesecu; } }

        // „15 za ceo mesec“ / „15 × 17/31 dana plana = 8“ / „15 × (31 − 5 odsustvo)/31 = 12“ / „15 × (17 − 2 odsustvo)/31 = 7“.
        internal string Obrazlozenje
        {
            get
            {
                if (!Umanjen) return PraviloSmena + " za ceo mesec";
                string deo = DanaOdsustva == 0 ? DanaPlana + "/" + DanaUMesecu + " dana plana"
                    : "(" + DanaPlana + " − " + DanaOdsustva + " odsustvo)/" + DanaUMesecu;
                return PraviloSmena + " × " + deo + " = " + Minimum;
            }
        }
    }

    // Jedna smena u stvarnom planu radnika (provera ograničenja nad planom).
    internal sealed class SmenaPlana
    {
        internal DateTime Datum;
        internal DateTime Od;
        internal DateTime Do;
        internal bool Broji;            // broji se kao smena (MS i mesečni minimum)
    }

    // Red planiranje.OP_TurnusPomakPromena (OP_063): od OdDatuma radnik radi turnus TurnusID, a na OdDatuma je na danu ciklusa Pomak (od 0).
    // Važi do sledećeg reda istog radnika; pre prvog reda važe OP_OsobljePlan.TurnusID / TurnusPomak (od datuma početka stanice).
    internal sealed class PromenaPomaka
    {
        internal int ID;
        internal int DeSifra;
        internal DateTime OdDatuma;
        internal int TurnusID;
        internal int Pomak;
        internal string Razlog;
        internal char Uloga;
        internal string Izmenio;
        internal DateTime? DatumIzmene;
    }

    // Plan turnusa po radniku i danu (OP_TurnusPlanDan, KP-26-12-09-Turnusi generisanje). Logika bez baze:
    //  - dan ciklusa radnika na dan d = (dana od DatumPocetka stanice do d + TurnusPomak) mod ciklus;
    //  - stavka i pravilo dana slede iz tog dana (stavka sa BrojDana > 1 zauzima više dana; vreme samo prvog dana, kao TurnusStavke);
    //  - smena po izboru (I) se generiše u podrazumevanoj varijanti (Varijanta NULL);
    //  - provera ograničenja nad stvarnim planom (stvarni datumi, izabrane varijante, otkazani dani se ne broje).
    internal static class TurnusPlan
    {
        internal const char Planirano = 'P', Potvrdjeno = 'V', Otkazano = 'X';
        internal const char UlogaPlaner = 'P', UlogaRadnik = 'R', UlogaGenerator = 'G';
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");

        internal static int Mod(int a, int m)
        {
            return ((a % m) + m) % m;
        }

        // Dan ciklusa (0-based) radnika na dan.
        internal static int DanCiklusa(DateTime datumPocetka, int pomak, DateTime dan, int ciklus)
        {
            return Mod((dan.Date - datumPocetka.Date).Days + pomak, ciklus);
        }

        // Dan plana iz stavki turnusa (varijante pravila I povezane, TurnusStavke.PoveziVarijante). null = turnus nema stavki.
        internal static GenerisanDan Dan(IList<PraviloDana> stavke, DateTime datumPocetka, int pomak, DateTime dan)
        {
            int ciklus = TurnusStavke.CiklusDana(stavke);
            if (ciklus <= 0) return null;
            int idx = DanCiklusa(datumPocetka, pomak, dan, ciklus);
            int[] pocetni = TurnusStavke.PocetniDani(stavke);
            int i = 0;
            for (int k = 0; k < stavke.Count; k++) if (pocetni[k] <= idx) i = k;
            PraviloDana p = stavke[i];
            // Šablon perioda (OP_065) ponavlja stavke: StavkaRB je redni broj stavke u turnusu, ne mesto u šablonu.
            var g = new GenerisanDan { StavkaRB = p.Redni > 0 ? p.Redni : i + 1, PraviloDanID = p.ID, Tip = p.Tip };
            PraviloDana vreme = p;
            if (p.Izbor)
            {
                vreme = TurnusStavke.PodrazumevanaOznaka(p) == 'B' ? p.VarijantaB : p.VarijantaA;
                g.Tip = vreme != null && vreme.Radna ? vreme.Tip : 'O';
            }
            if (idx == pocetni[i]) PostaviVreme(g, vreme, dan);
            return g;
        }

        // Vreme smene prvog dana stavke (dnevna / noćna sa početkom i trajanjem).
        internal static void PostaviVreme(GenerisanDan g, PraviloDana vreme, DateTime dan)
        {
            g.Od = g.Do = null;
            if (vreme == null || !vreme.Radna || !vreme.SaVremenom) return;
            g.Od = dan.Date + vreme.Pocetak.Value;
            g.Do = g.Od.Value.AddMinutes((double)(vreme.TrajanjeH.Value * 60m));
        }

        // Izbor varijante 'A' / 'B' za pravilo I na dan: tip i vreme izabrane varijante.
        internal static GenerisanDan Varijanta(PraviloDana izbor, char ab, int stavkaRb, DateTime dan)
        {
            PraviloDana v = ab == 'B' ? izbor.VarijantaB : izbor.VarijantaA;
            if (v == null || !v.Radna) throw new InvalidOperationException("Pravilo „" + izbor.Naziv + "“ nema varijantu " + ab + " (dnevnu ili noćnu).");
            var g = new GenerisanDan { StavkaRB = stavkaRb, PraviloDanID = izbor.ID, Tip = v.Tip };
            PostaviVreme(g, v, dan);
            return g;
        }

        // Varijanta pravila I koja je dnevna ('D') ili noćna ('N'): 'A' ili 'B'; '\0' kada je nema.
        internal static char OznakaZaTip(PraviloDana izbor, char tip)
        {
            if (izbor == null || !izbor.Izbor) return '\0';
            if (izbor.VarijantaA != null && izbor.VarijantaA.Tip == tip) return 'A';
            if (izbor.VarijantaB != null && izbor.VarijantaB.Tip == tip) return 'B';
            return '\0';
        }

        // ---------- Ručne izmene (KP-26-12-10-Turnusi izmena plana) ----------

        // Osnovno pravilo za ručnu izmenu planera (022, Stefan 25.12.2026): menja se današnji dan – i kada je smena već počela, uz razlog
        // u istoriji – i svaki dan posle njega; prošli dani su zaključani. Potvrđen i zahtevom zaključan dan proveravaju se posebno.
        internal static bool Otkljucan(DateTime datum, DateTime sada) { return datum.Date >= sada.Date; }

        // Dan čija smena još nije počela: odobravanje zahteva zaposlenih (isto pravilo ima i server, UGOVOR_odluke), automatska oznaka
        // odsustva i podrazumevani početak ± pomaka. Danas bez smene (slobodan, kod kuće) = nije počela.
        internal static bool NijePocela(DateTime datum, DateTime? od, DateTime sada)
        {
            if (datum.Date > sada.Date) return true;
            if (datum.Date < sada.Date) return false;
            return !od.HasValue || od.Value > sada;
        }

        // Današnja smena koja je već počela.
        internal static bool SmenaPocela(DateTime datum, DateTime? od, DateTime sada)
        {
            return datum.Date == sada.Date && od.HasValue && od.Value <= sada;
        }

        // Prvi dan od koga ± pomaka važi: danas ako smena nije počela, inače sutra.
        internal static DateTime PrviMenjiv(DateTime? odDanas, DateTime sada)
        {
            return NijePocela(sada.Date, odDanas, sada) ? sada.Date : sada.Date.AddDays(1);
        }

        // Važeća izmena na dan (poslednja sa OdDatuma <= dan); lista je jednog radnika. null = važi OP_OsobljePlan.
        internal static PromenaPomaka Vazeca(IEnumerable<PromenaPomaka> promene, DateTime dan)
        {
            PromenaPomaka v = null;
            if (promene == null) return null;
            foreach (PromenaPomaka p in promene)
                if (p.OdDatuma.Date <= dan.Date && (v == null || p.OdDatuma > v.OdDatuma)) v = p;
            return v;
        }

        // Pomak (dan ciklusa na dan X) posle pomeranja smene za n dana: n > 0 – smena dana X ide n dana kasnije, pa je na X dan ciklusa
        // koji je bio n dana ranije; n < 0 obrnuto.
        internal static int PomakPosle(int danCiklusaNaX, int n, int ciklus)
        {
            return Mod(danCiklusaNaX - n, ciklus);
        }

        // Pomaci pri prvom generisanju stanice: radnici istog turnusa redom po imenu dobijaju 0, 1, 2 … po modulu ciklusa
        // (kao Osoba 1…N na dijagramu). Ulaz: (DeSifra, Naziv, TurnusID); ciklus po turnusu.
        internal static Dictionary<int, int> PocetniPomaci(IEnumerable<Tuple<int, string, int>> radnici, IDictionary<int, int> ciklus)
        {
            var d = new Dictionary<int, int>();
            var poredi = StringComparer.Create(Srpski, true);
            foreach (var g in radnici.GroupBy(r => r.Item3))
            {
                int c;
                if (!ciklus.TryGetValue(g.Key, out c) || c <= 0) continue;
                int i = 0;
                foreach (var r in g.OrderBy(x => x.Item2 ?? "", poredi).ThenBy(x => x.Item1))
                    d[r.Item1] = i++ % c;
            }
            return d;
        }

        // Pomak za radnika koji kasnije dobije turnus: najmanje zauzet dan ciklusa među radnicima istog turnusa (pri jednakom – manji).
        internal static int SlobodanPomak(IEnumerable<int> zauzeti, int ciklus)
        {
            if (ciklus <= 0) return 0;
            var broj = new int[ciklus];
            foreach (int p in zauzeti) broj[Mod(p, ciklus)]++;
            int naj = 0;
            for (int i = 1; i < ciklus; i++) if (broj[i] < broj[naj]) naj = i;
            return naj;
        }

        // ---------- Mesečni minimum smena (KP-26-12-14) – JEDINO mesto gde se računa ----------
        // BrojSmena mesečnog pravila je minimum smena za CEO kalendarski mesec, bez obzira na BrojDana pravila i broj dana u mesecu
        // („20/15“ = najmanje 15 smena u mesecu, „30/15“ isto). BrojDana se za minimum ne koristi. Minimum se srazmerno smanjuje samo:
        //  (a) kada plan radnika ne pokriva ceo mesec (počeo / završio usred meseca): × dani plana u mesecu / dani u mesecu;
        //  (b) za dane odsustva (GO, SD, BO, LP celog dana, OS, SL krsna slava – OdsustvoUmanjujeMinimum): × (dani u mesecu − dani odsustva) / dani u mesecu.
        // Oba zajedno: minimum × (dani plana − dani odsustva u planu) / dani u mesecu, zaokruženo naniže. Dani „kod kuće“ iz turnusa su
        // dani plana i NE smanjuju minimum. Koriste ga gantogram (Generisanje, Pregled), prozor Turnus radnika i tab Pravila (ceo mesec);
        // OP_004 (provere 24 i 57) računa isto u SQL-u.
        internal static int MesecniMinimum(int brojSmena, int danaUMesecu, int danaPlana, int danaOdsustva)
        {
            if (brojSmena <= 0 || danaUMesecu <= 0) return 0;
            int plan = Math.Max(0, Math.Min(danaPlana, danaUMesecu));
            int odsustvo = Math.Max(0, Math.Min(danaOdsustva, plan));
            return brojSmena * (plan - odsustvo) / danaUMesecu;     // celobrojno deljenje nenegativnih = naniže
        }

        // OP_077 – zbir smena u mesecu kao u evidenciji: dnevna se broji 1 u danu početka, a noćna 0,5 u danu početka i 0,5 u sledećem
        // danu (noćna 31. u mesecu deli se između dva meseca: 15,5 + 0,5). Udeo jedne smene (datum početka, tip D/N) u mesecu (prvi dan meseca).
        // Zbir se poredi sa MesecniMinimum (celobrojni minimum, npr. 15,5 ≥ 15). Koriste ga gantogram, Turnus radnika i OP_004 (57).
        internal static decimal UdeoUMesecu(DateTime datum, char tip, DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1), @do = od.AddMonths(1);
            Func<DateTime, bool> u = d => d.Date >= od && d.Date < @do;
            if (tip != 'N') return u(datum) ? 1m : 0m;
            return (u(datum) ? 0.5m : 0m) + (u(datum.AddDays(1)) ? 0.5m : 0m);
        }

        // „15“, „15,5“ (zbir smena).
        internal static string Broj(decimal n)
        {
            return n.ToString("0.#", Srpski);
        }

        // Minimum za kalendarski mesec (prvi dan meseca) sa obrazloženjem za opis.
        internal static MinimumMeseca MinimumZaMesec(int brojSmena, DateTime mesec, int danaPlana, int danaOdsustva)
        {
            int dana = DateTime.DaysInMonth(mesec.Year, mesec.Month);
            var m = new MinimumMeseca
            {
                PraviloSmena = brojSmena, DanaUMesecu = dana,
                DanaPlana = Math.Max(0, Math.Min(danaPlana, dana)), DanaOdsustva = Math.Max(0, danaOdsustva)
            };
            m.DanaOdsustva = Math.Min(m.DanaOdsustva, m.DanaPlana);
            m.Minimum = MesecniMinimum(brojSmena, dana, m.DanaPlana, m.DanaOdsustva);
            return m;
        }

        // Odsustvo koje smanjuje mesečni minimum: GO, SD, BO, OS, SL (krsna slava, OP_068) i lekarski CELOG dana. Lekarski u delu dana (smena se preklapa ± 1 h),
        // istekao lekarski / periodični (IL, IP) i „kod kuće“ iz turnusa ne smanjuju minimum. odsustva = evidencija radnika (za LP).
        internal static bool OdsustvoUmanjujeMinimum(string kod, DateTime dan, IEnumerable<OdsustvoRadnika> odsustva)
        {
            switch (kod)
            {
                case "GO": case "SD": case "BO": case "OS": case Slava: return true;
                case "LP":
                    if (odsustva == null) return true;
                    List<OdsustvoRadnika> lp = odsustva.Where(o => o.Potvrdjeno && o.Kod == "LP" && o.Pokriva(dan)).ToList();
                    return lp.Count == 0 || lp.Any(o => o.CeoDan);
                default: return false;
            }
        }

        // ---------- Odsustva (KP-26-12-10-Turnusi odsustva, OP_064) ----------

        internal const string IstekaoLekarski = "IL", IstekaoPeriodicni = "IP";
        // Krsna slava radnika (OP_068): izvor SLAVA u OP_vOdsustvoPlan, jedan potvrđen dan; ne unosi se kao odsustvo (forma Krsne slave).
        internal const string Slava = "SL", IzvorSlave = "SLAVA";

        // Opis dana slave: „Krsna slava: Nikoljdan“ (Napomena izvora SLAVA = naziv slave).
        internal static string TekstSlave(OdsustvoRadnika o)
        {
            if (o == null || o.Kod != Slava) return null;
            return "Krsna slava" + (string.IsNullOrWhiteSpace(o.Napomena) ? "" : ": " + o.Napomena.Trim());
        }
        // Lekarski pregled u delu dana blokira smenu koja se preklapa sa njim uz ovoliko sati pre i posle (put do lekara i nazad).
        internal const int LekarskiRezervaSati = 1;

        // Kod odsustva koji isključuje smenu dana: istekao lekarski (dan posle isteka, na dan isteka još važi), odsustvo celog dana,
        // pa lekarski sa vremenom koji se preklapa sa smenom ± 1 h (proverava se svaki lekarski radnika, i sutrašnji za noćnu).
        // Dan bez smene (slobodan, kod kuće) dobija oznaku samo za odsustvo celog dana i istek. null = radnik radi.
        // OP_077: dan „Odmor iz noćne“ (tip R) je neradni dan koji odsustva ne troše – ostaje R (vidi se u planu); samo bolovanje ga označava.
        internal static string Blokira(IEnumerable<OdsustvoRadnika> odsustva, DateTime? istekLekarskog, DateTime dan, DateTime? od, DateTime? @do, char tip = '\0')
        {
            if (tip == TurnusStavke.OdmorIzNocne)
                return odsustva != null && odsustva.Any(o => o.Potvrdjeno && o.CeoDan && o.Kod == "BO" && o.Pokriva(dan)) ? "BO" : null;
            if (istekLekarskog.HasValue && dan.Date > istekLekarskog.Value.Date) return IstekaoLekarski;
            if (odsustva == null) return null;
            // Samo potvrđena odsustva blokiraju (OP_065); zahtevano se samo prikazuje (ZahtevNaCekanju).
            OdsustvoRadnika ceo = odsustva.Where(o => o.Potvrdjeno && o.CeoDan && o.Pokriva(dan)).OrderByDescending(o => o.Od).ThenByDescending(o => o.IzvorID).FirstOrDefault();
            if (ceo != null) return ceo.Kod;
            if (od.HasValue && @do.HasValue && odsustva.Any(o => o.Potvrdjeno && PreklapaLekarski(o, od.Value, @do.Value))) return "LP";
            return null;
        }

        // „Zahtevano: Slobodan (zahtev 10.12.2026.)“
        internal static string TekstZahteva(OdsustvoRadnika o)
        {
            if (o == null) return null;
            return "Zahtevano: " + (NazivOdsustva(o.Kod) ?? o.Kod) + (o.DatumZahteva.HasValue ? " (zahtev " + o.DatumZahteva.Value.ToString("dd.MM.yyyy.", Srpski) + ")" : "") +
                   (o.Izvor == "ZAHTEV" ? ", mobilni zahtev" : o.Izvor == "DOPUST" ? ", kadrovska evidencija" : "");
        }

        // Lekarski sa vremenom koji se preklapa sa smenom [od, do) uz rezervu ± 1 h.
        internal static bool PreklapaLekarski(OdsustvoRadnika o, DateTime od, DateTime @do)
        {
            if (o == null || o.CeoDan) return false;
            DateTime p = o.Od.Date + o.OdVreme.Value - TimeSpan.FromHours(LekarskiRezervaSati);
            DateTime k = o.Od.Date + o.DoVreme.Value + TimeSpan.FromHours(LekarskiRezervaSati);
            return od < k && @do > p;
        }

        // Lekarski u delu dana koji ne blokira smenu (ćelija dobija malu oznaku „LP“): tekst „Lekarski 09–11“ ili null.
        internal static string LekarskiUDeluDana(IEnumerable<OdsustvoRadnika> odsustva, DateTime dan)
        {
            if (odsustva == null) return null;
            OdsustvoRadnika o = odsustva.FirstOrDefault(x => x.Potvrdjeno && !x.CeoDan && x.Pokriva(dan));
            return o == null ? null : "Lekarski " + Sat(dan.Date + o.OdVreme.Value) + "–" + Sat(dan.Date + o.DoVreme.Value);
        }

        // Odsustvo na dan (za tekst i boju): prvo ceo dan, pa lekarski sa vremenom.
        internal static OdsustvoRadnika NaDan(IEnumerable<OdsustvoRadnika> odsustva, DateTime dan)
        {
            if (odsustva == null) return null;
            return odsustva.Where(o => o.Pokriva(dan)).OrderBy(o => o.Potvrdjeno ? 0 : 1).ThenBy(o => o.CeoDan ? 0 : 1).ThenByDescending(o => o.Od).ThenByDescending(o => o.IzvorID).FirstOrDefault();
        }

        internal static string NazivOdsustva(string kod)
        {
            switch (kod)
            {
                case "GO": return "Godišnji";
                case "SD": return "Slobodan";
                case "LP": return "Lekarski";
                case "BO": return "Bolovanje";
                case "OS": return "Ostalo";
                case Slava: return "Slava";
                case IstekaoLekarski: return "Istekao lekarski";
                case IstekaoPeriodicni: return "Istekao periodični";
                default: return null;
            }
        }

        // Vrsta u OP_Odsustvo (CK_OP_Odsustvo_Vrsta) ↔ kod.
        internal static string VrstaZaKod(string kod)
        {
            switch (kod)
            {
                case "GO": return "GODISNJI";
                case "SD": return "SLOBODAN";
                case "LP": return "LEKARSKI";
                case "BO": return "BOLOVANJE";
                default: return "OSTALO";
            }
        }

        // Provera unosa odsustva (pre upisa): period, vreme samo za lekarski jednog dana, bez preklapanja sa drugim odsustvom radnika.
        // izuzmiID = ID ručnog odsustva koje se menja. Vraća poruku greške ili null.
        internal static string ProveriOdsustvo(string kod, DateTime od, DateTime @do, TimeSpan? odVreme, TimeSpan? doVreme,
                                               IEnumerable<OdsustvoRadnika> postojeca, int? izuzmiID)
        {
            if (NazivOdsustva(kod) == null || kod == IstekaoLekarski || kod == IstekaoPeriodicni || kod == Slava) return "Nepoznata vrsta odsustva.";
            if (@do.Date < od.Date) return "Kraj odsustva je pre početka.";
            if (odVreme.HasValue != doVreme.HasValue) return "Za lekarski pregled u delu dana unesite i početak i kraj.";
            if (odVreme.HasValue)
            {
                if (kod != "LP") return "Vreme se unosi samo za lekarski pregled.";
                if (od.Date != @do.Date) return "Lekarski pregled sa vremenom traje jedan dan (Od = Do).";
                if (doVreme.Value <= odVreme.Value) return "Kraj lekarskog pregleda mora biti posle početka.";
            }
            if (postojeca != null)
                foreach (OdsustvoRadnika o in postojeca)
                {
                    if (izuzmiID.HasValue && o.Izvor == "PLANIRANJE" && o.IzvorID == izuzmiID.Value) continue;
                    if (!o.Potvrdjeno) continue;   // zahtevano (nepotvrđeno) ne smeta unosu
                    if (o.Izvor == IzvorSlave) continue;   // dan slave unutar godišnjeg / bolovanja ne smeta (ostaje neradni dan)

                    if (o.Od.Date <= @do.Date && o.Do.Date >= od.Date)
                        return "Preklapa se sa odsustvom " + (NazivOdsustva(o.Kod) ?? o.Kod).ToLowerInvariant() + " " + o.Od.ToString("dd.MM.yyyy.", Srpski) +
                               (o.Do.Date == o.Od.Date ? "" : " – " + o.Do.ToString("dd.MM.yyyy.", Srpski)) +
                               (o.Izvor == "PLANIRANJE" ? "" : " (kadrovska evidencija)") + ".";
                }
            return null;
        }

        // Tekst ćelije / kolone na Osoblju (isti kao planiranje.OP_fSmenaTekst): „D 07–19“, „N 19–07“, „D/N“, „Slobodan“, „Kod kuće“, „Otkazano“.
        internal static string Tekst(char tip, char praviloTip, char? varijanta, char status, DateTime? od, DateTime? @do)
        {
            if (status == Otkazano) return "Otkazano";
            if (praviloTip == 'I' && !varijanta.HasValue) return "D/N";
            if ((tip == 'D' || tip == 'N') && od.HasValue && @do.HasValue) return tip + " " + Sat(od.Value) + "–" + Sat(@do.Value);
            switch (tip)
            {
                case 'D': return "Dnevna";
                case 'N': return "Noćna";
                case 'S': return "Slobodan";
                case 'K': return "Kod kuće";
                case TurnusStavke.OdmorIzNocne: return "Odm. noć";
                default: return "Ostalo";
            }
        }

        internal static string Sat(DateTime t)
        {
            return t.Minute == 0 ? t.ToString("HH", CultureInfo.InvariantCulture) : t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        // OP_077: noćna se prikazuje na oba dana. Deo na danu početka („19–24“) ili null; nastavak na sledećem danu („00–07“) ili null.
        internal static string NocDanas(char tip, char status, string odsustvo, DateTime datum, DateTime? od, DateTime? @do)
        {
            if (tip != 'N' || status == Otkazano || odsustvo != null || !od.HasValue || !@do.HasValue || @do.Value.Date <= datum.Date) return null;
            return Sat(od.Value) + "–24";
        }

        internal static string NocOdJuce(char tip, char status, string odsustvo, DateTime datumJuce, DateTime? od, DateTime? @do)
        {
            if (tip != 'N' || status == Otkazano || odsustvo != null || !od.HasValue || !@do.HasValue || @do.Value.Date != datumJuce.Date.AddDays(1) || @do.Value <= @do.Value.Date) return null;
            return "00–" + Sat(@do.Value);
        }

        internal static string NazivStatusa(char s)
        {
            return s == Potvrdjeno ? "potvrđeno" : s == Otkazano ? "otkazano" : "planirano";
        }

        internal static string NazivUloge(char u)
        {
            return u == UlogaPlaner ? "planer" : u == UlogaRadnik ? "radnik" : "generator";
        }

        // ---------- Ograničenja nad stvarnim planom ----------

        // Prekršaji po danu smene (ključ = Datum smene). Isto značenje kao TurnusStavke.ProveriOgranicenja, ali na stvarnim datumima:
        //  MS: smena kojom prozor od BrojDana dana (koji se završava njenim danom) prelazi BrojSmena;
        //  MO: smena posle odmora kraćeg od Sati (preklapanje se javlja posebno);
        //  OP: smena posle dostignutog maksimuma (MS) sa odmorom kraćim od Sati; niz prekida odmor od najmanje Sati;
        //  MD: smena u čijem prozoru od 24 h (od njenog početka ili do njenog kraja) ima više od Sati h rada.
        // Otkazane smene se ne predaju (pozivalac ih izostavlja). Upozorenje ne zabranjuje izmenu.
        internal static Dictionary<DateTime, List<string>> ProveriPlan(IList<SmenaPlana> smene, IList<OgranicenjeTurnusa> ogranicenja)
        {
            var r = new Dictionary<DateTime, List<string>>();
            if (smene == null || smene.Count == 0 || ogranicenja == null || ogranicenja.Count == 0) return r;
            List<SmenaPlana> s = smene.OrderBy(x => x.Od).ThenBy(x => x.Datum).ToList();
            Action<DateTime, string> dodaj = (dan, poruka) =>
            {
                List<string> l;
                if (!r.TryGetValue(dan.Date, out l)) r[dan.Date] = l = new List<string>();
                if (!l.Contains(poruka)) l.Add(poruka);
            };
            List<OgranicenjeTurnusa> ms = ogranicenja.Where(o => o.Tip == "MS" && TurnusStavke.ProveriPravilo(o).Count == 0).ToList();

            for (int i = 1; i < s.Count; i++)
                if (s[i].Od < s[i - 1].Do)
                    dodaj(s[i].Datum, "Preklapa se sa smenom " + s[i - 1].Od.ToString("dd.MM. HH:mm", Srpski) + "–" + s[i - 1].Do.ToString("HH:mm", Srpski) + ".");

            foreach (OgranicenjeTurnusa o in ogranicenja)
            {
                if (TurnusStavke.ProveriPravilo(o).Count > 0) continue;
                string oznaka = TurnusStavke.Oznaka(o);
                switch (o.Tip)
                {
                    case "MS":
                        foreach (SmenaPlana x in s.Where(z => z.Broji))
                        {
                            DateTime prvi = x.Datum.Date.AddDays(1 - o.BrojDana.Value);
                            int n = s.Count(z => z.Broji && z.Datum.Date >= prvi && z.Datum.Date <= x.Datum.Date);
                            if (n > o.BrojSmena.Value)
                                dodaj(x.Datum, oznaka + ": od " + prvi.ToString("dd.MM.", Srpski) + " do " + x.Datum.ToString("dd.MM.", Srpski) + " " + n + " " +
                                               TurnusStavke.Mnozina(n, "smena", "smene", "smena") + " (najviše " + o.BrojSmena.Value + ").");
                        }
                        break;
                    case "MO":
                        for (int i = 1; i < s.Count; i++)
                        {
                            decimal odmor = Sati(s[i].Od - s[i - 1].Do);
                            if (odmor >= 0 && odmor < o.Sati.Value)
                                dodaj(s[i].Datum, oznaka + ": odmor posle smene " + s[i - 1].Od.ToString("dd.MM. HH:mm", Srpski) + " je " + TurnusStavke.Sati(odmor) + " h.");
                        }
                        break;
                    case "OP":
                        if (ms.Count == 0)
                        {
                            foreach (SmenaPlana x in s) dodaj(x.Datum, oznaka + ": za turnus nije čekirano MS, pa odmor posle maksimuma ne može da se proveri.");
                            break;
                        }
                        foreach (OgranicenjeTurnusa m in ms)
                            for (int i = 0; i + 1 < s.Count; i++)
                            {
                                if (!s[i].Broji) continue;
                                int u = 0;
                                for (int k = i; k >= 0 && s[k].Datum.Date > s[i].Datum.Date.AddDays(-m.BrojDana.Value); k--)
                                {
                                    if (k < i && Sati(s[k + 1].Od - s[k].Do) >= o.Sati.Value) break;
                                    if (s[k].Broji) u++;
                                }
                                if (u < m.BrojSmena.Value) continue;
                                decimal odmor = Sati(s[i + 1].Od - s[i].Do);
                                if (odmor < o.Sati.Value)
                                    dodaj(s[i + 1].Datum, oznaka + " (posle " + m.BrojSmena.Value + " " + TurnusStavke.Mnozina(m.BrojSmena.Value, "smene", "smene", "smena") + " u " +
                                                          m.BrojDana.Value + " dana): odmor posle " + s[i].Od.ToString("dd.MM.", Srpski) + " je " + TurnusStavke.Sati(odmor) + " h.");
                            }
                        break;
                    case "MD":
                        foreach (SmenaPlana a in s)
                            foreach (DateTime od in new[] { a.Od, a.Do.AddHours(-24) })
                            {
                                DateTime @do = od.AddHours(24);
                                double h = 0;
                                foreach (SmenaPlana b in s)
                                {
                                    DateTime x1 = b.Od < od ? od : b.Od, x2 = b.Do > @do ? @do : b.Do;
                                    if (x2 > x1) h += (x2 - x1).TotalHours;
                                }
                                decimal sati = Math.Round((decimal)h, 2);
                                if (sati > o.Sati.Value)
                                {
                                    dodaj(a.Datum, oznaka + ": " + TurnusStavke.Sati(sati) + " h rada u 24 h od " + od.ToString("dd.MM. HH:mm", Srpski) + ".");
                                    break;
                                }
                            }
                        break;
                }
            }
            return r;
        }

        private static decimal Sati(TimeSpan t)
        {
            return Math.Round((decimal)t.TotalHours, 2);
        }
    }
}
