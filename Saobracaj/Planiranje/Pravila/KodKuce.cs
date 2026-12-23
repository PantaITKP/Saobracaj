using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Dan postojećeg plana koji generator ne menja (prošao, ručno menjan, potvrđen, otkazan, zaključan, pre granice preračuna):
    // simulacija ga uzima kao činjenicu i nastavlja od njega. Isti oblik služi i za proveru stvarnog plana (Proveri).
    internal sealed class FiksniDan
    {
        internal DateTime Datum;
        internal int StavkaRB;
        internal char Tip;
    }

    // Dan iz simulacije: sadržaj (kao generator) i dan osnovnog ciklusa (−1 = dan bloka kod kuće).
    internal sealed class DanKodKuce
    {
        internal GenerisanDan Gen;
        internal int DanCiklusa;
        internal bool Fiksni;
    }

    // Blok „kod kuće“: pripada mesecu u kome počinje, traje BrojDana dana (sme da pređe u sledeći mesec).
    internal sealed class BlokKodKuce
    {
        internal DateTime Pocetak;
        internal int Dana;
        internal string Izvor;      // "plan" (postojeći / ručni dani), "predlog" (ravnomerno kroz mesec), "pomeren" (izbor planera)
        internal DateTime Kraj { get { return Pocetak.AddDays(Dana - 1); } }
        internal int KljucMeseca { get { return KodKuce.Kljuc(Pocetak); } }
    }

    internal sealed class SimulacijaKodKuce
    {
        internal readonly Dictionary<DateTime, DanKodKuce> Dani = new Dictionary<DateTime, DanKodKuce>();
        internal readonly List<BlokKodKuce> Blokovi = new List<BlokKodKuce>();
        // Ključ meseca (KodKuce.Kljuc) → upozorenje (nema dozvoljenog početka, pomeren početak više ne važi).
        internal readonly Dictionary<int, string> Upozorenja = new Dictionary<int, string>();
        // Ključ meseca → dozvoljeni počeci bloka (dan posle noćne, razmak od prethodnog bloka, otključani dani).
        internal readonly Dictionary<int, List<DateTime>> Dozvoljeni = new Dictionary<int, List<DateTime>>();
        internal readonly Dictionary<int, DateTime> Zeljeni = new Dictionary<int, DateTime>();

        internal BlokKodKuce BlokMeseca(DateTime dan)
        {
            int k = KodKuce.Kljuc(dan);
            return Blokovi.FirstOrDefault(b => b.KljucMeseca == k);
        }

        // Blok koji pokriva dan (i kada je počeo u prethodnom mesecu).
        internal BlokKodKuce BlokNaDan(DateTime dan)
        {
            return Blokovi.FirstOrDefault(b => dan.Date >= b.Pocetak && dan.Date <= b.Kraj);
        }
    }

    // 020: „kod kuće“ po kalendaru (OP_OsobljeKodKuce, OP_084) – svakog meseca istih dana.
    //  DanDo null = do kraja meseca; DanDo < DanOd = prelazak u sledeći mesec (26.–5.); dan koji mesec nema (31.) = poslednji dan meseca.
    internal sealed class KalendarKodKuce
    {
        internal const char PrviDnevna = 'D', PrviPrvaStavka = 'X';
        internal int ID;
        internal int DeSifra;
        internal string Naziv;
        internal int DanOd;
        internal int? DanDo;
        internal DateTime VaziOd;
        internal DateTime? VaziDo;
        internal char PrviDanPosle = PrviDnevna;
        internal string Napomena;
        internal bool Aktivan = true;
        internal string Kreirao;
        internal DateTime Kreirano;

        internal bool VaziNa(DateTime dan) { return Aktivan && dan.Date >= VaziOd.Date && (!VaziDo.HasValue || dan.Date <= VaziDo.Value.Date); }

        // Dan je „kod kuće“ po kalendaru (u važenju).
        internal bool Sadrzi(DateTime dan) { return VaziNa(dan) && DanUMesecu(dan); }

        internal bool DanUMesecu(DateTime dan)
        {
            int dim = DateTime.DaysInMonth(dan.Year, dan.Month);
            int od = Math.Min(DanOd, dim), @do = DanDo.HasValue ? Math.Min(DanDo.Value, dim) : dim;
            if (DanOd <= (DanDo ?? 31)) return dan.Day >= od && dan.Day <= @do;
            return dan.Day >= od || dan.Day <= @do;
        }

        internal string Opis
        {
            get
            {
                string d = DanDo.HasValue ? DanDo.Value + "." : "kraj meseca";
                return DanOd + ".–" + d + (DanDo.HasValue && DanDo.Value < DanOd ? " narednog meseca" : "");
            }
        }

        // Dva kalendara istog zaposlenog se preklapaju u važenju.
        internal bool PreklapaVazenje(KalendarKodKuce x)
        {
            DateTime k1 = VaziDo ?? DateTime.MaxValue.Date, k2 = x.VaziDo ?? DateTime.MaxValue.Date;
            return x.Aktivan && Aktivan && VaziOd.Date <= k2 && x.VaziOd.Date <= k1;
        }
    }

    // Prekršaj pravila „kod kuće“ u stvarnom planu (provera ručne izmene, generatora i OP_004).
    internal sealed class PrekrsajKodKuce
    {
        internal string Kljuc;          // za poređenje pre / posle izmene
        internal DateTime Datum;
        internal string Poruka;
        internal DateTime? DozvoljenOd;
        internal bool SamoInfo;         // mesec bez bloka: upozorenje, ne sprečava izmenu koja ga nije napravila
    }

    // Stavka „kod kuće“ (JednomUPeriodu) – jedan pun blok po kalendarskom mesecu, početak dan posle noćne (KP-26-12-11):
    //  - stavke koje se ponavljaju (npr. D, N, S) čine osnovni ciklus; stavke „jednom“ redom čine blok od BrojDana dana;
    //  - u mesecu počinje tačno jedan blok; blok pripada mesecu u kome počinje i sme da pređe u sledeći;
    //  - blok počinje dan posle noćne i zamenjuje ono što bi sledilo; posle povratka ciklus kreće od prve stavke;
    //  - OP_077: kada iza noćne stoji „Odmor iz noćne“ (R), R ostaje u planu (kao u evidenciji: noćna, pa odmor iz noćne), a blok počinje
    //    dan posle R;
    //  - između dva bloka bar jedan ceo osnovni ciklus rada (nikad dva bloka zaredom);
    //  - radnici iste stanice i istog turnusa: željeni početak ≈ 1 + i × (dani u mesecu − 1) / n, pa prvi dozvoljen dan na tom datumu
    //    ili posle njega, inače najbliži raniji; planer može da pomeri početak (OP_TurnusPeriodRadnik).
    internal static class KodKuce
    {
        internal const string Objasnjenje = "Program raspoređuje odlaske kući ravnomerno kroz mesec; planer može da pomeri blok za svakog radnika.";
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");

        internal static int Kljuc(DateTime d) { return d.Year * 12 + d.Month - 1; }
        internal static DateTime IzKljuca(int k) { return new DateTime(k / 12, k % 12 + 1, 1); }
        internal static string NazivMeseca(int k) { return IzKljuca(k).ToString("MMMM yyyy.", Srpski); }

        // Turnus ima stavku „jednom“ i bar jednu koja se ponavlja.
        internal static bool Vazi(IList<PraviloDana> osnovne)
        {
            return osnovne != null && osnovne.Any(s => s.JednomUPeriodu) && osnovne.Any(s => !s.JednomUPeriodu);
        }

        internal static List<PraviloDana> Ciklus(IList<PraviloDana> osnovne) { return osnovne.Where(s => !s.JednomUPeriodu).ToList(); }
        internal static List<PraviloDana> Blok(IList<PraviloDana> osnovne) { return osnovne.Where(s => s.JednomUPeriodu).ToList(); }
        internal static int Dana(IEnumerable<PraviloDana> l) { return l.Sum(s => Math.Max(1, s.BrojDana)); }

        // Tip dana stavke (izbor: podrazumevana varijanta).
        internal static char TipStavke(PraviloDana s)
        {
            if (!s.Izbor) return s.Tip;
            PraviloDana v = TurnusStavke.PodrazumevanaOznaka(s) == 'B' ? s.VarijantaB : s.VarijantaA;
            return v != null && v.Radna ? v.Tip : 'O';
        }

        // Dan pripada bloku: tip stavke bloka, a redni broj stavke bloka ili tip K (ručno „Promeni u → Kod kuće“).
        internal static bool JeBlok(IList<PraviloDana> osnovne, int stavkaRb, char tip)
        {
            foreach (PraviloDana s in Blok(osnovne))
                if (tip == TipStavke(s) && (s.Redni == stavkaRb || tip == 'K')) return true;
            return false;
        }

        internal static DateTime ZeljeniPocetak(int godina, int mesec, int indeks, int broj)
        {
            int dana = DateTime.DaysInMonth(godina, mesec);
            int n = Math.Max(1, broj), i = Math.Max(0, Math.Min(indeks, n - 1));
            return new DateTime(godina, mesec, 1 + i * (dana - 1) / n);
        }

        // Ulaz simulacije jednog radnika.
        internal sealed class Ulaz
        {
            internal IList<PraviloDana> Osnovne;
            internal DateTime Pocetak;                      // prvi dan (datum početka stanice ili izmene turnusa)
            internal int Pomak;                             // dan osnovnog ciklusa na Pocetak
            internal DateTime DoIskljucivo;
            internal Func<DateTime, FiksniDan> Fiksni;      // dan koji se ne menja; null = nema
            internal Func<DateTime, int?> NovaPozicija;     // izmena turnusa / pomaka od tog dana: dan osnovnog ciklusa
            internal Func<DateTime, bool> VanTurnusa;       // tog dana važi drugi turnus (dan se preskače)
            internal int Indeks, Broj = 1;                  // mesto radnika među radnicima iste stanice i turnusa
            internal IDictionary<int, DateTime> Pomereni;   // ključ meseca → početak koji je planer izabrao
            // 020: „kod kuće“ po kalendaru (OP_OsobljeKodKuce) – dan iz kalendara je dan bloka (bez pravila „posle noćne“ i razmaka);
            // automatski blok meseca se tada ne pravi; posle kalendara prvi radni dan je dnevna (KalendarPrviD) ili prva stavka.
            internal Func<DateTime, bool> Kalendar;
            internal bool KalendarPrviD = true;
        }

        private sealed class Stanje
        {
            internal int Poz, Off;              // stavka osnovnog ciklusa i dan u njoj
            internal bool UBloku;
            internal bool KalendarBlok;         // 020: blok iz kalendara „kod kuće“
            internal int BlokOff;               // dana bloka do sada
            internal bool BlokFiksni;
            internal int? PosleBloka;           // dana od povratka (null = nema prethodnog bloka)
            internal bool PosleNoci;            // juče je bila noćna
            internal int FiksniRb = -1, FiksniOff;   // stavka i dan u stavci jučerašnjeg fiksnog dana (stavke od više dana)
            internal HashSet<int> Meseci = new HashSet<int>();
            internal Stanje Kopija()
            {
                var s = (Stanje)MemberwiseClone();
                s.Meseci = new HashSet<int>(Meseci);
                return s;
            }
        }

        private sealed class Kontekst
        {
            internal Ulaz U;
            internal List<PraviloDana> C, B;
            internal int[] PocC, PocB;
            internal int DanaC, L;
        }

        private static int[] Pocetni(List<PraviloDana> l)
        {
            var p = new int[l.Count];
            int x = 0;
            for (int i = 0; i < l.Count; i++) { p[i] = x; x += Math.Max(1, l[i].BrojDana); }
            return p;
        }

        private static GenerisanDan Gen(PraviloDana s, int off, DateTime dan)
        {
            var g = new GenerisanDan { StavkaRB = s.Redni, PraviloDanID = s.ID, Tip = s.Tip };
            PraviloDana vreme = s;
            if (s.Izbor)
            {
                vreme = TurnusStavke.PodrazumevanaOznaka(s) == 'B' ? s.VarijantaB : s.VarijantaA;
                g.Tip = vreme != null && vreme.Radna ? vreme.Tip : 'O';
            }
            if (off == 0) TurnusPlan.PostaviVreme(g, vreme, dan);
            return g;
        }

        private static void PostaviPoziciju(Kontekst k, Stanje s, int danCiklusa)
        {
            int d = TurnusPlan.Mod(danCiklusa, k.DanaC);
            for (int i = 0; i < k.C.Count; i++)
                if (d >= k.PocC[i] && d < k.PocC[i] + Math.Max(1, k.C[i].BrojDana)) { s.Poz = i; s.Off = d - k.PocC[i]; return; }
            s.Poz = 0; s.Off = 0;
        }

        private static void ZavrsiBlok(Stanje s)
        {
            s.UBloku = false;
            s.KalendarBlok = false;
            s.BlokOff = 0;
            s.Poz = 0;
            s.Off = 0;
            s.PosleBloka = 0;
            s.PosleNoci = false;
            s.FiksniRb = -1;
        }

        // Dan bloka (redom stavke „jednom“).
        private static DanKodKuce DanBloka(Kontekst k, int off, DateTime d)
        {
            int i = 0;
            for (int x = 0; x < k.B.Count; x++) if (k.PocB[x] <= off) i = x;
            return new DanKodKuce { Gen = Gen(k.B[i], off - k.PocB[i], d), DanCiklusa = -1 };
        }

        // Jedan dan: fiksni dan se prepisuje u stanje; slobodan dan sledi blok ili osnovni ciklus; pocni odlučuje da li blok počinje.
        private static DanKodKuce Korak(Kontekst k, Stanje s, DateTime d, Func<DateTime, Stanje, bool> pocni, List<BlokKodKuce> blokovi)
        {
            if (k.U.VanTurnusa != null && k.U.VanTurnusa(d))
            {
                s.UBloku = false; s.BlokOff = 0; s.PosleNoci = false; s.PosleBloka = null; s.FiksniRb = -1;
                return null;
            }
            FiksniDan f = k.U.Fiksni == null ? null : k.U.Fiksni(d);
            bool fBlok = f != null && JeBlok(k.U.Osnovne, f.StavkaRB, f.Tip);
            bool kal = f == null && k.U.Kalendar != null && k.U.Kalendar(d);
            // Kraj bloka: pun blok (slobodni dani) ili fiksni dan koji nije blok; blok iz kalendara traje dok traje kalendar (020).
            if (s.UBloku && s.KalendarBlok && f == null && !kal)
            {
                ZavrsiBlok(s);
                if (k.U.KalendarPrviD) PrviDnevna(k, s);
            }
            if (s.UBloku && ((f != null && !fBlok) || (f == null && !s.KalendarBlok && s.BlokOff >= k.L))) ZavrsiBlok(s);
            int? np = k.U.NovaPozicija == null ? null : k.U.NovaPozicija(d);
            if (np.HasValue && !s.UBloku) { PostaviPoziciju(k, s, np.Value); s.FiksniRb = -1; }

            if (f != null)
            {
                if (fBlok)
                {
                    if (!s.UBloku)
                    {
                        s.UBloku = true; s.BlokOff = 0; s.BlokFiksni = true;
                        s.Meseci.Add(Kljuc(d));
                        if (blokovi != null) blokovi.Add(new BlokKodKuce { Pocetak = d, Dana = 0, Izvor = "plan" });
                    }
                    DanKodKuce fb = DanBloka(k, Math.Min(s.BlokOff, k.L - 1), d);
                    s.BlokOff++;
                    if (blokovi != null && s.BlokFiksni && blokovi.Count > 0) blokovi[blokovi.Count - 1].Dana = Math.Max(blokovi[blokovi.Count - 1].Dana, s.BlokOff);
                    s.PosleNoci = false; s.FiksniRb = -1;
                    fb.Fiksni = true;
                    return fb;
                }
                int idx = k.C.FindIndex(x => x.Redni == f.StavkaRB);
                if (idx >= 0)
                {
                    // Stavka od više dana: nastavak iste stavke kao juče (fiksni dan), inače njen prvi dan.
                    int off = s.FiksniRb == f.StavkaRB ? s.FiksniOff + 1 : 0;
                    s.Poz = idx; s.Off = Math.Min(off, Math.Max(1, k.C[idx].BrojDana) - 1);
                }
                s.FiksniOff = s.Off;
                int dc = k.PocC[s.Poz] + s.Off;
                // Sadržaj koji bi generator dao na toj poziciji (za oznaku „ne slaže se sa predlogom“).
                var fd = new DanKodKuce { Gen = Gen(k.C[s.Poz], s.Off, d), DanCiklusa = dc, Fiksni = true };
                s.PosleNoci = f.Tip == 'N' || (f.Tip == TurnusStavke.OdmorIzNocne && s.PosleNoci);
                s.FiksniRb = f.StavkaRB;
                Napred(k, s);
                return fd;
            }

            s.FiksniRb = -1;
            if (kal)
            {
                // 020: dan iz kalendara „kod kuće“ – dan bloka, bez pravila „posle noćne“ i razmaka.
                if (!s.UBloku)
                {
                    s.UBloku = true; s.BlokOff = 0; s.BlokFiksni = false;
                    s.Meseci.Add(Kljuc(d));
                    if (blokovi != null) blokovi.Add(new BlokKodKuce { Pocetak = d, Dana = 0, Izvor = "kalendar" });
                }
                s.KalendarBlok = true;
                DanKodKuce kb = DanBloka(k, Math.Min(s.BlokOff, k.L - 1), d);
                s.BlokOff++;
                if (blokovi != null && blokovi.Count > 0 && blokovi[blokovi.Count - 1].Izvor == "kalendar")
                    blokovi[blokovi.Count - 1].Dana = (d - blokovi[blokovi.Count - 1].Pocetak).Days + 1;
                s.PosleNoci = false;
                return kb;
            }
            if (s.UBloku)
            {
                DanKodKuce b = DanBloka(k, s.BlokOff, d);
                s.BlokOff++;
                return b;
            }
            if (s.PosleNoci && !OdmorNaRedu(k, s) && pocni(d, s))
            {
                s.UBloku = true; s.BlokOff = 0; s.BlokFiksni = false;
                s.Meseci.Add(Kljuc(d));
                if (blokovi != null) blokovi.Add(new BlokKodKuce { Pocetak = d, Dana = k.L, Izvor = "predlog" });
                DanKodKuce b = DanBloka(k, 0, d);
                s.BlokOff = 1;
                s.PosleNoci = false;
                return b;
            }
            // 020 (Stefan 23.12.): odlazak kući po kalendaru je posle noćne – dnevna dan pre kalendarskog bloka postaje noćna.
            if (k.U.Kalendar != null && k.U.Kalendar(d.AddDays(1)) && TipStavke(k.C[s.Poz]) == 'D' && s.Off == 0)
            {
                int iN = k.C.FindIndex(x => TipStavke(x) == 'N');
                if (iN >= 0) { s.Poz = iN; s.Off = 0; }
            }
            PraviloDana it = k.C[s.Poz];
            var dan = new DanKodKuce { Gen = Gen(it, s.Off, d), DanCiklusa = k.PocC[s.Poz] + s.Off };
            // Odmor iz noćne posle noćne: „posle noćne“ traje i kroz R (blok počinje dan posle R).
            s.PosleNoci = (s.Off == Math.Max(1, it.BrojDana) - 1 && TipStavke(it) == 'N') || (TipStavke(it) == TurnusStavke.OdmorIzNocne && s.PosleNoci);
            Napred(k, s);
            return dan;
        }

        // 020: posle kalendara „kod kuće“ prvi radni dan je dnevna (prva stavka tipa D osnovnog ciklusa; bez nje prva stavka).
        private static void PrviDnevna(Kontekst k, Stanje s)
        {
            int i = k.C.FindIndex(x => TipStavke(x) == 'D');
            s.Poz = i < 0 ? 0 : i;
            s.Off = 0;
        }

        // Sledeći dan osnovnog ciklusa je „Odmor iz noćne“ (R): blok kod kuće ne počinje na njemu, nego dan posle.
        private static bool OdmorNaRedu(Kontekst k, Stanje s)
        {
            return TipStavke(k.C[s.Poz]) == TurnusStavke.OdmorIzNocne;
        }

        private static void Napred(Kontekst k, Stanje s)
        {
            s.Off++;
            if (s.Off >= Math.Max(1, k.C[s.Poz].BrojDana)) { s.Off = 0; s.Poz = (s.Poz + 1) % k.C.Count; }
            if (s.PosleBloka.HasValue) s.PosleBloka++;
        }

        private static bool Slobodan(Kontekst k, DateTime d)
        {
            return (k.U.Fiksni == null || k.U.Fiksni(d) == null) && (k.U.VanTurnusa == null || !k.U.VanTurnusa(d));
        }

        // Dozvoljeni počeci bloka u mesecu (od dana d, stanje pre dana d), bez novog bloka u međuvremenu.
        // rucniBlok = u mesecu već počinje blok iz plana (ručni / postojeći) – generator ne dodaje drugi.
        private static List<DateTime> Kandidati(Kontekst k, Stanje pocetno, DateTime d, int mesec, out bool rucniBlok)
        {
            var l = new List<DateTime>();
            rucniBlok = false;
            Stanje s = pocetno.Kopija();
            for (DateTime x = d; Kljuc(x) == mesec && x < k.U.DoIskljucivo.AddDays(62); x = x.AddDays(1))
            {
                if (!s.UBloku && s.PosleNoci && !OdmorNaRedu(k, s) && (!s.PosleBloka.HasValue || s.PosleBloka.Value >= k.DanaC) && Slobodan(k, x))
                {
                    bool ceo = true;
                    for (int i = 0; i < k.L && ceo; i++) if (!Slobodan(k, x.AddDays(i))) ceo = false;
                    if (ceo) l.Add(x);
                }
                Korak(k, s, x, (a, b) => false, null);
                if (s.Meseci.Contains(mesec)) { rucniBlok = true; break; }
            }
            return l;
        }

        // Simulacija od Pocetak do DoIskljucivo.
        internal static SimulacijaKodKuce Simuliraj(Ulaz u)
        {
            var rez = new SimulacijaKodKuce();
            var k = new Kontekst { U = u, C = Ciklus(u.Osnovne), B = Blok(u.Osnovne) };
            if (k.C.Count == 0 || k.B.Count == 0 || u.DoIskljucivo <= u.Pocetak) return rez;
            k.PocC = Pocetni(k.C); k.PocB = Pocetni(k.B);
            k.DanaC = Dana(k.C); k.L = Dana(k.B);
            var s = new Stanje();
            PostaviPoziciju(k, s, u.Pomak);
            var izbor = new Dictionary<int, DateTime?>();
            Func<DateTime, Stanje, bool> pocni = (d, st) =>
            {
                if (u.Kalendar != null) return false;   // 020: kalendar zamenjuje automatski blok meseca
                int m = Kljuc(d);
                if (st.Meseci.Contains(m)) return false;
                DateTime? x;
                if (!izbor.TryGetValue(m, out x))
                {
                    bool rucni;
                    List<DateTime> kand = Kandidati(k, st, d, m, out rucni);
                    rez.Dozvoljeni[m] = kand;
                    DateTime zeljeni = ZeljeniPocetak(d.Year, d.Month, u.Indeks, u.Broj);
                    rez.Zeljeni[m] = zeljeni;
                    x = null;
                    if (!rucni)
                    {
                        DateTime p;
                        if (u.Pomereni != null && u.Pomereni.TryGetValue(m, out p))
                        {
                            if (kand.Contains(p.Date)) x = p.Date;
                            else rez.Upozorenja[m] = NazivMeseca(m) + ": pomeren početak bloka " + p.ToString("dd.MM.") + " više nije dozvoljen (" +
                                                     RazlogNedozvoljenog(k, st, d, p.Date, kand) + ") – uzet je predlog.";
                        }
                        if (!x.HasValue)
                        {
                            if (kand.Any(c => c >= zeljeni)) x = kand.First(c => c >= zeljeni);
                            else if (kand.Count > 0) x = kand.Last();
                        }
                        if (!x.HasValue && !rez.Upozorenja.ContainsKey(m))
                            rez.Upozorenja[m] = NazivMeseca(m) + ": nema dozvoljenog početka bloka kod kuće (razmak od prethodnog bloka ili zaključani dani).";
                    }
                    izbor[m] = x;
                }
                return x.HasValue && x.Value == d;
            };
            for (DateTime d = u.Pocetak.Date; d < u.DoIskljucivo; d = d.AddDays(1))
            {
                DanKodKuce dan = Korak(k, s, d, pocni, rez.Blokovi);
                if (dan != null) rez.Dani[d] = dan;
            }
            foreach (BlokKodKuce b in rez.Blokovi)
                if (b.Izvor == "predlog" && u.Pomereni != null && u.Pomereni.ContainsKey(b.KljucMeseca) && u.Pomereni[b.KljucMeseca].Date == b.Pocetak) b.Izvor = "pomeren";
            // Mesec sa slobodnim danima bez bloka (npr. ceo mesec bez dana posle noćne).
            for (int m = Kljuc(u.Pocetak); m <= Kljuc(u.DoIskljucivo.AddDays(-1)) && u.Kalendar == null; m++)
            {
                if (s.Meseci.Contains(m) || rez.Upozorenja.ContainsKey(m)) continue;
                DateTime prvi = IzKljuca(m), kraj = prvi.AddMonths(1);
                if (prvi < u.Pocetak.Date || kraj > u.DoIskljucivo) continue;   // delimičan mesec na rubu se ne ocenjuje
                bool slobodan = false;
                for (DateTime d = prvi; d < kraj && !slobodan; d = d.AddDays(1)) slobodan = Slobodan(k, d);
                if (slobodan) rez.Upozorenja[m] = NazivMeseca(m) + ": u mesecu ne počinje blok kod kuće.";
            }
            return rez;
        }

        // Zašto dan nije dozvoljen početak (za poruku planeru).
        private static string RazlogNedozvoljenog(Kontekst k, Stanje stanje, DateTime od, DateTime dan, List<DateTime> kand)
        {
            if (Kljuc(dan) != Kljuc(od)) return "blok pripada mesecu u kome počinje";
            Stanje s = stanje.Kopija();
            for (DateTime x = od; x < dan; x = x.AddDays(1)) Korak(k, s, x, (a, b) => false, null);
            if (!Slobodan(k, dan)) return dan.ToString("dd.MM.") + " je zaključan, potvrđen ili ručno menjan";
            if (s.UBloku) return "tada traje prethodni blok";
            if (!s.PosleNoci) return "blok počinje samo dan posle noćne";
            if (OdmorNaRedu(k, s)) return "posle noćne sledi odmor iz noćne – blok počinje dan posle njega";
            if (s.PosleBloka.HasValue && s.PosleBloka.Value < k.DanaC) return "između dva bloka mora biti bar jedan ceo osnovni ciklus rada (" + k.DanaC + " dana)";
            for (int i = 0; i < k.L; i++)
                if (!Slobodan(k, dan.AddDays(i))) return dan.AddDays(i).ToString("dd.MM.") + " u bloku je zaključan, potvrđen ili ručno menjan";
            return "nije dozvoljen";
        }

        // Poruka za pomeranje bloka na dan koji nije dozvoljen: razlog i dozvoljeni počeci u mesecu.
        internal static string ZastoNije(Ulaz u, SimulacijaKodKuce sim, DateTime dan)
        {
            var k = new Kontekst { U = u, C = Ciklus(u.Osnovne), B = Blok(u.Osnovne) };
            k.PocC = Pocetni(k.C); k.PocB = Pocetni(k.B); k.DanaC = Dana(k.C); k.L = Dana(k.B);
            var s = new Stanje();
            PostaviPoziciju(k, s, u.Pomak);
            DateTime prvi = new DateTime(dan.Year, dan.Month, 1);
            if (prvi < u.Pocetak.Date) prvi = u.Pocetak.Date;
            // Stanje na prvi dan meseca: blokovi pre meseca kao u simulaciji (predlog / pomereni).
            var izbor = sim.Blokovi.Where(b => b.Pocetak < prvi).Select(b => b.Pocetak).ToList();
            for (DateTime x = u.Pocetak.Date; x < prvi; x = x.AddDays(1)) Korak(k, s, x, (a, b) => izbor.Contains(a), null);
            List<DateTime> kand;
            sim.Dozvoljeni.TryGetValue(Kljuc(dan), out kand);
            kand = kand ?? new List<DateTime>();
            string razlog = RazlogNedozvoljenog(k, s, prvi, dan, kand);
            return razlog + "." + (kand.Count > 0 ? " Dozvoljeni počeci u " + NazivMeseca(Kljuc(dan)).TrimEnd('.') + ": " + string.Join(", ", kand.Select(x => x.ToString("dd.MM.")).ToArray()) + "."
                                                  : " U tom mesecu nema dozvoljenog početka.");
        }

        // ---------- Provera stvarnog plana ----------

        // dani: redovi plana radnika (svi dani perioda, redom); osnovne: stavke turnusa. Blok koji dodiruje rub podataka se ne meri.
        //  kalendar (020): dani „kod kuće“ po kalendaru – niz koji ih sadrži se ne ocenjuje, a mesec bez bloka nije prekršaj.
        internal static List<PrekrsajKodKuce> Proveri(IList<FiksniDan> dani, IList<PraviloDana> osnovne, Func<DateTime, bool> kalendar = null)
        {
            var l = new List<PrekrsajKodKuce>();
            if (!Vazi(osnovne) || dani == null || dani.Count == 0) return l;
            int L = Dana(Blok(osnovne)), C = Dana(Ciklus(osnovne));
            List<FiksniDan> sorted = dani.OrderBy(x => x.Datum).ToList();
            var poDanu = sorted.GroupBy(x => x.Datum.Date).ToDictionary(g => g.Key, g => g.First());
            DateTime prvi = sorted[0].Datum.Date, poslednji = sorted[sorted.Count - 1].Datum.Date;
            // Nizovi dana bloka.
            var nizovi = new List<Tuple<DateTime, DateTime>>();
            DateTime? od = null, pre = null;
            foreach (FiksniDan x in sorted)
            {
                bool b = JeBlok(osnovne, x.StavkaRB, x.Tip);
                if (b && od.HasValue && pre.HasValue && x.Datum.Date == pre.Value.AddDays(1)) { pre = x.Datum.Date; continue; }
                if (od.HasValue) nizovi.Add(Tuple.Create(od.Value, pre.Value));
                od = b ? x.Datum.Date : (DateTime?)null;
                pre = b ? x.Datum.Date : (DateTime?)null;
            }
            if (od.HasValue) nizovi.Add(Tuple.Create(od.Value, pre.Value));
            if (kalendar != null) nizovi.RemoveAll(n => { for (DateTime x = n.Item1; x <= n.Item2; x = x.AddDays(1)) if (kalendar(x)) return true; return false; });

            Func<DateTime, string> dat = d => d.ToString("dd.MM.yyyy.");
            for (int i = 0; i < nizovi.Count; i++)
            {
                DateTime a = nizovi[i].Item1, z = nizovi[i].Item2;
                int dana = (z - a).Days + 1;
                bool ceo = poDanu.ContainsKey(a.AddDays(-1)) && poDanu.ContainsKey(z.AddDays(1));
                if (ceo && dana != L)
                    l.Add(new PrekrsajKodKuce { Kljuc = "DUZINA|" + a.ToString("yyyyMMdd") + "|" + dana, Datum = a,
                                                Poruka = "blok kod kuće " + a.ToString("dd.MM.") + "–" + dat(z) + " traje " + dana + " dana, a mora tačno " + L + " (najduže neprekidno kod kuće je " + L + " dana)" });
                FiksniDan juce;
                if (poDanu.TryGetValue(a.AddDays(-1), out juce) && !PosleNoci(poDanu, a))
                    l.Add(new PrekrsajKodKuce { Kljuc = "NOC|" + a.ToString("yyyyMMdd"), Datum = a,
                                                Poruka = "blok kod kuće od " + dat(a) + " ne počinje dan posle noćne (" + a.AddDays(-1).ToString("dd.MM.") + " je " + juce.Tip + ")" });
                if (i > 0)
                {
                    DateTime krajPre = nizovi[i - 1].Item2;
                    int rad = (a - krajPre).Days - 1;
                    if (rad < C)
                    {
                        DateTime dozvoljen = DozvoljenPosle(poDanu, krajPre, C);
                        l.Add(new PrekrsajKodKuce { Kljuc = "RAZMAK|" + a.ToString("yyyyMMdd"), Datum = a, DozvoljenOd = dozvoljen,
                                                    Poruka = rad <= 0 ? "dva bloka kod kuće zaredom (" + dat(krajPre) + " i " + dat(a) + ") – između njih mora biti bar jedan ceo osnovni ciklus rada (" + C + " dana)"
                                                                      : "između bloka do " + dat(krajPre) + " i bloka od " + dat(a) + " je samo " + rad + " dana rada – mora biti bar ceo osnovni ciklus (" + C + " dana), pa posle noćne" });
                    }
                }
            }
            foreach (var g in nizovi.GroupBy(n => Kljuc(n.Item1)).Where(g => g.Count() > 1))
            {
                List<DateTime> poceci = g.Select(n => n.Item1).OrderBy(x => x).ToList();
                l.Add(new PrekrsajKodKuce { Kljuc = "DVA|" + g.Key + "|" + string.Join(",", poceci.Select(x => x.ToString("yyyyMMdd")).ToArray()), Datum = poceci[1],
                                            Poruka = NazivMeseca(g.Key) + ": počinju " + poceci.Count + " bloka kod kuće (" + string.Join(", ", poceci.Select(x => x.ToString("dd.MM.")).ToArray()) + ") – dozvoljen je jedan po kalendarskom mesecu" });
            }
            // Mesec bez bloka (samo meseci koje podaci pokrivaju ceo).
            var saBlokom = new HashSet<int>(nizovi.Select(n => Kljuc(n.Item1)));
            for (int m = Kljuc(prvi); m <= Kljuc(poslednji); m++)
            {
                DateTime p = IzKljuca(m), k = p.AddMonths(1).AddDays(-1);
                if (p < prvi || k > poslednji || saBlokom.Contains(m) || kalendar != null) continue;
                l.Add(new PrekrsajKodKuce { Kljuc = "BEZ|" + m, Datum = p, SamoInfo = true, Poruka = NazivMeseca(m) + ": u mesecu ne počinje blok kod kuće" });
            }
            return l;
        }

        // Dan je „posle noćne“: juče noćna, ili juče odmor iz noćne (R) a prekjuče noćna (OP_077).
        private static bool PosleNoci(Dictionary<DateTime, FiksniDan> poDanu, DateTime dan)
        {
            FiksniDan juce, prekjuce;
            if (!poDanu.TryGetValue(dan.AddDays(-1), out juce)) return false;
            if (juce.Tip == 'N') return true;
            return juce.Tip == TurnusStavke.OdmorIzNocne && poDanu.TryGetValue(dan.AddDays(-2), out prekjuce) && prekjuce.Tip == 'N';
        }

        // Prvi dan posle noćne kada je posle bloka (do krajPre) prošao bar ceo osnovni ciklus rada.
        private static DateTime DozvoljenPosle(Dictionary<DateTime, FiksniDan> poDanu, DateTime krajPre, int c)
        {
            DateTime x = krajPre.AddDays(c + 1);
            for (int i = 0; i < 62; i++, x = x.AddDays(1))
            {
                FiksniDan danas;
                if (PosleNoci(poDanu, x) && !(poDanu.TryGetValue(x, out danas) && danas.Tip == TurnusStavke.OdmorIzNocne)) return x;
            }
            return krajPre.AddDays(c + 1);
        }

        // Intervali za dijagram (tab Pravila): simulacija bez plana, osoba i od n, od prvog dana u mesecu.
        internal static SimulacijaKodKuce Primer(IList<PraviloDana> osnovne, DateTime prviDan, DateTime doIskljucivo, int osoba, int broj)
        {
            int c = Dana(Ciklus(osnovne));
            return Simuliraj(new Ulaz
            {
                Osnovne = osnovne, Pocetak = new DateTime(prviDan.Year, prviDan.Month, 1), Pomak = c <= 0 ? 0 : TurnusPlan.Mod(osoba, c),
                DoIskljucivo = doIskljucivo, Indeks = osoba, Broj = broj
            });
        }

        // Kratak opis bloka za tooltip i kraj reda gantograma.
        internal static string Opis(BlokKodKuce b)
        {
            return "kod kuće " + b.Pocetak.ToString("dd.MM.") + "–" + b.Kraj.ToString("dd.MM.") + " (blok za " + NazivMeseca(b.KljucMeseca).TrimEnd('.') + ")";
        }
    }
}
