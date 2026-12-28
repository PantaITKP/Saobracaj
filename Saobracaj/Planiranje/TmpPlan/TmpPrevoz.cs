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
        internal double Km, Cena;
    }

    // Prevoz osoblja (dorada v4, odeljak 3): preuzimanje i dostava sa vremenskim prozorima. Zahtevi se umeću redom po vremenu, svaki na
    // najjeftiniji način (naš voz, automobil koji već ide, automobil koji stoji u stanici, kolega, svoj automobil), a zatim se izbori menjaju
    // i ceo raspored pravi ponovo. Automobil ostaje gde ga poslednji čovek ostavi, pa ga odatle uzima ko prvi krene.
    internal sealed class TmpPrevoz
    {
        private const double CenaBezDolaska = 1e7, CenaBezPovratka = 1e6, CenaSvog = 3e4, CenaKolege = 2e4, CenaAutomobila = 5000, CenaPraznogMesta = 300, CenaCekanja = 50, CenaRanije = 10, CenaVoza = 5;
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
            internal bool Povratak { get { return Svrha == SvrhaPuta.Povratak; } }
            internal DateTime Red { get { return Povratak ? Naj : Rok; } }
        }

        private struct Jahac
        {
            internal int Z, A, B;           // zahtev, stanica ulaska i izlaska (indeks)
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
        }

        private sealed class Stanje
        {
            internal Tura[][] Lanci;
            internal double[] CenaLanca;
            internal Izbor[] Izbori;
            internal int?[] SvojAuto;       // po osobi (smeni): stanica u kojoj je njegov automobil
            internal double Cena;
            internal Stanje Kopija() { var s = (Stanje)MemberwiseClone(); s.Lanci = (Tura[][])Lanci.Clone(); s.CenaLanca = (double[])CenaLanca.Clone(); s.Izbori = (Izbor[])Izbori.Clone(); s.SvojAuto = (int?[])SvojAuto.Clone(); return s; }
        }

        private readonly UlazPlana u;
        private readonly PuteviAuta putevi;
        private readonly int mesta, putnikaLok;
        private readonly double skretanje, cekaVoz, primopredaja;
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

        private bool MestoUKabini(Stanje s, Linija l, int a, int b)
        {
            for (int i = a; i < b; i++)
            {
                int n = 0;
                foreach (Izbor q in s.Izbori) if (q != null && q.Nacin == NacinPuta.Voz && q.Voz.L == l.I && q.Voz.A <= i && q.Voz.B > i) n++;
                if (n >= putnikaLok) return false;
            }
            return true;
        }

        private void Vozom(Stanje s, Zahtev z, int cilj, List<Izbor> r)
        {
            foreach (Linija l in linije)
                for (int a = 0; a < l.St.Length - 1; a++)
                {
                    if (l.St[a] != z.Od || l.Pol[a] < z.Naj || (z.Povratak && (l.Pol[a] - z.Naj).TotalMinutes > cekaVoz)) continue;
                    if (l.Usput[a] && zaliha[l.Z[a]] < 2 * StajanjeMin) continue;
                    for (int b = a + 1; b < l.St.Length; b++)
                    {
                        if (l.St[b] == z.Od) break;
                        if (l.St[b] != cilj) continue;
                        DateTime stize = l.Dol[b].AddMinutes(l.Usput[a] && l.Z[a] == l.Z[b - 1] ? StajanjeMin : 0);
                        if (stize >= z.Najranije && stize <= RokU(z, cilj) && (!l.Usput[b] || zaliha[l.Z[b - 1]] >= 2 * StajanjeMin) && MestoUKabini(s, l, a, b))
                            r.Add(new Izbor { Nacin = NacinPuta.Voz, Kljuc = 1000000L + l.I * 1000 + a, Voz = new Vozi { L = l.I, A = a, B = b }, Cilj = cilj, Polazak = l.Pol[a], Dolazak = stize,
                                Cena = CenaVoza + (z.Povratak ? CenaCekanja * (l.Pol[a] - z.Naj).TotalHours : CenaRanije * (z.Rok - stize).TotalHours) });
                        break;
                    }
                    break;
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
                    foreach (Jahac j in t.J) if (j.Z >= 0 && !zahtevi[j.Z].Povratak) rok = true;
                    if (!Napred(t, slobodan, rok && najkasnije[k] != DateTime.MaxValue ? najkasnije[k] : (DateTime?)null)) return false;
                    foreach (Jahac j in t.J) if (j.Z >= 0 && t.Dol[j.B] < zahtevi[j.Z].Najranije) return false;
                }
                slobodan = t.Dol[t.St.Length - 1].AddMinutes(primopredaja);
            }
            return true;
        }

        private DateTime Spreman(Tura t, int i) { DateTime m = DateTime.MinValue; foreach (Jahac j in t.J) if (j.A == i && j.Z >= 0 && zahtevi[j.Z].Naj > m) m = zahtevi[j.Z].Naj; return m; }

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
                if (p0 > pol[0].AddMinutes(1)) return Napred(t, slobodan, p0);
            }
            foreach (Jahac j in t.J)
            {
                if (j.Z < 0) continue;
                Zahtev z = zahtevi[j.Z];
                if (dol[j.B] > RokU(z, t.St[j.B]) || pol[j.A] > z.NajkasnijePolazi) return false;
                double stoji = 0;
                for (int i = j.A + 1; i < j.B; i++) stoji += (pol[i] - dol[i]).TotalMinutes;
                if (stoji > skretanje) return false;
            }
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
                    if (j.Z < 0) continue;
                    if (j.B == i && RokU(zahtevi[j.Z], t.St[i]) < polazi) polazi = RokU(zahtevi[j.Z], t.St[i]);
                    if (j.A == i && zahtevi[j.Z].NajkasnijePolazi < polazi) polazi = zahtevi[j.Z].NajkasnijePolazi;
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
                    Zahtev z = zahtevi[j.Z];
                    c += z.Povratak ? CenaCekanja * (t.Pol[j.A] - z.Naj).TotalHours : CenaRanije * (z.Rok - t.Dol[j.B]).TotalHours;
                }
            }
            return c;
        }

        private double Km(int[] st) { double km = 0; for (int i = 1; i < st.Length; i++) km += putevi.Km(st[i - 1], st[i]) ?? 9999; return km; }

        private static readonly DateTime Mirno = new DateTime(2026, 12, 20, 12, 0, 0);     // nedelja: vreme bez špica
        private readonly Dictionary<long, double> minuta = new Dictionary<long, double>();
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
                foreach (Jahac j in t.J) if (j.A <= i && j.B > i) { n++; vozi |= zahtevi[j.Z].Vozi; }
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
            foreach (Jahac q in t.J) if (q.Z == z.I) j = q;
            r.Add(new Izbor { Nacin = t.Kolega >= 0 ? NacinPuta.Kolega : NacinPuta.Auto, Kljuc = 2000000L + auto * 10000 + k * 100 + vrsta, Auto = auto, Lanac = lanac, Cilj = cilj, Cena = Cena(lanac) - s.CenaLanca[auto], Polazak = t.Pol[j.A], Dolazak = t.Dol[j.B] });
        }

        private static T[] Umetni<T>(T[] a, int gde, T x) { var r = new T[a.Length + 1]; Array.Copy(a, r, gde); r[gde] = x; Array.Copy(a, gde, r, gde + 1, a.Length - gde); return r; }

        private void Automobilom(Stanje s, Zahtev z, int cilj, List<Izbor> r)
        {
            var probano = new HashSet<ValueTuple<int, DateTime>>();
            for (int a = 0; a < vozila.Count; a++)
            {
                Tura[] lanac = s.Lanci[a];
                // Automobili koji još nemaju vožnju, a stoje na istom mestu, su isti: dovoljan je prvi.
                if (lanac.Length == 0 && !probano.Add(ValueTuple.Create(vozila[a].Stanica, vozila[a].Slobodan))) continue;
                int gde = vozila[a].Stanica;
                for (int k = 0; k <= lanac.Length; k++)
                {
                    if (k > 0) gde = lanac[k - 1].St[lanac[k - 1].St.Length - 1];
                    // Nova vožnja automobilom koji tu stoji; usred lanca samo ako se vraća na isto mesto.
                    if (gde == z.Od && z.Vozi && (k == lanac.Length || cilj == z.Od))
                        Probaj(s, z, cilj, a, Umetni(lanac, k, new Tura { St = new[] { z.Od, cilj }, J = new[] { new Jahac { Z = z.I, A = 0, B = 1 } } }), k, 0, r);
                    Kolegom(s, z, cilj, a, gde, k, r);
                    if (k < lanac.Length && lanac[k].Fiksna == null) Pridruzi(s, z, cilj, a, k, r);
                }
            }
        }

        // Kolega iz iste OJ odveze ili doveze i vrati automobil.
        private void Kolegom(Stanje s, Zahtev z, int cilj, int a, int gde, int k, List<Izbor> r)
        {
            double? doNjega = putevi.Km(gde, z.Od);
            if (!(doNjega <= najveciKrug)) return;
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
                    lanac = Umetni(s.Lanci[a], k, new Tura { St = st.ToArray(), Kolega = c, J = new[] { new Jahac { Z = z.I, A = ulaz, B = izlaz } } });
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
            lanac[k] = new Tura { St = st, J = Umetni(j, j.Length, new Jahac { Z = z.I, A = ulaz, B = izlaz }), Kolega = lanac[k].Kolega };
            Probaj(s, z, cilj, a, lanac, k, 2 + Math.Min(ulaz, 6) * 10 + Math.Min(izlaz, 7), r);
        }

        // Skretanje do AUTO_SKRETANJE_MAX_MIN; kolega koji je sam u automobilu sme i dalje.
        private bool Usput(Tura t, int i, int mesto)
        {
            if (t.St[i] == mesto || t.St[i + 1] == mesto) return false;
            bool ima = false;
            foreach (Jahac j in t.J) if (j.A <= i && j.B > i) ima = true;
            double vise = Minuta(t.St[i], mesto) + Minuta(mesto, t.St[i + 1]) - Minuta(t.St[i], t.St[i + 1]);
            return vise <= (ima ? skretanje : 3 * skretanje);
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

        private List<Izbor> Izbori(Stanje s, Zahtev z)
        {
            var r = new List<Izbor>();
            // Ko je došao svojim automobilom vraća se do njega, pa njime kući.
            if (z.Pre != null && s.Izbori[z.Pre.I] != null && s.Izbori[z.Pre.I].Nacin == NacinPuta.Nema) { r.Add(new Izbor { Kljuc = 9, Cilj = z.Do, Polazak = z.Naj, Dolazak = z.Naj, Cena = CenaBezDolaska * Tezina(z) }); return r; }
            int cilj = z.Povratak && s.SvojAuto[z.Osoba].HasValue && s.SvojAuto[z.Osoba] != z.Od ? s.SvojAuto[z.Osoba].Value : z.Do;
            if (z.Od == cilj) { r.Add(new Izbor { Nacin = NacinPuta.Tu, Kljuc = 1, Cilj = cilj, Polazak = z.Povratak ? z.Naj : z.Rok, Dolazak = z.Povratak ? z.Naj : z.Rok }); return r; }
            // Ko završi tamo gde mu je automobil vraća se njime; inače bi automobil ostao na poslu.
            if (!(z.Povratak && s.SvojAuto[z.Osoba] == z.Od))
            {
                Vozom(s, z, cilj, r);
                Automobilom(s, z, cilj, r);
            }
            Svojim(s, z, cilj, r);
            r.Add(new Izbor { Kljuc = 9, Cilj = cilj, Polazak = z.Naj, Dolazak = z.Naj, Cena = (z.Povratak ? CenaBezPovratka : CenaBezDolaska) * Tezina(z) });
            return r;
        }

        private static double Tezina(Zahtev z) { return z.O.Obavezan ? 1 : z.O.Posada ? 0.2 : 0.05; }

        private Stanje Primeni(Stanje s, Zahtev z, Izbor i)
        {
            Stanje n = s.Kopija();
            n.Izbori[z.I] = i;
            n.Cena += i.Cena;
            if (i.Lanac != null) { n.Lanci[i.Auto] = i.Lanac; n.CenaLanca[i.Auto] += i.Cena; }
            if (i.SvojU.HasValue) n.SvojAuto[z.Osoba] = i.SvojU;
            return n;
        }

        private Stanje Pocetno(int osoba, List<VoznjaAuta> zakljucane)
        {
            var s = new Stanje { Lanci = vozila.Select(v => new Tura[0]).ToArray(), CenaLanca = new double[vozila.Count], Izbori = new Izbor[zahtevi.Length], SvojAuto = new int?[osoba] };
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
                    Zahtev z = zahtevi.FirstOrDefault(w => s.Izbori[w.I] == null && w.O.R.Osoba.DeSifra == q.DeSifra && w.Od == od && w.Do == doS && pol >= w.Naj.AddMinutes(-1) && dol <= w.Rok.AddMinutes(1));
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
                    s.Izbori[w.Value.I] = new Izbor { Nacin = svoj ? NacinPuta.Svoj : kolega >= 0 ? NacinPuta.Kolega : NacinPuta.Auto, Kljuc = 5, Auto = a, Cilj = doS, Polazak = x.Mesta[w.Key.OdRB - 1].Polazak, Dolazak = x.Mesta[w.Key.DoRB - 1].Dolazak, SvojU = svoj ? doS : (int?)null };
                    if (svoj) { s.SvojAuto[w.Value.Osoba] = doS; svoje.Add(x); }
                }
            }
            s.Cena = s.CenaLanca.Sum();
            return s;
        }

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

        // Ceo raspored redom po zahtevima; želja važi dok je izvodljiva, inače najjeftinije. Povratak može da sačeka red (kasni, u satima),
        // a ko nema čime nazad dolazi na red ponovo na kraju, kad se zna gde će koji automobil ostati.
        private Stanje Napravi(Stanje s, long[] zelje, List<long>[] kljucevi, double[] kasni)
        {
            Zahtev[] red = zahtevi;
            if (kasni != null) red = zahtevi.OrderBy(z => z.O.Red).ThenBy(z => z.Red.AddHours(kasni[z.I])).ThenBy(z => z.I).ToArray();
            List<Zahtev> kraj = null;
            for (int k = 0; k < red.Length + (kraj == null ? 0 : kraj.Count); k++)
            {
                bool drugi = k >= red.Length;
                Zahtev z = drugi ? kraj[k - red.Length] : red[k];
                if (s.Izbori[z.I] != null) continue;
                // Pre polaska na novu smenu mora da se zna da li se iz prethodne vratio.
                if (z.Pre != null && s.Izbori[z.Pre.I] == null) s = Primeni(s, z.Pre, Najbolji(s, z.Pre, zelje, kljucevi));
                Izbor naj = Najbolji(s, z, zelje, kljucevi);
                if (!drugi && z.Povratak && naj.Nacin == NacinPuta.Nema) { (kraj ?? (kraj = new List<Zahtev>())).Add(z); continue; }
                s = Primeni(s, z, naj);
            }
            return s;
        }

        private Izbor Najbolji(Stanje s, Zahtev z, long[] zelje, List<long>[] kljucevi)
        {
            Izbor naj = null;
            bool zeljen = false;
            List<Izbor> l = Izbori(s, z);
            if (kljucevi != null) { kljucevi[z.I].Clear(); foreach (Izbor i in l) kljucevi[z.I].Add(i.Kljuc); }
            foreach (Izbor i in l)
            {
                bool w = zelje != null && zelje[z.I] == i.Kljuc;
                if (naj == null || (w && !zeljen) || (w == zeljen && i.Cena < naj.Cena - 1e-9)) { naj = i; zeljen = w; }
            }
            return naj;
        }

        private Stanje Trazi(Stanje pocetno, int koraka)
        {
            int n = zahtevi.Length;
            var kljucevi = Enumerable.Range(0, n).Select(i => new List<long>()).ToArray();
            Stanje naj = Napravi(pocetno, null, kljucevi, null), tek = naj;
            if (koraka == 0 || n == 0) return naj;
            var slucaj = new Random(Seme);
            var kasniTek = new double[n];
            for (int k = 0; k < koraka; k++)
            {
                long[] zelje = tek.Izbori.Select(i => i.Kljuc).ToArray();
                var kasni = (double[])kasniTek.Clone();
                if (slucaj.NextDouble() < 0.4)
                {
                    int i = slucaj.Next(n);
                    if (zahtevi[i].Povratak) kasni[i] = kasni[i] > 0 ? 0 : 1 + 5 * slucaj.NextDouble();
                }
                int prvi = n;
                for (int m = 1 + slucaj.Next(3); m > 0; m--)
                {
                    int i = slucaj.Next(n);
                    if (kljucevi[i].Count == 0) continue;
                    zelje[i] = slucaj.NextDouble() < 0.2 ? 0 : kljucevi[i][slucaj.Next(kljucevi[i].Count)];
                    if (i < prvi) prvi = i;
                }
                // Posle promene ostali biraju ponovo ili zadržavaju svoj način.
                if (prvi < n && slucaj.NextDouble() < 0.6) for (int i = prvi + 1; i < n; i++) if (slucaj.NextDouble() < 0.7 && zelje[i] == tek.Izbori[i].Kljuc) zelje[i] = 0;
                Stanje novo = Napravi(pocetno, zelje, kljucevi, kasni);
                if (novo.Cena < tek.Cena - 1e-9 || slucaj.NextDouble() < Math.Exp((tek.Cena - novo.Cena) / (400 * (1 - (double)k / koraka) + 1))) { tek = novo; kasniTek = kasni; }
                if (novo.Cena < naj.Cena - 1e-9) naj = novo;
            }
            return naj;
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

        internal ResenjePrevoza Resi(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane, int koraka) { return Izvezi(Trazi(Pripremi(ljudi, zadaci, zakljucane), koraka)); }

        internal ResenjePrevoza ResiPotpuno(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci) { Stanje s = Pripremi(ljudi, zadaci, null); return Izvezi(Potpuna(s, null)); }

        // Samo mere, za ocenu rasporeda dok pretraga lokomotiva radi.
        internal ResenjePrevoza Oceni(List<RadOsobe> ljudi, List<ZadatakPlana> zadaci, List<VoznjaAuta> zakljucane)
        {
            Stanje s = Trazi(Pripremi(ljudi, zadaci, zakljucane), 0);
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
                if (nacin == NacinPuta.Nema) { if (z.Povratak) r.BezPovratka++; else { r.BezDolaska++; if (z.O.Obavezan) r.Nema.Add(Ostao(s, z) ? ValueTuple.Create(z.O.R.Osoba.DeSifra, z.Pre.Od, TmpPosada.BezPovratka) : ValueTuple.Create(z.O.R.Osoba.DeSifra, z.Od, z.Do)); } }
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
            foreach (Zahtev z in zahtevi)
            {
                Izbor i = s.Izbori[z.I];
                var p = new PutovanjeOsobe { DeSifra = z.O.R.Osoba.DeSifra, Osoba = z.O.R.Osoba.Naziv, Uloga = z.O.Uloga, Svrha = z.Svrha, Nacin = i.Nacin, OdID = z.Od, DoID = i.Cilj, Polazak = i.Polazak, Dolazak = i.Dolazak, Rok = z.Povratak ? (DateTime?)null : z.Rok, ZadatakRB = z.RB };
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
                else if (i.Nacin == NacinPuta.Nema) p.Napomena = z.Povratak ? "nema povratka iz st. " + u.Kontekst.Naziv(z.Od) : Ostao(s, z) ? "posle prethodne smene je ostao u st. " + u.Kontekst.Naziv(z.Pre.Od) + ", pa ne može iz OJ do st. " + u.Kontekst.Naziv(z.Do) : "nema prevoza do st. " + u.Kontekst.Naziv(z.Do);
                else if (i.Auto >= 0)
                {
                    // Vreme i vožnja su iz konačnog rasporeda: kasnije pridruženi su mogli da ga pomere.
                    foreach (Tura t in s.Lanci[i.Auto])
                    {
                        bool moja = false;
                        foreach (Jahac j in t.J) if (j.Z == z.I) { moja = true; p.Polazak = t.Pol[j.A]; p.Dolazak = t.Dol[j.B]; }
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
                // Vraćen do svog automobila: njime do OJ.
                if (z.Povratak && i.Nacin != NacinPuta.Nema && i.Cilj != z.Do)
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
                    List<Jahac> tu = t.J.Where(j => j.A <= i && j.B > i && zahtevi[j.Z].Vozi).ToList();
                    if (!tu.Any(j => zahtevi[j.Z].O.R.Osoba.DeSifra == vozac)) vozac = tu.OrderByDescending(j => j.B).ThenBy(j => j.Z).Select(j => zahtevi[j.Z].O.R.Osoba.DeSifra).First();
                }
                v.Mesta.Add(new MestoVoznje { StanicaID = t.St[i], Dolazak = t.Dol[i], Polazak = t.Pol[i], VozacID = vozac, Km = i == 0 ? 0 : putevi.Km(t.St[i - 1], t.St[i]) ?? 0 });
                if (i > 0 && putevi.Procena(t.St[i - 1], t.St[i])) v.Procena = true;
            }
            if (t.Kolega >= 0) v.Putnici.Add(new PutnikVoznje { DeSifra = kolege[t.Kolega].Osoba.DeSifra, Osoba = kolege[t.Kolega].Osoba.Naziv, OdRB = 1, DoRB = t.St.Length });
            v.Putnici.AddRange(t.J.OrderBy(j => j.A).ThenBy(j => j.Z).Select(j => new PutnikVoznje { DeSifra = zahtevi[j.Z].O.R.Osoba.DeSifra, Osoba = zahtevi[j.Z].O.R.Osoba.Naziv, OdRB = j.A + 1, DoRB = j.B + 1 }));
            return v;
        }
    }
}
