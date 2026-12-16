using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Pravilo na nivou dana (OP_TurnusPraviloDan): stavka turnusa. Tip D dnevna, N noćna, S slobodan, K kod kuće, O ostalo,
    // R odmor iz noćne (OP_077: dan posle noćne 07–24, neradni ceo dan, nije smena, BrojDana 1),
    // I smena po izboru (dan ili noć: VarijantaA / VarijantaB su pravila tipa D ili N, Podrazumevana 'A' ili 'B').
    // Stavka zauzima BrojDana kalendarskih dana; dnevna i noćna počinju u svoje vreme prvog dana (noćna se završava sutradan).
    internal sealed class PraviloDana
    {
        internal int ID;
        internal string Naziv;
        internal char Tip;
        internal TimeSpan? Pocetak;
        internal decimal? TrajanjeH;
        internal int BrojDana = 1;
        internal bool Smena;            // broji se kao smena za mesečno pravilo
        internal string Opis;
        internal bool Aktivan = true;
        internal int? VarijantaAID;     // samo tip I
        internal int? VarijantaBID;
        internal char? Podrazumevana;   // 'A' ili 'B'
        internal PraviloDana VarijantaA; // povezano po ID (TurnusStavke.PoveziVarijante)
        internal PraviloDana VarijantaB;
        // Stavka turnusa (OP_065): redni broj u turnusu (1…N, 0 = pravilo iz šifarnika) i „jednom u periodu“ (OP_TurnusStavka.JednomUPeriodu).
        internal int Redni;
        internal bool JednomUPeriodu;

        // Kopija za stavku turnusa / šablon perioda (varijante ostaju povezane na pravila iz šifarnika).
        internal PraviloDana Kopija() { return (PraviloDana)MemberwiseClone(); }

        internal bool Radna { get { return Tip == 'D' || Tip == 'N'; } }
        internal bool Izbor { get { return Tip == 'I'; } }
        internal bool SaVremenom { get { return Pocetak.HasValue && TrajanjeH.HasValue && TrajanjeH.Value > 0; } }
        // Stavka tipa I se uvek broji kao jedna smena.
        internal bool BrojiSe { get { return Smena || Izbor; } }
    }

    // Stavka postavljena u vreme (dijagram): radna od–do ili ceo dan / više celih dana.
    internal sealed class IntervalTurnusa
    {
        internal int RB;
        internal char Tip;
        internal string Naziv;
        internal DateTime Od;
        internal DateTime Do;
        internal bool CeoDan;
        internal bool Izbor;            // smena po izboru (crta se šrafirano, oznaka „D/N“)
        internal char Varijanta;        // 'A' / 'B' za izbor, inače '\0'
        internal string Opis;           // za izbor: obe varijante (tooltip)
    }

    // Polja starog modela OP_Turnus (generator smena čita Obrazac / DanaRada / DanaOdmora / Pocetak / TrajanjeMin / Nocna),
    // izračunata iz stavki pri čuvanju.
    internal sealed class ObrazacIzStavki
    {
        internal string Obrazac;        // npr. D,N,-,-; null kad je ciklus duži od 31 dana
        internal TimeSpan Pocetak;
        internal int TrajanjeMin;
        internal int DanaRada;
        internal int DanaOdmora;
        internal bool Nocna;
        internal string Razlog;         // null = postojeći generator smena prati stavke tačno; inače zašto ne
    }

    // Ograničenje turnusa (OP_TurnusOgranicenje).
    //  MS = najviše BrojSmena smena u bilo kojih BrojDana uzastopnih dana (klizni prozor);
    //  OP = posle dostignutog maksimuma (MS istog turnusa) obavezan odmor od Sati h;
    //  MO = najmanji odmor između kraja jedne i početka sledeće smene, Sati h;
    //  MD = najviše Sati h rada u bilo kojih 24 h.
    internal sealed class OgranicenjeTurnusa
    {
        internal int ID;
        internal string Naziv;
        internal string Tip;
        internal int? BrojSmena;
        internal int? BrojDana;
        internal decimal? Sati;
        internal string Opis;
        internal bool Aktivan = true;
    }

    // Turnus kao niz stavki (pravila na nivou dana) koji se ponavlja. Logika bez UI-ja: forma Turnusi i provera OP_004 (stavke 24 i 31)
    // koriste isto pravilo brojanja smena.
    internal static class TurnusStavke
    {
        internal const string Tipovi = "DNISKOR";
        internal const char OdmorIzNocne = 'R';
        internal static readonly string[] TipoviOgranicenja = { "MS", "OP", "MO", "MD" };
        internal const int NajviseDanaStavke = 31;
        private const int NajvisePoruka = 8;
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private static readonly DateTime Nula = new DateTime(2000, 1, 3);

        internal static string NazivTipa(char tip)
        {
            switch (tip)
            {
                case 'D': return "Dnevna";
                case 'N': return "Noćna";
                case 'I': return "Dan ili noć";
                case 'S': return "Slobodan";
                case 'K': return "Kod kuće";
                case 'O': return "Ostalo";
                case OdmorIzNocne: return "Odmor iz noćne";
                default: return tip.ToString();
            }
        }

        internal static string NazivTipaOgranicenja(string tip)
        {
            switch (tip)
            {
                case "MS": return "Najviše smena u danima";
                case "OP": return "Odmor posle maksimuma";
                case "MO": return "Najmanji odmor između smena";
                case "MD": return "Najviše sati rada u 24 h";
                default: return tip ?? "";
            }
        }

        // Kratka oznaka tipa u ćeliji (gantogram, kalendar, dijagram): R = „ON“ (odmor iz noćne), ostali tip slovom.
        internal static string Oznaka(char tip)
        {
            return tip == OdmorIzNocne ? "ON" : tip.ToString();
        }

        // Tip smene stavke (izbor: podrazumevana varijanta), za brojanje noćne po pola.
        private static char TipSmene(PraviloDana p)
        {
            if (!p.Izbor) return p.Tip;
            PraviloDana v = Varijanta(p, PodrazumevanaOznaka(p));
            return v != null && v.Radna ? v.Tip : 'O';
        }

        // OP_077: noćne stavke (N, i izbor sa podrazumevanom noćnom) iza kojih (u krug) ne stoji „Odmor iz noćne“ (R) – redni brojevi.
        // Upozorenje pri čuvanju turnusa i OP_004 (provera 61); nije zabrana.
        internal static List<int> NocneBezOdmora(IList<PraviloDana> stavke)
        {
            var l = new List<int>();
            if (stavke == null || stavke.Count == 0) return l;
            for (int i = 0; i < stavke.Count; i++)
            {
                if (TipSmene(stavke[i]) != 'N' || stavke[i].JednomUPeriodu) continue;
                PraviloDana sled = stavke[(i + 1) % stavke.Count];
                if (sled.Tip != OdmorIzNocne) l.Add(RB(stavke, i));
            }
            return l;
        }

        // ---------- Smena po izboru ----------

        // Varijante A/B (po ID) se povezuju sa pravilima iz istog šifarnika.
        internal static void PoveziVarijante(IDictionary<int, PraviloDana> pravila)
        {
            foreach (PraviloDana p in pravila.Values)
            {
                PraviloDana a = null, b = null;
                if (p.Izbor && p.VarijantaAID.HasValue) pravila.TryGetValue(p.VarijantaAID.Value, out a);
                if (p.Izbor && p.VarijantaBID.HasValue) pravila.TryGetValue(p.VarijantaBID.Value, out b);
                p.VarijantaA = a;
                p.VarijantaB = b;
            }
        }

        private static PraviloDana Varijanta(PraviloDana p, char ab)
        {
            return ab == 'B' ? p.VarijantaB : p.VarijantaA;
        }

        internal static char PodrazumevanaOznaka(PraviloDana p)
        {
            return p.Podrazumevana == 'B' ? 'B' : 'A';
        }

        private static char DrugaOznaka(char ab)
        {
            return ab == 'B' ? 'A' : 'B';
        }

        // Varijante koje stavka može da ima u vremenu: D/N sa vremenom = jedna (oznaka '\0'); I = A i B (one koje imaju vreme).
        private static List<KeyValuePair<char, PraviloDana>> Varijante(PraviloDana p)
        {
            var l = new List<KeyValuePair<char, PraviloDana>>();
            if (p.Radna && p.SaVremenom) l.Add(new KeyValuePair<char, PraviloDana>('\0', p));
            else if (p.Izbor)
                foreach (char ab in new[] { 'A', 'B' })
                {
                    PraviloDana v = Varijanta(p, ab);
                    if (v != null && v.Radna && v.SaVremenom) l.Add(new KeyValuePair<char, PraviloDana>(ab, v));
                }
            return l;
        }

        // Stavke sa izborom zamenjenim izabranom varijantom (podrazumevana ili druga); I bez varijante ostaje I bez vremena.
        internal static List<PraviloDana> Razresi(IList<PraviloDana> stavke, bool drugaVarijanta = false)
        {
            var l = new List<PraviloDana>();
            foreach (PraviloDana p in stavke)
            {
                if (!p.Izbor) { l.Add(p); continue; }
                char ab = PodrazumevanaOznaka(p);
                if (drugaVarijanta) ab = DrugaOznaka(ab);
                PraviloDana v = Varijanta(p, ab);
                l.Add(v == null ? p : new PraviloDana
                {
                    ID = p.ID, Naziv = p.Naziv, Tip = v.Tip, Pocetak = v.Pocetak, TrajanjeH = v.TrajanjeH,
                    BrojDana = 1, Smena = true, Aktivan = p.Aktivan, Redni = p.Redni, JednomUPeriodu = p.JednomUPeriodu
                });
            }
            return l;
        }

        // ---------- Period turnusa (stavka jednom u periodu, OP_065) ----------

        // Redni broj stavke i u listi (šablon ponavlja stavke; Redni = mesto u turnusu).
        internal static int RB(IList<PraviloDana> stavke, int i)
        {
            return stavke[i].Redni > 0 ? stavke[i].Redni : i + 1;
        }

        // Stavke turnusa sa rednim brojem (kopije; varijante ostaju povezane).
        internal static List<PraviloDana> SaRednim(IEnumerable<PraviloDana> stavke)
        {
            var l = new List<PraviloDana>();
            foreach (PraviloDana p in stavke)
            {
                PraviloDana k = p.Kopija();
                k.Redni = l.Count + 1;
                l.Add(k);
            }
            return l;
        }

        // Šablon perioda: turnus bez stavke „jednom u periodu“ ostaje kakav jeste (ciklus = zbir dana stavki). Inače period = BrojDana
        // mesečnog pravila: prvo sve stavke redom (jednom-stavke samo tada), pa se ostale stavke ponavljaju dok se ne popuni period; poslednja
        // se skraćuje. Posle perioda kreće ponovo od RB 1, pa je ciklus šablona = period. Primer (30): D, N, S, K×10, pa D, N, S … do 30. dana.
        // Neispravan period (ProveriPeriod) daje šablon koliko može: bez perioda ili bez stavke koja se ponavlja – samo prvi prolaz.
        internal static List<PraviloDana> SablonPerioda(IList<PraviloDana> stavke, int? periodDana)
        {
            if (stavke == null) return new List<PraviloDana>();
            if (!stavke.Any(s => s.JednomUPeriodu) || !periodDana.HasValue || periodDana.Value <= 0) return stavke.ToList();
            int period = periodDana.Value, dana = 0;
            var l = new List<PraviloDana>();
            Func<PraviloDana, int, bool> dodaj = (s, i) =>
            {
                if (dana >= period) return false;
                PraviloDana k = s.Kopija();
                if (k.Redni <= 0) k.Redni = i + 1;
                int d = Math.Max(1, s.BrojDana);
                if (dana + d > period) k.BrojDana = period - dana;   // poslednja stavka perioda se skraćuje
                dana += Math.Max(1, k.BrojDana);
                l.Add(k);
                return true;
            };
            for (int i = 0; i < stavke.Count; i++) if (!dodaj(stavke[i], i)) break;
            var ponavljaju = stavke.Select((s, i) => new { s, i }).Where(x => !x.s.JednomUPeriodu).ToList();
            if (ponavljaju.Count == 0) return l;
            while (dana < period)
                foreach (var x in ponavljaju)
                    if (!dodaj(x.s, x.i)) break;
            return l;
        }

        internal static bool ImaJednom(IList<PraviloDana> stavke)
        {
            return stavke != null && stavke.Any(s => s.JednomUPeriodu);
        }

        // Greške perioda (sprečavaju čuvanje): turnus sa stavkom jednom traži mesečno pravilo, zbir dana jednom-stavki manji od perioda i bar
        // jednu stavku koja se ponavlja. Prazno = u redu (i za turnus bez stavke jednom).
        internal static List<string> ProveriPeriod(IList<PraviloDana> stavke, int? periodDana)
        {
            var g = new List<string>();
            if (!ImaJednom(stavke)) return g;
            if (!periodDana.HasValue || periodDana.Value <= 0) { g.Add("Stavka „jednom u periodu“ traži mesečno pravilo (period = njegov broj dana)."); return g; }
            int jednom = stavke.Where(s => s.JednomUPeriodu).Sum(s => Math.Max(1, s.BrojDana));
            if (jednom >= periodDana.Value)
                g.Add("Stavke „jednom u periodu“ zauzimaju " + jednom + " " + Mnozina(jednom, "dan", "dana", "dana") + ", a period ima " + periodDana.Value +
                      " – zbir mora biti manji od perioda.");
            if (!stavke.Any(s => !s.JednomUPeriodu)) g.Add("Turnus sa stavkom „jednom u periodu“ mora imati bar jednu stavku koja se ponavlja.");
            return g;
        }

        // „Period 30 dana: 10 kod kuće + 20 dana smena (14 smena, minimum 15)“; null za turnus bez stavke jednom.
        internal static string OpisPerioda(IList<PraviloDana> stavke, int? periodDana, int? minimum)
        {
            if (!ImaJednom(stavke) || !periodDana.HasValue || periodDana.Value <= 0) return null;
            int p = periodDana.Value;
            var jednom = stavke.Where(s => s.JednomUPeriodu).ToList();
            int danaJednom = jednom.Sum(s => Math.Max(1, s.BrojDana));
            string deo = string.Join(" + ", jednom.GroupBy(s => s.Tip).Select(gr =>
            {
                int d = gr.Sum(s => Math.Max(1, s.BrojDana));
                return d + " " + (gr.Key == 'K' ? "kod kuće" : gr.Key == 'S' ? Mnozina(d, "slobodan", "slobodna", "slobodnih") : NazivTipa(gr.Key).ToLower(Srpski));
            }).ToArray());
            int smena = BrojSmena(SablonPerioda(stavke, p), p);
            int ostalo = Math.Max(0, p - danaJednom);
            return "Period " + p + " " + Mnozina(p, "dan", "dana", "dana") + ": " + deo + " + " + ostalo + " " + Mnozina(ostalo, "dan", "dana", "dana") + " smena (" +
                   smena + " " + Mnozina(smena, "smena", "smene", "smena") + (minimum.HasValue ? ", minimum " + minimum.Value : "") + ").";
        }

        // ---------- Ciklus i broj smena ----------

        // Dužina ciklusa u danima: zbir BrojDana svih stavki.
        internal static int CiklusDana(IList<PraviloDana> stavke)
        {
            return stavke == null ? 0 : stavke.Sum(s => Math.Max(1, s.BrojDana));
        }

        // Dan ciklusa (od 0) u kome počinje svaka stavka.
        internal static int[] PocetniDani(IList<PraviloDana> stavke)
        {
            var d = new int[stavke.Count];
            int pomak = 0;
            for (int i = 0; i < stavke.Count; i++)
            {
                d[i] = pomak;
                pomak += Math.Max(1, stavke[i].BrojDana);
            }
            return d;
        }

        // Broj smena u prvih brojDana dana kada se ciklus ponavlja od 1. dana: svaka stavka sa Smena = 1 (i svaka stavka po izboru)
        // broji se jednom, prvog dana na koji pada (isto pravilo kao OP_004, stavka 24).
        internal static int BrojSmena(IList<PraviloDana> stavke, int brojDana)
        {
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0 || brojDana <= 0) return 0;
            int[] pocetak = PocetniDani(stavke);
            int broj = 0;
            for (int i = 0; i < stavke.Count; i++)
                if (stavke[i].BrojiSe && pocetak[i] < brojDana)
                    broj += (brojDana - 1 - pocetak[i]) / ciklus + 1;
            return broj;
        }

        // Broj smena turnusa u kalendarskom mesecu od danaUMesecu dana (KP-26-12-14), mesec počinje prvom stavkom. Turnus sa stavkom
        // „jednom u periodu“ (blok kod kuće, jedan po kalendarskom mesecu – KodKuce): stavke jednom jednom u mesecu, ostali dani su osnovni
        // ciklus (stavke koje se ponavljaju); inače ciklus svih stavki. Isto računa OP_004, provera 24.
        // OP_077: noćna se broji kao 0,5 u danu početka i 0,5 u sledećem danu (kao u evidenciji). Mesec usred ponavljanja: noćna poslednjeg
        // dana prethodnog ciklusa (saPrethodnim) ulazi sa 0,5 u 1. dan, a noćna poslednjeg dana meseca sa 0,5.
        internal static decimal BrojSmenaPoDanima(IList<PraviloDana> stavke, int brojDana, bool saPrethodnim)
        {
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0 || brojDana <= 0) return 0;
            int[] pocetak = PocetniDani(stavke);
            decimal broj = 0;
            for (int i = 0; i < stavke.Count; i++)
            {
                if (!stavke[i].BrojiSe) continue;
                bool noc = TipSmene(stavke[i]) == 'N';
                for (int d = pocetak[i] - (saPrethodnim ? ciklus : 0); d < brojDana; d += ciklus)
                {
                    if (!noc) { if (d >= 0) broj += 1; continue; }
                    if (d >= 0) broj += 0.5m;
                    if (d + 1 >= 0 && d + 1 < brojDana) broj += 0.5m;
                }
            }
            return broj;
        }

        internal static decimal SmenaUMesecu(IList<PraviloDana> osnovne, int danaUMesecu)
        {
            if (osnovne == null || osnovne.Count == 0 || danaUMesecu <= 0) return 0;
            if (!ImaJednom(osnovne)) return BrojSmenaPoDanima(osnovne, danaUMesecu, true);
            List<PraviloDana> jednom = osnovne.Where(s => s.JednomUPeriodu).ToList();
            List<PraviloDana> ciklus = osnovne.Where(s => !s.JednomUPeriodu).ToList();
            int blok = jednom.Sum(s => Math.Max(1, s.BrojDana));
            return jednom.Count(s => s.BrojiSe) + BrojSmenaPoDanima(ciklus, Math.Max(0, danaUMesecu - blok), false);
        }

        // „15“, „15,5“ i reč: „15,5 smena“, „2 smene“.
        internal static string BrojSmenaTekst(decimal n)
        {
            string broj = n.ToString("0.#", Srpski);
            if (n != Math.Floor(n)) return broj + " smena";
            return broj + " " + Mnozina((int)n, "smena", "smene", "smena");
        }

        // Tab Pravila: „U mesecu: 30 dana – 13 smena, 31 dan – 14 smena (minimum 15) – manje od minimuma.“ (jedan broj kada su isti).
        // Minimum = BrojSmena mesečnog pravila za ceo mesec (TurnusPlan.MesecniMinimum bez umanjenja). ispod = bar jedan mesec ispod minimuma.
        internal static string OpisMeseca(IList<PraviloDana> osnovne, int brojSmenaPravila, out bool ispod)
        {
            decimal s30 = SmenaUMesecu(osnovne, 30), s31 = SmenaUMesecu(osnovne, 31);
            int min30 = TurnusPlan.MesecniMinimum(brojSmenaPravila, 30, 30, 0), min31 = TurnusPlan.MesecniMinimum(brojSmenaPravila, 31, 31, 0);
            ispod = s30 < min30 || s31 < min31;
            string broj = s30 == s31 ? BrojSmenaTekst(s30)
                : "30 dana – " + BrojSmenaTekst(s30) + ", 31 dan – " + BrojSmenaTekst(s31);
            return "U mesecu: " + broj + " (minimum " + min31 + ") " + (ispod ? "– manje od minimuma." : "✓");
        }

        // ---------- Dijagram ----------

        // Stavke postavljene u vreme od dana pocetak (ciklus se ponavlja unapred, pre početka nema ništa),
        // samo one koje seku [periodOd, periodDo). Stavka po izboru: podrazumevana varijanta (ili druga, drugaVarijanta = true).
        internal static IEnumerable<IntervalTurnusa> Intervali(IList<PraviloDana> stavke, DateTime pocetak, DateTime periodOd, DateTime periodDo, bool drugaVarijanta = false)
        {
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0 || periodDo <= periodOd) yield break;
            int[] dan = PocetniDani(stavke);
            DateTime start = pocetak.Date;
            long k = Math.Max(0, (long)Math.Floor((periodOd - start).TotalDays / ciklus) - 1);
            for (; ; k++)
            {
                DateTime ciklusOd = start.AddDays(k * ciklus);
                if (ciklusOd >= periodDo) yield break;
                for (int i = 0; i < stavke.Count; i++)
                {
                    PraviloDana s = stavke[i];
                    DateTime prvi = ciklusOd.AddDays(dan[i]);
                    var iv = new IntervalTurnusa { RB = RB(stavke, i), Tip = s.Tip, Naziv = s.Naziv };
                    PraviloDana vreme = s;
                    if (s.Izbor)
                    {
                        char ab = PodrazumevanaOznaka(s);
                        if (drugaVarijanta) ab = DrugaOznaka(ab);
                        iv.Izbor = true;
                        iv.Varijanta = ab;
                        iv.Opis = OpisIzbora(s);
                        vreme = Varijanta(s, ab);
                        if (vreme != null && vreme.Radna) iv.Tip = vreme.Tip;
                    }
                    if (vreme != null && vreme.SaVremenom && (vreme.Radna || !s.Izbor))
                    {
                        iv.Od = prvi + vreme.Pocetak.Value;
                        iv.Do = iv.Od.AddMinutes((double)(vreme.TrajanjeH.Value * 60m));
                    }
                    else
                    {
                        iv.Od = prvi;
                        iv.Do = prvi.AddDays(Math.Max(1, s.BrojDana));
                        iv.CeoDan = true;
                    }
                    if (iv.Do <= periodOd || iv.Od >= periodDo) continue;
                    yield return iv;
                }
            }
        }

        // „A: 12h dan 07:00–19:00 (podrazumevana) / B: 12h noć 19:00–07:00 (sutradan)“
        internal static string OpisIzbora(PraviloDana p)
        {
            if (p == null || !p.Izbor) return "";
            char pod = PodrazumevanaOznaka(p);
            var delovi = new List<string>();
            foreach (char ab in new[] { 'A', 'B' })
            {
                PraviloDana v = Varijanta(p, ab);
                delovi.Add(ab + ": " + (v == null ? "nije izabrana" : v.Naziv + " " + OpisVremena(v)) + (ab == pod ? " (podrazumevana)" : ""));
            }
            return string.Join(" / ", delovi.ToArray());
        }

        // ---------- Pojave smena u razvijenom ciklusu (provere) ----------

        // Smena na danu Dan (može biti van [0, ciklus) – prethodni / sledeći ciklus) sa svim mogućim varijantama.
        private sealed class Pojava
        {
            internal int Stavka;        // indeks stavke
            internal int Dan;           // dan od početka ciklusa 0 (može biti negativan)
            internal bool Broji;        // broji se kao smena (MS)
            internal bool Izbor;
            internal List<KeyValuePair<char, PraviloDana>> Var;

            internal DateTime Od(int j) { return Nula.AddDays(Dan) + Var[j].Value.Pocetak.Value; }
            internal DateTime Do(int j) { return Od(j).AddMinutes((double)(Var[j].Value.TrajanjeH.Value * 60m)); }
        }

        // Pojave radnih stavki (D/N sa vremenom i stavke po izboru) sa početnim danom u [odDana, doDana).
        private static List<Pojava> Pojave(IList<PraviloDana> stavke, int odDana, int doDana)
        {
            var l = new List<Pojava>();
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0) return l;
            int[] dan = PocetniDani(stavke);
            var varijante = stavke.Select(Varijante).ToList();
            int k0 = (int)Math.Floor(odDana / (double)ciklus) - 1;
            for (int k = k0; k * ciklus < doDana; k++)
                for (int i = 0; i < stavke.Count; i++)
                {
                    int d = k * ciklus + dan[i];
                    if (d < odDana || d >= doDana || varijante[i].Count == 0) continue;
                    l.Add(new Pojava { Stavka = i, Dan = d, Broji = stavke[i].BrojiSe, Izbor = stavke[i].Izbor, Var = varijante[i] });
                }
            return l.OrderBy(p => p.Dan).ThenBy(p => p.Stavka).ToList();
        }

        private static int Mod(int a, int m)
        {
            return ((a % m) + m) % m;
        }

        // „dan 2 noćna“; dan je dan ciklusa (1…C), uz „(sledeći ciklus)“ kada pojava pripada sledećem ciklusu u odnosu na prvu.
        private static string OpisPojave(Pojava p, int j, int ciklus, int ciklusPrve)
        {
            string t = "dan " + (Mod(p.Dan, ciklus) + 1) + " " + NazivTipa(p.Var[j].Value.Tip).ToLower(Srpski);
            int c = (int)Math.Floor(p.Dan / (double)ciklus);
            if (c > ciklusPrve) t += " (sledeći ciklus)";
            return t;
        }

        // Rečenica za kombinaciju: „ako je dan 2 noćna, a dan 3 dnevna, odmor je 0 h“ (sa izborom),
        // „dan 2 noćna i dan 3 dnevna: odmor je 0 h“ (bez izbora).
        private static string Kombinacija(IList<KeyValuePair<Pojava, int>> pojave, int ciklus, string rezultat)
        {
            if (pojave.Count == 0) return rezultat;
            int prvi = (int)Math.Floor(pojave[0].Key.Dan / (double)ciklus);
            List<string> delovi = pojave.Select(x => OpisPojave(x.Key, x.Value, ciklus, prvi)).ToList();
            bool izbor = pojave.Any(x => x.Key.Izbor);
            string spoj = izbor ? ", a " : " i ";
            string lista = delovi.Count == 1 ? delovi[0]
                : string.Join(", ", delovi.Take(delovi.Count - 1).ToArray()) + spoj + delovi[delovi.Count - 1];
            return izbor ? "ako je " + lista + ", " + rezultat : lista + ": " + rezultat;
        }

        // Sve kombinacije varijanti za listu pojava (proizvod broja varijanti).
        private static IEnumerable<int[]> Kombinacije(IList<Pojava> pojave)
        {
            var izbor = new int[pojave.Count];
            while (true)
            {
                yield return (int[])izbor.Clone();
                int i = 0;
                while (i < pojave.Count)
                {
                    izbor[i]++;
                    if (izbor[i] < pojave[i].Var.Count) break;
                    izbor[i] = 0;
                    i++;
                }
                if (i == pojave.Count) yield break;
            }
        }

        // Odmor između pojava a i b (b posle a) za najgoru kombinaciju varijanti: najmanji razmak b.Od − a.Do.
        private static decimal NajmanjiOdmor(Pojava a, Pojava b, out int ja, out int jb)
        {
            ja = jb = 0;
            double naj = double.MaxValue;
            for (int x = 0; x < a.Var.Count; x++)
                for (int y = 0; y < b.Var.Count; y++)
                {
                    double h = (b.Od(y) - a.Do(x)).TotalHours;
                    if (h < naj) { naj = h; ja = x; jb = y; }
                }
            return Math.Round((decimal)naj, 2);
        }

        // Upozorenja: radna stavka počinje pre nego što se prethodna radna stavka završila (i preko granice ciklusa),
        // za najgoru kombinaciju varijanti stavki po izboru.
        internal static List<string> Preklapanja(IList<PraviloDana> stavke)
        {
            var poruke = new List<string>();
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0) return poruke;
            List<Pojava> pojave = Pojave(stavke, -ciklus - 2, 2 * ciklus + 3);
            var vec = new HashSet<string>();
            for (int i = 0; i < pojave.Count; i++)
            {
                Pojava a = pojave[i];
                if (a.Dan < 0 || a.Dan >= ciklus) continue;
                for (int k = i + 1; k < pojave.Count && pojave[k].Dan - a.Dan <= 2; k++)
                {
                    Pojava b = pojave[k];
                    int ja, jb;
                    decimal odmor = NajmanjiOdmor(a, b, out ja, out jb);
                    if (odmor >= 0 || !vec.Add(RB(stavke, a.Stavka) + "-" + RB(stavke, b.Stavka))) continue;
                    string tekst = "Stavka " + RB(stavke, b.Stavka) + " (" + stavke[b.Stavka].Naziv + ") počinje " + Sati(-odmor) + " h pre kraja stavke " + RB(stavke, a.Stavka) +
                                   " (" + stavke[a.Stavka].Naziv + ")";
                    if (a.Izbor || b.Izbor)
                        tekst += " – " + Kombinacija(new[] { new KeyValuePair<Pojava, int>(a, ja), new KeyValuePair<Pojava, int>(b, jb) }, ciklus, "preklapaju se");
                    poruke.Add(tekst + ".");
                }
            }
            return poruke;
        }

        // ---------- Ograničenja ----------

        // Provera čekiranih ograničenja kroz ponovljen ciklus (najmanje 2 ciklusa ili 31 dan, i ceo najduži prozor MS):
        // svaka stavka po izboru može u svakom ciklusu biti druga varijanta, pa se za svaki par susednih smena (MO, OP) i svaki
        // prozor od 24 h (MD) uzima najgora kombinacija varijanti; MS ne zavisi od varijante (izbor je jedna smena svog dana).
        // Prazna lista = sva ograničenja su ispunjena.
        internal static List<string> ProveriOgranicenja(IList<PraviloDana> stavke, IList<OgranicenjeTurnusa> ogranicenja)
        {
            var poruke = new List<string>();
            int ciklus = CiklusDana(stavke);
            if (ciklus <= 0 || ogranicenja == null || ogranicenja.Count == 0) return poruke;
            List<OgranicenjeTurnusa> ms = ogranicenja.Where(o => o.Tip == "MS" && o.BrojSmena.HasValue && o.BrojDana.HasValue).ToList();
            int prozor = ms.Count == 0 ? 1 : ms.Max(o => o.BrojDana.Value);
            int duzina = Math.Max(Math.Max(2 * ciklus, 31), ciklus + prozor + 1);
            // Jedan ciklus pre (smene koje utiču na prve dane) i razvijeno unapred dovoljno za sve prozore.
            List<Pojava> pojave = Pojave(stavke, -ciklus - 2, duzina + ciklus + 2);

            foreach (OgranicenjeTurnusa o in ogranicenja)
            {
                List<string> greske = ProveriPravilo(o);
                if (greske.Count > 0) { poruke.Add(Oznaka(o) + ": " + greske[0]); continue; }
                switch (o.Tip)
                {
                    case "MS": poruke.AddRange(ProveriMS(o, pojave, ciklus)); break;
                    case "MO": poruke.AddRange(ProveriMO(o, pojave, ciklus)); break;
                    case "MD": poruke.AddRange(ProveriMD(o, pojave, ciklus)); break;
                    case "OP":
                        if (ms.Count == 0) poruke.Add(Oznaka(o) + ": za turnus nije čekirano ograničenje MS (najviše smena u danima), pa odmor posle maksimuma ne može da se proveri.");
                        else foreach (OgranicenjeTurnusa m in ms) poruke.AddRange(ProveriOP(o, m, pojave, ciklus));
                        break;
                }
            }
            if (poruke.Count > NajvisePoruka)
            {
                int vise = poruke.Count - NajvisePoruka + 1;
                poruke = poruke.Take(NajvisePoruka - 1).ToList();
                poruke.Add("… i još " + vise + " " + Mnozina(vise, "prekršaj", "prekršaja", "prekršaja") + ".");
            }
            return poruke;
        }

        // „MO 12 h“, „MS 6 u 7 dana“, „OP 24 h“, „MD 12 h“
        internal static string Oznaka(OgranicenjeTurnusa o)
        {
            if (o.Tip == "MS") return "MS " + (o.BrojSmena.HasValue ? o.BrojSmena.Value.ToString(CultureInfo.InvariantCulture) : "?") + " u " +
                                      (o.BrojDana.HasValue ? o.BrojDana.Value + " " + Mnozina(o.BrojDana.Value, "dan", "dana", "dana") : "? dana");
            return o.Tip + " " + (o.Sati.HasValue ? Sati(o.Sati.Value) : "?") + " h";
        }

        // Broj smena (stavke koje se broje) sa početnim danom u [w, w + dana).
        private static List<Pojava> UProzoru(List<Pojava> pojave, int w, int dana)
        {
            return pojave.Where(p => p.Broji && p.Dan >= w && p.Dan < w + dana).ToList();
        }

        private static IEnumerable<string> ProveriMS(OgranicenjeTurnusa o, List<Pojava> pojave, int ciklus)
        {
            int dana = o.BrojDana.Value, najvise = o.BrojSmena.Value;
            int naj = -1, najW = 0, prozora = 0;
            for (int w = 0; w < ciklus; w++)
            {
                int n = UProzoru(pojave, w, dana).Count;
                if (n <= najvise) continue;
                prozora++;
                if (n > naj) { naj = n; najW = w; }
            }
            if (prozora == 0) yield break;
            int doDana = najW + dana - 1;
            string dani = "od dana " + (najW + 1) + " do dana " + (Mod(doDana, ciklus) + 1) + (doDana >= ciklus ? " (sledeći ciklus)" : "");
            yield return Oznaka(o) + ": " + dani + " ima " + naj + " " + Mnozina(naj, "smenu", "smene", "smena") + " (najviše " + najvise + ")" +
                         (prozora > 1 ? "; prekoračenje u " + prozora + " od " + ciklus + " prozora ciklusa." : ".");
        }

        private static IEnumerable<string> ProveriMO(OgranicenjeTurnusa o, List<Pojava> pojave, int ciklus)
        {
            var vec = new HashSet<string>();
            for (int i = 0; i + 1 < pojave.Count; i++)
            {
                Pojava a = pojave[i], b = pojave[i + 1];
                if (a.Dan < 0 || a.Dan >= ciklus) continue;
                int ja, jb;
                decimal odmor = NajmanjiOdmor(a, b, out ja, out jb);
                if (odmor < 0 || odmor >= o.Sati.Value || !vec.Add(a.Stavka + "-" + b.Stavka)) continue;   // preklapanje se javlja posebno
                yield return Oznaka(o) + ": " + Kombinacija(new[] { new KeyValuePair<Pojava, int>(a, ja), new KeyValuePair<Pojava, int>(b, jb) }, ciklus,
                                                            "odmor je " + Sati(odmor) + " h") + ".";
            }
        }

        // OP: posle prozora (MS) u kome je dostignut maksimum, razmak od kraja poslednje smene u prozoru do sledeće smene >= Sati.
        private static IEnumerable<string> ProveriOP(OgranicenjeTurnusa o, OgranicenjeTurnusa ms, List<Pojava> pojave, int ciklus)
        {
            // Maksimum je dostignut na smeni s kada prozor od BrojDana dana koji se završava danom smene s ima najmanje BrojSmena smena
            // iz istog niza: niz prekida odmor od najmanje Sati h (taj odmor je već „obavezan odmor“, pa se smene pre njega ne broje).
            // Inače bi kod 6 radnih + 1 slobodnog svaki prozor imao 6 smena i tražilo bi se 24 h posle svake smene.
            // Za odmor u nizu i posle maksimuma uzima se najgora kombinacija varijanti. Jedna poruka: najkraći odmor i broj prekršaja.
            int dana = ms.BrojDana.Value, prekrsaja = 0;
            decimal naj = decimal.MaxValue;
            KeyValuePair<Pojava, int>[] najPar = null;
            for (int i = 0; i + 1 < pojave.Count; i++)
            {
                Pojava s = pojave[i];
                if (s.Dan < 0 || s.Dan >= ciklus || !s.Broji) continue;
                int u = 0, ja, jb;
                for (int k = i; k >= 0 && pojave[k].Dan > s.Dan - dana; k--)
                {
                    if (k < i && NajmanjiOdmor(pojave[k], pojave[k + 1], out ja, out jb) >= o.Sati.Value) break;
                    if (pojave[k].Broji) u++;
                }
                if (u < ms.BrojSmena.Value) continue;
                Pojava sled = pojave[i + 1];
                decimal odmor = NajmanjiOdmor(s, sled, out ja, out jb);
                if (odmor >= o.Sati.Value) continue;
                prekrsaja++;
                if (odmor < naj) { naj = odmor; najPar = new[] { new KeyValuePair<Pojava, int>(s, ja), new KeyValuePair<Pojava, int>(sled, jb) }; }
            }
            if (najPar == null) yield break;
            yield return Oznaka(o) + " (posle " + ms.BrojSmena.Value + " " + Mnozina(ms.BrojSmena.Value, "smene", "smene", "smena") + " u " + dana + " " +
                         Mnozina(dana, "dan", "dana", "dana") + "): " + Kombinacija(najPar, ciklus, "odmor je " + Sati(naj) + " h") +
                         (prekrsaja > 1 ? "; prekršaj posle " + prekrsaja + " " + Mnozina(prekrsaja, "smene", "smena", "smena") + " ciklusa." : ".");
        }

        // MD: najviše Sati h rada u bilo kojih 24 h. Najveći zbir se postiže kada prozor počinje na početku neke smene ili se završava
        // na kraju neke smene; u prozor od 24 h mogu da upadnu samo smene koje počinju najviše 2 dana pre ili posle (smena <= 24 h).
        private static IEnumerable<string> ProveriMD(OgranicenjeTurnusa o, List<Pojava> pojave, int ciklus)
        {
            var vec = new HashSet<string>();
            for (int i = 0; i < pojave.Count; i++)
            {
                Pojava a = pojave[i];
                if (a.Dan < 0 || a.Dan >= ciklus) continue;
                List<Pojava> blizu = pojave.Where(p => Math.Abs(p.Dan - a.Dan) <= 2).ToList();
                double naj = -1;
                int[] najKomb = null;
                DateTime najOd = DateTime.MinValue;
                int ia = blizu.IndexOf(a);
                foreach (int[] komb in Kombinacije(blizu))
                    foreach (DateTime od in new[] { a.Od(komb[ia]), a.Do(komb[ia]).AddHours(-24) })
                    {
                        DateTime @do = od.AddHours(24);
                        double h = 0;
                        for (int k = 0; k < blizu.Count; k++)
                        {
                            DateTime x1 = blizu[k].Od(komb[k]), x2 = blizu[k].Do(komb[k]);
                            if (x1 < od) x1 = od;
                            if (x2 > @do) x2 = @do;
                            if (x2 > x1) h += (x2 - x1).TotalHours;
                        }
                        if (h > naj) { naj = h; najKomb = komb; najOd = od; }
                    }
                decimal sati = Math.Round((decimal)naj, 2);
                if (najKomb == null || sati <= o.Sati.Value) continue;
                DateTime kraj = najOd.AddHours(24);
                var u = new List<KeyValuePair<Pojava, int>>();
                for (int k = 0; k < blizu.Count; k++)
                    if (blizu[k].Od(najKomb[k]) < kraj && blizu[k].Do(najKomb[k]) > najOd) u.Add(new KeyValuePair<Pojava, int>(blizu[k], najKomb[k]));
                string kljuc = string.Join(",", u.Select(x => x.Key.Stavka + ":" + x.Value).ToArray());
                if (!vec.Add(kljuc)) continue;
                yield return Oznaka(o) + ": " + Kombinacija(u, ciklus, Sati(sati) + " h rada u 24 h") + ".";
            }
        }

        // Greške ograničenja (sprečavaju čuvanje).
        internal static List<string> ProveriPravilo(OgranicenjeTurnusa o)
        {
            var g = new List<string>();
            string ime = string.IsNullOrWhiteSpace(o.Naziv) ? "(bez naziva)" : o.Naziv.Trim();
            if (string.IsNullOrWhiteSpace(o.Naziv)) g.Add("Ograničenje nema naziv.");
            if (!TipoviOgranicenja.Contains(o.Tip)) { g.Add(ime + ": izaberite tip (MS, OP, MO, MD)."); return g; }
            if (o.Tip == "MS")
            {
                if (!o.BrojSmena.HasValue || !o.BrojDana.HasValue) g.Add(ime + ": MS traži broj smena i broj dana (npr. 6 u 7).");
                else
                {
                    if (o.BrojDana.Value < 1 || o.BrojDana.Value > 31) g.Add(ime + ": broj dana mora biti od 1 do 31.");
                    if (o.BrojSmena.Value < 1 || o.BrojSmena.Value > o.BrojDana.Value) g.Add(ime + ": broj smena mora biti od 1 do broja dana.");
                }
            }
            else if (!o.Sati.HasValue) g.Add(ime + ": " + o.Tip + " traži broj sati.");
            else if (o.Sati.Value <= 0 || o.Sati.Value > (o.Tip == "MD" ? 24 : 240))
                g.Add(ime + ": sati moraju biti veći od 0 i najviše " + (o.Tip == "MD" ? "24" : "240") + ".");
            return g;
        }

        // „Najviše 6 smena u 7 dana“, „Odmor 24 h posle maksimuma“, „Najmanji odmor 12 h“, „Najviše 12 h rada u 24 h“.
        internal static string PredlogNazivaOgranicenja(string tip, int? brojSmena, int? brojDana, decimal? sati)
        {
            switch (tip)
            {
                case "MS":
                    return brojSmena.HasValue && brojDana.HasValue
                        ? "Najviše " + brojSmena.Value + " " + Mnozina(brojSmena.Value, "smena", "smene", "smena") + " u " + brojDana.Value + " " + Mnozina(brojDana.Value, "dan", "dana", "dana")
                        : "";
                case "OP": return sati.HasValue ? "Odmor " + Sati(sati.Value) + " h posle maksimuma" : "";
                case "MO": return sati.HasValue ? "Najmanji odmor " + Sati(sati.Value) + " h" : "";
                case "MD": return sati.HasValue ? "Najviše " + Sati(sati.Value) + " h rada u 24 h" : "";
                default: return "";
            }
        }

        // ---------- Obrazac za stari generator ----------

        // Obrazac dana i ostala polja starog modela za postojeći generator smena (pravilo 8.8a: D u Pocetak, N u Pocetak + TrajanjeMin,
        // sve smene traju TrajanjeMin). Dan ciklusa dobija D ili N kada na njemu počinje dnevna ili noćna stavka, inače „-“.
        // Stavka po izboru = podrazumevana varijanta.
        internal static ObrazacIzStavki Obrazac(IList<PraviloDana> stavke)
        {
            var r = new ObrazacIzStavki { Pocetak = new TimeSpan(7, 0, 0), TrajanjeMin = 720, DanaRada = 1, DanaOdmora = 0 };
            if (stavke == null || stavke.Count == 0) { r.Obrazac = "-"; r.Razlog = "turnus nema stavki"; return r; }
            var razlozi = new List<string>();
            // OP_065: stari generator ne zna za period (stavka jednom u periodu) – obrazac se ne pravi (forma to javlja).
            if (stavke.Any(s => s.JednomUPeriodu))
            {
                r.Obrazac = null;
                r.Razlog = "turnus ima stavku „jednom u periodu“ – stari generator smena ne prati period (plan turnusa ga prati)";
                return r;
            }
            if (stavke.Any(s => s.Izbor)) razlozi.Add("smena po izboru se upisuje kao podrazumevana varijanta");
            stavke = Razresi(stavke);
            int ciklus = CiklusDana(stavke);
            int[] dan = PocetniDani(stavke);
            var oznake = Enumerable.Repeat('-', ciklus).ToArray();
            for (int i = 0; i < stavke.Count; i++)
                if (stavke[i].Radna)
                {
                    if (oznake[dan[i]] != '-') razlozi.Add("dve radne stavke istog dana");
                    oznake[dan[i]] = stavke[i].Tip;
                }
            var radne = stavke.Where(s => s.Radna && s.SaVremenom).ToList();
            int radnihDana = oznake.Count(c => c != '-');
            r.DanaRada = Math.Max(1, Math.Min(255, radnihDana));
            r.DanaOdmora = Math.Max(0, Math.Min(255, ciklus - radnihDana));
            r.Nocna = radne.Count > 0 && radne.All(s => s.Tip == 'N');
            if (radne.Count > 0)
            {
                decimal t = radne[0].TrajanjeH.Value;
                r.TrajanjeMin = (int)Math.Max(1, Math.Min(1440, Math.Round(t * 60m)));
                PraviloDana d = radne.FirstOrDefault(s => s.Tip == 'D');
                TimeSpan p = d != null ? d.Pocetak.Value : radne[0].Pocetak.Value - TimeSpan.FromMinutes(r.TrajanjeMin);
                p = TimeSpan.FromMinutes(((p.TotalMinutes % 1440) + 1440) % 1440);
                r.Pocetak = p;
                if (radne.Any(s => s.TrajanjeH.Value != t)) razlozi.Add("radne stavke nisu istog trajanja");
                if (radne.Any(s => s.Tip == 'D' && s.Pocetak.Value != p)) razlozi.Add("dnevne stavke ne počinju u isto vreme");
                TimeSpan noc = p + TimeSpan.FromMinutes(r.TrajanjeMin);
                if (radne.Any(s => s.Tip == 'N' && (s.Pocetak.Value != noc || noc.TotalHours >= 24)))
                    razlozi.Add("noćna ne počinje tačno kad se dnevna završi");
            }
            if (stavke.Any(s => (s.Radna && !s.SaVremenom) || s.Izbor)) razlozi.Add("radna stavka bez vremena");
            if (ciklus > Turnusi.NajviseDanaObrasca)
                razlozi.Add("ciklus je duži od " + Turnusi.NajviseDanaObrasca + " dana");
            else
                r.Obrazac = string.Join(",", oznake.Select(c => c.ToString()).ToArray());
            r.Razlog = razlozi.Count == 0 ? null : string.Join(", ", razlozi.Distinct().ToArray());
            return r;
        }

        // ---------- Pravila dana ----------

        // Greške pravila na nivou dana (sprečavaju čuvanje). Varijante tipa I moraju biti povezane (PoveziVarijante) da bi se proverio njihov tip.
        internal static List<string> ProveriPravilo(PraviloDana p)
        {
            var g = new List<string>();
            string ime = string.IsNullOrWhiteSpace(p.Naziv) ? "(bez naziva)" : p.Naziv.Trim();
            if (string.IsNullOrWhiteSpace(p.Naziv)) g.Add("Pravilo dana nema naziv.");
            if (Tipovi.IndexOf(p.Tip) < 0) g.Add(ime + ": izaberite tip (dnevna, noćna, dan ili noć, slobodan, kod kuće, ostalo, odmor iz noćne).");
            if (p.Radna && !p.Pocetak.HasValue) g.Add(ime + ": dnevna i noćna moraju imati početak (npr. 07:00).");
            if (p.Radna && !p.TrajanjeH.HasValue) g.Add(ime + ": dnevna i noćna moraju imati trajanje u satima (npr. 12).");
            if (p.TrajanjeH.HasValue && (p.TrajanjeH.Value <= 0 || p.TrajanjeH.Value > 24)) g.Add(ime + ": trajanje mora biti veće od 0 i najviše 24 h.");
            if (p.BrojDana < 1 || p.BrojDana > NajviseDanaStavke) g.Add(ime + ": broj dana mora biti od 1 do " + NajviseDanaStavke + ".");
            if (p.Izbor)
            {
                if (!p.VarijantaAID.HasValue || !p.VarijantaBID.HasValue) g.Add(ime + ": dan ili noć traži obe varijante (A i B).");
                else if (p.VarijantaAID.Value == p.VarijantaBID.Value) g.Add(ime + ": varijante A i B moraju biti različita pravila.");
                foreach (char ab in new[] { 'A', 'B' })
                {
                    PraviloDana v = Varijanta(p, ab);
                    if (v != null && !v.Radna) g.Add(ime + ": varijanta " + ab + " („" + v.Naziv + "“) mora biti dnevna ili noćna.");
                }
                if (p.Podrazumevana != 'A' && p.Podrazumevana != 'B') g.Add(ime + ": izaberite podrazumevanu varijantu (A ili B).");
                if (p.Pocetak.HasValue || p.TrajanjeH.HasValue) g.Add(ime + ": dan ili noć nema svoj početak i trajanje (uzimaju se iz varijanti).");
                if (p.BrojDana != 1) g.Add(ime + ": dan ili noć traje jedan dan.");
            }
            else if (p.VarijantaAID.HasValue || p.VarijantaBID.HasValue || p.Podrazumevana.HasValue)
                g.Add(ime + ": varijante ima samo tip „dan ili noć“.");
            if (p.Tip == OdmorIzNocne)
            {
                if (p.Pocetak.HasValue || p.TrajanjeH.HasValue) g.Add(ime + ": odmor iz noćne je ceo dan (bez početka i trajanja).");
                if (p.BrojDana != 1) g.Add(ime + ": odmor iz noćne traje jedan dan.");
                if (p.Smena) g.Add(ime + ": odmor iz noćne nije smena (odčekirajte Smena).");
            }
            return g;
        }

        // „07:00–19:00“, „19:00–07:00 (sutradan)“, „ceo dan“, „10 dana“; izbor: „07:00–19:00 ili 19:00–07:00 (sutradan)“.
        internal static string OpisVremena(PraviloDana p)
        {
            if (p == null) return "";
            if (p.Izbor)
            {
                char pod = PodrazumevanaOznaka(p);
                Func<char, string> v = ab => Varijanta(p, ab) == null ? "?" : OpisVremena(Varijanta(p, ab)) + (ab == pod ? "*" : "");
                return v('A') + " ili " + v('B');
            }
            if (p.SaVremenom)
            {
                DateTime od = new DateTime(2000, 1, 1) + p.Pocetak.Value;
                DateTime @do = od.AddMinutes((double)(p.TrajanjeH.Value * 60m));
                int dana = (@do.Date - od.Date).Days;
                return od.ToString("HH:mm") + "–" + @do.ToString("HH:mm") + (dana == 1 ? " (sutradan)" : dana > 1 ? " (+" + dana + " dana)" : "");
            }
            return p.BrojDana <= 1 ? "ceo dan" : p.BrojDana + " " + Mnozina(p.BrojDana, "dan", "dana", "dana");
        }

        // Dani ciklusa koje stavka zauzima: „1.“ ili „3.–12.“.
        internal static string OpisDana(int pocetniDan, int brojDana)
        {
            int od = pocetniDan + 1, @do = pocetniDan + Math.Max(1, brojDana);
            return od == @do ? od + "." : od + ".–" + @do + ".";
        }

        // Predlog naziva mesečnog pravila: „30 dana – 15 smena“.
        internal static string PredlogNazivaMeseca(int brojDana, int brojSmena)
        {
            return brojDana + " " + Mnozina(brojDana, "dan", "dana", "dana") + " – " + brojSmena + " " + Mnozina(brojSmena, "smena", "smene", "smena");
        }

        // Predlog naziva dnevnog pravila: „12h dan“, „12h noć“, „Slobodan dan“, „10 dana kod kuće“.
        internal static string PredlogNazivaDana(char tip, decimal? trajanjeH, int brojDana)
        {
            string h = trajanjeH.HasValue ? Sati(trajanjeH.Value) + "h " : "";
            string dana = brojDana + " " + Mnozina(brojDana, "dan", "dana", "dana");
            switch (tip)
            {
                case 'D': return h + "dan" + (brojDana > 1 ? " (" + dana + ")" : "");
                case 'N': return h + "noć" + (brojDana > 1 ? " (" + dana + ")" : "");
                case 'S': return brojDana <= 1 ? "Slobodan dan" : dana + " slobodno";
                case 'K': return dana + " kod kuće";
                case 'O': return "Ostalo" + (brojDana > 1 ? " (" + dana + ")" : "");
                case OdmorIzNocne: return "Odmor iz noćne";
                case 'I': return "Dan ili noć";
                default: return "";
            }
        }

        // Predlog naziva smene po izboru: „12h dan ili noć“ (dnevna i noćna istog trajanja), inače „<A> ili <B>“.
        internal static string PredlogNazivaIzbora(PraviloDana a, PraviloDana b)
        {
            if (a == null || b == null) return "Dan ili noć";
            if (a.Radna && b.Radna && a.Tip != b.Tip && a.TrajanjeH.HasValue && a.TrajanjeH == b.TrajanjeH)
                return Sati(a.TrajanjeH.Value) + "h " + (a.Tip == 'D' ? "dan ili noć" : "noć ili dan");
            return a.Naziv + " ili " + b.Naziv;
        }

        // 1 smena, 2 smene, 5 smena; 21 dan, 22 dana.
        internal static string Mnozina(int n, string jedan, string dva, string pet)
        {
            int d = Math.Abs(n) % 10, s = Math.Abs(n) % 100;
            if (d == 1 && s != 11) return jedan;
            if (d >= 2 && d <= 4 && (s < 12 || s > 14)) return dva;
            return pet;
        }

        // Radni sati (D i N) u periodu; intervali se seku granicama perioda.
        internal static decimal RadniSati(IEnumerable<IntervalTurnusa> intervali, DateTime periodOd, DateTime periodDo)
        {
            double sati = 0;
            foreach (IntervalTurnusa i in intervali)
            {
                if (i.CeoDan || (i.Tip != 'D' && i.Tip != 'N')) continue;
                DateTime od = i.Od < periodOd ? periodOd : i.Od;
                DateTime @do = i.Do > periodDo ? periodDo : i.Do;
                if (@do > od) sati += (@do - od).TotalHours;
            }
            return Math.Round((decimal)sati, 2);
        }

        internal static string Sati(decimal h)
        {
            return h == Math.Floor(h) ? ((int)h).ToString(CultureInfo.InvariantCulture) : h.ToString("0.##", Srpski);
        }
    }
}
