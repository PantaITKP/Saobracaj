using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Ono što je korisnik u pregledu potvrdio ili ispravio. Čuva se uz plan (tmpPlanOperatikaStavka) i važi i kad se tekst dopuni.
    internal static class VrstaIspravke
    {
        internal const string Stavka = "STAVKA",        // stavka se čita kao druga rečenica (Vrednost)
            Napomena = "NAPOMENA",                      // tekst nije zadatak
            Stanica = "STANICA",                        // naziv iz teksta → stanica
            Najava = "NAJAVA",                          // ID iz teksta → ceo broj najave; 0 = bez najave
            Lokomotiva = "LOKOMOTIVA",                  // broj iz teksta → lokomotiva
            Spor = "SPOR",                              // kad se dva pasusa ne slažu: koji važi
            Pocetak = "POCETAK",                        // odakle lokomotiva kreće u prvi zadatak
            Masa = "MASA",                              // bruto masa voza u tonama; ima prednost nad tekstom i najavom
            Prihvaceno = "PRIHVACENO";
    }

    internal sealed class IspravkaTeksta
    {
        internal string Vrsta, Kljuc, Vrednost;
        internal bool Pamti;                // naziv važi i za sledeće tekstove (tmpPlanOperatikaPojam)
    }

    internal sealed class IzborTeksta
    {
        internal string Naziv;
        internal IspravkaTeksta Ispravka;
    }

    internal sealed class PorukaTeksta
    {
        internal string Tekst;
        internal bool Trazi;                // „proveriti“; inače samo napomena
        internal List<IzborTeksta> Izbori = new List<IzborTeksta>();    // prvi je predlog
        internal StavkaTeksta Drugo;        // drugo mesto u tekstu
    }

    internal sealed class VozTeksta
    {
        internal string Oznaka;             // ID kako piše u tekstu; null = voz bez ID-a
        internal NajavaTmp Najava;
        internal List<NajavaTmp> IsteCifre = new List<NajavaTmp>();
        internal PrevozPosla Prevoz;
        internal string Naziv { get { return "ID " + (Oznaka ?? "bez broja"); } }
    }

    internal sealed class ZadatakTeksta
    {
        internal int RB;                    // ide uz zadatak plana kao TekstRB
        internal StavkaTeksta Izvor, Drugi; // Drugi: ista vožnja u pasusu druge lokomotive
        internal List<StavkaTeksta> Ostali = new List<StavkaTeksta>();      // ista vožnja u pasusu treće i sledećih lokomotiva
        internal bool Ima(StavkaTeksta x) { return x != null && (Izvor == x || Drugi == x || Ostali.Contains(x)); }
        internal string Vrsta;
        internal int? OdID, DoID, ViaID;
        internal bool OdNapisano;
        internal List<LokNaZadatku> Lokomotive = new List<LokNaZadatku>();
        internal List<KolaTeksta> Kola = new List<KolaTeksta>();
        internal List<VozTeksta> Vozovi = new List<VozTeksta>();
        internal MasaVoza Masa;             // samo za vožnju voza
        internal string Manevra;
        internal bool Carina, PoPotrebi, NaPoziv, PosleRaspreme;
        internal DateTime? Najranije, Kraj; // Kraj: do kada traje rasprema ili manevra
        internal List<PorukaTeksta> Poruke = new List<PorukaTeksta>();
        internal StanjeStavke Stanje { get { return Poruke.Any(p => p.Trazi) ? StanjeStavke.Proveriti : StanjeStavke.Prepoznato; } }
        internal int? BrojKola { get { return Kola.Count > 0 && Kola.All(k => k.Broj.HasValue) ? Kola.Sum(k => k.Broj.Value) : (int?)null; } }
        internal string Deo { get { return Kola.Count == 1 ? Kola[0].Deo : null; } }
        // Delovi istog voza su različita kola; bez oznake dela su ista.
        internal bool IstaKola(ZadatakTeksta x) { return Deo == null || x.Deo == null || Deo == x.Deo; }
        internal string Uloga(int lok) { return Lokomotive.Where(l => l.LokomotivaID == lok).Select(l => l.Uloga).FirstOrDefault(); }
    }

    internal sealed class PregledOperatike
    {
        internal string Tekst;
        internal DateTime Pocetak;
        internal List<PasusTeksta> Pasusi = new List<PasusTeksta>();
        internal List<ZadatakTeksta> Zadaci = new List<ZadatakTeksta>();        // redom iz teksta
        internal List<ZadatakTeksta> Redom = new List<ZadatakTeksta>();         // redom kojim mogu da se rade
        internal Dictionary<int, List<ZadatakTeksta>> Red = new Dictionary<int, List<ZadatakTeksta>>();
        internal List<int> Lokomotive = new List<int>();                        // redosled pasusa
        internal List<VozTeksta> Vozovi = new List<VozTeksta>();
        internal List<string> Sukobi = new List<string>();
        internal Dictionary<StavkaTeksta, List<PorukaTeksta>> Neprepoznato = new Dictionary<StavkaTeksta, List<PorukaTeksta>>();
        internal IEnumerable<StavkaTeksta> Stavke { get { return Pasusi.SelectMany(p => p.Stavke); } }
        internal int Prepoznato { get { return Zadaci.Count(z => z.Stanje == StanjeStavke.Prepoznato); } }
        internal int Proveriti { get { return Zadaci.Count(z => z.Stanje == StanjeStavke.Proveriti); } }
    }

    internal sealed class SifarnikOperatike
    {
        internal List<StanicaTeksta> Stanice = new List<StanicaTeksta>();
        internal List<KeyValuePair<string, int>> Pojmovi = new List<KeyValuePair<string, int>>();
        internal List<LokomotivaPlana> Lokomotive = new List<LokomotivaPlana>();
        internal List<NajavaTmp> Najave = new List<NajavaTmp>();                // sve sa ciframa iz teksta
        internal IDictionary<int, StanicaNajave> StaniceNajava = new Dictionary<int, StanicaNajave>();
        internal Func<int, int, decimal?> Km = (a, b) => null;
        internal TmpParametri Parametri = new TmpParametri();
    }

    // Od pročitanog teksta do zadataka (dorada v5, 3.2–3.4): isti voz iz dva pasusa je jedan zadatak, ID se vezuje za najavu, a redosled ostaje iz teksta.
    internal sealed partial class TmpOperatika
    {
        private readonly SifarnikOperatike u;
        private readonly List<IspravkaTeksta> ispravke;
        private readonly TmpOperatikaStanice stanice;
        private readonly PregledOperatike r = new PregledOperatike();
        private readonly Dictionary<int, LokomotivaPlana> lokPoCiframa = new Dictionary<int, LokomotivaPlana>();
        private readonly HashSet<int> saPasusom = new HashSet<int>();

        private TmpOperatika(SifarnikOperatike sifarnik, IEnumerable<IspravkaTeksta> isp)
        {
            u = sifarnik;
            ispravke = (isp ?? new IspravkaTeksta[0]).ToList();
            var pojmovi = u.Pojmovi.Concat(ispravke.Where(x => x.Vrsta == VrstaIspravke.Stanica).Select(x => new KeyValuePair<string, int>(x.Kljuc, Ceo(x.Vrednost)))).ToList();
            stanice = new TmpOperatikaStanice(u.Stanice, pojmovi);
            foreach (LokomotivaPlana l in u.Lokomotive)
            {
                string c = new string((l.Broj ?? "").Where(char.IsDigit).ToArray());
                if (c.Length >= 6) lokPoCiframa[int.Parse(c.Substring(0, 6))] = l;
            }
        }

        private static int Ceo(string s) { int n; return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0; }
        private string Vrednost(string vrsta, string kljuc) { return ispravke.Where(x => x.Vrsta == vrsta && x.Kljuc == kljuc).Select(x => x.Vrednost).LastOrDefault(); }
        private static IspravkaTeksta Isp(string vrsta, string kljuc, string vrednost, bool pamti = false) { return new IspravkaTeksta { Vrsta = vrsta, Kljuc = kljuc, Vrednost = vrednost, Pamti = pamti }; }
        private string St(int? id) { return id.HasValue ? stanice.Naziv(id.Value) : "?"; }

        // Brojevi najava koje treba pročitati iz baze.
        internal static List<int> Brojevi(string tekst, IEnumerable<IspravkaTeksta> isp)
        {
            var prazne = new TmpOperatikaStanice(new StanicaTeksta[0]);
            IEnumerable<string> tekstovi = new[] { tekst }.Concat((isp ?? new IspravkaTeksta[0]).Where(x => x.Vrsta == VrstaIspravke.Stavka).Select(x => "185.681 – " + x.Vrednost));
            return tekstovi.SelectMany(t => new TmpOperatikaTekst(t, prazne).Procitaj()).SelectMany(p => p.Stavke).SelectMany(x => x.Kola).SelectMany(k => k.Brojevi).Select(Ceo).Where(n => n > 0).Distinct().ToList();
        }

        internal static PregledOperatike Procitaj(string tekst, DateTime pocetak, SifarnikOperatike sifarnik, IEnumerable<IspravkaTeksta> ispravke = null)
        {
            var o = new TmpOperatika(sifarnik, ispravke);
            o.r.Tekst = tekst ?? "";
            o.r.Pocetak = pocetak;
            o.Sastavi();
            return o.r;
        }

        private void Sastavi()
        {
            r.Pasusi = new TmpOperatikaTekst(r.Tekst, stanice).Procitaj();
            foreach (PasusTeksta p in r.Pasusi) for (int i = 0; i < p.Stavke.Count; i++) p.Stavke[i] = Ispravi(p, p.Stavke[i]);
            StaniceIzNajava();
            foreach (PasusTeksta p in r.Pasusi.Where(x => x.Loks.Count > 0)) Pasus(p);
            foreach (StavkaTeksta x in r.Stavke.Where(q => q.Stanje == StanjeStavke.Neprepoznato && !r.Neprepoznato.ContainsKey(q)).ToList()) Neprepoznata(x, x.Fali);
            Spari();
            for (int i = 0; i < r.Zadaci.Count; i++) r.Zadaci[i].RB = i + 1;
            PoveziVozove();
            Redosled();
            Stanice();
            PoveziKola();
            Mase();
            Prevozi();
            foreach (ZadatakTeksta z in r.Zadaci) { StanicePoruke(z); Razlike(z); }
            foreach (ZadatakTeksta z in r.Zadaci) foreach (StavkaTeksta x in new[] { z.Izvor, z.Drugi }.Concat(z.Ostali)) if (x != null) x.Stanje = z.Stanje;
        }

        private StavkaTeksta Ispravi(PasusTeksta p, StavkaTeksta x)
        {
            if (ispravke.Any(q => q.Vrsta == VrstaIspravke.Napomena && q.Kljuc == x.Kljuc)) { x.Vrsta = null; x.Fali = null; x.Stanje = StanjeStavke.Napomena; return x; }
            string zamena = Vrednost(VrstaIspravke.Stavka, x.Kljuc);
            if (zamena == null || p.Loks.Count == 0) return x;
            StavkaTeksta n = new TmpOperatikaTekst(p.Naslov + " – " + zamena, stanice).Procitaj().SelectMany(q => q.Stavke).FirstOrDefault(q => q.Vrsta != null);
            if (n == null) return x;
            n.Pasus = x.Pasus; n.Recenica = x.Recenica; n.Od = x.Od; n.Duzina = x.Duzina; n.Tekst = x.Tekst; n.Kljuc = x.Kljuc;
            return n;
        }

        // „Iz HIP-a prevlači 23 Za tov. (ID 1853)“: naziv nije u šifarniku, a najava kaže gde su kola. To je predlog koji korisnik potvrđuje.
        // Samo za početak voza koji još nije krenuo: krajnja stanica iz teksta može da bude i usput.
        private void StaniceIzNajava()
        {
            Func<MestoTeksta, bool> nema = m => m != null && !m.ID.HasValue;
            Func<StavkaTeksta, List<int>> brojevi = x => x.Kola.SelectMany(k => k.Brojevi).Select(Ceo).Distinct().ToList();
            List<StavkaTeksta> voznje = r.Stavke.Where(x => x.Vrsta == VrstaZadatka.Prevoz).ToList();
            foreach (StavkaTeksta x in voznje.Where(q => nema(q.Iz)))
            {
                List<int> b = brojevi(x);
                if (b.Count != 1) continue;
                NajavaTmp n = Najava(b[0], u.Najave.Where(q => q.ID % 10000 == b[0] % 10000).ToList());
                if (n == null || n.Status == 8 || n.Status == UPutu) continue;
                int? a = Kraj(n, true);
                bool? tov = TmpNajave.Tovareno(n);
                if (!a.HasValue || (x.Do != null && x.Do.ID == a) || x.Kola.Any(k => k.TovPraz || !k.Tovareno.HasValue || (tov.HasValue && k.Tovareno != tov))) continue;
                if (voznje.Any(q => q != x && brojevi(q).Any(w => w % 10000 == b[0] % 10000) && q.Iz != null && q.Iz.ID == a)) continue;
                string k0 = TmpOperatikaStanice.Kljuc(x.Iz.Tekst);
                foreach (StavkaTeksta q in r.Stavke.Where(w => w.Vrsta != null))
                {
                    bool nasao = false;
                    foreach (MestoTeksta m in new[] { q.Iz, q.Do, q.Via }.Where(w => nema(w) && TmpOperatikaStanice.Kljuc(w.Tekst) == k0))
                    {
                        m.Nalaz = new NalazStanice { ID = a, Priblizno = true, Kandidati = { a.Value }, Opis = "Naziv nije u šifarniku; kola su po najavi " + n.ID + " u st. " + St(a) + "." };
                        nasao = true;
                    }
                    if (!nasao || q.Stanje != StanjeStavke.Neprepoznato) continue;
                    q.Fali = TmpOperatikaTekst.Nepotpuna(q);
                    if (q.Fali == null) q.Stanje = StanjeStavke.Prepoznato;
                }
            }
        }

        private void Neprepoznata(StavkaTeksta x, string zasto)
        {
            x.Stanje = StanjeStavke.Neprepoznato;
            var l = new List<PorukaTeksta>();
            r.Neprepoznato[x] = l;
            var p = new PorukaTeksta { Trazi = true, Tekst = zasto ?? "Program ne zna šta ovaj deo teksta znači. Pretvoriti ga u zadatak („Ispravi…“) ili označiti kao napomenu." };
            foreach (MestoTeksta m in new[] { x.Iz, x.Do, x.Via }.Where(q => q != null && !q.ID.HasValue)) p.Izbori.AddRange(m.Nalaz.Kandidati.Select(id => IzborStanice(m, id)));
            l.Add(p);
        }

        private IzborTeksta IzborStanice(MestoTeksta m, int id)
        {
            string k = TmpOperatikaStanice.Kljuc(m.Tekst);
            return new IzborTeksta { Naziv = "„" + m.Tekst + "“ je " + St(id), Ispravka = Isp(VrstaIspravke.Stanica, k, id.ToString(CultureInfo.InvariantCulture), !k.Contains("/")) };
        }

        private int? Lok(LokTeksta l, out PorukaTeksta poruka)
        {
            poruka = null;
            string v = Vrednost(VrstaIspravke.Lokomotiva, l.Cifre);
            if (v != null) return Ceo(v);
            LokomotivaPlana x;
            if (lokPoCiframa.TryGetValue(Ceo(l.Cifre), out x)) return x.ID;
            poruka = new PorukaTeksta { Trazi = true, Tekst = "Lokomotiva " + l.Oznaka + " nije u šifarniku." };
            foreach (KeyValuePair<int, LokomotivaPlana> q in lokPoCiframa.OrderBy(q => q.Key.ToString("000000").Zip(l.Cifre, (a, b) => a == b ? 0 : 1).Sum()).ThenBy(q => q.Key).Take(6))
                poruka.Izbori.Add(new IzborTeksta { Naziv = l.Oznaka + " je " + q.Value.Oznaka, Ispravka = Isp(VrstaIspravke.Lokomotiva, l.Cifre, q.Value.ID.ToString()) });
            return null;
        }

        private void Pasus(PasusTeksta p)
        {
            var svoje = new List<int>();
            foreach (LokTeksta l in p.Loks)
            {
                PorukaTeksta m;
                int? id = Lok(l, out m);
                if (!id.HasValue)
                {
                    foreach (StavkaTeksta x in p.Stavke.Where(q => q.Vrsta != null)) { Neprepoznata(x, null); r.Neprepoznato[x].Clear(); r.Neprepoznato[x].Add(m); }
                    return;
                }
                if (!svoje.Contains(id.Value)) svoje.Add(id.Value);
            }
            foreach (int id in svoje) { saPasusom.Add(id); if (!r.Lokomotive.Contains(id)) r.Lokomotive.Add(id); }
            StavkaTeksta nejasna = null;                // vožnja koja nije prepoznata, neposredno ispred ovog zadatka
            foreach (StavkaTeksta x in p.Stavke.Where(q => q.Vrsta != null))
            {
                if (x.Stanje == StanjeStavke.Neprepoznato) { if (x.Vrsta == VrstaZadatka.Prevoz || x.Vrsta == VrstaZadatka.Rezi) nejasna = x; continue; }
                var z = new ZadatakTeksta
                {
                    Izvor = x, Vrsta = x.Vrsta, OdID = x.Iz == null ? null : x.Iz.ID, OdNapisano = x.Iz != null, DoID = x.Do == null ? null : x.Do.ID, ViaID = x.Via == null ? null : x.Via.ID, Kola = x.Kola, Manevra = x.Manevra,
                    Carina = x.Carina, PoPotrebi = x.PoPotrebi, NaPoziv = x.NaPoziv, Najranije = x.Polazak == null ? (DateTime?)null : x.Polazak.Kada(r.Pocetak, u.Parametri), Kraj = x.Kraj == null ? (DateTime?)null : x.Kraj.Kada(r.Pocetak, u.Parametri)
                };
                for (int i = 0; i < svoje.Count; i++) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = svoje[i], Uloga = x.PreveziSe ? UlogaLok.PreveziSe : i == 0 ? UlogaLok.Vucna : UlogaLok.Druga });
                if (x.Provera != null)
                {
                    string kp = x.Kljuc + "|oblik";
                    z.Poruke.Add(new PorukaTeksta { Trazi = Vrednost(VrstaIspravke.Prihvaceno, kp) == null, Tekst = x.Provera, Izbori = { new IzborTeksta { Naziv = "Dobro je pročitano", Ispravka = Isp(VrstaIspravke.Prihvaceno, kp, "1") } } });
                }
                if (x.CarinaMesto != null) z.Poruke.Add(new PorukaTeksta { Tekst = "Carina iz teksta: " + x.CarinaMesto + ". Ne menja vreme u planu." });
                PorukaTeksta losa = null;
                bool prva = x.PreveziSe;
                foreach (LokTeksta l in x.Loks)
                {
                    int? id = Lok(l, out losa);
                    if (!id.HasValue) break;
                    if (z.Uloga(id.Value) != null) continue;
                    var n = new LokNaZadatku { LokomotivaID = id.Value, Uloga = prva ? UlogaLok.Vucna : x.PreveziSe && l.Uloga == UlogaLok.Vucna ? UlogaLok.Druga : l.Uloga };
                    if (prva) z.Lokomotive.Insert(0, n); else z.Lokomotive.Add(n);
                    prva = false;
                }
                if (losa != null) { Neprepoznata(x, null); r.Neprepoznato[x].Clear(); r.Neprepoznato[x].Add(losa); continue; }
                // „… do HIP-a gde će da radi postavku …“: mesto manevre je kraj vožnje koja nije ušla u plan, a ne stanica pre nje.
                if (nejasna != null && x.Iz == null)
                {
                    if (nejasna.Do != null && nejasna.Do.ID.HasValue) z.OdID = nejasna.Do.ID;
                    string kn = x.Kljuc + "|posle";
                    z.Poruke.Add(new PorukaTeksta { Trazi = Vrednost(VrstaIspravke.Prihvaceno, kn) == null, Drugo = nejasna, Tekst = "Vožnja ispred ovog zadatka nije prepoznata, pa ni stanica u kojoj zadatak počinje nije sigurna.", Izbori = { new IzborTeksta { Naziv = "Početna stanica je dobra", Ispravka = Isp(VrstaIspravke.Prihvaceno, kn, "1") } } });
                }
                nejasna = null;
                r.Zadaci.Add(z);
            }
        }

        // ---------- isti voz u pasusima dve lokomotive ----------

        private static HashSet<int> Cifre(ZadatakTeksta z) { return new HashSet<int>(z.Kola.SelectMany(k => k.Brojevi).Select(x => Ceo(x) % 10000)); }

        private void Spari()
        {
            foreach (ZadatakTeksta x in r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Izvor.Loks.Count > 0).ToList())
            {
                if (!r.Zadaci.Contains(x) || x.Drugi != null) continue;
                ZadatakTeksta a = x;
                HashSet<int> cifre = Cifre(a);
                // Pasusi koji su već u ovom zadatku. Lokomotiva koju pominje tek drugi pasus proverava se isto kao i ostale.
                var svoje = new HashSet<int>(SvojeLok(a));
                var gotove = new HashSet<int>();
                while (true)
                {
                    LokNaZadatku l = a.Lokomotive.FirstOrDefault(q => !svoje.Contains(q.LokomotivaID) && !gotove.Contains(q.LokomotivaID));
                    if (l == null) break;
                    int druga = l.LokomotivaID;
                    gotove.Add(druga);
                    if (!saPasusom.Contains(druga)) { a.Poruke.Add(new PorukaTeksta { Tekst = "Lokomotiva " + Oz(druga) + " nema svoj pasus, pa se planira samo ono što piše ovde." }); continue; }
                    ZadatakTeksta b = r.Zadaci.Where(q => q != a && q.Drugi == null && q.Vrsta == VrstaZadatka.Prevoz && SvojeLok(q).Contains(druga)).Select(q => new { Q = q, O = Ocena(a, cifre, svoje, q) }).Where(q => q.O >= 6).OrderByDescending(q => q.O).Select(q => q.Q).FirstOrDefault();
                    if (b == null) { NemaGa(a, druga); continue; }
                    // Zadatak nosi pasus lokomotive koja vuče.
                    ZadatakTeksta glavni = a.Izvor.PreveziSe && !b.Izvor.PreveziSe ? b : r.Zadaci.IndexOf(a) < r.Zadaci.IndexOf(b) || b.Izvor.PreveziSe ? a : b, drugi = glavni == a ? b : a;
                    foreach (int id in SvojeLok(b)) svoje.Add(id);
                    Spoji(glavni, drugi);
                    a = glavni;
                }
            }
        }

        private IEnumerable<int> SvojeLok(ZadatakTeksta z)
        {
            int n = r.Pasusi[z.Izvor.Pasus - 1].Loks.Count;
            foreach (LokTeksta l in r.Pasusi[z.Izvor.Pasus - 1].Loks.Take(n)) { PorukaTeksta p; int? id = Lok(l, out p); if (id.HasValue) yield return id.Value; }
        }

        private int Ocena(ZadatakTeksta a, HashSet<int> cifre, HashSet<int> svoje, ZadatakTeksta b)
        {
            if (!a.IstaKola(b)) return 0;
            HashSet<int> cb = Cifre(b);
            bool isti = cifre.Count > 0 && cifre.Overlaps(cb), pominje = b.Lokomotive.Any(l => svoje.Contains(l.LokomotivaID)), doIste = a.DoID == b.DoID;
            if (!isti && (cifre.Count > 0 && cb.Count > 0 || !pominje || !doIste)) return 0;
            if (!pominje && !(doIste && a.OdID == b.OdID)) return 0;
            return (isti ? 4 : 2) + (pominje ? 3 : 0) + (doIste ? 3 : 0) + (a.OdID == b.OdID ? 1 : 0) + (a.BrojKola == b.BrojKola ? 1 : 0);
        }

        private void NemaGa(ZadatakTeksta a, int druga)
        {
            string k = a.Izvor.Kljuc + "|nema|" + Oz(druga), v = Vrednost(VrstaIspravke.Spor, k);
            if (v == "skloni") { a.Lokomotive.RemoveAll(l => l.LokomotivaID == druga); return; }
            if (a.Poruke.Any(p => p.Tekst == "U pasusu lokomotive " + Oz(druga) + " nema ovog voza.")) return;
            a.Poruke.Add(new PorukaTeksta
            {
                Trazi = v == null, Tekst = "U pasusu lokomotive " + Oz(druga) + " nema ovog voza.",
                Izbori = { new IzborTeksta { Naziv = Oz(druga) + " je na ovom vozu", Ispravka = Isp(VrstaIspravke.Spor, k, "ostaje") }, new IzborTeksta { Naziv = Oz(druga) + " nije na ovom vozu", Ispravka = Isp(VrstaIspravke.Spor, k, "skloni") } }
            });
        }

        private string Oz(int lok) { LokomotivaPlana l = u.Lokomotive.FirstOrDefault(x => x.ID == lok); return l == null ? lok.ToString() : l.Oznaka; }

        private void Spoji(ZadatakTeksta a, ZadatakTeksta b)
        {
            foreach (StavkaTeksta x in new[] { b.Izvor, b.Drugi }.Concat(b.Ostali).Where(q => q != null)) if (a.Drugi == null) a.Drugi = x; else a.Ostali.Add(x);
            a.Poruke.AddRange(b.Poruke.Where(p => a.Poruke.All(q => q.Tekst != p.Tekst)));
            r.Zadaci.Remove(b);
            string pa = r.Pasusi[a.Izvor.Pasus - 1].Naslov, pb = r.Pasusi[b.Izvor.Pasus - 1].Naslov;
            Action<string, string, string, Action> spor = (sta, ovde, tamo, uzmi) =>
            {
                if (ovde == tamo) return;
                string k = a.Izvor.Kljuc + "|" + sta, v = Vrednost(VrstaIspravke.Spor, k);
                if (v == "2") uzmi();
                a.Poruke.Add(new PorukaTeksta
                {
                    Trazi = v == null, Drugo = b.Izvor, Tekst = "Pasusi se ne slažu (" + sta + "): " + pa + " – " + ovde + ", " + pb + " – " + tamo + ".",
                    Izbori = { new IzborTeksta { Naziv = "Važi pasus " + pa + ": " + ovde, Ispravka = Isp(VrstaIspravke.Spor, k, "1") }, new IzborTeksta { Naziv = "Važi pasus " + pb + ": " + tamo, Ispravka = Isp(VrstaIspravke.Spor, k, "2") } }
                });
            };
            Func<ZadatakTeksta, string> kola = z => string.Join(" + ", z.Kola.Select(k => (k.Broj.HasValue ? k.Broj.ToString() : "x") + " " + k.Serija + (k.Tovareno.HasValue ? k.Tovareno.Value ? " tov." : " praz." : "")));
            if (b.Kola.Count > 0 && a.Kola.Count > 0) spor("kola", kola(a), kola(b), () => a.Kola = b.Kola);
            else if (a.Kola.Count == 0) a.Kola = b.Kola;
            if (a.Kola.Count > 0 && b.Kola.Count > 0 && !Cifre(a).SetEquals(Cifre(b))) spor("ID", string.Join("/", a.Kola.SelectMany(k => k.Brojevi)), string.Join("/", b.Kola.SelectMany(k => k.Brojevi)), () => a.Kola = b.Kola);
            // Masa može da piše samo u jednom od dva pasusa.
            Func<ZadatakTeksta, decimal?> masa = z => z.Kola.Any(k => k.MasaT.HasValue) ? z.Kola.Sum(k => k.MasaT) : null;
            if (a.Kola != b.Kola && masa(b).HasValue)
            {
                Action uzmi = () => { foreach (KolaTeksta k in a.Kola) k.MasaT = null; a.Kola[a.Kola.Count - 1].MasaT = masa(b); };
                if (!masa(a).HasValue) uzmi(); else spor("masa", masa(a).Value.ToString("0") + " t", masa(b).Value.ToString("0") + " t", uzmi);
            }
            spor("krajnja stanica", St(a.DoID), St(b.DoID), () => a.DoID = b.DoID);
            if (a.OdNapisano && b.OdNapisano) spor("početna stanica", St(a.OdID), St(b.OdID), () => a.OdID = b.OdID);
            else if (b.OdNapisano) { a.OdID = b.OdID; a.OdNapisano = true; }
            foreach (LokNaZadatku l in b.Lokomotive)
            {
                string uloga = a.Uloga(l.LokomotivaID);
                if (uloga == null) { a.Lokomotive.Add(new LokNaZadatku { LokomotivaID = l.LokomotivaID, Uloga = l.Uloga == UlogaLok.Vucna ? UlogaLok.Druga : l.Uloga }); continue; }
                bool vuceA = uloga != UlogaLok.PreveziSe, vuceB = l.Uloga != UlogaLok.PreveziSe;
                if (vuceA != vuceB) spor("uloga " + Oz(l.LokomotivaID), vuceA ? "vuče" : "prevozi se", vuceB ? "vuče" : "prevozi se", () => a.Lokomotive.First(q => q.LokomotivaID == l.LokomotivaID).Uloga = vuceB ? UlogaLok.Druga : UlogaLok.PreveziSe);
            }
            a.ViaID = a.ViaID ?? b.ViaID;
            a.Carina |= b.Carina;
            a.Najranije = a.Najranije ?? b.Najranije;
            a.NaPoziv |= b.NaPoziv;
        }

        // ---------- redosled po lokomotivama ----------

        private void Redosled()
        {
            foreach (ZadatakTeksta z in r.Zadaci) foreach (LokNaZadatku l in z.Lokomotive) if (!r.Red.ContainsKey(l.LokomotivaID)) r.Red[l.LokomotivaID] = new List<ZadatakTeksta>();
            foreach (PasusTeksta p in r.Pasusi)
                foreach (StavkaTeksta x in p.Stavke)
                {
                    ZadatakTeksta z = r.Zadaci.FirstOrDefault(q => q.Ima(x));
                    if (z == null) continue;
                    foreach (int id in p.Loks.Select(l => { PorukaTeksta m; return Lok(l, out m); }).Where(id => id.HasValue).Select(id => id.Value))
                        if (z.Uloga(id) != null && !r.Red[id].Contains(z)) r.Red[id].Add(z);
                }
            // Lokomotiva pomenuta samo u tuđem pasusu: iza zadatka posle kog je u toj stanici, inače na kraju.
            foreach (ZadatakTeksta z in r.Zadaci)
                foreach (int id in z.Lokomotive.Select(l => l.LokomotivaID).Where(id => !r.Red[id].Contains(z)).ToList())
                {
                    List<ZadatakTeksta> l = r.Red[id];
                    int i = saPasusom.Contains(id) && z.OdID.HasValue ? l.FindLastIndex(q => q.DoID == z.OdID) : -1;
                    if (i >= 0) l.Insert(i + 1, z); else l.Add(z);
                    if (!r.Lokomotive.Contains(id)) r.Lokomotive.Add(id);
                }
            // Rasprema određuje kada sledeći zadatak sme da krene.
            foreach (List<ZadatakTeksta> l in r.Red.Values)
                for (int i = 0; i + 1 < l.Count; i++)
                {
                    if (l[i].Vrsta != VrstaZadatka.Rasprema) continue;
                    ZadatakTeksta n = l.Skip(i + 1).FirstOrDefault(q => q.Vrsta != VrstaZadatka.Rasprema);
                    if (n == null) continue;
                    n.PosleRaspreme = true;
                    if (l[i].Kraj.HasValue && (!n.Najranije.HasValue || n.Najranije < l[i].Kraj)) n.Najranije = l[i].Kraj;
                    n.NaPoziv |= l[i].NaPoziv;
                }
        }

        // ---------- vozovi i najave ----------

        // Najava tekuće pa prethodne godine (BrojNajave); u decembru može već da postoji i najava za sledeću godinu.
        private int? Broj(string b, List<NajavaTmp> l)
        {
            Func<int, bool> ima = id => l.Any(q => q.ID == id);
            return BrojNajave.Nadji(b, r.Pocetak.AddMonths(1), ima) ?? BrojNajave.Nadji(b, r.Pocetak, ima);
        }

        // Najava za broj iz teksta: izbor korisnika, inače po godini.
        private NajavaTmp Najava(int n, List<NajavaTmp> l)
        {
            string izbor = Vrednost(VrstaIspravke.Najava, n.ToString());
            if (izbor != null) return l.FirstOrDefault(q => q.ID == Ceo(izbor));
            int? id = Broj(n >= 10000 ? n.ToString() : n.ToString("0000"), l);
            return l.FirstOrDefault(q => q.ID == id);
        }

        private void PoveziVozove()
        {
            var poKljucu = new Dictionary<string, VozTeksta>();
            foreach (ZadatakTeksta z in r.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz || q.Vrsta == VrstaZadatka.Manevra))
                foreach (string b in z.Kola.SelectMany(k => k.Brojevi).Distinct())
                {
                    int n = Ceo(b);
                    List<NajavaTmp> l = u.Najave.Where(q => q.ID % 10000 == n % 10000).OrderByDescending(q => q.ID).ToList();
                    NajavaTmp naj = Najava(n, l);
                    string k = naj == null ? "t" + n : "n" + naj.ID;
                    VozTeksta v;
                    if (!poKljucu.TryGetValue(k, out v)) { poKljucu[k] = v = new VozTeksta { Oznaka = n >= 10000 ? b : n.ToString("0000"), Najava = naj, IsteCifre = l }; r.Vozovi.Add(v); }
                    if (!z.Vozovi.Contains(v)) z.Vozovi.Add(v);
                }
            // Voz bez ID-a: nastavak iste kompozicije u istom pasusu je isti voz.
            foreach (ZadatakTeksta z in r.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Count == 0))
            {
                ZadatakTeksta pre = r.Zadaci.TakeWhile(q => q != z).LastOrDefault(q => q.Izvor.Pasus == z.Izvor.Pasus && q.Vrsta == VrstaZadatka.Prevoz);
                bool isti = pre != null && pre.Vozovi.Count == 1 && pre.Vozovi[0].Oznaka == null && (!z.OdID.HasValue || pre.DoID == z.OdID) && pre.Kola.Select(k => k.Serija + k.Tovareno).SequenceEqual(z.Kola.Select(k => k.Serija + k.Tovareno));
                VozTeksta v = isti ? pre.Vozovi[0] : new VozTeksta();
                if (!isti) r.Vozovi.Add(v);
                z.Vozovi.Add(v);
            }
        }

        private const int UPutu = 5;                    // StatusVoza „U putu“
        private const int PredataDana = 30;             // kola posle predaje još stoje u stanici i rade se manevre
        private const decimal UzStanicuKm = 15;         // „Subotica“ u tekstu, „Subotica gr.“ u najavi

        private bool Blizu(int? a, int? b)
        {
            if (!a.HasValue || !b.HasValue) return false;
            if (a == b) return true;
            decimal? km = u.Km(a.Value, b.Value);
            return km.HasValue && km <= UzStanicuKm;
        }

        // Razlika koja ne dovodi u pitanje da je to ta najava: piše uz zadatak, ali se ne traži potvrda. Uvek važi tekst.
        private bool SigurnoTa(ZadatakTeksta z, NajavaTmp n, List<string> ne)
        {
            if (n.Status == 8 || ne.Any(x => x.StartsWith("u tekstu") || x.StartsWith("broj kola"))) return false;
            int? a = Kraj(n, true), b = Kraj(n, false);
            if (z.Vrsta == VrstaZadatka.Manevra)
            {
                // Utovar, istovar ili izmena na početku ili kraju puta; posle predaje samo na kraju, i to nedavne.
                if (Gotova(n)) return n.StvarnaPredaja.HasValue && n.StvarnaPredaja >= r.Pocetak.AddDays(-PredataDana) && Blizu(z.OdID, b);
                return Blizu(z.OdID, a) || Blizu(z.OdID, b);
            }
            if (Gotova(n) || z.Vozovi.Count != 1 || z.Deo != null || !z.BrojKola.HasValue || z.BrojKola != n.BrojKola || !a.HasValue || !b.HasValue || !z.OdID.HasValue || !z.DoID.HasValue) return false;
            bool serija = ne.Any(x => x.StartsWith("serija")), stanice = ne.Any(x => x.StartsWith("stanice"));
            if (serija && stanice) return false;
            decimal? pre = u.Km(z.OdID.Value, b.Value), posle = z.DoID == b ? 0 : u.Km(z.DoID.Value, b.Value);
            // Ista kola na obilaznom putu: posle ove vožnje su bliže cilju.
            return stanice ? pre.HasValue && posle.HasValue && posle < pre : true;
        }

        private static bool Gotova(NajavaTmp n) { return n.StvarnaPredaja.HasValue || n.Status == 7 || n.Status == 8; }

        private string OpisNajave(NajavaTmp n)
        {
            PrevozPosla x = TmpNajave.Jedan(n, u.StaniceNajava, r.Pocetak, u.Parametri);
            return n.ID + ", " + Relacija(n) + ", " + (n.BrojKola.HasValue ? n.BrojKola.ToString() : "?") + " " + (n.Serija ?? "").Trim() + (x.Tovareno.HasValue ? x.Tovareno.Value ? " tov." : " praz." : "") + (n.Primanje.HasValue ? ", primanje " + n.Primanje.Value.ToString("dd.MM.yyyy. HH:mm") : "") + ", " + x.Stanje + (n.StvarnaPredaja.HasValue ? " " + n.StvarnaPredaja.Value.ToString("dd.MM.yyyy") : "");
        }

        private string Relacija(NajavaTmp n)
        {
            Func<int?, string> st = id => { StanicaNajave s; return id.HasValue && u.StaniceNajava.TryGetValue(id.Value, out s) ? (s.Naziv ?? "").Trim() : "?"; };
            return st(TmpNajave.Merodavna(n.Otpravna, n.OtpravnaGr, u.StaniceNajava)) + " – " + st(TmpNajave.Merodavna(n.Uputna, n.UputnaGr, u.StaniceNajava));
        }

        private int? Kraj(NajavaTmp n, bool pocetni)
        {
            StanicaNajave s;
            int? id = pocetni ? TmpNajave.Merodavna(n.Otpravna, n.OtpravnaGr, u.StaniceNajava) : TmpNajave.Merodavna(n.Uputna, n.UputnaGr, u.StaniceNajava);
            return id.HasValue && u.StaniceNajava.TryGetValue(id.Value, out s) && !s.Nema ? s.PlanID : null;
        }

        // Zadatak može da bude deo puta najave: stanice iz teksta su na putu od početne do krajnje, uz razuman obilazak.
        private bool NaPutu(NajavaTmp n, int? od, int? doS)
        {
            int? a = Kraj(n, true), b = Kraj(n, false);
            if (!a.HasValue || !b.HasValue) return true;        // nema sa čim da se uporedi
            var mesta = new List<int> { a.Value };
            if (od.HasValue) mesta.Add(od.Value);
            if (doS.HasValue) mesta.Add(doS.Value);
            mesta.Add(b.Value);
            decimal zbir = 0;
            for (int i = 0; i + 1 < mesta.Count; i++)
            {
                if (mesta[i] == mesta[i + 1]) continue;
                decimal? km = u.Km(mesta[i], mesta[i + 1]);
                if (!km.HasValue) return true;
                zbir += km.Value;
            }
            decimal? ceo = a == b ? 0 : u.Km(a.Value, b.Value);
            return !ceo.HasValue || zbir <= ceo.Value * 1.25m + 40;
        }

        private static bool IstaSerija(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return true;
            Func<string, string[]> d = s => s.ToLowerInvariant().Split(new[] { '/', ',', ' ', '+' }, StringSplitOptions.RemoveEmptyEntries);
            return d(a).Any(x => d(b).Any(y => x.StartsWith(y) || y.StartsWith(x)));
        }

        private List<string> Neslaganja(ZadatakTeksta z, NajavaTmp n, bool jedina)
        {
            var l = new List<string>();
            if (z.Vrsta == VrstaZadatka.Prevoz && !NaPutu(n, z.OdNapisano || z.OdID.HasValue ? z.OdID : null, z.DoID)) l.Add("stanice: u tekstu " + St(z.OdID) + " – " + St(z.DoID) + ", u najavi " + Relacija(n));
            if (jedina && z.Deo == null && z.BrojKola.HasValue && n.BrojKola.HasValue && z.BrojKola != n.BrojKola) l.Add("broj kola: u tekstu " + z.BrojKola + ", u najavi " + n.BrojKola);
            string serija = string.Join("/", z.Kola.Select(k => k.Serija).Where(s => s != null));
            if (!IstaSerija(serija, n.Serija)) l.Add("serija: u tekstu " + serija + ", u najavi " + n.Serija.Trim());
            bool? tov = TmpNajave.Tovareno(n);
            List<bool?> t = z.Kola.Where(k => jedina || k.Brojevi.Any(b => Ceo(b) % 10000 == n.ID % 10000)).Where(k => !k.TovPraz && k.Tovareno.HasValue).Select(k => k.Tovareno).Distinct().ToList();
            if (t.Count == 1 && tov.HasValue && t[0] != tov) l.Add("u tekstu " + (t[0].Value ? "tovarena" : "prazna") + ", u najavi " + (tov.Value ? "tovarena" : "prazna"));
            return l;
        }

        private void Razlike(ZadatakTeksta z)
        {
            bool jedina = z.Vozovi.Count == 1;
            foreach (VozTeksta v in z.Vozovi)
            {
                if (v.Oznaka == null && z.Kola.Count == 0 && z.Lokomotive.Any(l => l.Uloga == UlogaLok.PreveziSe)) { z.Poruke.Add(new PorukaTeksta { Tekst = "U vozu su samo lokomotive." }); continue; }
                if (v.Oznaka == null) { z.Poruke.Add(new PorukaTeksta { Tekst = ZnaMasu(z) ? "Voz nema ID: dužina nije proverena." : "Voz nema ID: masa i dužina nisu proverene." }); continue; }
                string broj = Ceo(v.Oznaka).ToString(), izabrano = Vrednost(VrstaIspravke.Najava, broj);
                if (v.Najava == null)
                {
                    z.Poruke.Add(new PorukaTeksta
                    {
                        Trazi = izabrano == null, Tekst = v.IsteCifre.Count == 0 || izabrano == null ? "Najava sa brojem " + v.Oznaka + " ne postoji" + (v.IsteCifre.Count == 0 ? "" : " u ovoj ni u prethodnoj godini") + ". Zadatak ostaje sa podacima iz teksta: " + (ZnaMasu(z) ? "dužina nije proverena." : "masa i dužina nisu proverene.") : ZnaMasu(z) ? "Voz je bez najave: dužina nije proverena." : "Voz je bez najave: masa i dužina nisu proverene.",
                        Izbori = new[] { new IzborTeksta { Naziv = "Ostaje bez najave", Ispravka = Isp(VrstaIspravke.Najava, broj, "0") } }.Concat(v.IsteCifre.Take(6).Select(n => IzborNajave(z, n, broj))).ToList()
                    });
                    continue;
                }
                if (z.Masa != null && !z.Masa.T.HasValue && v == z.Vozovi[0]) z.Poruke.Add(new PorukaTeksta { Tekst = "Masa nije proverena: " + z.Masa.Opis.TrimEnd('.') + "." });
                List<string> ne = Neslaganja(z, v.Najava, jedina);
                if (Gotova(v.Najava)) ne.Insert(0, v.Najava.Status == 8 ? "najava je otkazana" : "najava je predata" + (v.Najava.StvarnaPredaja.HasValue ? " " + v.Najava.StvarnaPredaja.Value.ToString("dd.MM.yyyy. HH:mm") : ""));
                if (ne.Count == 0) continue;
                string k = z.Izvor.Kljuc + "|najava|" + v.Najava.ID;
                var izbori = new List<IzborTeksta> { new IzborTeksta { Naziv = "Važi tekst, uz najavu " + v.Najava.ID, Ispravka = Isp(VrstaIspravke.Prihvaceno, k, "1") } };
                izbori.AddRange(v.IsteCifre.Where(n => n != v.Najava).OrderBy(n => Neslaganja(z, n, jedina).Count + (Gotova(n) ? 1 : 0)).ThenByDescending(n => n.ID).Take(6).Select(n => IzborNajave(z, n, broj)));
                izbori.Add(new IzborTeksta { Naziv = "Bez najave", Ispravka = Isp(VrstaIspravke.Najava, broj, "0") });
                z.Poruke.Add(new PorukaTeksta { Trazi = Vrednost(VrstaIspravke.Prihvaceno, k) == null && !SigurnoTa(z, v.Najava, ne), Tekst = "Najava " + OpisNajave(v.Najava) + ". Ne slaže se: " + string.Join("; ", ne) + ". Važi tekst.", Izbori = izbori });
            }
        }

        private IzborTeksta IzborNajave(ZadatakTeksta z, NajavaTmp n, string broj)
        {
            return new IzborTeksta { Naziv = "Najava " + OpisNajave(n) + (!Gotova(n) && Neslaganja(z, n, z.Vozovi.Count == 1).Count == 0 ? " (slaže se)" : ""), Ispravka = Isp(VrstaIspravke.Najava, broj, n.ID.ToString()) };
        }

        // ---------- stanice ----------

        private void StanicePoruke(ZadatakTeksta z)
        {
            foreach (MestoTeksta m in new[] { z.Izvor.Iz, z.Izvor.Do, z.Izvor.Via }.Where(q => q != null && !q.Nalaz.Sigurno))
                z.Poruke.Add(new PorukaTeksta { Trazi = true, Tekst = "„" + m.Tekst + "“: " + (m.ID.HasValue ? m.Nalaz.Opis + " Uzeto je " + St(m.ID) + "." : "stanica nije prepoznata, pa put voza bira program."), Izbori = m.Nalaz.Kandidati.Select(id => IzborStanice(m, id)).ToList() });
        }

        private void Stanice()
        {
            foreach (int lok in r.Lokomotive.Where(r.Red.ContainsKey))
            {
                LokomotivaPlana l = u.Lokomotive.FirstOrDefault(x => x.ID == lok);
                int? gps = l == null ? null : l.StanicaID, gde = null;
                List<ZadatakTeksta> red = r.Red[lok];
                bool prvi = true;
                foreach (ZadatakTeksta z in red)
                {
                    bool svoj = SvojeLok(z).Contains(lok) || (z.Drugi != null);
                    if (!z.OdID.HasValue && svoj)
                    {
                        string v = Vrednost(VrstaIspravke.Pocetak, z.Izvor.Kljuc);
                        if (v != null) z.OdID = Ceo(v);
                        else if (gde.HasValue) z.OdID = gde;
                        else
                        {
                            z.OdID = z.Vrsta == VrstaZadatka.Prevoz ? OdakleKola(z) ?? gps : gps;
                            if (VozUPutu(z, l)) z.OdID = gps;
                        }
                    }
                    if (prvi && z.OdID.HasValue && l != null && z.Vrsta != VrstaZadatka.Rezi) Pocetak(z, l, gps);
                    if (!z.OdID.HasValue) z.Poruke.Add(new PorukaTeksta { Trazi = true, Tekst = "Nije poznato odakle " + Oz(lok) + " kreće: u tekstu ne piše, a lokomotiva nema poziciju. Upisati njenu stanicu ili ispraviti stavku." });
                    if (gde.HasValue && z.OdID.HasValue && z.OdID != gde && z.OdNapisano)
                    {
                        string k = z.Izvor.Kljuc + "|nastavak";
                        z.Poruke.Add(new PorukaTeksta { Trazi = saPasusom.Contains(lok) && Vrednost(VrstaIspravke.Prihvaceno, k) == null, Tekst = Oz(lok) + " je posle prethodnog zadatka u st. " + St(gde) + ", a ovaj počinje u st. " + St(z.OdID) + ". Između ide reži.", Izbori = { new IzborTeksta { Naziv = "Između ide reži " + St(gde) + " – " + St(z.OdID), Ispravka = Isp(VrstaIspravke.Prihvaceno, k, "1") } } });
                    }
                    if (z.Vrsta != VrstaZadatka.Prevoz && z.Vrsta != VrstaZadatka.Rezi) z.DoID = z.OdID;
                    if (z.Vrsta == VrstaZadatka.Rezi && z.OdID.HasValue && z.OdID == z.DoID) z.Poruke.Add(new PorukaTeksta { Tekst = Oz(lok) + " je već u st. " + St(z.DoID) + ", pa ova vožnja ne postoji u planu." });
                    gde = z.DoID ?? gde;
                    prvi = false;
                }
            }
        }

        // Voz je krenuo, a lokomotiva je sa njim između početne stanice i one do koje ide: zadatak je ostatak te vožnje.
        private bool VozUPutu(ZadatakTeksta z, LokomotivaPlana l)
        {
            if (z.Vrsta != VrstaZadatka.Prevoz || l == null || l.IzvorPozicije != "GPS" || !l.StanicaID.HasValue || !(l.VremePozicije >= r.Pocetak.AddHours(-12)) || !z.OdID.HasValue || !z.DoID.HasValue) return false;
            int gps = l.StanicaID.Value, od = z.OdID.Value;
            if (gps == od || gps == z.DoID || z.Vozovi.Count == 0 || z.Vozovi.Any(v => v.Najava == null || v.Najava.Status != UPutu || Kraj(v.Najava, true) != od)) return false;
            decimal? ceo = u.Km(od, z.DoID.Value), a = u.Km(od, gps), b = u.Km(gps, z.DoID.Value);
            if (!ceo.HasValue || !a.HasValue || !b.HasValue || a + b > ceo * 1.1m + 10) return false;
            string k = z.Izvor.Kljuc;
            z.Poruke.Add(new PorukaTeksta { Tekst = "Voz je u putu: " + l.Oznaka + " je u st. " + St(gps) + " (" + l.OpisPozicije() + "), pa zadatak počinje tu.", Izbori = { new IzborTeksta { Naziv = "Zadatak počinje u st. " + St(od), Ispravka = Isp(VrstaIspravke.Pocetak, k, od.ToString()) } } });
            return true;
        }

        // Kola su tamo gde ih je ostavio raniji zadatak iz teksta, a inače u početnoj stanici posla.
        private int? OdakleKola(ZadatakTeksta z)
        {
            VozTeksta v = z.Vozovi.FirstOrDefault();
            if (v == null) return null;
            int? pocetna = v.Najava == null ? null : Kraj(v.Najava, true);
            List<ZadatakTeksta> ostali = r.Zadaci.Where(q => q != z && q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Contains(v) && z.IstaKola(q) && q.DoID.HasValue && q.DoID != z.DoID).ToList();
            // Dalji deo puta istog voza, posle ovog zadatka, ne može da bude njegov početak.
            var posle = new HashSet<int>();
            if (z.DoID.HasValue) posle.Add(z.DoID.Value);
            for (int n = -1; n != posle.Count;) { n = posle.Count; foreach (ZadatakTeksta q in ostali.Where(q => q.OdNapisano && q.OdID.HasValue && posle.Contains(q.OdID.Value))) posle.Add(q.DoID.Value); }
            ostali.RemoveAll(q => q.OdNapisano && q.OdID.HasValue && posle.Contains(q.OdID.Value));
            var zauzete = new HashSet<int>(ostali.Where(q => q.OdNapisano && q.OdID.HasValue).Select(q => q.OdID.Value));
            Func<int?, decimal> daljina = st => !pocetna.HasValue || !st.HasValue ? -1 : st == pocetna ? 0 : u.Km(pocetna.Value, st.Value) ?? -1;
            decimal moja = daljina(z.DoID);
            // Zadatak koji ni sam nema početnu stanicu je pre ovog samo ako kola ostavlja bliže početku puta.
            ZadatakTeksta pre = ostali.Where(q => !zauzete.Contains(q.DoID.Value) && (q.OdNapisano || (moja >= 0 && daljina(q.DoID) >= 0 ? daljina(q.DoID) < moja : q.RB < z.RB))).OrderByDescending(q => daljina(q.DoID)).ThenBy(q => q.RB).FirstOrDefault();
            if (pre != null) return pre.DoID;
            // Ceo voz se u nekoj usputnoj stanici tek postavlja manevrom, pa odatle i kreće.
            ZadatakTeksta m = r.Zadaci.FirstOrDefault(q => q.Vrsta == VrstaZadatka.Manevra && q.OdNapisano && q.OdID.HasValue && q.OdID != z.DoID && z.Vozovi.All(w => w.Oznaka != null && q.Vozovi.Contains(w)) && moja > 0 && daljina(q.OdID) >= 0 && daljina(q.OdID) < moja);
            return m != null ? m.OdID : pocetna;
        }

        private void Pocetak(ZadatakTeksta z, LokomotivaPlana l, int? gps)
        {
            if (!gps.HasValue || gps == z.OdID) return;
            decimal? km = u.Km(gps.Value, z.OdID.Value);
            if (km.HasValue && km <= u.Parametri.GpsStanicaKm) return;
            string k = z.Izvor.Kljuc, poz = l.OpisPozicije();
            bool svoj = !z.OdNapisano && SvojeLok(z).Contains(l.ID);
            var p = new PorukaTeksta { Trazi = svoj && Vrednost(VrstaIspravke.Pocetak, k) == null, Tekst = l.Oznaka + " je u st. " + St(gps) + " (" + poz + "), a zadatak počinje u st. " + St(z.OdID) + ". Prvo ide reži" + (km.HasValue ? ", " + km.Value.ToString("0") + " km" : "") + "." };
            if (svoj)
            {
                p.Izbori.Add(new IzborTeksta { Naziv = "Zadatak počinje u st. " + St(z.OdID) + ", lokomotiva prvo ide reži", Ispravka = Isp(VrstaIspravke.Pocetak, k, z.OdID.Value.ToString()) });
                p.Izbori.Add(new IzborTeksta { Naziv = "Zadatak počinje u st. " + St(gps) + ", gde je lokomotiva", Ispravka = Isp(VrstaIspravke.Pocetak, k, gps.Value.ToString()) });
            }
            z.Poruke.Add(p);
        }

        // ---------- zavisnosti ----------

        private void PoveziKola()
        {
            var pre = r.Zadaci.ToDictionary(z => z, z => new HashSet<ZadatakTeksta>());
            foreach (List<ZadatakTeksta> l in r.Red.Values) for (int i = 1; i < l.Count; i++) pre[l[i]].Add(l[i - 1]);
            Func<ZadatakTeksta, ZadatakTeksta, bool?> istaLok = (a, b) =>
            {
                foreach (List<ZadatakTeksta> l in r.Red.Values) { int i = l.IndexOf(a), j = l.IndexOf(b); if (i >= 0 && j >= 0) return i < j; }
                return null;
            };
            foreach (VozTeksta v in r.Vozovi)
            {
                List<ZadatakTeksta> deo = r.Zadaci.Where(z => z.Vozovi.Contains(v) && z.OdID.HasValue && z.DoID.HasValue && (z.Vrsta == VrstaZadatka.Prevoz)).ToList();
                int? pocetna = v.Najava == null ? null : Kraj(v.Najava, true);
                var bez = new List<ZadatakTeksta>();
                foreach (ZadatakTeksta b in deo)
                {
                    var moguci = deo.Where(a => a != b && a.IstaKola(b) && a.DoID == b.OdID && istaLok(a, b) != false && !(b.DoID == a.OdID && istaLok(a, b) == null && (b.OdID == pocetna || (a.OdID != pocetna && b.RB < a.RB)))).ToList();
                    if (moguci.Count == 0) bez.Add(b); else foreach (ZadatakTeksta a in moguci) pre[b].Add(a);
                }
                if (bez.Count < 2) continue;
                // Dve lokomotive koje iz iste stanice voze delove istog voza nisu sukob.
                ZadatakTeksta prvi = bez.OrderBy(z => z.OdID == pocetna ? 0 : 1).ThenBy(z => z.RB).First();
                foreach (ZadatakTeksta b in bez.Where(z => z != prvi && z.OdID != prvi.OdID))
                {
                    string gde = string.Join(" ili ", deo.Where(a => a != b).Select(a => St(a.DoID)).Distinct()), k = b.Izvor.Kljuc + "|kola|" + v.Oznaka, op = "Kola " + v.Naziv + " po tekstu nisu u st. " + St(b.OdID) + ": ostali zadaci ih ostavljaju u st. " + gde + ".";
                    r.Sukobi.Add(op + " " + Recenica(b));
                    b.Poruke.Add(new PorukaTeksta { Trazi = Vrednost(VrstaIspravke.Prihvaceno, k) == null, Tekst = op, Drugo = prvi.Izvor, Izbori = { new IzborTeksta { Naziv = "Ostaje kako piše", Ispravka = Isp(VrstaIspravke.Prihvaceno, k, "1") } } });
                }
            }
            // Manevra ID-a koji je u istoj stanici upravo dovezen čeka taj voz.
            foreach (ZadatakTeksta m in r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Manevra))
                foreach (ZadatakTeksta a in r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Vozovi.Any(m.Vozovi.Contains) && istaLok(z, m) == null))
                    if (a.DoID == m.OdID) pre[m].Add(a); else if (a.OdID == m.OdID) pre[a].Add(m);

            var ostalo = new List<ZadatakTeksta>(r.Zadaci);
            var gotovi = new HashSet<ZadatakTeksta>();
            while (ostalo.Count > 0)
            {
                ZadatakTeksta z = ostalo.FirstOrDefault(q => pre[q].All(gotovi.Contains));
                if (z == null) { Krug(ostalo, pre, gotovi); z = ostalo[0]; }
                ostalo.Remove(z);
                gotovi.Add(z);
                r.Redom.Add(z);
            }
        }

        private string Recenica(ZadatakTeksta z) { return r.Pasusi[z.Izvor.Pasus - 1].Naslov + ": „" + z.Izvor.Tekst.Trim() + "“"; }

        private void Krug(List<ZadatakTeksta> ostalo, Dictionary<ZadatakTeksta, HashSet<ZadatakTeksta>> pre, HashSet<ZadatakTeksta> gotovi)
        {
            var put = new List<ZadatakTeksta>();
            ZadatakTeksta z = ostalo[0];
            while (!put.Contains(z)) { put.Add(z); z = pre[z].First(q => !gotovi.Contains(q)); }
            put = put.Skip(put.IndexOf(z)).ToList();
            put.Reverse();
            string op = "Zadaci se čekaju u krug: " + string.Join(" → ", put.Select(Recenica)) + ".";
            if (r.Sukobi.Contains(op)) return;
            r.Sukobi.Add(op);
            string k = put.OrderBy(q => q.RB).First().Izvor.Kljuc + "|krug";
            foreach (ZadatakTeksta q in put) q.Poruke.Add(new PorukaTeksta { Trazi = Vrednost(VrstaIspravke.Prihvaceno, k) == null, Tekst = op + " U planu ide onaj koji je prvi u tekstu.", Drugo = put.First(w => w != q || put.Count == 1).Izvor, Izbori = { new IzborTeksta { Naziv = "Ostaje kako piše", Ispravka = Isp(VrstaIspravke.Prihvaceno, k, "1") } } });
        }

        // ---------- podaci voza ----------

        private void Prevozi()
        {
            int bez = 0;
            foreach (VozTeksta v in r.Vozovi)
            {
                List<ZadatakTeksta> deo = r.Redom.Where(z => z.Vozovi.Contains(v)).ToList(), voznje = deo.Where(z => z.Vrsta == VrstaZadatka.Prevoz).ToList();
                PrevozPosla x = v.Najava == null ? new PrevozPosla { JobID = --bez, Kreirano = r.Pocetak } : TmpNajave.Jedan(v.Najava, u.StaniceNajava, r.Pocetak, u.Parametri);
                x.Izvor = IzvorPlana.Operatika;
                x.Oznaka = v.Oznaka;
                KolaTeksta k = deo.SelectMany(z => z.Kola).FirstOrDefault(q => v.Oznaka == null || q.Brojevi.Any(b => Ceo(b) % 10000 == Ceo(v.Oznaka) % 10000));
                bool sam = k != null && k.Brojevi.Count <= 1;
                if (k != null)
                {
                    if (sam && k.Deo == null && k.Broj.HasValue) x.BrojKola = k.Broj;
                    x.Serija = k.Serija ?? x.Serija;
                    if (sam && k.Tovareno.HasValue) x.Tovareno = k.Tovareno;
                }
                // Masa koja nije verovatna ne sme da odlučuje o ruti ni da se predstavi kao proverena.
                x.Provera = null;
                MasaVoza masa = voznje.Select(z => z.Masa).FirstOrDefault();
                x.BrutoT = masa == null ? null : masa.Po[v];
                if (masa != null && !masa.T.HasValue) x.Napomene.Add("Masa voza nije proverena (" + masa.Opis + "), pa ni vučna moć.");
                if (v.Najava == null) x.Napomene.Add("Dužina voza nije proverena.");
                else if (Gotova(v.Najava)) { x.RaspolozivOd = null; x.Rok = null; }
                x.Nedostaje.Clear();
                if (voznje.Count > 0) { x.OdID = voznje[0].OdID; x.DoID = voznje[voznje.Count - 1].DoID; }
                v.Prevoz = x;
            }
            // Dve najave istih cifara u istom planu nose ceo broj.
            foreach (var g in r.Vozovi.Where(v => v.Najava != null).GroupBy(v => v.Najava.ID % 10000).Where(g => g.Count() > 1)) foreach (VozTeksta v in g) v.Prevoz.Oznaka = v.Najava.ID.ToString();
        }
    }
}
