using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Raspoloživost jednog radnika: smena iz turnusa, dan dežurstva ili dan na poziv.
    internal sealed class RadnikTmp
    {
        internal OsobaPlan Osoba;
        internal int? OJ;
        internal string Izvor = IzvorOsobe.Turnus;
        internal DateTime Od;
        internal DateTime Do;
        // Pravilo odmora vrste turnusa (dežurstvo, na poziv); 0 = nema.
        internal decimal SatiU24h;
        internal decimal MinOdmorH;
        internal bool Redovni { get { return Izvor == IzvorOsobe.Turnus; } }
    }

    internal sealed class OsobljeUlaz
    {
        internal OsobljeKontekst Kontekst;
        internal List<RadnikTmp> Radnici = new List<RadnikTmp>();
        internal List<PrijavaSmene> Prijave = new List<PrijavaSmene>();
        internal PravilaOsoblja Pravila = new PravilaOsoblja();
        internal double OdmorPosleSmeneH = 12;
    }

    // Predlog osoblja (dorada v2). Posada na vozu se bira za niz uzastopnih zadataka lokomotive: redovni ostaje na njoj do kraja smene,
    // dežurni i na poziv preuzimaju bilo kad, a smenjuje se samo u stanici, dok voz stoji. Zatim se probaju drugi rasporedi sa istim ljudima,
    // a ostaje onaj sa najmanje sati vožnje bez mašinovođe. Stanično osoblje (pregledač, manevrista) se bira posle posade.
    internal sealed class TmpOsoblje
    {
        // Ko preuzima vozi do kraja zadatka ili bar ovoliko; inače bi se posada menjala na svakoj stanici.
        private const double NajmanjeRadaH = 3, ProzorSmeneH = 2, NajmanjeUopsteH = 1;
        private const int NajvisePokusaja = 120, NajvisePraznina = 14, Uporedo = 6;

        private sealed class Rad
        {
            internal MestoOsoblja M;
            internal RadnikTmp R;
        }

        // Dokle bi radnik vozio od datog mesta: sati vožnje na nizu zadataka i, kad ne može do kraja prvog zadatka, mesto smene na putu.
        private sealed class Domet
        {
            internal DateTime Pocetak;
            internal double Sati;
            internal int Mesto = -1;
            internal bool Ceo { get { return Mesto < 0; } }
        }

        private sealed class Kandidat
        {
            internal RadnikTmp R;
            internal Domet D;
            internal int Korak;
            internal int? KrugKm;
            internal decimal Km;
            internal int Rang;
            internal bool Tu;
        }

        private sealed class Potreba
        {
            internal ZadatakPlana Z;
            internal int Lok;
        }

        // Jedan raspored: kopija plana (vremena se menjaju kad se čeka posada) i osoblje na njoj.
        private sealed class Pokusaj
        {
            internal PlanTmp Plan;
            internal Dictionary<int, List<Rad>> Rad = new Dictionary<int, List<Rad>>();
            internal Dictionary<int, Kandidat> Drzi = new Dictionary<int, Kandidat>();
            internal Dictionary<int, MestoOsoblja> Poslednji = new Dictionary<int, MestoOsoblja>();
            internal List<Potreba> Red = new List<Potreba>();
            internal List<KeyValuePair<string, int>> Izbor = new List<KeyValuePair<string, int>>();
            internal HashSet<string> BezMasinovodje = new HashSet<string>();
            // Zadaci koji su čekali posadu duže od pola sata.
            internal HashSet<int> Cekali = new HashSet<int>();
            internal double BezH, PomerenoH, Trosak;

            internal Pokusaj Kopija()
            {
                var x = new Pokusaj { Plan = Plan.Kopija(), BezMasinovodje = new HashSet<string>(BezMasinovodje), PomerenoH = PomerenoH };
                var po = x.Plan.Osoblje.ToDictionary(m => m.RB);
                foreach (KeyValuePair<int, List<Rad>> r in Rad) x.Rad[r.Key] = r.Value.Select(q => new Rad { M = po[q.M.RB], R = q.R }).ToList();
                return x;
            }

            internal List<Rad> RadOsobe(int deSifra)
            {
                List<Rad> l;
                if (!Rad.TryGetValue(deSifra, out l)) Rad[deSifra] = l = new List<Rad>();
                return l;
            }

            internal void Upisi(MestoOsoblja m, RadnikTmp r)
            {
                m.RB = Plan.Osoblje.Count == 0 ? 1 : Plan.Osoblje.Max(x => x.RB) + 1;
                Plan.Osoblje.Add(m);
                if (m.DeSifra.HasValue) RadOsobe(m.DeSifra.Value).Add(new Rad { M = m, R = r });
            }
        }

        private readonly UlazPlana u;
        private readonly OsobljeUlaz o;
        private readonly TmpMreza mreza;
        private readonly TmpParametri p;
        private readonly Dictionary<int, int> lokSerije = new Dictionary<int, int>();
        private readonly ConcurrentDictionary<ValueTuple<int, int>, string> znaSeriju = new ConcurrentDictionary<ValueTuple<int, int>, string>();
        private readonly ConcurrentDictionary<ValueTuple<int, int?, int, int>, bool> znaDeonicu = new ConcurrentDictionary<ValueTuple<int, int?, int, int>, bool>();
        // Parovi „lokomotiva|posao“ za koje pri polasku nije nađen mašinovođa.
        internal readonly HashSet<string> BezMasinovodje = new HashSet<string>();
        // Sati vožnje bez mašinovođe u poslednjem rasporedu.
        internal double BezMasinovodjeH { get; private set; }

        internal TmpOsoblje(UlazPlana ulaz, TmpMreza m)
        {
            u = ulaz;
            o = ulaz.Osoblje;
            p = ulaz.Parametri;
            mreza = m;
            foreach (LokomotivaPlana l in ulaz.Lokomotive.Where(x => x.Serija != null)) if (!lokSerije.ContainsKey(l.Serija.ID)) lokSerije[l.Serija.ID] = l.ID;
        }

        // ---- znanje serije i pruge (samo ono što je upisano) --------------------------------------------------------------

        private string Nezna(OsobaPlan osoba, SerijaLok s, TerminPosla t)
        {
            // Kontekst puni svoje indekse pri prvom pozivu, pa uporedni lanci pretrage ulaze jedan po jedan.
            lock (o.Kontekst) return PonudaOsoblja.NeznaVoz(o.Kontekst, osoba.DeSifra, new[] { lokSerije[s.ID] }, t, u.Sada);
        }

        private bool ZnaSeriju(OsobaPlan osoba, SerijaLok s)
        {
            string r;
            var kljuc = ValueTuple.Create(osoba.DeSifra, s.ID);
            if (!znaSeriju.TryGetValue(kljuc, out r)) znaSeriju[kljuc] = r = Nezna(osoba, s, new TerminPosla()) ?? "";
            return r.Length == 0;
        }

        private bool ZnaDeonicu(OsobaPlan osoba, SerijaLok s, DeonicaRute d)
        {
            bool r;
            var kljuc = ValueTuple.Create(osoba.DeSifra, d.PrugaID, d.OdID, d.DoID);
            if (znaDeonicu.TryGetValue(kljuc, out r)) return r;
            var t = new TerminPosla();
            t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
            return znaDeonicu[kljuc] = Nezna(osoba, s, t) == null;
        }

        // Redni broj mesta na putu do kog radnik zna prugu, počev od mesta „od“.
        private int ZnaDo(OsobaPlan osoba, SerijaLok s, List<DeonicaRute> deonice, int od)
        {
            int i = od;
            while (i < deonice.Count && ZnaDeonicu(osoba, s, deonice[i])) i++;
            return i;
        }

        // Da li iko raspoloživ u periodu zna seriju i ceo put (za izbor lokomotive).
        internal bool ImaMasinovodju(SerijaLok s, PutVoza put)
        {
            if (o == null || s.BezMasinovodje) return o == null;
            return o.Radnici.Where(r => r.Osoba.Masinovodja && Sposoban(r.Osoba, u.Sada) == null && r.Do > u.Sada && r.Od < u.Kraj).Any(r => ZnaSeriju(r.Osoba, s) && ZnaDo(r.Osoba, s, put.Deonice, 0) == put.Deonice.Count);
        }

        private static string Sposoban(OsobaPlan x, DateTime dan)
        {
            if (!x.Aktivan) return "nije aktivan";
            if (!x.VaziLekarski(dan)) return "bez važećeg lekarskog";
            return x.PeriodicniIspit ? null : "bez periodičnog ispita";
        }

        private static bool ImaUlogu(OsobaPlan x, string uloga)
        {
            if (uloga == PonudaOsoblja.UlogaPrijem || uloga == PonudaOsoblja.UlogaPredaja) return x.Pregledac || x.Manevrista;
            if (x.SamoPregled) return false;
            switch (uloga)
            {
                case PonudaOsoblja.UlogaMasinovodja: return x.Masinovodja;
                case PonudaOsoblja.UlogaPomocnik: return x.Pomocnik;
                case PonudaOsoblja.UlogaVozovodja: return x.Vozovodja;
                case PonudaOsoblja.UlogaManevrista: return x.Manevrista;
                case PonudaOsoblja.UlogaMasinovodjaManevra: return x.MasinovodjaManevra;
                default: return false;
            }
        }

        // ---- put, smena i odmor -------------------------------------------------------------------------------------------

        private DateTime? Stize(int od, int doS, DateTime krece)
        {
            if (od == doS) return krece;
            decimal? km = mreza.Km(od, doS);
            return km.HasValue ? krece.AddHours((double)(km.Value / p.BrzinaPutaOsoblja)) : (DateTime?)null;
        }

        // Najraniji dolazak iz OJ na prvi zadatak: kasnije od početka smene i početka plana, pa put.
        private DateTime? IzOJ(RadnikTmp r, int st) { return r.OJ.HasValue ? Stize(r.OJ.Value, st, Kasnije(r.Od, u.Sada)) : null; }

        private static DateTime Kasnije(DateTime a, DateTime b) { return a > b ? a : b; }

        private bool Odsutan(int deSifra, DateTime od, DateTime doV) { return o.Kontekst.Odsustva.Any(x => x.DeSifra == deSifra && x.Od.Date <= doV.Date && x.Do.Date >= od.Date); }

        // Kraj rada kad radnik počne u trenutku t: redovnom iz turnusa, a dežurnom i na poziv najduže MAX_RAD_POZIV_H od prvog zadatka.
        private DateTime KrajRada(Pokusaj x, RadnikTmp r, DateTime t)
        {
            if (r.Redovni) return r.Do;
            foreach (Rad q in x.RadOsobe(r.Osoba.DeSifra)) if (q.R == r && q.M.Od < t) t = q.M.Od;
            return t.AddHours(p.MaxRadPozivH);
        }

        // Odmor između dve smene i pravilo odmora dežurstva; računa se od stvarnog kraja rada (i posle produžene smene).
        private bool Odmoran(Pokusaj x, RadnikTmp r, DateTime od, DateTime doV)
        {
            List<Rad> l = x.RadOsobe(r.Osoba.DeSifra);
            if (l.Any(q => q.R != r && ((q.M.Do <= od && (od - q.M.Do).TotalHours < o.OdmorPosleSmeneH) || (q.M.Od >= doV && (q.M.Od - doV).TotalHours < o.OdmorPosleSmeneH)))) return false;
            return r.Redovni || r.SatiU24h <= 0 || l.Any(q => q.R == r) || PraviloOdmora.Proveri(r.Osoba.DeSifra, o.Prijave.Where(q => q.DeSifra == r.Osoba.DeSifra), od, r.SatiU24h, r.MinOdmorH) == null;
        }

        // ---- posada na vozu -----------------------------------------------------------------------------------------------

        // Dokle radnik može od mesta „mesto“ prvog zadatka niza. „od“ je najranije vreme (primopredaja), „najviseCeka“ koliko sati voz sme da ga čeka,
        // „deli“ da li se vožnja sme podeliti u stanici na putu. Null = ne može, sa razlogom.
        private Domet Dokle(Pokusaj x, RadnikTmp r, SerijaLok s, List<ZadatakPlana> niz, int mesto, DateTime od, double najviseCeka, bool deli, bool drzi, out string razlog)
        {
            ZadatakPlana z = niz[0];
            KeyValuePair<int, DateTime> gde = mesto == 0 ? new KeyValuePair<int, DateTime>(z.OdID, z.Polazak) : z.Prolasci()[mesto];
            int sifra = r.Osoba.DeSifra;
            if ((razlog = Sposoban(r.Osoba, gde.Value)) != null) return null;
            if (s != null && !ZnaSeriju(r.Osoba, s)) { razlog = "ne zna seriju"; return null; }
            DateTime t = Kasnije(gde.Value, od);
            List<Rad> rad = x.RadOsobe(sifra);
            if (!drzi)
            {
                if (r.Od > gde.Value.AddHours(najviseCeka) || r.Do <= t) { razlog = "nema smenu u to vreme"; return null; }
                Rad pre = rad.Where(q => q.M.Od <= gde.Value).OrderByDescending(q => q.M.Do).FirstOrDefault();
                DateTime? stize = pre != null && pre.R == r ? Stize(pre.M.StanicaDoID, gde.Key, pre.M.Do) : IzOJ(r, gde.Key);
                if (!stize.HasValue || stize.Value > t) t = stize ?? DateTime.MaxValue;
                if (t > gde.Value.AddHours(najviseCeka)) { razlog = pre != null && pre.R == r ? pre.M.Do > gde.Value ? "zauzet na drugom zadatku" : "ne stiže sa prethodnog zadatka" : "ne stiže iz OJ"; return null; }
                if (t >= r.Do) { razlog = "nema smenu u to vreme"; return null; }
            }
            else
            {
                // Posada koja drži lokomotivu mogla je u međuvremenu da dobije drugu ulogu, na istom ili na drugom vozu.
                if (rad.Any(q => q.M.ZadatakRB == z.RB || (q.M.Od <= gde.Value && RadiDo(x, q) > gde.Value))) { razlog = "zauzet na drugom zadatku"; return null; }
                Rad pre = rad.Where(q => q.M.Od <= gde.Value).OrderByDescending(q => RadiDo(x, q)).FirstOrDefault();
                if (pre != null && !z.Vucne.Contains(pre.M.LokomotivaID ?? 0) && !(Stize(pre.M.StanicaDoID, gde.Key, RadiDo(x, pre)) <= gde.Value)) { razlog = "ne stiže sa prethodnog zadatka"; return null; }
            }
            DateTime kraj = KrajRada(x, r, t), produzeno = kraj.AddMinutes(p.ProduzenjeSmeneMin);
            // Raniji zadatak pomera početak smene dežurnog, pa i ono što je već dobio mora da stane u nju.
            if (!r.Redovni && rad.Any(q => q.R == r && q.M.Do > kraj)) { razlog = "smena mu ističe"; return null; }
            Rad posle = rad.Where(q => q.M.Od > gde.Value).OrderBy(q => q.M.Od).FirstOrDefault();
            if (posle != null && posle.M.Od < t) { razlog = "zauzet na drugom zadatku"; return null; }
            var d = new Domet { Pocetak = t };
            DateTime slobodna = t;
            for (int k = 0; k < niz.Count; k++)
            {
                ZadatakPlana q = niz[k];
                int m0 = k == 0 ? mesto : 0, n = q.Deonice.Count;
                DateTime pocetak = k == 0 ? t : Kasnije(q.Polazak, slobodna);
                TimeSpan za = pocetak - (k == 0 ? gde.Value : q.Polazak);
                DateTime dolazak = q.Dolazak + za;
                if (pocetak >= kraj) { if (k == 0) { razlog = "smena mu ističe"; return null; } break; }
                int zna = s == null ? n : ZnaDo(r.Osoba, s, q.Deonice, m0);
                bool stigne = dolazak <= kraj || (q.Voznja && dolazak < produzeno), ceo = zna == n && stigne;
                string ne = zna < n ? "ne zna prugu" : "smena mu ističe";
                if (ceo && Odsutan(sifra, pocetak, dolazak)) { ceo = false; zna = m0; ne = "odsutan"; }
                if (ceo && posle != null)
                {
                    DateTime? st = Stize(q.DoID, posle.M.StanicaOdID, dolazak);
                    if (!st.HasValue || st.Value > posle.M.Od) { ceo = false; zna = m0; ne = posle.M.Od < dolazak ? "zauzet na drugom zadatku" : "ne stiže na sledeći zadatak"; }
                }
                if (!ceo)
                {
                    // Poslednja stanica na putu u kojoj sme smena, pre kraja radnog vremena i pre deonice koju ne zna.
                    int i = -1;
                    if (deli && zna > m0)
                    {
                        List<KeyValuePair<int, DateTime>> pr = q.Prolasci();
                        for (int j = Math.Min(zna, n - 1); j > m0 && i < 0; j--) if (pr[j].Value + za <= kraj && MestoSmene(pr[j].Key) && (posle == null || Stize(pr[j].Key, posle.M.StanicaOdID, pr[j].Value + za) <= posle.M.Od)) i = j;
                        if (i > 0) d.Sati += (pr[i].Value + za - pocetak).TotalHours;
                    }
                    if (k > 0) break;
                    if (i < 0 || (!drzi && d.Sati < NajmanjeUopsteH)) { razlog = ne; return null; }
                    d.Mesto = i;
                    break;
                }
                d.Sati += (dolazak - pocetak).TotalHours;
                slobodna = dolazak.AddMinutes(q.PauzaMin);
                if (dolazak > kraj) break;
            }
            if (!drzi && !Odmoran(x, r, t, t.AddHours(d.Sati))) { razlog = "nema odmor"; return null; }
            return d;
        }

        private bool MestoSmene(int stanica) { return u.MestaSmene.Count == 0 || u.MestaSmene.Contains(stanica); }

        private static bool Prava(MestoOsoblja m) { return m != null && m.DeSifra.HasValue; }

        // Kandidati za niz zadataka lokomotive, od najboljeg: redovni iz najbliže OJ, dežurni i na poziv po krugovima, redovni po krugovima;
        // u istom rangu prednost ima ko pokriva duži deo niza, uz manje čekanja voza, pa bliži.
        private List<Kandidat> Nadji(Pokusaj x, string uloga, int lok, List<ZadatakPlana> niz, int mesto, MestoOsoblja pre, DateTime? krajPre, HashSet<string> zabrane, out Dictionary<int, string> odbijeni)
        {
            ZadatakPlana z = niz[0];
            KeyValuePair<int, DateTime> gde = mesto == 0 ? new KeyValuePair<int, DateTime>(z.OdID, z.Polazak) : z.Prolasci()[mesto];
            bool masinovodja = uloga == PonudaOsoblja.UlogaMasinovodja, usput = mesto > 0 || z.Nastavak;
            LokomotivaPlana l = x.Plan.Lok(lok);
            SerijaLok s = masinovodja && l != null ? l.Serija : null;
            double ceka = !masinovodja || (z.Fiksan && !usput) ? 0 : usput ? p.SmenaCekanjeMin / 60 : p.MaxCekanjeH;
            decimal[] krugovi = p.Krugovi;
            decimal najdalje = krugovi.Max();
            string potreba = Potrebno(lok, uloga, z, gde.Key);
            var svi = new List<Kandidat>();
            odbijeni = new Dictionary<int, string>();
            decimal? najbliza = null;
            Dictionary<int, decimal> doMesta = Rastojanja(gde.Key);
            foreach (RadnikTmp r in SaUlogom(uloga))
            {
                decimal kmOJ;
                decimal? km = r.OJ.HasValue && doMesta.TryGetValue(r.OJ.Value, out kmOJ) ? kmOJ : (decimal?)null;
                if (!km.HasValue || km.Value > najdalje) continue;
                if (r.Do > gde.Value && r.Od <= gde.Value.AddHours(Math.Min(ceka, p.SmenaCekanjeMin / 60)) && (!najbliza.HasValue || km.Value < najbliza.Value)) najbliza = km;
                string ne = "nema smenu u to vreme";
                Domet d = r.Do <= gde.Value || r.Od > gde.Value.AddHours(ceka + 0.25) ? null : ZaKandidata(x, r, uloga, lok, s, niz, mesto, gde, pre, krajPre, ceka, masinovodja, out ne);
                if (d != null && zabrane != null && zabrane.Contains(potreba + "|" + r.Osoba.DeSifra)) { d = null; ne = "zauzet na drugom zadatku"; }
                if (d == null)
                {
                    string stari;
                    if (!odbijeni.TryGetValue(r.Osoba.DeSifra, out stari) || stari == "nema smenu u to vreme") odbijeni[r.Osoba.DeSifra] = ne;
                    continue;
                }
                svi.Add(new Kandidat { R = r, D = d, Km = Math.Round(km.Value, 1), Tu = x.RadOsobe(r.Osoba.DeSifra).Any(q => q.M.Do <= gde.Value && q.M.StanicaDoID == gde.Key) });
            }
            foreach (Kandidat c in svi)
            {
                int krug = Array.FindIndex(krugovi, k => c.Km <= k);
                if (krug < 0) krug = krugovi.Length - 1;
                if (c.R.Redovni && najbliza.HasValue && c.Km <= Math.Round(najbliza.Value, 1)) { c.Korak = 1; c.Rang = 0; }
                else { c.Korak = c.R.Redovni ? 3 : 2; c.KrugKm = (int)krugovi[krug]; c.Rang = (c.R.Redovni ? 4 : 1) + krug; }
                // Kratko pokrivanje i dugo čekanje samo kad niko drugi ne može.
                if (!c.D.Ceo && c.D.Sati < NajmanjeRadaH) c.Rang += 10;
                if ((c.D.Pocetak - gde.Value).TotalMinutes > p.SmenaCekanjeMin) c.Rang += 20;
            }
            return svi.OrderBy(c => c.Rang).ThenByDescending(c => Math.Round(c.D.Sati - 0.5 * (c.D.Pocetak - gde.Value).TotalHours, 1)).ThenBy(c => c.Km).ThenBy(c => c.Tu ? 0 : 1).ThenByDescending(c => c.R.Do).ThenBy(c => c.R.Osoba.DeSifra).ToList();
        }

        private string Razlog(Dictionary<int, string> odbijeni)
        {
            string krug = p.Krugovi.Max().ToString("0") + " km";
            return odbijeni.Count == 0 ? "nijedan radnik sa tom ulogom i turnusom u krugu od " + krug
                : odbijeni.Count + " u krugu od " + krug + ": " + string.Join(", ", odbijeni.Values.GroupBy(q => q).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Count() + " " + Mnozina(g.Key, g.Count())));
        }

        private readonly ConcurrentDictionary<string, List<RadnikTmp>> saUlogom = new ConcurrentDictionary<string, List<RadnikTmp>>();
        private List<RadnikTmp> SaUlogom(string uloga) { return saUlogom.GetOrAdd(uloga, k => o.Radnici.Where(q => ImaUlogu(q.Osoba, k)).ToList()); }

        // Km od stanice do svih ostalih (mreža je u oba smera ista).
        private Dictionary<int, decimal> Rastojanja(int st) { return mreza.OdStanice(st, new KlasaVoza()); }

        private static string Potrebno(int lok, string uloga, ZadatakPlana z, int st) { return lok + "|" + uloga + "|" + z.OdID + "|" + st + "|" + string.Join(",", z.Poslovi.Select(j => j.Kljuc + "/" + j.Deo)); }

        // Pravila smene (1.1) za jednog kandidata, pa njegov domet.
        private Domet ZaKandidata(Pokusaj x, RadnikTmp r, string uloga, int lok, SerijaLok s, List<ZadatakPlana> niz, int mesto, KeyValuePair<int, DateTime> gde, MestoOsoblja pre, DateTime? krajPre, double ceka, bool deli, out string razlog)
        {
            int sifra = r.Osoba.DeSifra;
            DateTime od = gde.Value;
            if (x.RadOsobe(sifra).Any(m => m.M.ZadatakRB == niz[0].RB)) { razlog = "zauzet na drugom zadatku"; return null; }
            // Radnik koji drži drugu lokomotivu ostaje na njoj dok ona do kraja njegove smene ima posla.
            foreach (Potreba q in x.Red)
            {
                if (q.Lok == lok) continue;
                Kandidat c;
                bool drzi = x.Drzi.TryGetValue(q.Lok, out c) && c.R.Osoba.DeSifra == sifra;
                if ((drzi && q.Z.Polazak < KrajRada(x, c.R, od)) || (r.Redovni && q.Z.Polazak < r.Do && x.RadOsobe(sifra).Any(m => m.R == r && m.M.LokomotivaID == q.Lok && m.M.Uloga == uloga))) { razlog = "vezan za svoju lokomotivu"; return null; }
            }
            if (r.Redovni && x.Plan.Osoblje.Any(m => m.LokomotivaID == lok && m.Uloga == uloga && m.Izvor == IzvorOsobe.Turnus && m.DeSifra != sifra && m.SmenaOd < r.Do && m.SmenaDo > r.Od)) { razlog = "lokomotiva već ima redovnog u toj smeni"; return null; }
            if (Prava(pre) && pre.DeSifra != sifra && krajPre.HasValue && (gde.Value - krajPre.Value).TotalHours < p.RaspremaOdH)
            {
                // Van stanice nema primopredaje: nova posada preuzima tek lokomotivu koja je raspremljena.
                od = Kasnije(od, MestoSmene(gde.Key) ? krajPre.Value.AddMinutes(p.PrimopredajaMin) : krajPre.Value.AddHours(p.RaspremaOdH));
                if (r.Redovni && pre.Izvor == IzvorOsobe.Turnus && pre.SmenaDo.HasValue) od = Kasnije(od, pre.SmenaDo.Value);
                if ((!deli && od > gde.Value) || (od - gde.Value).TotalHours > ceka + 0.2) { razlog = MestoSmene(gde.Key) ? "ne stiže iz OJ" : "smena nije moguća van stanice"; return null; }
                ceka = Math.Max(ceka, (od - gde.Value).TotalHours);
            }
            return Dokle(x, r, s, niz, mesto, od, ceka, deli, false, out razlog);
        }

        private bool Trazi(string uloga, ZadatakPlana z, int lok)
        {
            if (z.Stajanje || !z.Vucne.Contains(lok)) return false;
            if (uloga == PonudaOsoblja.UlogaMasinovodja) return z.Voznja || z.Vrsta == VrstaZadatka.Manevra;
            if (z.Vrsta != VrstaZadatka.Prevoz || z.Vucna != lok) return false;
            string vrsta = VrstaTaska(z);
            LokomotivaPlana l = u.Lokomotive.FirstOrDefault(q => q.ID == lok);
            return o.Pravila.Pravila.Any(m => m.VrstaTaska == vrsta && m.Uloga == uloga && m.Termin != RadnaMestaTaska.PrePolaska && m.Termin != RadnaMestaTaska.PosleDolaska && Pogon(m, l));
        }

        private static bool Pogon(PraviloMesta m, LokomotivaPlana l) { return m.Pogon == null || l == null || l.Serija == null || m.Pogon == (l.Serija.Elektro ? "E" : "D"); }

        private Pokusaj Rasporedi(Pokusaj osnova, string uloga, HashSet<string> zabrane)
        {
            Pokusaj x = osnova.Kopija();
            foreach (ZadatakPlana z in x.Plan.Zadaci) foreach (int l in z.Vucne) if (Trazi(uloga, z, l)) x.Red.Add(new Potreba { Z = z, Lok = l });
            for (int korak = 0; x.Red.Count > 0 && korak < 3000; korak++)
            {
                Potreba q = x.Red[0];
                foreach (Potreba w in x.Red) if (Pre(w, q)) q = w;
                Popuni(x, uloga, q, zabrane);
                x.Red.Remove(q);
            }
            foreach (MestoOsoblja m in x.Plan.Osoblje.Where(q => q.Uloga == uloga))
            {
                if (m.Nedostaje) { x.BezH += (m.Do - m.Od).TotalHours; x.Trosak += 1; }
                else x.Trosak += ((m.Korak ?? 1) - 1) * 0.2 + (double)(m.UdaljenostKm ?? 0) * 0.002 + (m.MenjaRB.HasValue ? 0.3 : 0);
            }
            x.Trosak += Math.Round(x.BezH, 2) * 100 + x.PomerenoH * 3;
            return x;
        }

        private static bool Pre(Potreba a, Potreba b)
        {
            int c = a.Z.Polazak.CompareTo(b.Z.Polazak);
            if (c == 0) c = a.Z.Dolazak.CompareTo(b.Z.Dolazak);
            if (c == 0) c = a.Z.RB.CompareTo(b.Z.RB);
            return c != 0 ? c < 0 : a.Lok < b.Lok;
        }

        private void Popuni(Pokusaj x, string uloga, Potreba q, HashSet<string> zabrane)
        {
            ZadatakPlana z = q.Z;
            int lok = q.Lok;
            MestoOsoblja pre;
            x.Poslednji.TryGetValue(lok, out pre);
            MestoOsoblja rucno = x.Plan.Osoblje.FirstOrDefault(m => m.ZadatakRB == z.RB && m.Uloga == uloga && m.Izvor == IzvorOsobe.Rucno && (m.LokomotivaID ?? lok) == lok);
            if (rucno != null) { x.Drzi.Remove(lok); x.Poslednji[lok] = rucno; return; }
            bool masinovodja = uloga == PonudaOsoblja.UlogaMasinovodja;
            LokomotivaPlana l = x.Plan.Lok(lok);
            SerijaLok s = masinovodja && l != null ? l.Serija : null;
            List<ZadatakPlana> niz = x.Red.Where(w => w.Lok == lok && (w == q || Pre(q, w))).Select(w => w.Z).OrderBy(w => w == z ? 0 : 1).ThenBy(w => w.Polazak).ThenBy(w => w.Dolazak).ToList();
            ZadatakPlana prethodni = pre == null ? null : x.Plan.Zadatak(pre.ZadatakRB);
            DateTime? krajPre = prethodni == null ? (DateTime?)null : prethodni.Dolazak;
            string razlog;
            Kandidat c;
            if (x.Drzi.TryGetValue(lok, out c))
            {
                c.D = Dokle(x, c.R, s, niz, 0, z.Polazak, 0, masinovodja, true, out razlog);
                if (c.D == null) { x.Drzi.Remove(lok); c = null; }
            }
            if (c == null)
            {
                Dictionary<int, string> odbijeni;
                foreach (Kandidat k in Nadji(x, uloga, lok, niz, 0, pre, krajPre, zabrane, out odbijeni))
                    if (Pomeri(x, z, k.D.Pocetak)) { c = k; break; }
                if (c == null)
                {
                    // Niko od početka: možda neko može od neke stanice na putu (npr. od početka sledeće smene).
                    if (masinovodja)
                    {
                        if (!z.Nastavak) foreach (JobNaZadatku j in z.Poslovi) x.BezMasinovodje.Add(lok + "|" + j.Kljuc);
                        List<KeyValuePair<int, DateTime>> pr = z.Prolasci();
                        for (int i = 1; i < pr.Count - 1; i++)
                        {
                            Dictionary<int, string> ne;
                            if (!MestoSmene(pr[i].Key) || pr[i].Key == pr[i - 1].Key || Rucni(x, z)) continue;
                            if (!Nadji(x, uloga, lok, niz, i, null, null, zabrane, out ne).Any(k => k.Rang < 20 && (k.D.Ceo || k.D.Sati >= NajmanjeRadaH))) continue;
                            Podeli(x, uloga, lok, z, i);
                            break;
                        }
                    }
                    Fali(x, z, lok, uloga, Razlog(odbijeni), pre);
                    x.Drzi.Remove(lok);
                    return;
                }
                x.Izbor.Add(new KeyValuePair<string, int>(Potrebno(lok, uloga, z, z.OdID), c.R.Osoba.DeSifra));
                // Ko preuzme drugu lokomotivu više ne drži prethodnu.
                foreach (int l0 in x.Drzi.Where(d => d.Value.R.Osoba.DeSifra == c.R.Osoba.DeSifra).Select(d => d.Key).ToList()) x.Drzi.Remove(l0);
                x.Drzi[lok] = c;
            }
            if (!c.D.Ceo)
            {
                if (Rucni(x, z)) { Fali(x, z, lok, uloga, "smena ističe usred puta", pre); x.Drzi.Remove(lok); return; }
                Podeli(x, uloga, lok, z, StanicaSmene(x, uloga, lok, niz, c, zabrane));
            }
            MestoOsoblja r = Red(x, z, lok, uloga, c);
            r.MenjaRB = pre != null && pre.DeSifra != r.DeSifra ? pre.RB : (int?)null;
            x.Upisi(r, c.R);
            x.Poslednji[lok] = r;
            if (!c.D.Ceo) x.Drzi.Remove(lok);
        }

        // Zadatak sa ručno izabranom posadom ostaje ceo.
        private static bool Rucni(Pokusaj x, ZadatakPlana z) { return x.Plan.Osoblje.Any(m => m.ZadatakRB == z.RB && m.Izvor == IzvorOsobe.Rucno); }

        // Od stanica u poslednja dva sata pre kraja rada: poslednja u kojoj ima ko da preuzme, a kad je nema, poslednja uopšte.
        private int StanicaSmene(Pokusaj x, string uloga, int lok, List<ZadatakPlana> niz, Kandidat c, HashSet<string> zabrane)
        {
            List<KeyValuePair<int, DateTime>> pr = niz[0].Prolasci();
            DateTime smenaOd, smenaDo;
            Smena(x, c.R, niz[0].Polazak, out smenaOd, out smenaDo);
            for (int i = c.D.Mesto; i > 0 && (pr[c.D.Mesto].Value - pr[i].Value).TotalHours <= ProzorSmeneH; i--)
            {
                Dictionary<int, string> ne;
                if (!MestoSmene(pr[i].Key)) continue;
                var silazi = new MestoOsoblja { DeSifra = c.R.Osoba.DeSifra, Izvor = c.R.Izvor, SmenaOd = smenaOd, SmenaDo = smenaDo };
                // Redovni bi u ovom trenutku još bio na lokomotivi, pa se i on računa kao redovni te smene.
                if (Nadji(x, uloga, lok, niz, i, silazi, pr[i].Value, zabrane, out ne).Any(k => k.R.Osoba.DeSifra != c.R.Osoba.DeSifra && k.Rang < 20 && (!k.R.Redovni || !c.R.Redovni || k.R.Od >= smenaDo))) return i;
            }
            return c.D.Mesto;
        }

        private void Smena(Pokusaj x, RadnikTmp r, DateTime t, out DateTime od, out DateTime doV)
        {
            od = r.Od;
            doV = r.Do;
            if (r.Redovni) return;
            doV = KrajRada(x, r, t);
            od = doV.AddHours(-p.MaxRadPozivH);
        }

        // Vožnja se deli u stanici smene: voz tu stoji, a nastavak je nov zadatak iste lokomotive.
        private void Podeli(Pokusaj x, string uloga, int lok, ZadatakPlana z, int i)
        {
            ZadatakPlana b = TmpPomeranje.Podeli(x.Plan, mreza, z, i);
            foreach (int l in b.Vucne) if (Trazi(uloga, b, l)) x.Red.Add(new Potreba { Z = b, Lok = l });
            // Drugi mašinovođa istog voza je već upisan do kraja puta: njegov prvi deo se skraćuje, a nastavak se popunjava ponovo.
            foreach (MestoOsoblja m in x.Plan.Osoblje.Where(q => q.ZadatakRB == z.RB && q.Do > z.Dolazak)) { m.Do = z.Dolazak; m.StanicaDoID = z.DoID; }
            TmpPomeranje.Pomeri(x.Plan, u, mreza, b, z.Dolazak.AddMinutes(p.PrimopredajaMin));
        }

        // Kasniji polazak zadatka do dolaska posade; već upisana posada istog voza mora i dalje da stigne u svoje vreme.
        private bool Pomeri(Pokusaj x, ZadatakPlana z, DateTime od)
        {
            if (od <= z.Polazak) return true;
            TimeSpan za = od - z.Polazak;
            if (!TmpPomeranje.Pomeri(x.Plan, u, mreza, z, od, (q, t) => x.Plan.Osoblje.Where(m => m.ZadatakRB == q.RB && m.Izvor != IzvorOsobe.Rucno && !m.Nedostaje).All(m =>
                !m.SmenaDo.HasValue || q.Dolazak + t < m.SmenaDo.Value.AddMinutes(p.ProduzenjeSmeneMin)))) return false;
            foreach (MestoOsoblja m in x.Plan.Osoblje)
            {
                ZadatakPlana q = x.Plan.Zadatak(m.ZadatakRB);
                if (q == null || m.Od == q.Polazak) continue;
                m.Od = q.Polazak;
                m.Do = m.Nedostaje || q.Kraj > m.SmenaDo ? q.Dolazak : q.Kraj;
            }
            x.PomerenoH += za.TotalHours;
            if (za.TotalMinutes > 30) x.Cekali.Add(z.RB);
            return true;
        }

        private MestoOsoblja Red(Pokusaj x, ZadatakPlana z, int? lok, string uloga, Kandidat c)
        {
            DateTime od, doV;
            Smena(x, c.R, z.Polazak, out od, out doV);
            var r = new MestoOsoblja
            {
                ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, DeSifra = c.R.Osoba.DeSifra, Osoba = c.R.Osoba.Naziv, OJStanicaID = c.R.OJ, UdaljenostKm = c.Km, Korak = c.Korak, KrugKm = c.KrugKm,
                Od = z.Polazak, Do = z.Kraj <= doV ? z.Kraj : z.Dolazak, SmenaOd = od, SmenaDo = doV, StanicaOdID = z.OdID, StanicaDoID = z.DoID, Izvor = c.R.Izvor
            };
            // Pauza ne prelazi u posao koji je osobi već dodeljen.
            Rad sledeci = x.RadOsobe(c.R.Osoba.DeSifra).Where(q => q.M.Od >= z.Dolazak).OrderBy(q => q.M.Od).FirstOrDefault();
            if (sledeci != null && sledeci.M.Od < r.Do) r.Do = sledeci.M.Od;
            if (sledeci != null && sledeci.M.StanicaOdID != z.DoID) r.Do = z.Dolazak;
            return r;
        }

        private void Fali(Pokusaj x, ZadatakPlana z, int? lok, string uloga, string razlog, MestoOsoblja pre)
        {
            var r = new MestoOsoblja { ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, Izvor = IzvorOsobe.Nedostaje, Razlog = razlog, MenjaRB = pre == null ? (int?)null : pre.RB };
            x.Upisi(r, null);
            if (lok.HasValue) x.Poslednji[lok.Value] = r;
        }

        // Lokalna zamena: čovek koji bi mogao da vozi voz bez mašinovođe uskraćuje se na mestu gde je sada, pa se ceo raspored pravi ponovo.
        private Pokusaj Najbolji(Pokusaj osnova, string uloga)
        {
            Pokusaj naj = Rasporedi(osnova, uloga, null);
            var zabrane = new HashSet<string>();
            var probano = new HashSet<string>();
            int pokusaja = 0;
            for (bool promena = true; promena && (naj.BezH > 0.01 || naj.Cekali.Count > 0) && pokusaja < NajvisePokusaja;)
            {
                promena = false;
                foreach (MestoOsoblja f in naj.Plan.Osoblje.Where(m => m.Uloga == uloga && (m.Nedostaje || naj.Cekali.Contains(m.ZadatakRB))).OrderBy(m => m.Nedostaje ? 0 : 1).ThenByDescending(m => m.Do - m.Od).ThenBy(m => m.RB).Take(NajvisePraznina).ToList())
                {
                    ZadatakPlana z = naj.Plan.Zadatak(f.ZadatakRB);
                    LokomotivaPlana l = naj.Plan.Lok(f.LokomotivaID ?? 0);
                    SerijaLok s = uloga == PonudaOsoblja.UlogaMasinovodja && l != null ? l.Serija : null;
                    var mogu = new HashSet<int>(o.Radnici.Where(r => ImaUlogu(r.Osoba, uloga) && r.Do > f.Od && r.Od < f.Do && r.OJ.HasValue && mreza.Km(r.OJ.Value, f.StanicaOdID) <= p.Krugovi.Max()
                        && (s == null || (ZnaSeriju(r.Osoba, s) && (z.Deonice.Count == 0 || ZnaDeonicu(r.Osoba, s, z.Deonice[0]))))).Select(r => r.Osoba.DeSifra));
                    var probe = new List<HashSet<string>>();
                    foreach (KeyValuePair<string, int> i in naj.Izbor.Where(q => mogu.Contains(q.Value)))
                    {
                        string nova = i.Key + "|" + i.Value;
                        var probna = new HashSet<string>(zabrane) { nova };
                        if (zabrane.Contains(nova) || !probano.Add(string.Join(";", probna.OrderBy(q => q, StringComparer.Ordinal)))) continue;
                        probe.Add(probna);
                    }
                    // Po nekoliko proba uporedo, a uzima se prva bolja po redu: broj jezgara ne utiče na rezultat.
                    for (int b = 0; b < probe.Count && !promena && pokusaja < NajvisePokusaja; b += Uporedo)
                    {
                        List<HashSet<string>> grupa = probe.Skip(b).Take(Uporedo).ToList();
                        var n = new Pokusaj[grupa.Count];
                        pokusaja += grupa.Count;
                        System.Threading.Tasks.Parallel.For(0, n.Length, i => n[i] = Rasporedi(osnova, uloga, grupa[i]));
                        int koji = Array.FindIndex(n, q => q.Trosak < naj.Trosak - 1e-6);
                        if (koji < 0) continue;
                        naj = n[koji];
                        zabrane = grupa[koji];
                        promena = true;
                    }
                    if (promena || pokusaja >= NajvisePokusaja) break;
                }
            }
            return naj;
        }

        // ---- stanično osoblje ---------------------------------------------------------------------------------------------

        // Mesto vezano za stanicu (pregledač, manevrista) radi samo u svojoj smeni. Kad je jedini pregledač zauzet drugim vozom, pregled ide
        // odmah pre ili posle njegovog: prijem najranije od kad su kola tu, a predaja do dva sata posle dolaska.
        private void Tacka(Pokusaj x, ZadatakPlana z, string uloga, int st, DateTime od, int min, bool pre)
        {
            if (x.Plan.Osoblje.Any(m => m.ZadatakRB == z.RB && m.Uloga == uloga && m.Izvor == IzvorOsobe.Rucno)) return;
            string razlog = null;
            DateTime najranije = Kasnije(x.Plan.Od, z.KolaOd ?? x.Plan.Od);
            foreach (int pomak in new[] { 0, 1, 2 })
            {
                DateTime a = od.AddMinutes((pre ? -1 : 1) * pomak * min), b = a.AddMinutes(min);
                if (pomak > 0 && pre && a < najranije) break;
                string ne;
                Kandidat c = NadjiStanicnog(x, uloga, st, a, b, out ne);
                if (razlog == null) razlog = ne;
                if (c == null) continue;
                DateTime smenaOd, smenaDo;
                Smena(x, c.R, a, out smenaOd, out smenaDo);
                foreach (Rad q in x.RadOsobe(c.R.Osoba.DeSifra)) if (q.M.Od < a) { if (q.M.StanicaDoID != st && q.M.Do > RadiDo(x, q)) q.M.Do = RadiDo(x, q); else if (q.M.Do > a) q.M.Do = a; }
                x.Upisi(new MestoOsoblja
                {
                    ZadatakRB = z.RB, Uloga = uloga, DeSifra = c.R.Osoba.DeSifra, Osoba = c.R.Osoba.Naziv, OJStanicaID = c.R.OJ, UdaljenostKm = c.Km, Korak = c.Korak, KrugKm = c.KrugKm,
                    Od = a, Do = b, SmenaOd = smenaOd, SmenaDo = smenaDo, StanicaOdID = st, StanicaDoID = st, Izvor = c.R.Izvor
                }, c.R);
                return;
            }
            x.Upisi(new MestoOsoblja { ZadatakRB = z.RB, Uloga = uloga, Od = od, Do = od.AddMinutes(min), StanicaOdID = st, StanicaDoID = st, Izvor = IzvorOsobe.Nedostaje, Razlog = razlog }, null);
        }

        private Kandidat NadjiStanicnog(Pokusaj x, string uloga, int st, DateTime od, DateTime doV, out string razlog)
        {
            decimal[] krugovi = p.Krugovi;
            decimal najdalje = krugovi.Max();
            decimal? najbliza = null;
            var odbijeni = new Dictionary<int, string>();
            var svi = new List<Kandidat>();
            Dictionary<int, decimal> doMesta = Rastojanja(st);
            foreach (RadnikTmp r in SaUlogom(uloga))
            {
                decimal kmOJ;
                decimal? km = r.OJ.HasValue && doMesta.TryGetValue(r.OJ.Value, out kmOJ) ? kmOJ : (decimal?)null;
                if (!km.HasValue || km.Value > najdalje) continue;
                if (r.Od <= od && r.Do > od && (!najbliza.HasValue || km.Value < najbliza.Value)) najbliza = km;
                string ne = OdbijaStanicnog(x, r, st, od, doV);
                if (ne == null) { svi.Add(new Kandidat { R = r, Km = Math.Round(km.Value, 1), Tu = x.RadOsobe(r.Osoba.DeSifra).Any(q => q.M.StanicaDoID == st) }); continue; }
                string stari;
                if (!odbijeni.TryGetValue(r.Osoba.DeSifra, out stari) || stari == "nema smenu u to vreme") odbijeni[r.Osoba.DeSifra] = ne;
            }
            foreach (Kandidat c in svi)
            {
                int krug = Math.Max(0, Array.FindIndex(krugovi, k => c.Km <= k));
                if (c.R.Redovni && najbliza.HasValue && c.Km <= Math.Round(najbliza.Value, 1)) c.Korak = 1;
                else { c.Korak = c.R.Redovni ? 3 : 2; c.KrugKm = (int)krugovi[krug]; c.Rang = (c.R.Redovni ? 4 : 1) + krug; }
            }
            razlog = Razlog(odbijeni);
            return svi.OrderBy(c => c.Rang).ThenBy(c => c.Km).ThenBy(c => c.Tu ? 0 : 1).ThenByDescending(c => c.R.Do).ThenBy(c => c.R.Osoba.DeSifra).FirstOrDefault();
        }

        private string OdbijaStanicnog(Pokusaj x, RadnikTmp r, int st, DateTime od, DateTime doV)
        {
            string s = Sposoban(r.Osoba, od);
            if (s != null) return s;
            if (r.Od > od || r.Do <= od) return "nema smenu u to vreme";
            List<Rad> l = x.RadOsobe(r.Osoba.DeSifra);
            DateTime kraj = KrajRada(x, r, od);
            if (doV > kraj || (!r.Redovni && l.Any(q => q.R == r && q.M.Do > kraj))) return "smena mu ističe";
            if (Odsutan(r.Osoba.DeSifra, od, doV)) return "odsutan";
            if (l.Any(q => q.M.Od < doV && RadiDo(x, q) > od)) return "zauzet na drugom zadatku";
            Rad pre = l.Where(q => RadiDo(x, q) <= od).OrderByDescending(q => RadiDo(x, q)).FirstOrDefault(), posle = l.Where(q => q.M.Od >= doV).OrderBy(q => q.M.Od).FirstOrDefault();
            DateTime? stize = pre != null && pre.R == r ? Stize(pre.M.StanicaDoID, st, RadiDo(x, pre)) : IzOJ(r, st);
            if (!stize.HasValue || stize.Value > od) return pre != null && pre.R == r ? "ne stiže sa prethodnog zadatka" : "ne stiže iz OJ";
            if (posle != null) { stize = Stize(st, posle.M.StanicaOdID, doV); if (!stize.HasValue || stize.Value > posle.M.Od) return "ne stiže na sledeći zadatak"; }
            return Odmoran(x, r, od, doV) ? null : "nema odmor";
        }

        // Pauza posade posle dolaska nije rad: u njoj sme da pregleda voz ili da pođe na drugi zadatak.
        private static DateTime RadiDo(Pokusaj x, Rad q)
        {
            ZadatakPlana z = q.M.LokomotivaID.HasValue ? x.Plan.Zadatak(q.M.ZadatakRB) : null;
            return z != null && z.Dolazak < q.M.Do ? z.Dolazak : q.M.Do;
        }

        private static string Mnozina(string razlog, int n)
        {
            if (n == 1) return razlog;
            switch (razlog)
            {
                case "ne zna prugu": return "ne znaju prugu";
                case "ne zna seriju": return "ne znaju seriju";
                case "odsutan": return "odsutna";
                case "nema odmor": return "nemaju odmor";
                case "nema smenu u to vreme": return "nemaju smenu u to vreme";
                case "smena mu ističe": return "smena ističe";
                case "zauzet na drugom zadatku": return "zauzeta na drugom zadatku";
                case "vezan za svoju lokomotivu": return "vezana za svoju lokomotivu";
                case "ne stiže iz OJ": return "ne stižu iz OJ";
                case "ne stiže sa prethodnog zadatka": return "ne stižu sa prethodnog zadatka";
                case "ne stiže na sledeći zadatak": return "ne stižu na sledeći zadatak";
                default: return razlog;
            }
        }

        // ---- dodela -------------------------------------------------------------------------------------------------------

        internal void Dodeli(PlanTmp plan)
        {
            // Ručno izabrana osoba ostaje na svom mestu.
            var rucni = plan.Osoblje.Where(x => x.Izvor == IzvorOsobe.Rucno).ToList();
            foreach (ZadatakPlana z in plan.Zadaci.Where(x => x.RucnoOsoblje != null))
            {
                foreach (MestoOsoblja r in z.RucnoOsoblje.Select(x => x.Kopija())) { r.ZadatakRB = z.RB; rucni.Add(r); }
                z.RucnoOsoblje = null;
            }
            plan.Osoblje.Clear();
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Osoblje);
            BezMasinovodje.Clear();
            BezMasinovodjeH = 0;
            if (o == null) return;
            var x0 = new Pokusaj { Plan = plan.Kopija() };
            x0.Plan.Zadaci.RemoveAll(z => z.Stajanje && !z.Fiksan);
            foreach (MestoOsoblja r in rucni)
            {
                ZadatakPlana z = x0.Plan.Zadatak(r.ZadatakRB);
                if (z == null) continue;
                r.Od = z.Polazak; r.Do = z.Dolazak; r.StanicaOdID = z.OdID; r.StanicaDoID = z.DoID; r.MenjaRB = null;
                x0.Upisi(r, null);
            }
            Pokusaj naj = Najbolji(x0, PonudaOsoblja.UlogaMasinovodja);
            BezMasinovodjeH = naj.BezH;
            foreach (string b in naj.BezMasinovodje) BezMasinovodje.Add(b);
            foreach (string uloga in new[] { PonudaOsoblja.UlogaPomocnik, PonudaOsoblja.UlogaVozovodja }) naj = Rasporedi(naj, uloga, null);
            foreach (ZadatakPlana z in naj.Plan.Zadaci.Where(x => x.Vucna.HasValue && (x.Vrsta == VrstaZadatka.Prevoz || x.Vrsta == VrstaZadatka.Manevra)).OrderBy(x => x.Polazak).ThenBy(x => x.Dolazak).ThenBy(x => x.RB).ToList())
            {
                if (z.Vrsta == VrstaZadatka.Manevra) { Tacka(naj, z, PonudaOsoblja.UlogaManevrista, z.OdID, z.Polazak, z.TrajanjeMin, true); continue; }
                string vrsta = VrstaTaska(z);
                LokomotivaPlana lok = naj.Plan.Lok(z.Vucna.Value);
                bool prvi = !z.Nastavak && z.Poslovi.Any(j => u.Prevozi.Any(x => x.Kljuc == j.Kljuc && x.OdID == z.OdID));
                foreach (PraviloMesta m in o.Pravila.Pravila.Where(x => x.VrstaTaska == vrsta && Pogon(x, lok)).OrderBy(x => x.RB))
                {
                    if (m.Termin == RadnaMestaTaska.PrePolaska) { if (prvi) Tacka(naj, z, m.Uloga, z.OdID, z.Polazak.AddMinutes(-m.TrajanjeMin), m.TrajanjeMin, true); }
                    else if (m.Termin == RadnaMestaTaska.PosleDolaska) { if (z.Krajnji) Tacka(naj, z, m.Uloga, z.DoID, z.Dolazak, m.TrajanjeMin, false); }
                }
            }
            // Smena dežurnog i radnika na poziv teče od najranijeg zadatka, a on ne mora da bude prvi dodeljen.
            foreach (var g in naj.Plan.Osoblje.Where(x => x.DeSifra.HasValue && NaPoziv(x)).GroupBy(x => x.DeSifra.Value))
            {
                DateTime od = g.Min(x => x.Od);
                foreach (MestoOsoblja m in g) { m.SmenaOd = od; m.SmenaDo = od.AddHours(p.MaxRadPozivH); }
            }
            Preuzmi(plan, naj.Plan);
        }

        private static bool NaPoziv(MestoOsoblja m) { return m.Izvor == IzvorOsobe.Dezurstvo || m.Izvor == IzvorOsobe.NaPoziv; }

        // Zadaci (sa vremenima i podelom za smenu posade) i osoblje najboljeg rasporeda ulaze u plan.
        private void Preuzmi(PlanTmp plan, PlanTmp naj)
        {
            plan.Zadaci = naj.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.RB).ToList();
            var rb = plan.Zadaci.ToDictionary(z => z.RB);
            List<MestoOsoblja> l = naj.Osoblje.Where(m => rb.ContainsKey(m.ZadatakRB)).OrderBy(m => rb[m.ZadatakRB].Polazak).ThenBy(m => m.ZadatakRB).ThenBy(m => m.RB).ToList();
            var novi = new Dictionary<int, int>();
            for (int i = 0; i < l.Count; i++) novi[l[i].RB] = i + 1;
            foreach (MestoOsoblja m in l)
            {
                int n;
                m.RB = novi[m.RB];
                m.MenjaRB = m.MenjaRB.HasValue && novi.TryGetValue(m.MenjaRB.Value, out n) ? n : (int?)null;
            }
            plan.Osoblje = l;
            foreach (MestoOsoblja m in l.Where(x => x.Nedostaje))
            {
                ZadatakPlana z = rb[m.ZadatakRB];
                plan.Problemi.Add(new ProblemPlana
                {
                    Vrsta = VrstaProblema.Osoblje, Razlog = "NEDOSTAJE " + MestoOsoblja.NazivUloge(m.Uloga), ZadatakRB = z.RB, LokomotivaID = m.LokomotivaID ?? z.Vucna, JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(),
                    Grupa = z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(), Opis = "St. " + mreza.Naziv(m.StanicaOdID) + " u " + m.Od.ToString("dd.MM. HH:mm") + ": " + m.Razlog + "."
                });
            }
            plan.Mere.Nepopunjeno = l.Count(x => x.Nedostaje);
            plan.Mere.BezMasinovodje = l.Count(x => x.Nedostaje && x.Uloga == PonudaOsoblja.UlogaMasinovodja);
        }

        private string VrstaTaska(ZadatakPlana z)
        {
            PrevozPosla x = u.Prevozi.FirstOrDefault(q => z.Poslovi.Any(j => j.Kljuc == q.Kljuc));
            int od = x != null && x.OdID.HasValue ? x.OdID.Value : z.OdID, doS = x != null && x.DoID.HasValue ? x.DoID.Value : z.DoID;
            bool a = o.Pravila.Granicne.Contains(od), b = o.Pravila.Granicne.Contains(doS);
            return a && b ? RadnaMestaTaska.Tranzit : a ? RadnaMestaTaska.PrijemGr : b ? RadnaMestaTaska.PredajaGr : RadnaMestaTaska.PrijemUn;
        }

        // Da li se osoba sme ručno staviti na zadatak: jedina zabrana je da bude na dva mesta; ostalo se samo prijavljuje.
        internal static string NaDvaMesta(PlanTmp plan, ZadatakPlana z, int deSifra, MestoOsoblja osim)
        {
            MestoOsoblja d = plan.Osoblje.FirstOrDefault(x => x != osim && x.DeSifra == deSifra && x.Od < z.Dolazak && x.Do > z.Polazak && x.ZadatakRB != z.RB);
            return d == null ? null : d.Osoba + " je u to vreme na drugom zadatku (" + d.Od.ToString("dd.MM. HH:mm") + "–" + d.Do.ToString("HH:mm") + ").";
        }
    }
}
