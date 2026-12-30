using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal static class SvrhaPuta
    {
        internal const string Dolazak = "DOLAZAK", Prelaz = "PRELAZ", Povratak = "POVRATAK", Vozi = "VOZI";
        internal static string Naziv(string s) { return s == Dolazak ? "na posao" : s == Prelaz ? "na drugu lokomotivu" : s == Povratak ? "povratak" : "vozi kolege"; }
    }

    internal static class NacinPuta
    {
        internal const string Tu = "VEC_TU", Voz = "VOZ", Auto = "AUTO", Kolega = "KOLEGA", Svoj = "SVOJ_AUTO", Nema = "NEMA";
        internal static string Naziv(string n)
        {
            switch (n)
            {
                case Tu: return "već je tu";
                case Voz: return "našim vozom";
                case Auto: return "službenim autom";
                case Kolega: return "vozi ga kolega";
                case Svoj: return "svojim autom (predlog)";
                default: return "nema prevoza";
            }
        }
    }

    // Jedna stanica na vožnji automobila; VozacID vozi od nje dalje, Km je od prethodne.
    internal sealed class MestoVoznje
    {
        internal int StanicaID;
        internal DateTime Dolazak, Polazak;
        internal int? VozacID;
        internal double Km;
        internal MestoVoznje Kopija() { return (MestoVoznje)MemberwiseClone(); }
    }

    internal sealed class PutnikVoznje
    {
        internal int DeSifra;
        internal string Osoba;
        internal int OdRB, DoRB;            // redni broj stanice vožnje, od 1
        internal PutnikVoznje Kopija() { return (PutnikVoznje)MemberwiseClone(); }
    }

    internal sealed class VoznjaAuta
    {
        internal int RB;
        internal int? VoziloID;             // službeni automobil
        internal int? VlasnikID;            // predlog: svojim automobilom
        internal string Oznaka;
        internal List<MestoVoznje> Mesta = new List<MestoVoznje>();
        internal List<PutnikVoznje> Putnici = new List<PutnikVoznje>();     // zajedno sa vozačima
        internal bool Procena, Zakljucana, Rucno;
        internal DateTime Polazak { get { return Mesta[0].Polazak; } }
        internal DateTime Dolazak { get { return Mesta[Mesta.Count - 1].Dolazak; } }
        internal int OdID { get { return Mesta[0].StanicaID; } }
        internal int DoID { get { return Mesta[Mesta.Count - 1].StanicaID; } }
        internal double Km { get { return Mesta.Sum(m => m.Km); } }
        internal VoznjaAuta Kopija() { var v = (VoznjaAuta)MemberwiseClone(); v.Mesta = Mesta.Select(m => m.Kopija()).ToList(); v.Putnici = Putnici.Select(q => q.Kopija()).ToList(); return v; }
    }

    // Jedan put jednog čoveka: iz OJ na posao, na drugu lokomotivu ili nazad u OJ.
    internal sealed class PutovanjeOsobe
    {
        internal int RB, DeSifra;
        internal string Osoba, Uloga, Svrha, Nacin;
        internal int OdID, DoID;
        internal DateTime Polazak, Dolazak;
        internal DateTime? Rok;
        internal int? VoznjaRB, ZadatakRB, LokomotivaID;    // LokomotivaID: kojom lokomotivom se vozi kao putnik
        internal string Napomena;
        internal PutovanjeOsobe Kopija() { return (PutovanjeOsobe)MemberwiseClone(); }
    }

    // Šta čovek radi u jednoj smeni, redom; prevoz ga dovodi iz OJ, prebacuje i vraća.
    internal sealed class RadOsobe
    {
        internal RadnikTmp R;
        internal string Uloga;
        internal bool Obavezan = true;      // mašinovođa: bez dolaska nema ni voza
        internal bool Posada = true;        // na vozu; stanično osoblje se pridružuje ako ima mesta
        internal int Red { get { return Obavezan ? 0 : Posada ? 1 : 2; } }
        internal DateTime Krece;            // najranije iz OJ
        internal DateTime? Vrati;           // u OJ mora biti do tada (odmor pre naredne smene)
        internal List<DeoRada> Delovi = new List<DeoRada>();
    }

    internal sealed class DeoRada
    {
        internal int OdID, DoID;
        internal DateTime Od, Do;
        internal int? Lok, RB;
    }

    internal sealed class ResenjePrevoza
    {
        internal List<VoznjaAuta> Voznje = new List<VoznjaAuta>();
        internal List<PutovanjeOsobe> Putovanja = new List<PutovanjeOsobe>();
        internal int BezDolaska, BezPovratka, Automobila, SvojAuto, Kolega;
        internal List<ValueTuple<int, int, int>> Nema = new List<ValueTuple<int, int, int>>();     // mašinovođa bez dolaska ili prelaska: ko, odakle, dokle
        internal List<int> Ostaju = new List<int>();        // mašinovođe bez povratka
        internal double Km, Cena;
    }

    // Prevoz osoblja (dorada v4, odeljak 3): preuzimanje i dostava sa vremenskim prozorima. Zahtevi se umeću redom po vremenu, svaki na
    // najjeftiniji način (naš voz, automobil koji već ide, automobil koji stoji u stanici, kolega, svoj automobil), a zatim se izbori menjaju
    // i ceo raspored pravi ponovo. Automobil ostaje gde ga poslednji čovek ostavi, pa ga odatle uzima ko prvi krene.
    internal sealed class TmpPrevoz
    {
        private const double CenaBezDolaska = 1e7, CenaBezPovratka = 1e6, CenaSvog = 3e4, CenaKolege = 2e4, CenaAutomobila = 5000, CenaPraznogMesta = 300, CenaCekanja = 50, CenaRanije = 10, CenaVoza = 5, CenaPresedanja = 200;
        private const double NajduzeCekaH = 6, SpojTrasaMin = 60, StajanjeMin = 5;
        private const int Seme = 20261226;

        private sealed class Zahtev
        {
            internal int I, Osoba;
            internal RadOsobe O;
            internal bool Vozi;             // ima dozvolu za službeni automobil
            internal string Svrha;
            internal int Od, Do;
            internal DateTime Naj, Rok, NajkasnijePolazi;
            internal DateTime Najranije;    // u stanicu preuzimanja ne stiže ranije (dorada v6)
            internal Zahtev Pre;            // povratak iz prethodne smene: ko ga nema ne kreće iz OJ
            internal int? RB;
            internal int Deo;               // deo puta sa presedanjem: 1 do stanice presedanja, 2 od nje; 0 = ceo put
            internal bool Povratak { get { return Svrha == SvrhaPuta.Povratak; } }
            internal Zahtev Kopija() { return (Zahtev)MemberwiseClone(); }
            internal DateTime Red { get { return Povratak ? Naj : Rok; } }
        }

        private struct Jahac
        {
            internal Zahtev Z;
            internal int A, B;              // stanica ulaska i izlaska (indeks)
        }

        private sealed class Tura
        {
            internal int[] St;
            internal Jahac[] J;
            internal DateTime[] Dol, Pol;
            internal int Kolega = -1;
            internal VoznjaAuta Fiksna;
            internal double Km;
            internal Tura Kopija() { return (Tura)MemberwiseClone(); }
        }

        private sealed class Vozilo
        {
            internal int I, ID, Stanica;
            internal string Oznaka;
            internal DateTime Slobodan;
        }

        // Neprekidna vožnja jedne lokomotive kroz stanice, za putnike u kabini.
        private sealed class Linija
        {
            internal int I, Lok;
            internal int[] St;
            internal DateTime[] Dol, Pol;
            internal ZadatakPlana[] Z;      // zadatak na delu od i do i+1
            internal bool[] Usput;          // prolaz usred vožnje: ulazak i izlazak traže stajanje
        }

        private struct Vozi
        {
            internal int L, A, B;
        }

        private sealed class Izbor
        {
            internal string Nacin = NacinPuta.Nema;
            internal long Kljuc;
            internal double Cena;           // porast ukupne cene
            internal int Auto = -1;
            internal Tura[] Lanac;
            internal Vozi Voz;
            internal int Cilj;              // gde čovek stiže (svoj automobil ili OJ)
            internal DateTime Polazak, Dolazak;
            internal int? SvojU;            // gde posle ostaje njegov automobil
            internal Zahtev Z;              // kod presedanja: zahtev tog dela puta
            internal Izbor[] Delovi;        // presedanje: oba dela, redom kojim se primenjuju
        }

        private sealed class Stanje
        {
            internal Tura[][] Lanci;
            internal double[] CenaLanca;
            internal Izbor[] Izbori;
            internal int?[] SvojAuto;       // po osobi (smeni): stanica u kojoj je njegov automobil
            internal Izbor[] Vezan;         // deo puta u zaključanoj vožnji; drugi deo se traži uz njega
            internal double Cena;
            internal Stanje Kopija() { var s = (Stanje)MemberwiseClone(); s.Lanci = (Tura[][])Lanci.Clone(); s.CenaLanca = (double[])CenaLanca.Clone(); s.Izbori = (Izbor[])Izbori.Clone(); s.SvojAuto = (int?[])SvojAuto.Clone(); return s; }
        }

        private readonly UlazPlana u;
        private readonly PuteviAuta putevi;
        private readonly int mesta, putnikaLok;
        private readonly double skretanje, cekaVoz, primopredaja, presedaCeka, presedaRezerva, kolegaCeka;
        private readonly double najveciKrug;
        private readonly List<Vozilo> vozila = new List<Vozilo>();
        private readonly Dictionary<int, int> vozilo = new Dictionary<int, int>();
        private readonly List<RadnikTmp> kolege = new List<RadnikTmp>();

        // Stanje jednog računa.
        private Zahtev[] zahtevi;
        private Linija[] linije;
        private bool[] zauzetKolega;
        private Dictionary<ZadatakPlana, double> zaliha;

        // Vožnje koje je korisnik zaključao, a više ne mogu ili nikome ne trebaju, sa razlogom.
        internal readonly List<string> Odbacene = new List<string>();

        // Pri preračunu važe automobili i početak plana, a ne trenutno stanje: vožnje od jutros su već obavljene.
        internal TmpPrevoz(UlazPlana ulaz, List<AutoPlana> automobili = null, DateTime? pocetak = null)
        {
            DateTime sada = pocetak ?? ulaz.Sada;
            u = ulaz;
            putevi = ulaz.Putevi;
            mesta = ulaz.Parametri.AutoMesta;
            putnikaLok = ulaz.Parametri.LokPutnikaMax;
            skretanje = ulaz.Parametri.AutoSkretanjeMin;
            cekaVoz = ulaz.Parametri.PovratakCekanjeMin;
            primopredaja = ulaz.Parametri.PrimopredajaMin;
            presedaCeka = ulaz.Parametri.PresedanjeCekaMin;
            presedaRezerva = ulaz.Parametri.PresedanjeRezervaMin;
            kolegaCeka = ulaz.Parametri.KolegaCekaMin;
            najveciKrug = (double)ulaz.Parametri.Krugovi.Max();
            foreach (AutoPlana a in (automobili ?? ulaz.Automobili).Where(q => q.UPlanu && q.StanicaID.HasValue).OrderBy(q => q.ID))
            {
                vozilo[a.ID] = vozila.Count;
                vozila.Add(new Vozilo { I = vozila.Count, ID = a.ID, Oznaka = a.Registracija, Stanica = a.StanicaID.Value, Slobodan = a.SlobodanOd > sada ? a.SlobodanOd : sada });
            }
            if (ulaz.Osoblje != null)
                kolege.AddRange(ulaz.Osoblje.Radnici.Where(r => r.Redovni && r.OJ.HasValue && r.Osoba.Auto && r.Osoba.Aktivan && r.Do > sada).OrderBy(r => r.Osoba.Masinovodja ? 1 : 0).ThenBy(r => r.Osoba.DeSifra).ThenBy(r => r.Od));
        }

        private Dictionary<int, List<int>> kolegeU { get { return kolegePoOJ ?? (kolegePoOJ = Enumerable.Range(0, kolege.Count).GroupBy(i => kolege[i].OJ.Value).ToDictionary(g => g.Key, g => g.ToList())); } }
        private Dictionary<int, List<int>> kolegePoOJ;

        internal bool Radi { get { return putevi != null; } }

        private static DateTime Kasnije(DateTime a, DateTime b) { return a > b ? a : b; }

        // ---- zahtevi ------------------------------------------------------------------------------------------------------

        private void Zahtevi(List<RadOsobe> ljudi)
        {
            var l = new List<Zahtev>();
            for (int k = 0; k < ljudi.Count; k++)
            {
                RadOsobe o = ljudi[k];
                List<DeoRada> d = o.Delovi;
                Func<string, int, int, DateTime, DateTime, int?, Zahtev> novi = (s, od, doS, naj, rok, rb) => new Zahtev { O = o, Osoba = k, Vozi = o.R.Osoba.Auto, Svrha = s, Od = od, Do = doS, Naj = naj, Rok = rok, RB = rb, NajkasnijePolazi = DateTime.MaxValue };
                Zahtev dolazak = novi(SvrhaPuta.Dolazak, o.R.OJ.Value, d[0].OdID, o.Krece, d[0].Od.AddMinutes(o.R.OJ.Value == d[0].OdID ? 0 : -primopredaja), d[0].RB);
                dolazak.Najranije = Najranije(o, dolazak.Rok);
                dolazak.Pre = l.LastOrDefault(q => q.Povratak && q.O.R.Osoba.DeSifra == o.R.Osoba.DeSifra);
                l.Add(dolazak);
                for (int i = 1; i < d.Count; i++)
                    if (d[i].OdID != d[i - 1].DoID) l.Add(novi(SvrhaPuta.Prelaz, d[i - 1].DoID, d[i].OdID, d[i - 1].Do, d[i].Od.AddMinutes(-primopredaja), d[i].RB));
                DeoRada z = d[d.Count - 1];
                Zahtev p = novi(SvrhaPuta.Povratak, z.DoID, o.R.OJ.Value, z.Do.AddMinutes(primopredaja), o.Vrati ?? DateTime.MaxValue, z.RB);
                p.NajkasnijePolazi = p.Naj.AddHours(NajduzeCekaH);
                l.Add(p);
            }
            // Mašinovođe prve; ostali se pridružuju ako ima mesta.
            zahtevi = l.OrderBy(q => q.O.Red).ThenBy(q => q.Red).ThenBy(q => q.O.R.Osoba.DeSifra).ThenBy(q => q.Povratak ? 1 : 0).ToArray();
            for (int i = 0; i < zahtevi.Length; i++) zahtevi[i].I = i;
            zauzetKolega = new bool[kolege.Count];
            for (int i = 0; i < kolege.Count; i++)
                zauzetKolega[i] = ljudi.Any(o => o.R.Osoba.DeSifra == kolege[i].Osoba.DeSifra && o.Delovi[0].Od < kolege[i].Do.AddHours(12) && o.Delovi[o.Delovi.Count - 1].Do > kolege[i].Od.AddHours(-12));
        }

        // Redovni dolazi najviše DOLAZAK_PRE_PREUZIMANJA_MAX_H pre preuzimanja, a dežurnom i čoveku na poziv MAX_RAD_POZIV_H teče od dolaska
        // (dorada v6). Započeta vožnja sme preko toga za PRODUZENJE_SMENE_MAX_MIN, ali samo koliko mora.
        private DateTime Najranije(RadOsobe o, DateTime rok)
        {
            DeoRada prvi = o.Delovi[0], zadnji = o.Delovi[o.Delovi.Count - 1];
            if (o.R.Redovni) return prvi.Od.AddHours(-u.Parametri.DolazakPreH);
            if (o.R.Izvor == IzvorOsobe.Rucno) return DateTime.MinValue;
            DateTime t = zadnji.Do.AddHours(-u.Parametri.MaxRadPozivH), malo = rok.AddMinutes(-StajanjeMin);
            if (t <= malo) return t;
            DateTime produzeno = zadnji.Lok.HasValue ? t.AddMinutes(1 - u.Parametri.ProduzenjeSmeneMin) : t;
            return produzeno > malo ? produzeno : malo;
        }

        // ---- naš voz ------------------------------------------------------------------------------------------------------

        private void Linije(List<ZadatakPlana> zadaci)
        {
            var r = new List<Linija>();
            zaliha = new Dictionary<ZadatakPlana, double>();
            foreach (var g in zadaci.Where(z => z.Voznja && z.Vucna.HasValue).GroupBy(z => z.Vucna.Value).OrderBy(g => g.Key))
            {
                var st = new List<int>();
                var dol = new List<DateTime>();
                var pol = new List<DateTime>();
                var zz = new List<ZadatakPlana>();
                var usput = new List<bool>();
                Action zatvori = () =>
                {
                    if (st.Count > 1) r.Add(new Linija { I = r.Count, Lok = g.Key, St = st.ToArray(), Dol = dol.ToArray(), Pol = pol.ToArray(), Z = zz.ToArray(), Usput = usput.ToArray() });
                    st.Clear(); dol.Clear(); pol.Clear(); zz.Clear(); usput.Clear();
                };
                foreach (ZadatakPlana z in g.OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                {
                    if (z.Lokomotive.Any(q => q.Uloga == UlogaLok.Vucna && !q.Vozac.HasValue)) { zatvori(); continue; }
                    if (st.Count > 0 && (st[st.Count - 1] != z.OdID || (z.Polazak - dol[dol.Count - 1]).TotalMinutes > SpojTrasaMin)) zatvori();
                    List<KeyValuePair<int, DateTime>> put = z.Prolasci();
                    if (st.Count == 0) { st.Add(z.OdID); dol.Add(z.Polazak); pol.Add(z.Polazak); usput.Add(false); }
                    else pol[pol.Count - 1] = z.Polazak;
                    for (int i = 1; i < put.Count; i++)
                    {
                        bool kraj = i == put.Count - 1;
                        if (!kraj && u.MestaSmene.Count > 0 && !u.MestaSmene.Contains(put[i].Key)) continue;
                        zz.Add(z);
                        st.Add(put[i].Key);
                        DateTime t = kraj ? z.Dolazak : put[i].Value;
                        dol.Add(t); pol.Add(t); usput.Add(!kraj);
                    }
                }
                zatvori();
            }
            linije = r.ToArray();
            // Koliko voz sme da stoji usput, a da ništa posle njega ne zakasni.
            foreach (ZadatakPlana z in linije.SelectMany(q => q.Z).Distinct())
            {
                DateTime naredni = zadaci.Where(q => q != z && !q.Stajanje && q.Polazak >= z.Dolazak && (q.Lokomotive.Any(a => z.Lokomotive.Any(b => a.LokomotivaID == b.LokomotivaID || (a.Vozac.HasValue && a.Vozac == b.Vozac))) || q.Poslovi.Any(a => z.Poslovi.Any(b => a.JobID == b.JobID && a.Izvor == b.Izvor)))).Select(q => q.Polazak).DefaultIfEmpty(DateTime.MaxValue).Min();
                zaliha[z] = naredni == DateTime.MaxValue ? 1e6 : (naredni - z.Dolazak).TotalMinutes - z.PauzaMin;
            }
        }

        private static bool JeU(Izbor q, Linija l, int i) { return q.Nacin == NacinPuta.Voz && q.Voz.L == l.I && q.Voz.A <= i && q.Voz.B > i; }

        private bool MestoUKabini(Stanje s, Linija l, int a, int b)
        {
            for (int i = a; i < b; i++)
            {
                int n = 0;
                foreach (Izbor q in s.Izbori)
                {
                    if (q == null) continue;
                    if (q.Delovi == null) { if (JeU(q, l, i)) n++; }
                    else foreach (Izbor d in q.Delovi) if (JeU(d, l, i)) n++;
                }
                if (n >= putnikaLok) return false;
            }
            return true;
        }

        // samo: ključ izbora koji se traži (0 = svi).
        private void Vozom(Stanje s, Zahtev z, int cilj, List<Izbor> r, long samo = 0)
        {
            if (samo != 0 && samo / 1000000 != 1) return;
            foreach (Linija l in linije)
            {
                if (samo != 0 && samo % 1000000 / 1000 != l.I) continue;
                for (int a = 0; a < l.St.Length - 1; a++)
                {
                    if (l.St[a] != z.Od || l.Pol[a] < z.Naj || l.Pol[a] > z.NajkasnijePolazi || (z.Povratak && z.Deo != 2 && (l.Pol[a] - z.Naj).TotalMinutes > cekaVoz)) continue;
                    if (l.Usput[a] && zaliha[l.Z[a]] < 2 * StajanjeMin) continue;
                    for (int b = a + 1; b < l.St.Length; b++)
                    {
                        if (l.St[b] == z.Od) break;
                        if (l.St[b] != cilj) continue;
                        DateTime stize = l.Dol[b].AddMinutes(l.Usput[a] && l.Z[a] == l.Z[b - 1] ? StajanjeMin : 0);
                        if (stize >= z.Najranije && stize <= RokU(z, cilj) && (!l.Usput[b] || zaliha[l.Z[b - 1]] >= 2 * StajanjeMin) && MestoUKabini(s, l, a, b))
                            r.Add(new Izbor { Nacin = NacinPuta.Voz, Z = z, Kljuc = 1000000L + l.I * 1000 + a, Voz = new Vozi { L = l.I, A = a, B = b }, Cilj = cilj, Polazak = l.Pol[a], Dolazak = stize,
                                Cena = CenaVoza + (z.Povratak ? CenaCekanja * (l.Pol[a] - z.Naj).TotalHours : CenaRanije * (z.Rok - stize).TotalHours) });
                        break;
                    }
                    break;
                }
            }
        }

        // ---- vožnje jednog automobila ---------------------------------------------------------------------------------------

        // Ko se vraća do svog automobila mora da stigne dok još može njime do OJ na vreme.
        private DateTime RokU(Zahtev z, int stanica) { return z.Povratak && stanica != z.Do && z.Rok < DateTime.MaxValue ? putevi.Krece(stanica, z.Do, z.Rok) : z.Rok; }

        // Vremena svih vožnji jednog automobila: na posao što kasnije, a nazad čim je čovek slobodan. False = ne može na vreme.
        private bool Raspored(Vozilo v, Tura[] lanac)
        {
            DateTime slobodan = v.Slobodan;
            int gde = v.Stanica;
            for (int k = 0; k < lanac.Length; k++)
            {
                Tura t = lanac[k];
                if (t.St[0] != gde) return false;
                if (t.Fiksna != null) { if (k > 0 && t.Pol[0] < slobodan.AddMinutes(-primopredaja)) return false; }
                else if (!Napred(t, slobodan, null)) return false;
                gde = t.St[t.St.Length - 1];
                slobodan = t.Dol[t.St.Length - 1].AddMinutes(primopredaja);
            }
            // Najkasniji polasci, od poslednje vožnje unazad.
            DateTime granica = DateTime.MaxValue;
            var najkasnije = new DateTime[lanac.Length];
            for (int k = lanac.Length - 1; k >= 0; k--)
            {
                Tura t = lanac[k];
                if (t.Fiksna != null) { if (t.Dol[t.St.Length - 1] > granica) return false; najkasnije[k] = t.Pol[0]; }
                else
                {
                    najkasnije[k] = Nazad(t, granica);
                    if (najkasnije[k] < t.Pol[0]) return false;
                }
                granica = najkasnije[k] == DateTime.MaxValue ? DateTime.MaxValue : najkasnije[k].AddMinutes(-primopredaja);
            }
            slobodan = v.Slobodan;
            for (int k = 0; k < lanac.Length; k++)
            {
                Tura t = lanac[k];
                if (t.Fiksna == null)
                {
                    bool rok = false;
                    foreach (Jahac j in t.J) if (!j.Z.Povratak) rok = true;
                    if (!Napred(t, slobodan, rok && najkasnije[k] != DateTime.MaxValue ? najkasnije[k] : (DateTime?)null)) return false;
                    foreach (Jahac j in t.J) if (t.Dol[j.B] < j.Z.Najranije) return false;
                }
                slobodan = t.Dol[t.St.Length - 1].AddMinutes(primopredaja);
            }
            return true;
        }

        private DateTime Spreman(Tura t, int i) { DateTime m = DateTime.MinValue; foreach (Jahac j in t.J) if (j.A == i && j.Z.Naj > m) m = j.Z.Naj; return m; }

        private bool Napred(Tura t, DateTime slobodan, DateTime? polazak)
        {
            int n = t.St.Length;
            var dol = new DateTime[n];
            var pol = new DateTime[n];
            dol[0] = pol[0] = Kasnije(Kasnije(slobodan, Spreman(t, 0)), polazak ?? DateTime.MinValue);
            int ceka = 0;
            for (int i = 1; i < n; i++)
            {
                dol[i] = putevi.Stize(t.St[i - 1], t.St[i], pol[i - 1]);
                if (dol[i] == DateTime.MaxValue) return false;
                DateTime s = Spreman(t, i);
                pol[i] = i < n - 1 ? Kasnije(dol[i], s) : dol[i];
                if (pol[i] > dol[i]) ceka = i;
            }
            // Vozač ne kreće ranije samo da bi čekao: polazak se pomera ka prvom koga čeka.
            if (ceka > 0)
            {
                DateTime p0 = pol[ceka];
                for (int i = ceka - 1; i >= 0; i--) p0 = putevi.Krece(t.St[i], t.St[i + 1], p0);
                // Ko tom vožnjom ide na posao mora da stigne; kolega zato povratnog putnika čeka na licu mesta.
                foreach (Jahac j in t.J) if (!j.Z.Povratak) { DateTime zadnji = Nazad(t, DateTime.MaxValue); if (zadnji < p0) p0 = zadnji; break; }
                if (p0 > pol[0].AddMinutes(1)) return Napred(t, slobodan, p0);
            }
            foreach (Jahac j in t.J)
            {
                Zahtev z = j.Z;
                if (dol[j.B] > RokU(z, t.St[j.B]) || pol[j.A] > z.NajkasnijePolazi) return false;
                double stoji = 0;
                for (int i = j.A + 1; i < j.B; i++) stoji += (pol[i] - dol[i]).TotalMinutes;
                if (stoji > skretanje) return false;
            }
            // Kolega ne čeka duže od KOLEGA_CEKA_MAX_MIN na jednom mestu.
            if (t.Kolega >= 0) for (int i = 1; i < n - 1; i++) if ((pol[i] - dol[i]).TotalMinutes > kolegaCeka) return false;
            t.Dol = dol;
            t.Pol = pol;
            return true;
        }

        private DateTime Nazad(Tura t, DateTime granica)
        {
            DateTime stigao = granica;
            for (int i = t.St.Length - 1; i >= 0; i--)
            {
                DateTime polazi = i == t.St.Length - 1 || stigao == DateTime.MaxValue ? stigao : putevi.Krece(t.St[i], t.St[i + 1], stigao);
                foreach (Jahac j in t.J)
                {
                    if (j.B == i && RokU(j.Z, t.St[i]) < polazi) polazi = RokU(j.Z, t.St[i]);
                    if (j.A == i && j.Z.NajkasnijePolazi < polazi) polazi = j.Z.NajkasnijePolazi;
                }
                stigao = polazi;
            }
            return stigao;
        }

        private double Cena(Tura[] lanac)
        {
            if (lanac.Length == 0) return 0;
            double c = CenaAutomobila;
            foreach (Tura t in lanac)
            {
                if (t.Fiksna != null) continue;
                c += t.Km + (t.Kolega >= 0 ? CenaKolege : 0) + (t.J.Length + (t.Kolega >= 0 ? 1 : 0) < 2 ? CenaPraznogMesta : 0);
                foreach (Jahac j in t.J)
                {
                    Zahtev z = j.Z;
                    c += z.Povratak ? CenaCekanja * (t.Pol[j.A] - z.Naj).TotalHours : CenaRanije * (z.Rok - t.Dol[j.B]).TotalHours;
                }
            }
            return c;
        }

        private double Km(int[] st) { double km = 0; for (int i = 1; i < st.Length; i++) km += putevi.Km(st[i - 1], st[i]) ?? 9999; return km; }

        private static readonly DateTime Mirno = new DateTime(2026, 12, 20, 12, 0, 0);     // nedelja: vreme bez špica
        private Dictionary<long, double> minuta = new Dictionary<long, double>();
        private double Minuta(int a, int b)
        {
            if (a == b) return 0;
            double m;
            long k = ((long)a << 32) | (uint)b;
            if (!minuta.TryGetValue(k, out m)) minuta[k] = m = (putevi.Stize(a, b, Mirno) - Mirno).TotalMinutes;
            return m;
        }

        // U svakom delu puta najviše AUTO_MESTA ljudi i neko sa dozvolom, a niko se ne vozi više od AUTO_SKRETANJE_MAX_MIN duže od pravog puta.
        private bool Posada(Tura t)
        {
            foreach (Jahac j in t.J)
            {
                if (j.B == j.A + 1) continue;
                double m = -Minuta(t.St[j.A], t.St[j.B]);
                for (int i = j.A; i < j.B; i++) m += Minuta(t.St[i], t.St[i + 1]);
                if (m > skretanje) return false;
            }
            for (int i = 0; i < t.St.Length - 1; i++)
            {
                int n = t.Kolega >= 0 ? 1 : 0;
                bool vozi = n > 0;
                foreach (Jahac j in t.J) if (j.A <= i && j.B > i) { n++; vozi |= j.Z.Vozi; }
                if (!vozi || n > mesta) return false;
            }
            return true;
        }

        private bool KolegaMoze(Stanje s, int auto, Tura[] lanac)
        {
            foreach (Tura t in lanac)
            {
                if (t.Kolega < 0) continue;
                RadnikTmp r = kolege[t.Kolega];
                if (r.Od > t.Pol[0] || r.Do < t.Dol[t.St.Length - 1]) return false;
                for (int a = 0; a < s.Lanci.Length; a++)
                    foreach (Tura q in a == auto ? lanac : s.Lanci[a])
                        if (q != t && q.Kolega >= 0 && kolege[q.Kolega].Osoba == r.Osoba && q.Pol[0] < t.Dol[t.St.Length - 1] && q.Dol[q.St.Length - 1] > t.Pol[0]) return false;
            }
            return true;
        }

        // Nov lanac jednog automobila; ako može na vreme, dodaje se među izbore.
        private void Probaj(Stanje s, Zahtev z, int cilj, int auto, Tura[] lanac, int k, int vrsta, List<Izbor> r)
        {
            if (Izracunaj(auto, lanac, k) && KolegaMoze(s, auto, lanac)) Upisi(s, z, cilj, auto, lanac, k, vrsta, r);
        }

        private bool Izracunaj(int auto, Tura[] lanac, int k)
        {
            Tura t = lanac[k];
            t.Km = Km(t.St);
            if (t.Km > 9000 || !Posada(t)) return false;
            for (int i = 0; i < lanac.Length; i++) if (lanac[i].Fiksna == null && i != k) lanac[i] = lanac[i].Kopija();
            return Raspored(vozila[auto], lanac);
        }

        private void Upisi(Stanje s, Zahtev z, int cilj, int auto, Tura[] lanac, int k, int vrsta, List<Izbor> r)
        {
            Tura t = lanac[k];
            Jahac j = default(Jahac);
            foreach (Jahac q in t.J) if (q.Z == z) j = q;
            r.Add(new Izbor { Z = z, Nacin = t.Kolega >= 0 ? NacinPuta.Kolega : NacinPuta.Auto, Kljuc = 2000000L + auto * 10000 + k * 100 + vrsta, Auto = auto, Lanac = lanac, Cilj = cilj, Cena = Cena(lanac) - s.CenaLanca[auto], Polazak = t.Pol[j.A], Dolazak = t.Dol[j.B] });
        }

        private static T[] Umetni<T>(T[] a, int gde, T x) { var r = new T[a.Length + 1]; Array.Copy(a, r, gde); r[gde] = x; Array.Copy(a, gde, r, gde + 1, a.Length - gde); return r; }

        // Bez kolega; njih traži Kolege. samo: ključ izbora koji se traži (0 = svi).
        private void Automobilom(Stanje s, Zahtev z, int cilj, List<Izbor> r, long samo = 0)
        {
            if (samo != 0 && (samo / 1000000 != 2 || samo % 100 == 1)) return;
            var probano = new HashSet<ValueTuple<int, DateTime>>();
            for (int a = 0; a < vozila.Count; a++)
            {
                if (samo != 0 && samo % 1000000 / 10000 != a) continue;
                Tura[] lanac = s.Lanci[a];
                // Automobili koji još nemaju vožnju, a stoje na istom mestu, su isti: dovoljan je prvi.
                if (lanac.Length == 0 && samo == 0 && !probano.Add(ValueTuple.Create(vozila[a].Stanica, vozila[a].Slobodan))) continue;
                int gde = vozila[a].Stanica;
                for (int k = 0; k <= lanac.Length; k++)
                {
                    if (k > 0) gde = lanac[k - 1].St[lanac[k - 1].St.Length - 1];
                    if (samo != 0 && samo % 10000 / 100 != k) continue;
                    // Nova vožnja automobilom koji tu stoji; usred lanca samo ako se vraća na isto mesto.
                    if ((samo == 0 || samo % 100 == 0) && gde == z.Od && z.Vozi && (k == lanac.Length || cilj == z.Od) && Staje(z, lanac, k))
                        Probaj(s, z, cilj, a, Umetni(lanac, k, new Tura { St = new[] { z.Od, cilj }, J = new[] { new Jahac { Z = z, A = 0, B = 1 } } }), k, 0, r);
                    if ((samo == 0 || samo % 100 > 1) && k < lanac.Length && lanac[k].Fiksna == null && Blizu(z, lanac[k])) Pridruzi(s, z, cilj, a, k, r);
                }
            }
        }

        // Posebna vožnja kolege je najskuplji način, pa se računa samo kad nema jeftinijeg.
        private void Kolege(Stanje s, Zahtev z, int cilj, List<Izbor> r, long samo = 0)
        {
            if (samo != 0 && (samo / 1000000 != 2 || samo % 100 != 1)) return;
            // Presedanje: do stanice presedanja u povratku i od nje u dolasku ide se samo onim što već tamo ide.
            if ((z.Deo == 1 && z.Povratak) || (z.Deo == 2 && !z.Povratak)) return;
            if (samo == 0) foreach (Izbor i in r) if (i.Nacin != NacinPuta.Kolega && i.Cena < CenaKolege) return;
            var probano = new HashSet<ValueTuple<int, DateTime>>();
            for (int a = 0; a < vozila.Count; a++)
            {
                if (samo != 0 && samo % 1000000 / 10000 != a) continue;
                Tura[] lanac = s.Lanci[a];
                if (lanac.Length == 0 && samo == 0 && !probano.Add(ValueTuple.Create(vozila[a].Stanica, vozila[a].Slobodan))) continue;
                int gde = vozila[a].Stanica;
                for (int k = 0; k <= lanac.Length; k++)
                {
                    if (k > 0) gde = lanac[k - 1].St[lanac[k - 1].St.Length - 1];
                    if ((samo == 0 || samo % 10000 / 100 == k) && Staje(z, lanac, k)) Kolegom(s, z, cilj, a, gde, k, r);
                }
            }
        }

        // Grubo odsecanje pre računanja vremena: vožnje na posao sada kreću što kasnije i smeju najviše DolazakPreH ranije, a povratak sme da
        // sačeka NajduzeCekaH.
        private bool Staje(Zahtev z, Tura[] lanac, int k)
        {
            if (k > 0 && z.Povratak && z.NajkasnijePolazi < DateTime.MaxValue && Kraj(lanac[k - 1]) > z.NajkasnijePolazi.AddHours(u.Parametri.DolazakPreH)) return false;
            if (k > 0 && !z.Povratak && Kraj(lanac[k - 1]) > z.Rok.AddHours(u.Parametri.DolazakPreH)) return false;
            return k == lanac.Length || lanac[k].Pol[0].AddHours(NajduzeCekaH) > (z.Povratak ? z.Naj : Kasnije(z.Naj, z.Najranije));
        }

        private bool Blizu(Zahtev z, Tura t)
        {
            if (Kraj(t).AddHours(NajduzeCekaH) < (z.Povratak ? z.Naj : Kasnije(z.Naj, z.Najranije))) return false;
            DateTime zadnje = z.Povratak ? z.NajkasnijePolazi : z.Rok;
            return zadnje == DateTime.MaxValue || t.Pol[0] <= zadnje.AddHours(u.Parametri.DolazakPreH);
        }

        private static DateTime Kraj(Tura t) { return t.Dol[t.St.Length - 1]; }

        // Dvoje ili više koji čekaju u istom kraju, a niko drugi po njih ne može: vredi da kolega dođe i izdaleka.
        private bool ViseCeka(Stanje s, Zahtev z)
        {
            if (!drugiKrug || !z.Povratak || z.Deo != 0) return false;
            foreach (Zahtev w in zahtevi)
                if (w.O != z.O && w.Povratak && w.O.Posada && w.Od != w.Do && s.Izbori[w.I] == null && s.Vezan[w.I] == null && Math.Abs((w.Naj - z.Naj).TotalMinutes) <= kolegaCeka && Minuta(w.Od, z.Od) <= 2 * skretanje) return true;
            return false;
        }

        // Kolega iz iste OJ odveze ili doveze i vrati automobil.
        private void Kolegom(Stanje s, Zahtev z, int cilj, int a, int gde, int k, List<Izbor> r)
        {
            double? doNjega = putevi.Km(gde, z.Od);
            if (!(doNjega <= najveciKrug) && !(doNjega <= 3 * najveciKrug && ViseCeka(s, z))) return;
            var st = new List<int> { gde };
            if (z.Od != gde) st.Add(z.Od);
            int ulaz = st.Count - 1;
            st.Add(cilj);
            int izlaz = st.Count - 1;
            if (cilj != gde) st.Add(gde);
            List<int> tu;
            if (!kolegeU.TryGetValue(gde, out tu)) return;
            Tura[] lanac = null;
            foreach (int c in tu)
            {
                if (zauzetKolega[c] || kolege[c].Osoba == z.O.R.Osoba || kolege[c].Do < z.Naj || kolege[c].Od > z.Rok) continue;
                // Vremena ne zavise od toga ko vozi, pa se računaju jednom.
                if (lanac == null)
                {
                    lanac = Umetni(s.Lanci[a], k, new Tura { St = st.ToArray(), Kolega = c, J = new[] { new Jahac { Z = z, A = ulaz, B = izlaz } } });
                    if (!Izracunaj(a, lanac, k)) return;
                }
                lanac[k].Kolega = c;
                if (!KolegaMoze(s, a, lanac)) continue;
                Upisi(s, z, cilj, a, lanac, k, 1, r);
                return;
            }
        }

        // Vožnja koja već postoji: isti put, usputno mesto ili produžetak do cilja.
        private void Pridruzi(Stanje s, Zahtev z, int cilj, int a, int k, List<Izbor> r)
        {
            Tura[] lanac = s.Lanci[a];
            Tura t = lanac[k];
            int n = t.St.Length;
            for (int i = 0; i < n - 1; i++)
            {
                int[] st = t.St;
                Jahac[] j = t.J;
                int ulaz = i;
                if (st[i] != z.Od)
                {
                    if (st[i + 1] == z.Od || !Usput(t, i, z.Od)) continue;
                    ulaz = i + 1;
                    st = Umetni(st, ulaz, z.Od);
                    j = Pomeri(j, ulaz);
                }
                bool nasao = false;
                for (int b = ulaz + 1; b < st.Length && !nasao; b++)
                    if (st[b] == cilj) { nasao = true; Dodaj(s, z, cilj, a, k, st, j, ulaz, b, r); }
                if (nasao) continue;
                for (int b = ulaz; b < st.Length - 1; b++)
                {
                    var q = new Tura { St = st, J = j, Kolega = t.Kolega };
                    if (Usput(q, b, cilj)) Dodaj(s, z, cilj, a, k, Umetni(st, b + 1, cilj), Pomeri(j, b + 1), ulaz, b + 1, r);
                }
                if (t.Kolega < 0 && k == lanac.Length - 1) Dodaj(s, z, cilj, a, k, Umetni(st, st.Length, cilj), j, ulaz, st.Length, r);
            }
        }

        private void Dodaj(Stanje s, Zahtev z, int cilj, int a, int k, int[] st, Jahac[] j, int ulaz, int izlaz, List<Izbor> r)
        {
            var lanac = (Tura[])s.Lanci[a].Clone();
            lanac[k] = new Tura { St = st, J = Umetni(j, j.Length, new Jahac { Z = z, A = ulaz, B = izlaz }), Kolega = lanac[k].Kolega };
            Probaj(s, z, cilj, a, lanac, k, 2 + Math.Min(ulaz, 6) * 10 + Math.Min(izlaz, 7), r);
        }

        // Skretanje do AUTO_SKRETANJE_MAX_MIN; kolega koji je sam u automobilu sme i dalje, dok vraća automobil do kraja smene.
        private const double KolegaSkrece = 240;
        private bool Usput(Tura t, int i, int mesto)
        {
            if (t.St[i] == mesto || t.St[i + 1] == mesto) return false;
            bool ima = false;
            foreach (Jahac j in t.J) if (j.A <= i && j.B > i) ima = true;
            double vise = Minuta(t.St[i], mesto) + Minuta(mesto, t.St[i + 1]) - Minuta(t.St[i], t.St[i + 1]);
            return vise <= (ima ? skretanje : t.Kolega >= 0 ? KolegaSkrece : 3 * skretanje);
        }

        private static Jahac[] Pomeri(Jahac[] j, int od)
        {
            var r = new Jahac[j.Length];
            for (int i = 0; i < j.Length; i++) r[i] = new Jahac { Z = j[i].Z, A = j[i].A >= od ? j[i].A + 1 : j[i].A, B = j[i].B >= od ? j[i].B + 1 : j[i].B };
            return r;
        }

        // Svoj automobil: samo predlog. Ostaje tamo gde ga je ostavio, pa ga plan posle vraća po njega.
        private void Svojim(Stanje s, Zahtev z, int cilj, List<Izbor> r)
        {
            if (!z.Vozi) return;
            int? stoji = s.SvojAuto[z.Osoba];
            bool prvi = z.Svrha == SvrhaPuta.Dolazak;
            if (!prvi && stoji != z.Od) return;
            double? km = putevi.Km(z.Od, cilj);
            if (!km.HasValue) return;
            DateTime polazi = z.Povratak ? z.Naj : Kasnije(z.Naj, putevi.Krece(z.Od, cilj, z.Rok)), stize = putevi.Stize(z.Od, cilj, polazi);
            if (stize > z.Rok) return;
            r.Add(new Izbor { Nacin = NacinPuta.Svoj, Kljuc = 3000000, Cilj = cilj, Polazak = polazi, Dolazak = stize, SvojU = cilj, Cena = (prvi ? CenaSvog : 0) + km.Value });
        }

        // ---- pretraga -----------------------------------------------------------------------------------------------------

        // zelja: ako taj izbor i dalje može, vraća se samo on, pa se ostali ne računaju.
        private List<Izbor> Izbori(Stanje s, Zahtev z, long zelja = 0)
        {
            var r = new List<Izbor>();
            if (z.Pre != null && s.Izbori[z.Pre.I] != null && s.Izbori[z.Pre.I].Nacin == NacinPuta.Nema) { r.Add(new Izbor { Kljuc = 9, Cilj = z.Do, Polazak = z.Naj, Dolazak = z.Naj, Cena = CenaBezDolaska * Tezina(z) }); return r; }
            var nema = new Izbor { Kljuc = 9, Cilj = z.Do, Polazak = z.Naj, Dolazak = z.Naj, Cena = (z.Povratak ? CenaBezPovratka : CenaBezDolaska) * Tezina(z) };
            if (s.Vezan[z.I] != null) { UzVezan(s, z, s.Vezan[z.I], r); r.Add(nema); return r; }
            // Ko je došao svojim automobilom vraća se do njega, pa njime kući.
            int cilj = z.Povratak && s.SvojAuto[z.Osoba].HasValue && s.SvojAuto[z.Osoba] != z.Od ? s.SvojAuto[z.Osoba].Value : z.Do;
            if (z.Od == cilj) { r.Add(new Izbor { Nacin = NacinPuta.Tu, Kljuc = 1, Cilj = cilj, Polazak = z.Povratak ? z.Naj : z.Rok, Dolazak = z.Povratak ? z.Naj : z.Rok }); return r; }
            nema.Cilj = cilj;
            if (zelja == nema.Kljuc) { r.Add(nema); return r; }
            // Ko završi tamo gde mu je automobil vraća se njime; inače bi automobil ostao na poslu.
            bool svojTu = z.Povratak && s.SvojAuto[z.Osoba] == z.Od;
            if (zelja > 9 && !svojTu)
            {
                if (zelja >= Slozen) { if (cilj == z.Do && (konacno || !z.Povratak)) Preseda(s, z, r, zelja); }
                else if (zelja < 3000000) { Vozom(s, z, cilj, r, zelja); Automobilom(s, z, cilj, r, zelja); Kolege(s, z, cilj, r, zelja); }
                foreach (Izbor i in r) if (i.Kljuc == zelja) return new List<Izbor> { i };
                r.Clear();
            }
            if (!svojTu)
            {
                Vozom(s, z, cilj, r);
                Automobilom(s, z, cilj, r);
                Kolege(s, z, cilj, r);
                // Presedanje samo kad nema puta bez njega (ili bi kolega morao izdaleka), a u povratku tek kad se zna gde će koji automobil.
                if (cilj == z.Do && z.O.Posada && (konacno || !z.Povratak) && r.TrueForAll(i => i.Nacin == NacinPuta.Kolega && z.Povratak && drugiKrug)) Preseda(s, z, r, 0);
            }
            Svojim(s, z, cilj, r);
            r.Add(nema);
            return r;
        }

        // ---- presedanje -----------------------------------------------------------------------------------------------------

        private const long Slozen = 100000000000000L;       // ključ: stanica presedanja, pa ključ prvog i drugog dela
        private const double PresedaPomak = 5;              // toliko deo puta još sme da se pomeri kad mu se neko pridruži
        private bool drugiKrug;                             // ostali su samo oni koji nemaju povratak
        private bool konacno;                               // povratak se više ne odlaže
        private int najviseStanica = 6, najviseDelova = 2;

        // Jedno presedanje: prvo se bira deo koji zavisi od tuđeg puta, pa se za drugi zna vreme. Oba dela postoje ili nijedan.
        private void Preseda(Stanje s, Zahtev z, List<Izbor> r, long zelja)
        {
            long k1 = zelja % Slozen / 10000000, k2 = zelja % 10000000;
            foreach (int x in zelja != 0 ? new List<int> { (int)(zelja / Slozen) } : Stanice(s, z))
            {
                Zahtev a = Deo(z, x, z.Povratak ? 1 : 2);
                if (a == null) continue;
                var prvi = new List<Izbor>();
                Vozom(s, a, a.Do, prvi, k1);
                Automobilom(s, a, a.Do, prvi, k1);
                Kolege(s, a, a.Do, prvi, k1);
                if (zelja != 0) prvi.RemoveAll(i => i.Kljuc != k1);
                foreach (Izbor i in prvi.OrderBy(q => q.Cena).ThenBy(q => q.Kljuc).Take(zelja != 0 ? 1 : najviseDelova)) Drugi(s, z, x, Suzi(i), r, k2);
            }
        }

        // Uz izabrani deo puta traži se drugi, sa čekanjem do PRESEDANJE_CEKANJE_MAX_MIN.
        private void Drugi(Stanje s, Zahtev z, int x, Izbor prvi, List<Izbor> r, long k2)
        {
            Stanje n = s.Kopija();
            if (prvi.Lanac != null) { n.Lanci[prvi.Auto] = prvi.Lanac; n.CenaLanca[prvi.Auto] += prvi.Cena; }
            double pomak = prvi.Lanac == null ? 0 : PresedaPomak;
            Zahtev b = Deo(z, x, prvi.Z.Deo == 1 ? 2 : 1);
            if (b == null) return;
            if (b.Deo == 2)
            {
                double rezerva = z.Povratak ? StajanjeMin : presedaRezerva;
                b.Naj = prvi.Dolazak.AddMinutes(pomak + rezerva);
                b.NajkasnijePolazi = prvi.Dolazak.AddMinutes(presedaCeka - pomak);
            }
            else
            {
                double rezerva = z.Povratak ? StajanjeMin : presedaRezerva;
                b.Rok = prvi.Polazak.AddMinutes(-pomak - rezerva);
                b.Najranije = prvi.Polazak.AddMinutes(pomak - presedaCeka);
            }
            var l = new List<Izbor>();
            Vozom(n, b, b.Do, l, k2);
            Automobilom(n, b, b.Do, l, k2);
            Kolege(n, b, b.Do, l, k2);
            Izbor naj = null;
            foreach (Izbor i in l)
            {
                if ((k2 != 0 && i.Kljuc != k2) || (naj != null && i.Cena >= naj.Cena - 1e-9) || IstomVoznjom(prvi, i)) continue;
                naj = i;
            }
            if (naj == null) return;
            bool drugi = prvi.Z.Deo == 2;
            Izbor p = drugi ? naj : prvi, d = drugi ? prvi : naj;
            r.Add(new Izbor { Nacin = d.Nacin, Kljuc = Slozen * x + p.Kljuc * 10000000 + d.Kljuc, Delovi = new[] { prvi, naj }, Cilj = z.Do, Polazak = p.Polazak, Dolazak = d.Dolazak, Cena = prvi.Cena + naj.Cena + CenaPresedanja });
        }

        // Izlazak iz automobila ili voza i ponovni ulazak u isti nije presedanje.
        private static bool IstomVoznjom(Izbor a, Izbor b)
        {
            if (a.Lanac == null && b.Lanac == null) return a.Voz.L == b.Voz.L;
            if (b.Lanac == null || a.Auto != b.Auto) return false;
            foreach (Tura t in b.Lanac)
            {
                bool ima = false, oba = false;
                foreach (Jahac j in t.J) if (j.Z == a.Z || j.Z == b.Z) { oba = ima; ima = true; }
                if (oba) return true;
            }
            return false;
        }

        // Deo puta sa sopstvenim vremenima; null = do stanice presedanja ne može na vreme.
        private Zahtev Deo(Zahtev z, int x, int deo)
        {
            Zahtev d = z.Kopija();
            d.Deo = deo;
            if (deo == 1) { d.Do = x; d.Rok = DateTime.MaxValue; d.Najranije = DateTime.MinValue; return d; }
            d.Od = x;
            d.NajkasnijePolazi = DateTime.MaxValue;
            DateTime tamo = putevi.Stize(z.Od, x, z.Naj);
            if (tamo == DateTime.MaxValue) return null;
            // Naš voz može da stigne i pre automobila.
            foreach (Linija l in linije)
                for (int i = 0; i < l.St.Length; i++) if (l.St[i] == x && l.Dol[i] < tamo && l.Dol[i] > z.Naj) tamo = l.Dol[i];
            d.Naj = tamo.AddMinutes(z.Povratak ? StajanjeMin : presedaRezerva);
            return d;
        }

        // Izabrani deo više ne sme da se pomera toliko da drugi ne može.
        private Izbor Suzi(Izbor i)
        {
            if (i.Lanac == null) return i;
            Zahtev w = i.Z.Kopija();
            if (w.Deo == 1) { w.Najranije = i.Dolazak.AddMinutes(-PresedaPomak); DateTime rok = i.Dolazak.AddMinutes(PresedaPomak); if (rok < w.Rok) w.Rok = rok; }
            else { DateTime naj = i.Polazak.AddMinutes(-PresedaPomak); if (naj > w.Naj) w.Naj = naj; w.NajkasnijePolazi = i.Polazak.AddMinutes(PresedaPomak); }
            var lanac = (Tura[])i.Lanac.Clone();
            for (int k = 0; k < lanac.Length; k++)
                for (int m = 0; m < lanac[k].J.Length; m++)
                    if (lanac[k].J[m].Z == i.Z) { lanac[k] = lanac[k].Kopija(); lanac[k].J = (Jahac[])lanac[k].J.Clone(); lanac[k].J[m].Z = w; }
            return new Izbor { Z = w, Nacin = i.Nacin, Kljuc = i.Kljuc, Auto = i.Auto, Lanac = lanac, Cilj = i.Cilj, Cena = i.Cena, Polazak = i.Polazak, Dolazak = i.Dolazak };
        }

        // Gde sme da se preseda: stanice kroz koje posle (ili pre) prolazi naš voz ili automobil i one u kojima automobil stoji, uz najmanje obilaženja.
        private List<int> Stanice(Stanje s, Zahtev z)
        {
            var l = new HashSet<int>();
            double pravo = Minuta(z.Od, z.Do);
            foreach (Linija q in linije)
                for (int i = 0; i < q.St.Length; i++)
                    if (z.Povratak ? q.St[i] == z.Od && q.Pol[i] >= z.Naj && q.Pol[i] <= z.NajkasnijePolazi : q.St[i] == z.Do && q.Dol[i] <= z.Rok && q.Dol[i] >= z.Najranije)
                        for (int k = z.Povratak ? i + 1 : 0; k < (z.Povratak ? q.St.Length : i); k++) l.Add(q.St[k]);
            bool ide = l.Count > 0;
            for (int a = 0; a < vozila.Count; a++)
            {
                Tura[] lanac = s.Lanci[a];
                foreach (Tura t in lanac)
                {
                    if (t.Fiksna != null || (z.Povratak ? t.Dol[t.St.Length - 1] < z.Naj || t.Pol[0] > z.NajkasnijePolazi : t.Dol[t.St.Length - 1] < z.Najranije || t.Pol[0] > z.Rok)) continue;
                    ide = true;
                    foreach (int x in t.St) l.Add(x);
                }
            }
            // Bez voza i bez vožnje u to vreme nema čime ni do presedanja, osim automobilom koji stoji usput.
            if (!ide && !(z.Vozi && !z.Povratak)) return new List<int>();
            if (z.Vozi) for (int a = 0; a < vozila.Count; a++) l.Add(s.Lanci[a].Length == 0 ? vozila[a].Stanica : s.Lanci[a][s.Lanci[a].Length - 1].St[s.Lanci[a][s.Lanci[a].Length - 1].St.Length - 1]);
            l.Remove(z.Od);
            l.Remove(z.Do);
            // Obilaženje do trajanja pravog puta, a najmanje dva sata: iz Kelebije ide i preko Novog Sada.
            double vise = Math.Max(120, pravo);
            return l.Select(x => new { X = x, M = Minuta(z.Od, x) + Minuta(x, z.Do) }).Where(q => q.M <= pravo + vise && (z.Povratak ? Minuta(q.X, z.Do) < pravo : Minuta(z.Od, q.X) < pravo + vise)).OrderBy(q => q.M).ThenBy(q => q.X).Take(najviseStanica).Select(q => q.X).ToList();
        }

        // Jedan deo puta je u vožnji koju je korisnik zaključao: traži se samo drugi.
        private void UzVezan(Stanje s, Zahtev z, Izbor vezan, List<Izbor> r)
        {
            if (vezan.Delovi != null) r.Add(vezan); else Drugi(s, z, vezan.Z.Deo == 1 ? vezan.Z.Do : vezan.Z.Od, vezan, r, 0);
        }

        private static double Tezina(Zahtev z) { return z.O.Obavezan ? 1 : z.O.Posada ? 0.2 : 0.05; }

        private Stanje Primeni(Stanje s, Zahtev z, Izbor i)
        {
            Stanje n = s.Kopija();
            n.Izbori[z.I] = i;
            n.Cena += i.Cena;
            foreach (Izbor d in i.Delovi ?? new[] { i }) if (d.Lanac != null) { n.Lanci[d.Auto] = d.Lanac; n.CenaLanca[d.Auto] += d.Cena; }
            if (i.SvojU.HasValue) n.SvojAuto[z.Osoba] = i.SvojU;
            return n;
        }

        private Stanje Pocetno(int osoba, List<VoznjaAuta> zakljucane)
        {
            var s = new Stanje { Lanci = vozila.Select(v => new Tura[0]).ToArray(), CenaLanca = new double[vozila.Count], Izbori = new Izbor[zahtevi.Length], SvojAuto = new int?[osoba], Vezan = new Izbor[zahtevi.Length] };
            foreach (VoznjaAuta v in (zakljucane ?? new List<VoznjaAuta>()).OrderBy(q => q.Polazak))
            {
                int a = -1;
                bool svoj = v.VlasnikID.HasValue;
                if (!svoj && !(v.VoziloID.HasValue && vozilo.TryGetValue(v.VoziloID.Value, out a))) { Odbaci(v, "automobil nije u planu"); continue; }
                // Ostaju samo oni kojima put i dalje treba i kolega koji vozi.
                VoznjaAuta x = v.Kopija();
                var veza = new List<KeyValuePair<PutnikVoznje, Zahtev>>();
                foreach (PutnikVoznje q in x.Putnici)
                {
                    int od = x.Mesta[q.OdRB - 1].StanicaID, doS = x.Mesta[q.DoRB - 1].StanicaID;
                    DateTime pol = x.Mesta[q.OdRB - 1].Polazak, dol = x.Mesta[q.DoRB - 1].Dolazak;
                    Zahtev z = zahtevi.FirstOrDefault(w => s.Izbori[w.I] == null && w.O.R.Osoba.DeSifra == q.DeSifra && w.Od == od && w.Do == doS && pol >= w.Naj.AddMinutes(-1) && dol.AddMinutes(-1) <= w.Rok) ?? (svoj ? null : DeoZakljucane(s, q.DeSifra, od, doS, pol, dol));
                    if (z != null) veza.Add(new KeyValuePair<PutnikVoznje, Zahtev>(q, z));
                }
                if (veza.Count == 0) { Odbaci(v, "nikome više ne treba u to vreme"); continue; }
                int kolega = -1;
                if (!svoj)
                {
                    PutnikVoznje vozi = x.Putnici.FirstOrDefault(q => q.DeSifra == x.Mesta[0].VozacID && veza.All(w => w.Key != q) && q.DoRB == x.Mesta.Count);
                    if (vozi != null) kolega = Enumerable.Range(0, kolege.Count).Where(i => kolege[i].Osoba.DeSifra == vozi.DeSifra && !zauzetKolega[i] && kolege[i].Od <= x.Polazak && kolege[i].Do >= x.Dolazak).DefaultIfEmpty(-1).First();
                    x.Putnici.RemoveAll(q => !(kolega >= 0 && q == vozi) && veza.All(w => w.Key != q));
                    if (!Vozaci(x, veza, kolega)) { Odbaci(v, "nema ko da vozi"); continue; }
                    Tura zadnja = s.Lanci[a].LastOrDefault();
                    if ((zadnja == null ? vozila[a].Stanica : zadnja.St[zadnja.St.Length - 1]) != x.OdID || (zadnja == null ? vozila[a].Slobodan : zadnja.Dol[zadnja.St.Length - 1]) > x.Polazak) { Odbaci(v, "automobil tada nije u st. " + u.Kontekst.Naziv(x.OdID)); continue; }
                    s.Lanci[a] = Umetni(s.Lanci[a], s.Lanci[a].Length, new Tura { Fiksna = x, Kolega = kolega, St = x.Mesta.Select(m => m.StanicaID).ToArray(), Dol = x.Mesta.Select(m => m.Dolazak).ToArray(), Pol = x.Mesta.Select(m => m.Polazak).ToArray(), J = new Jahac[0], Km = x.Km });
                    s.CenaLanca[a] = CenaAutomobila;
                }
                foreach (KeyValuePair<PutnikVoznje, Zahtev> w in veza)
                {
                    int doS = x.Mesta[w.Key.DoRB - 1].StanicaID;
                    var i = new Izbor { Nacin = svoj ? NacinPuta.Svoj : kolega >= 0 ? NacinPuta.Kolega : NacinPuta.Auto, Kljuc = 5, Auto = a, Cilj = doS, Polazak = x.Mesta[w.Key.OdRB - 1].Polazak, Dolazak = x.Mesta[w.Key.DoRB - 1].Dolazak, SvojU = svoj ? doS : (int?)null };
                    if (w.Value.Deo != 0) { Vezi(s, w.Value, i); continue; }
                    s.Izbori[w.Value.I] = i;
                    if (svoj) { s.SvojAuto[w.Value.Osoba] = doS; svoje.Add(x); }
                }
            }
            s.Cena = s.CenaLanca.Sum();
            return s;
        }

        // Zaključana vožnja može da bude i samo jedan deo puta sa presedanjem.
        private Zahtev DeoZakljucane(Stanje s, int sifra, int od, int doS, DateTime pol, DateTime dol)
        {
            foreach (Zahtev w in zahtevi)
            {
                if (s.Izbori[w.I] != null || w.O.R.Osoba.DeSifra != sifra || bezVeze.Contains(w.I) || (w.Od == od) == (w.Do == doS)) continue;
                if (pol < w.Naj.AddMinutes(-1) || dol.AddMinutes(-1) > w.Rok || pol.AddMinutes(-presedaCeka) > w.NajkasnijePolazi) continue;
                int deo = w.Od == od ? 1 : 2;
                Izbor bio = s.Vezan[w.I];
                if (bio != null && (bio.Delovi != null || bio.Z.Deo == deo)) continue;
                Zahtev d = w.Kopija();
                d.Deo = deo;
                if (deo == 1) d.Do = doS; else d.Od = od;
                return d;
            }
            return null;
        }

        private void Vezi(Stanje s, Zahtev d, Izbor i)
        {
            i.Z = d;
            Izbor bio = s.Vezan[d.I];
            if (bio == null) { s.Vezan[d.I] = i; return; }
            Izbor p = d.Deo == 1 ? i : bio, k = d.Deo == 1 ? bio : i;
            double ceka = (k.Polazak - p.Dolazak).TotalMinutes;
            // Obe polovine su zaključane, ali više ne idu jedna uz drugu.
            if (p.Cilj != k.Z.Od || ceka < 0 || ceka > presedaCeka + 1) { bezVeze.Add(d.I); return; }
            s.Vezan[d.I] = new Izbor { Nacin = k.Nacin, Kljuc = 5, Delovi = new[] { p, k }, Cilj = k.Cilj, Polazak = p.Polazak, Dolazak = k.Dolazak };
        }

        private readonly HashSet<int> bezVeze = new HashSet<int>();     // zaključan deo puta za koji nema drugog dela: putnik izlazi iz vožnje
        private readonly List<VoznjaAuta> svoje = new List<VoznjaAuta>();
        private void Odbaci(VoznjaAuta v, string razlog) { Odbacene.Add(v.Oznaka + ", " + v.Polazak.ToString("dd.MM. HH:mm") + " " + u.Kontekst.Naziv(v.OdID) + " – " + u.Kontekst.Naziv(v.DoID) + ": " + razlog); }

        // Kad vozač izađe iz zaključane vožnje, vozi neko od preostalih; bez toga vožnja otpada.
        private bool Vozaci(VoznjaAuta x, List<KeyValuePair<PutnikVoznje, Zahtev>> veza, int kolega)
        {
            for (int i = 0; i < x.Mesta.Count - 1; i++)
            {
                if (kolega >= 0) { x.Mesta[i].VozacID = kolege[kolega].Osoba.DeSifra; continue; }
                List<int> tu = veza.Where(w => w.Key.OdRB <= i + 1 && w.Key.DoRB > i + 1 && w.Value.Vozi).OrderByDescending(w => w.Key.DoRB).ThenBy(w => w.Key.DeSifra).Select(w => w.Key.DeSifra).ToList();
                if (tu.Count == 0) return false;
                if (!x.Mesta[i].VozacID.HasValue || !tu.Contains(x.Mesta[i].VozacID.Value)) x.Mesta[i].VozacID = tu[0];
            }
            return true;
        }

        // Jedno pravljenje rasporeda, sa stanjem pre svakog koraka: posle promene se ponavlja samo od prvog koraka koji je njome pogođen.
        private sealed class Prolaz
        {
            internal Zahtev[] Red;
            internal Stanje[] Pre;          // pre koraka k
            internal int[] Korak;           // po zahtevu: kad je odlučen
            internal Stanje Kraj;
        }

        // Ceo raspored redom po zahtevima; želja važi dok je izvodljiva, inače najjeftinije. Povratak može da sačeka red (kasni, u satima),
        // a ko nema čime nazad dolazi na red ponovo na kraju, kad se zna gde će koji automobil ostati.
        private Prolaz Napravi(Stanje s, long[] zelje, List<long>[] kljucevi, double[] kasni, Prolaz bio)
        {
            var p = new Prolaz { Red = zahtevi, Pre = new Stanje[zahtevi.Length], Korak = new int[zahtevi.Length] };
            if (kasni != null) p.Red = zahtevi.OrderBy(z => z.O.Red).ThenBy(z => z.Red.AddHours(kasni[z.I])).ThenBy(z => z.I).ToArray();
            int n = p.Red.Length, k = 0;
            var kraj = new List<Zahtev>();
            if (bio != null)
            {
                int prvi = n;
                for (int i = 0; i < n; i++)
                {
                    if (p.Red[i] != bio.Red[i] && i < prvi) prvi = i;
                    Zahtev z = bio.Red[i];
                    if (zelje[z.I] != bio.Kraj.Izbori[z.I].Kljuc) prvi = Math.Min(prvi, Math.Min(i, bio.Korak[z.I]));
                }
                for (; k < prvi; k++)
                {
                    p.Pre[k] = bio.Pre[k];
                    if ((k + 1 < n ? bio.Pre[k + 1] : bio.Pre[k]).Izbori[p.Red[k].I] == null) kraj.Add(p.Red[k]);
                }
                Array.Copy(bio.Korak, p.Korak, n);
                if (prvi < n) s = bio.Pre[prvi]; else return bio;
            }
            drugiKrug = konacno = false;
            for (; k < n + kraj.Count; k++)
            {
                bool drugi = drugiKrug = konacno = k >= n;
                Zahtev z = drugi ? kraj[k - n] : p.Red[k];
                if (!drugi) p.Pre[k] = s;
                if (s.Izbori[z.I] != null) continue;
                // Pre polaska na novu smenu mora da se zna da li se iz prethodne vratio.
                if (z.Pre != null && s.Izbori[z.Pre.I] == null) { konacno = true; s = Primeni(s, z.Pre, Najbolji(s, z.Pre, zelje, kljucevi)); p.Korak[z.Pre.I] = k; konacno = drugiKrug; }
                Izbor naj = Najbolji(s, z, zelje, kljucevi);
                if (!drugi && z.Povratak && naj.Nacin == NacinPuta.Nema) { kraj.Add(z); continue; }
                s = Primeni(s, z, naj);
                p.Korak[z.I] = Math.Min(k, n);
            }
            drugiKrug = false;
            p.Kraj = s;
            return p;
        }

        private Izbor Najbolji(Stanje s, Zahtev z, long[] zelje, List<long>[] kljucevi)
        {
            long zelja = zelje == null ? 0 : zelje[z.I];
            List<Izbor> l = Izbori(s, z, zelja);
            if (l.Count == 1 && zelja >= 9 && l[0].Kljuc == zelja) return l[0];
            Izbor naj = null;
            bool zeljen = false;
            if (kljucevi != null) { kljucevi[z.I].Clear(); foreach (Izbor i in l) kljucevi[z.I].Add(i.Kljuc); }
            foreach (Izbor i in l)
            {
                bool w = zelje != null && zelja == i.Kljuc;
                if (naj == null || (w && !zeljen) || (w == zeljen && i.Cena < naj.Cena - 1e-9)) { naj = i; zeljen = w; }
            }
            return naj;
        }

        // Jedan niz pretrage: gde je sada i najbolje do sada.
        private sealed class Niz
        {
            internal TmpPrevoz T;
            internal Random Slucaj;
            internal Prolaz Tek, Naj;
            internal double[] Kasni, NajKasni;
            internal List<long>[] Kljucevi;

            internal void Od(Niz x)
            {
                Tek = Naj = x.Naj;
                Kasni = NajKasni = x.NajKasni;
                Kljucevi = x.Kljucevi.Select(l => new List<long>(l)).ToArray();
            }
        }

        private const int KorakaDela = 50;

        // Nizovi idu uporedo, svaki sa svojim slučajnim brojevima; posle svakog dela slabija polovina nastavlja od najboljeg. Broj jezgara ne
        // utiče na rezultat.
        private Stanje Trazi(Stanje pocetno, int koraka, int nizova)
        {
            int n = zahtevi.Length;
            if (n == 0) return pocetno;
            najviseStanica = koraka == 0 ? 3 : 5;
            najviseDelova = 1;
            if (koraka == 0) return Napravi(pocetno, null, null, null, null).Kraj;
            // Prethodni put istog čoveka u istoj smeni.
            svojPre = zahtevi.Select(z => zahtevi.Where(q => q.O == z.O && q != z && (q.Red < z.Red || (q.Red == z.Red && !q.Povratak && z.Povratak))).OrderByDescending(q => q.Red).ThenByDescending(q => q.I).Select(q => q.I).DefaultIfEmpty(-1).First()).ToArray();
            var prvi = new Niz { Kljucevi = Enumerable.Range(0, n).Select(i => new List<long>()).ToArray(), NajKasni = new double[n] };
            prvi.Naj = Napravi(pocetno, null, prvi.Kljucevi, null, null);
            var nizovi = Enumerable.Range(0, nizova).Select(i => { var x = new Niz { T = Radnik(), Slucaj = new Random(Seme + i) }; x.Od(prvi); return x; }).ToList();
            for (int od = 0; od < koraka; od += KorakaDela)
            {
                int k0 = od, k1 = Math.Min(koraka, od + KorakaDela);
                if (nizova == 1) nizovi[0].T.Koraci(nizovi[0], pocetno, k0, k1, koraka);
                else System.Threading.Tasks.Parallel.ForEach(nizovi, x => x.T.Koraci(x, pocetno, k0, k1, koraka));
                List<Niz> red = nizovi.OrderBy(x => Math.Round(x.Naj.Kraj.Cena, 6)).ToList();
                for (int i = nizova - nizova / 2; i < nizova; i++) red[i].Od(red[0]);
            }
            return nizovi.OrderBy(x => Math.Round(x.Naj.Kraj.Cena, 6)).First().Naj.Kraj;
        }

        private int[] svojPre;

        // Zahtevi i vozovi su isti i ne menjaju se; svaki niz ima samo svoje radne podatke.
        private TmpPrevoz Radnik()
        {
            var t = (TmpPrevoz)MemberwiseClone();
            t.minuta = new Dictionary<long, double>(minuta);
            return t;
        }

        private void Koraci(Niz x, Stanje pocetno, int od, int doK, int koraka)
        {
            int n = zahtevi.Length;
            Random slucaj = x.Slucaj;
            List<long>[] kljucevi = x.Kljucevi;
            Prolaz tek = x.Tek;
            double[] kasniTek = x.Kasni;
            for (int k = od; k < doK; k++)
            {
                long[] zelje = tek.Kraj.Izbori.Select(i => i.Kljuc).ToArray();
                double[] kasni = kasniTek;
                if (slucaj.NextDouble() < 0.4)
                {
                    int i = slucaj.Next(n);
                    if (zahtevi[i].Povratak) { kasni = (double[])kasniTek.Clone(); kasni[i] = kasni[i] > 0 ? 0 : 1 + 5 * slucaj.NextDouble(); }
                }
                int prvi = n;
                for (int m = 1 + slucaj.Next(3); m > 0; m--)
                {
                    int i = slucaj.Next(n);
                    if (kljucevi[i].Count == 0) continue;
                    zelje[i] = slucaj.NextDouble() < 0.2 ? 0 : kljucevi[i][slucaj.Next(kljucevi[i].Count)];
                    if (i < prvi) prvi = i;
                }
                // Ko je ostao bez prevoza dobija prednost: bira pre ostalih, a još neko iz istog vremena bira ponovo.
                int bez = 0;
                foreach (Izbor i in tek.Kraj.Izbori) if (i.Nacin == NacinPuta.Nema) bez++;
                if (bez > 0 && slucaj.NextDouble() < 0.5)
                {
                    int redni = slucaj.Next(bez), i = 0;
                    for (; ; i++) if (tek.Kraj.Izbori[i].Nacin == NacinPuta.Nema && redni-- == 0) break;
                    zelje[i] = 0;
                    if (i < prvi) prvi = i;
                    if (ReferenceEquals(kasni, kasniTek)) kasni = (double[])kasniTek.Clone();
                    double pre = -12 * slucaj.NextDouble();
                    // Svoj raniji put mora da ostane pre ovog.
                    if (svojPre[i] >= 0) pre = Math.Max(pre, (zahtevi[svojPre[i]].Red - zahtevi[i].Red).TotalHours + kasni[svojPre[i]] + 0.001);
                    kasni[i] = Math.Min(pre, 0);
                    for (int m = 0; m < 3; m++)
                    {
                        int j = slucaj.Next(n);
                        if (Math.Abs((zahtevi[j].Red - zahtevi[i].Red).TotalHours) > NajduzeCekaH) continue;
                        zelje[j] = 0;
                        if (j < prvi) prvi = j;
                    }
                }
                // Posle promene ostali biraju ponovo ili zadržavaju svoj način.
                if (prvi < n && slucaj.NextDouble() < 0.6) for (int i = prvi + 1; i < n; i++) if (slucaj.NextDouble() < 0.7 && zelje[i] == tek.Kraj.Izbori[i].Kljuc) zelje[i] = 0;
                Prolaz p = Napravi(pocetno, zelje, kljucevi, kasni, tek);
                Stanje novo = p.Kraj;
                if (novo.Cena < tek.Kraj.Cena - 1e-9 || slucaj.NextDouble() < Math.Exp((tek.Kraj.Cena - novo.Cena) / (400 * (1 - (double)k / koraka) + 1))) { tek = p; kasniTek = kasni; }
                if (novo.Cena < x.Naj.Kraj.Cena - 1e-9) { x.Naj = p; x.NajKasni = kasni; }
            }
            x.Tek = tek;
            x.Kasni = kasniTek;
        }

        // Svi izbori za svaki zahtev, uz odsecanje: samo za male primere, da se proveri pretraga.
        private Stanje Potpuna(Stanje s, Stanje naj)
        {
            if (naj != null && s.Cena >= naj.Cena - 1e-9) return naj;
            bool ima = false;
            foreach (Zahtev z in zahtevi)
            {
                if (s.Izbori[z.I] != null) continue;
                ima = true;
                if (z.Pre != null && s.Izbori[z.Pre.I] == null) continue;
                foreach (Izbor i in Izbori(s, z).OrderBy(q => q.Cena)) naj = Potpuna(Primeni(s, z, i), naj);
                // Povratak sme da sačeka; dolazak i prelaz se rešavaju odmah.
                if (!z.Povratak) break;
            }
            return ima ? naj : s;
        }

        // ---- poziv spolja ---------------------------------------------------------------------------------------------------

        private Stanje Pripremi(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane)
        {
            Zahtevi(ljudi);
            Linije(zadaci);
            return Pocetno(ljudi.Count, zakljucane);
        }

        internal ResenjePrevoza Resi(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane, int koraka, int nizova = 1) { return Izvezi(Nadji(ljudi, zadaci, zakljucane, koraka, nizova)); }

        // Ko u zaključanoj vožnji ima samo jedan deo puta, a za drugi više nema čime, izlazi iz nje: oba dela postoje ili nijedan.
        private Stanje Nadji(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane, int koraka, int nizova)
        {
            bezVeze.Clear();
            for (int krug = 0; ; krug++)
            {
                Odbacene.Clear();
                svoje.Clear();
                int pre = bezVeze.Count;
                Stanje s = Pripremi(ljudi, zadaci, zakljucane);
                if (bezVeze.Count == pre)
                {
                    s = Trazi(s, koraka, nizova);
                    foreach (Zahtev z in zahtevi) if (s.Vezan[z.I] != null && s.Izbori[z.I].Nacin == NacinPuta.Nema) bezVeze.Add(z.I);
                    if (bezVeze.Count == pre || krug > 20) return s;
                }
            }
        }

        internal ResenjePrevoza ResiPotpuno(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci) { najviseStanica = 6; konacno = true; Stanje s = Pripremi(ljudi, zadaci, null); return Izvezi(Potpuna(s, null)); }

        // Samo mere, za ocenu rasporeda dok pretraga lokomotiva radi.
        internal ResenjePrevoza Oceni(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane)
        {
            Stanje s = Nadji(ljudi, zadaci, zakljucane, 0, 1);
            var r = new ResenjePrevoza();
            Mere(s, r);
            return r;
        }

        private static bool Ostao(Stanje s, Zahtev z) { return z.Pre != null && s.Izbori[z.Pre.I].Nacin == NacinPuta.Nema; }

        private void Mere(Stanje s, ResenjePrevoza r)
        {
            foreach (Zahtev z in zahtevi)
            {
                string nacin = s.Izbori[z.I].Nacin;
                if (nacin == NacinPuta.Nema) { if (z.Povratak) { r.BezPovratka++; if (z.O.Obavezan) r.Ostaju.Add(z.O.R.Osoba.DeSifra); } else { r.BezDolaska++; if (z.O.Obavezan) r.Nema.Add(Ostao(s, z) ? ValueTuple.Create(z.O.R.Osoba.DeSifra, z.Pre.Od, TmpPosada.BezPovratka) : ValueTuple.Create(z.O.R.Osoba.DeSifra, z.Od, z.Do)); } }
                if (nacin == NacinPuta.Svoj && z.Svrha == SvrhaPuta.Dolazak) r.SvojAuto++;
            }
            r.Automobila = s.Lanci.Count(l => l.Length > 0);
            r.Kolega = s.Lanci.Sum(l => l.Count(t => t.Kolega >= 0));
            r.Km = s.Lanci.Sum(l => l.Sum(t => t.Km));
            r.Cena = s.Cena;
        }

        private ResenjePrevoza Izvezi(Stanje s)
        {
            var r = new ResenjePrevoza();
            Mere(s, r);
            var voznja = new Dictionary<Tura, VoznjaAuta>();
            foreach (var x in s.Lanci.SelectMany((l, a) => l.Select(t => new { T = t, A = a })).OrderBy(q => q.T.Pol[0]).ThenBy(q => q.A))
            {
                VoznjaAuta v = x.T.Fiksna != null ? x.T.Fiksna.Kopija() : Voznja(x.T, vozila[x.A]);
                voznja[x.T] = v;
                r.Voznje.Add(v);
            }
            foreach (Zahtev ceo in zahtevi)
            foreach (Izbor i in s.Izbori[ceo.I].Delovi ?? new[] { s.Izbori[ceo.I] })
            {
                Zahtev z = i.Z ?? ceo;
                var p = new PutovanjeOsobe { DeSifra = z.O.R.Osoba.DeSifra, Osoba = z.O.R.Osoba.Naziv, Uloga = z.O.Uloga, Svrha = z.Svrha, Nacin = i.Nacin, OdID = z.Od, DoID = i.Cilj, Polazak = i.Polazak, Dolazak = i.Dolazak, Rok = z.Povratak || z.Deo == 1 ? (DateTime?)null : z.Rok, ZadatakRB = z.RB };
                r.Putovanja.Add(p);
                if (i.Nacin == NacinPuta.Voz)
                {
                    Linija l = linije[i.Voz.L];
                    p.LokomotivaID = l.Lok;
                    var stoji = new List<int>();
                    if (l.Usput[i.Voz.A]) stoji.Add(z.Od);
                    if (l.Usput[i.Voz.B]) stoji.Add(i.Cilj);
                    if (stoji.Count > 0) p.Napomena = "voz usput staje 5 min u st. " + string.Join(" i ", stoji.Select(q => u.Kontekst.Naziv(q)));
                }
                else if (i.Nacin == NacinPuta.Nema) p.Napomena = z.Povratak ? "nema povratka iz st. " + u.Kontekst.Naziv(z.Od) + Zasto(s, z) : Ostao(s, z) ? "posle prethodne smene je ostao u st. " + u.Kontekst.Naziv(z.Pre.Od) + ", pa ne može iz OJ do st. " + u.Kontekst.Naziv(z.Do) : "nema prevoza do st. " + u.Kontekst.Naziv(z.Do);
                else if (i.Auto >= 0)
                {
                    // Vreme i vožnja su iz konačnog rasporeda: kasnije pridruženi su mogli da ga pomere.
                    foreach (Tura t in s.Lanci[i.Auto])
                    {
                        bool moja = false;
                        foreach (Jahac j in t.J) if (j.Z == z) { moja = true; p.Polazak = t.Pol[j.A]; p.Dolazak = t.Dol[j.B]; }
                        if (moja || (t.Fiksna != null && i.Kljuc == 5 && t.Fiksna.Putnici.Any(q => q.DeSifra == p.DeSifra) && t.Pol[0] <= p.Polazak && t.Dol[t.St.Length - 1] >= p.Dolazak)) VeziVoznju(p, voznja[t]);
                    }
                }
                else if (i.Nacin == NacinPuta.Svoj)
                {
                    VoznjaAuta v = Svoja(z.O.R.Osoba, z.Od, i.Cilj, i.Polazak, i.Dolazak);
                    r.Voznje.Add(v);
                    VeziVoznju(p, v);
                    if (z.Svrha == SvrhaPuta.Dolazak) p.Napomena = "predlog: svojim automobilom, vraća se po njega u st. " + u.Kontekst.Naziv(i.Cilj);
                }
                if (z.Deo == 1) p.Napomena = (p.Napomena == null ? "" : p.Napomena + "; ") + "preseda u st. " + u.Kontekst.Naziv(z.Do);
                // Vraćen do svog automobila: njime do OJ.
                if (z.Povratak && z.Deo == 0 && i.Nacin != NacinPuta.Nema && i.Cilj != z.Do)
                {
                    DateTime polazi = p.Dolazak, stize = putevi.Stize(i.Cilj, z.Do, polazi);
                    VoznjaAuta v = Svoja(z.O.R.Osoba, i.Cilj, z.Do, polazi, stize);
                    r.Voznje.Add(v);
                    var kuci = new PutovanjeOsobe { DeSifra = p.DeSifra, Osoba = p.Osoba, Uloga = p.Uloga, Svrha = p.Svrha, Nacin = NacinPuta.Svoj, OdID = i.Cilj, DoID = z.Do, Polazak = polazi, Dolazak = stize, ZadatakRB = p.ZadatakRB };
                    VeziVoznju(kuci, v);
                    r.Putovanja.Add(kuci);
                }
            }
            foreach (KeyValuePair<Tura, VoznjaAuta> x in voznja.Where(q => q.Key.Kolega >= 0))
            {
                RadnikTmp k = kolege[x.Key.Kolega];
                var p = new PutovanjeOsobe { DeSifra = k.Osoba.DeSifra, Osoba = k.Osoba.Naziv, Svrha = SvrhaPuta.Vozi, Nacin = NacinPuta.Auto, OdID = x.Value.OdID, DoID = x.Value.DoID, Polazak = x.Value.Polazak, Dolazak = x.Value.Dolazak };
                VeziVoznju(p, x.Value);
                r.Putovanja.Add(p);
            }
            r.Voznje = r.Voznje.OrderBy(v => v.Polazak).ThenBy(v => v.Oznaka, StringComparer.Ordinal).ToList();
            for (int i = 0; i < r.Voznje.Count; i++) r.Voznje[i].RB = i + 1;
            foreach (PutovanjeOsobe p in r.Putovanja) if (p.VoznjaRB.HasValue) p.VoznjaRB = vezano[p].RB;
            vezano.Clear();
            r.Putovanja = r.Putovanja.OrderBy(p => p.Polazak).ThenBy(p => p.Dolazak).ThenBy(p => p.DeSifra).ToList();
            for (int i = 0; i < r.Putovanja.Count; i++) r.Putovanja[i].RB = i + 1;
            return r;
        }

        // Zašto nema povratka: šta u to vreme prolazi, šta stoji i ko bi mogao da dođe po njega.
        private string Zasto(Stanje s, Zahtev z)
        {
            var l = new List<string>();
            string cilj = u.Kontekst.Naziv(z.Do);
            DateTime doKad = z.Naj.AddHours(NajduzeCekaH);
            foreach (var x in s.Lanci.SelectMany((q, a) => q.Select(t => new { T = t, A = vozila[a] })).OrderBy(q => q.T.Pol[0]))
            {
                int i = Array.IndexOf(x.T.St, z.Od);
                bool krece = i >= 0 && i < x.T.St.Length - 1;
                DateTime kad = i < 0 ? x.T.Pol[0] : x.T.Pol[i];
                if (i < 0)
                {
                    // Prolazi blizu, a ne staje.
                    for (int k = 0; k < x.T.St.Length - 1 && !krece; k++) if (Minuta(x.T.St[k], z.Od) + Minuta(z.Od, x.T.St[k + 1]) - Minuta(x.T.St[k], x.T.St[k + 1]) <= skretanje) { krece = true; i = k; kad = x.T.Pol[k].AddMinutes(Minuta(x.T.St[k], z.Od)); }
                }
                if (!krece || kad < z.Naj || kad > doKad) continue;
                int ljudi = x.T.Kolega >= 0 ? 1 : 0;
                foreach (Jahac j in x.T.J) if (j.A <= i && j.B > i) ljudi++;
                if (x.T.Fiksna != null) l.Add("auto " + x.A.Oznaka + " prolazi u " + kad.ToString("HH:mm") + ", ali je ta vožnja zaključana");
                else if (ljudi >= mesta) l.Add("auto " + x.A.Oznaka + " prolazi u " + kad.ToString("HH:mm") + ", ali je pun");
                else l.Add("auto " + x.A.Oznaka + " prolazi u " + kad.ToString("HH:mm") + ", ali ne ide ka st. " + cilj);
                if (l.Count == 2) break;
            }
            Linija voz = linije.FirstOrDefault(q => { for (int i = 0; i < q.St.Length - 1; i++) if (q.St[i] == z.Od && q.Pol[i] >= z.Naj && q.Pol[i] <= doKad) return true; return false; });
            if (voz != null && l.Count < 2)
            {
                int i = Enumerable.Range(0, voz.St.Length - 1).First(k => voz.St[k] == z.Od && voz.Pol[k] >= z.Naj);
                bool ide = Array.IndexOf(voz.St, z.Do, i) >= 0;
                l.Add("naš voz polazi u " + voz.Pol[i].ToString("HH:mm") + (ide ? (voz.Pol[i] - z.Naj).TotalMinutes > cekaVoz ? ", a to je duže čekanje od " + cekaVoz.ToString("0") + " min" : ", ali nema mesta u kabini ili ne može da stane" : ", ali ne ide do st. " + cilj));
            }
            for (int a = 0; a < vozila.Count; a++)
            {
                Tura t = s.Lanci[a].LastOrDefault();
                if ((t == null ? vozila[a].Stanica : t.St[t.St.Length - 1]) != z.Od || (t == null ? vozila[a].Slobodan : t.Dol[t.St.Length - 1]) > doKad) continue;
                l.Add("auto " + vozila[a].Oznaka + " tu stoji, ali " + (z.Vozi ? "njime ne stiže na vreme" : "nema dozvolu za službeni auto"));
                break;
            }
            l.Add(ZastoKolega(s, z));
            return ": " + string.Join("; ", l);
        }

        private string ZastoKolega(Stanje s, Zahtev z)
        {
            string oj = u.Kontekst.Naziv(z.Do);
            double? km = putevi.Km(z.Do, z.Od);
            DateTime nazad = putevi.Stize(z.Od, z.Do, z.Naj), tamo = putevi.Krece(z.Do, z.Od, z.Naj);
            List<int> tu;
            if (!kolegeU.TryGetValue(z.Do, out tu)) return "u st. " + oj + " nema nikog sa dozvolom za službeni auto";
            tu = tu.Where(c => kolege[c].Osoba != z.O.R.Osoba && kolege[c].Do > z.Naj && kolege[c].Od < z.Naj.AddHours(NajduzeCekaH)).ToList();
            if (tu.Count == 0) return "u st. " + oj + " tada niko sa dozvolom nije u smeni";
            tu = tu.Where(c => !zauzetKolega[c]).ToList();
            if (tu.Count == 0) return "svi sa dozvolom iz st. " + oj + " su na zadacima";
            if (!(km <= najveciKrug)) return "do st. " + oj + " je " + (km ?? 0).ToString("0") + " km, a kolega po jednog čoveka ide do " + najveciKrug.ToString("0") + " km";
            bool auto = false;
            for (int a = 0; a < vozila.Count; a++) { Tura t = s.Lanci[a].LastOrDefault(); auto |= (t == null ? vozila[a].Stanica : t.St[t.St.Length - 1]) == z.Do; }
            if (!auto) return "u st. " + oj + " nema slobodnog automobila";
            if (tu.All(c => kolege[c].Do < nazad || kolege[c].Od > tamo)) return "kolegi ističe smena pre povratka u " + nazad.ToString("HH:mm");
            return "kolega iz st. " + oj + " već vozi u to vreme";
        }

        private readonly Dictionary<PutovanjeOsobe, VoznjaAuta> vezano = new Dictionary<PutovanjeOsobe, VoznjaAuta>();
        private void VeziVoznju(PutovanjeOsobe p, VoznjaAuta v) { p.VoznjaRB = 0; vezano[p] = v; }

        private VoznjaAuta Svoja(OsobaPlan x, int od, int doS, DateTime polazak, DateTime dolazak)
        {
            var v = new VoznjaAuta { VlasnikID = x.DeSifra, Oznaka = "svoj – " + x.Naziv, Procena = putevi.Procena(od, doS) };
            v.Mesta.Add(new MestoVoznje { StanicaID = od, Dolazak = polazak, Polazak = polazak, VozacID = x.DeSifra });
            v.Mesta.Add(new MestoVoznje { StanicaID = doS, Dolazak = dolazak, Polazak = dolazak, Km = putevi.Km(od, doS) ?? 0 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = x.DeSifra, Osoba = x.Naziv, OdRB = 1, DoRB = 2 });
            v.Zakljucana = svoje.Any(q => q.VlasnikID == x.DeSifra && q.OdID == od && q.DoID == doS && q.Polazak == polazak);
            return v;
        }

        private VoznjaAuta Voznja(Tura t, Vozilo a)
        {
            var v = new VoznjaAuta { VoziloID = a.ID, Oznaka = a.Oznaka };
            int? vozac = null;
            for (int i = 0; i < t.St.Length; i++)
            {
                // Vozač ostaje isti dok je u automobilu; posle njega vozi ko ide najdalje.
                if (i == t.St.Length - 1) vozac = null;
                else if (t.Kolega >= 0) vozac = kolege[t.Kolega].Osoba.DeSifra;
                else
                {
                    List<Jahac> tu = t.J.Where(j => j.A <= i && j.B > i && j.Z.Vozi).ToList();
                    if (!tu.Any(j => j.Z.O.R.Osoba.DeSifra == vozac)) vozac = tu.OrderByDescending(j => j.B).ThenBy(j => j.Z.I).Select(j => j.Z.O.R.Osoba.DeSifra).First();
                }
                v.Mesta.Add(new MestoVoznje { StanicaID = t.St[i], Dolazak = t.Dol[i], Polazak = t.Pol[i], VozacID = vozac, Km = i == 0 ? 0 : putevi.Km(t.St[i - 1], t.St[i]) ?? 0 });
                if (i > 0 && putevi.Procena(t.St[i - 1], t.St[i])) v.Procena = true;
            }
            if (t.Kolega >= 0) v.Putnici.Add(new PutnikVoznje { DeSifra = kolege[t.Kolega].Osoba.DeSifra, Osoba = kolege[t.Kolega].Osoba.Naziv, OdRB = 1, DoRB = t.St.Length });
            v.Putnici.AddRange(t.J.OrderBy(j => j.A).ThenBy(j => j.Z.I).Select(j => new PutnikVoznje { DeSifra = j.Z.O.R.Osoba.DeSifra, Osoba = j.Z.O.R.Osoba.Naziv, OdRB = j.A + 1, DoRB = j.B + 1 }));
            return v;
        }
    }
}
