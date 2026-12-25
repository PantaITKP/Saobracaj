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

    // Predlog osoblja (odeljak 6 zahteva): potrebna mesta po zadatku, pretraga po OJ i koracima, smena posade usred posla.
    internal sealed class TmpOsoblje
    {
        // Ko preuzima mora da odradi celu vožnju ili bar ovoliko; inače bi se posada menjala na svakoj stanici.
        private const double NajmanjeRadaH = 3, ProzorSmeneH = 2;

        private sealed class Rad
        {
            internal DateTime Od, Do;
            internal int StanicaOd, StanicaDo;
            internal string Uloga;
            internal RadnikTmp R;
        }

        private sealed class Clan
        {
            internal RadnikTmp R;
            internal DateTime SmenaOd, SmenaDo;
            internal int? Korak, KrugKm;
            internal decimal? Km;
            internal MestoOsoblja Red;
        }

        private readonly UlazPlana u;
        private readonly OsobljeUlaz o;
        private readonly TmpMreza mreza;
        private readonly TmpParametri p;
        private readonly Dictionary<int, int> lokSerije = new Dictionary<int, int>();
        private readonly ConcurrentDictionary<ValueTuple<int, int, List<DeonicaRute>, int>, string> znanje = new ConcurrentDictionary<ValueTuple<int, int, List<DeonicaRute>, int>, string>();
        private readonly Dictionary<int, List<Rad>> rad = new Dictionary<int, List<Rad>>();
        private readonly Dictionary<string, Clan> posada = new Dictionary<string, Clan>();
        private readonly Dictionary<string, MestoOsoblja> poslednji = new Dictionary<string, MestoOsoblja>();
        private PlanTmp plan;
        // Parovi „lokomotiva|posao“ za koje pri polasku nije nađen mašinovođa.
        internal readonly HashSet<string> BezMasinovodje = new HashSet<string>();

        internal TmpOsoblje(UlazPlana ulaz, TmpMreza m)
        {
            u = ulaz;
            o = ulaz.Osoblje;
            p = ulaz.Parametri;
            mreza = m;
            foreach (LokomotivaPlana l in ulaz.Lokomotive.Where(x => x.Serija != null)) if (!lokSerije.ContainsKey(l.Serija.ID)) lokSerije[l.Serija.ID] = l.ID;
        }

        // Null = zna seriju i svaku deonicu od mesta „od“ do kraja; inače razlog.
        private string Nezna(OsobaPlan osoba, SerijaLok s, List<DeonicaRute> deonice, int od, DateTime datum)
        {
            string r;
            var kljuc = ValueTuple.Create(osoba.DeSifra, s.ID, deonice, od);
            if (znanje.TryGetValue(kljuc, out r)) return r;
            var t = new TerminPosla();
            foreach (DeonicaRute d in deonice.Skip(od)) t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
            // Kontekst puni svoje indekse pri prvom pozivu, pa uporedni lanci pretrage ulaze jedan po jedan.
            lock (o.Kontekst) return znanje[kljuc] = PonudaOsoblja.NeznaVoz(o.Kontekst, osoba.DeSifra, new[] { lokSerije[s.ID] }, t, datum);
        }

        // Da li iko raspoloživ u periodu zna seriju i ceo put (za izbor lokomotive).
        internal bool ImaMasinovodju(SerijaLok s, PutVoza put)
        {
            if (o == null || s.BezMasinovodje) return o == null;
            return o.Radnici.Where(r => r.Osoba.Masinovodja && Sposoban(r.Osoba, u.Sada) == null && r.Do > u.Sada && r.Od < u.Kraj).Any(r => Nezna(r.Osoba, s, put.Deonice, 0, u.Sada) == null);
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

        private List<Rad> RadOsobe(int deSifra)
        {
            List<Rad> l;
            if (!rad.TryGetValue(deSifra, out l)) rad[deSifra] = l = new List<Rad>();
            return l;
        }

        private Rad Sledeci(int deSifra, DateTime od) { return RadOsobe(deSifra).Where(x => x.Od >= od).OrderBy(x => x.Od).FirstOrDefault(); }

        // Kraj smene kad radnik počne u trenutku t: redovnom iz turnusa, a dežurnom i na poziv najduže MAX_RAD_POZIV_H od prvog zadatka.
        private DateTime KrajSmene(RadnikTmp r, DateTime t)
        {
            if (r.Redovni) return r.Do;
            DateTime prvi = RadOsobe(r.Osoba.DeSifra).Where(x => x.R == r).Select(x => x.Od).Concat(new[] { t }).Min();
            return prvi.AddHours(p.MaxRadPozivH);
        }

        // Razlog zbog kog radnik ne može od t do „treba“ u stanici st; null = može.
        private string Odbija(RadnikTmp r, string uloga, SerijaLok serija, List<DeonicaRute> deonice, int odMesta, int st, DateTime t, DateTime treba)
        {
            string s = Sposoban(r.Osoba, t);
            if (s != null) return s;
            if (r.Od > t || r.Do <= t) return "nema smenu u to vreme";
            DateTime kraj = KrajSmene(r, t);
            if (kraj < treba && (kraj - t).TotalHours < NajmanjeRadaH) return "smena mu ističe";
            // Raniji zadatak pomera početak smene dežurnog, pa i ono što je već dobio mora da stane u nju.
            if (!r.Redovni && RadOsobe(r.Osoba.DeSifra).Any(x => x.R == r && x.Do > kraj)) return "smena mu ističe";
            DateTime radiDo = kraj < treba ? kraj : treba;
            if (o.Kontekst.Odsustva.Any(x => x.DeSifra == r.Osoba.DeSifra && x.Od.Date <= radiDo.Date && x.Do.Date >= t.Date)) return "odsutan";
            List<Rad> l = RadOsobe(r.Osoba.DeSifra);
            bool pregled = uloga == PonudaOsoblja.UlogaPrijem || uloga == PonudaOsoblja.UlogaPredaja;
            if (l.Any(x => x.Od < radiDo && x.Do > t && !(pregled && x.StanicaOd == st && x.StanicaDo == st && x.Uloga.StartsWith("PREGLEDAC")))) return "zauzet na drugom zadatku";
            Rad pre = l.Where(x => x.Do <= t).OrderByDescending(x => x.Do).FirstOrDefault(), posle = l.Where(x => x.Od >= radiDo).OrderBy(x => x.Od).FirstOrDefault();
            if (pre != null && !Stize(pre.StanicaDo, st, pre.Do, t)) return "ne stiže sa prethodnog zadatka";
            int krajSt = deonice != null && deonice.Count > 0 ? deonice[deonice.Count - 1].DoID : st;
            if (posle != null && !Stize(krajSt, posle.StanicaOd, radiDo, posle.Od)) return "ne stiže na sledeći zadatak";
            // Odmor između dve smene u planu.
            if (l.Any(x => x.R != r && ((x.Do <= t && (t - x.Do).TotalHours < o.OdmorPosleSmeneH) || (x.Od >= radiDo && (x.Od - radiDo).TotalHours < o.OdmorPosleSmeneH)))) return "nema odmor";
            if (!r.Redovni && r.SatiU24h > 0 && !l.Any(x => x.R == r) && PraviloOdmora.Proveri(r.Osoba.DeSifra, o.Prijave.Where(x => x.DeSifra == r.Osoba.DeSifra), t, r.SatiU24h, r.MinOdmorH) != null) return "nema odmor";
            if (uloga == PonudaOsoblja.UlogaMasinovodja && serija != null)
            {
                string n = Nezna(r.Osoba, serija, deonice ?? Prazno, odMesta, t);
                if (n != null) return n.StartsWith("Bez serije") || n.StartsWith("Lokomotiva") ? "ne zna seriju" : "ne zna prugu";
            }
            return null;
        }

        private static readonly List<DeonicaRute> Prazno = new List<DeonicaRute>();

        private bool Stize(int od, int doS, DateTime krece, DateTime rok)
        {
            if (od == doS) return krece <= rok;
            decimal? km = mreza.Km(od, doS);
            return km.HasValue && krece.AddHours((double)(km.Value / p.BrzinaPutaOsoblja)) <= rok;
        }

        // Pretraga po koracima iz tabele u odeljku 6.
        private Clan Nadji(string uloga, SerijaLok serija, List<DeonicaRute> deonice, int odMesta, int st, DateTime t, DateTime treba, HashSet<int> bez, out string razlog)
        {
            decimal[] krugovi = p.Krugovi;
            decimal najdalje = krugovi.Max();
            var svi = o.Radnici.Where(r => ImaUlogu(r.Osoba, uloga) && (bez == null || !bez.Contains(r.Osoba.DeSifra)))
                .Select(r => new { R = r, Km = r.OJ.HasValue ? mreza.Km(r.OJ.Value, st) : null }).Where(x => x.Km.HasValue && x.Km.Value <= najdalje).ToList();
            var redovni = svi.Where(x => x.R.Redovni && x.R.Od <= t && x.R.Do > t).ToList();
            // Najbliža OJ je ona u kojoj u to vreme uopšte ima nekoga (redovnog, dežurnog ili na poziv); redovni iz dalje OJ je korak 3.
            decimal? najbliza = svi.Where(x => x.R.Od <= t && x.R.Do > t).Select(x => x.Km).Min();
            if (redovni.All(x => x.Km != najbliza)) najbliza = null;
            var koraci = new List<Tuple<int, int?, bool, decimal>>();       // korak, krug, redovni, najviše km
            if (najbliza.HasValue) koraci.Add(Tuple.Create(1, (int?)null, true, najbliza.Value));
            foreach (decimal k in krugovi) koraci.Add(Tuple.Create(2, (int?)(int)k, false, k));
            foreach (decimal k in krugovi) koraci.Add(Tuple.Create(3, (int?)(int)k, true, k));
            var odbijeni = new Dictionary<int, string>();
            foreach (var k in koraci)
            {
                var izbor = svi.Where(x => x.R.Redovni == k.Item3 && x.Km.Value <= k.Item4)
                    .Select(x => new { x.R, x.Km, Ne = Odbija(x.R, uloga, serija, deonice, odMesta, st, t, treba), Tu = RadOsobe(x.R.Osoba.DeSifra).Any(q => q.Do <= t && q.StanicaDo == st), Do = KrajSmene(x.R, t) }).ToList();
                foreach (var x in izbor.Where(q => q.Ne != null))
                {
                    string stari;
                    if (!odbijeni.TryGetValue(x.R.Osoba.DeSifra, out stari) || stari == "nema smenu u to vreme") odbijeni[x.R.Osoba.DeSifra] = x.Ne;
                }
                var naj = izbor.Where(x => x.Ne == null).OrderBy(x => x.Do >= treba ? 0 : 1).ThenBy(x => x.Km.Value).ThenBy(x => x.Tu ? 0 : 1).ThenByDescending(x => x.Do).ThenBy(x => x.R.Osoba.DeSifra).FirstOrDefault();
                if (naj == null) continue;
                razlog = null;
                return new Clan { R = naj.R, SmenaOd = naj.R.Redovni ? naj.R.Od : RadOsobe(naj.R.Osoba.DeSifra).Where(x => x.R == naj.R).Select(x => x.Od).Concat(new[] { t }).Min(), SmenaDo = naj.Do, Korak = k.Item1, KrugKm = k.Item2, Km = Math.Round(naj.Km.Value, 1) };
            }
            razlog = odbijeni.Count == 0 ? "nijedan radnik sa tom ulogom i turnusom u krugu od " + najdalje.ToString("0") + " km"
                : odbijeni.Count + " u krugu od " + najdalje.ToString("0") + " km: " + string.Join(", ", odbijeni.Values.GroupBy(x => x).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Count() + " " + Mnozina(g.Key, g.Count())));
            return null;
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
                case "ne stiže sa prethodnog zadatka": return "ne stižu sa prethodnog zadatka";
                case "ne stiže na sledeći zadatak": return "ne stižu na sledeći zadatak";
                default: return razlog;
            }
        }

        // ---- dodela -------------------------------------------------------------------------------------------------------

        internal void Dodeli(PlanTmp zaPlan)
        {
            plan = zaPlan;
            // Ručno izabrana osoba ostaje na svom mestu.
            var rucni = plan.Osoblje.Where(x => x.Izvor == IzvorOsobe.Rucno).ToList();
            foreach (ZadatakPlana z in plan.Zadaci.Where(x => x.RucnoOsoblje != null))
            {
                foreach (MestoOsoblja r in z.RucnoOsoblje.Select(x => x.Kopija())) { r.ZadatakRB = z.RB; rucni.Add(r); }
                z.RucnoOsoblje = null;
            }
            plan.Osoblje.Clear();
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Osoblje);
            rad.Clear();
            posada.Clear();
            poslednji.Clear();
            BezMasinovodje.Clear();
            if (o == null) return;
            foreach (MestoOsoblja r in rucni)
            {
                ZadatakPlana z = plan.Zadaci.FirstOrDefault(x => x.RB == r.ZadatakRB);
                if (z == null) continue;
                r.Od = z.Polazak; r.Do = z.Dolazak; r.StanicaOdID = z.OdID; r.StanicaDoID = z.DoID;
                Upisi(r, null);
            }
            foreach (ZadatakPlana z in plan.Zadaci.Where(x => (x.Voznja || x.Vrsta == VrstaZadatka.Manevra) && x.Vucne.Any()).OrderBy(x => x.Polazak).ThenBy(x => x.Dolazak).ThenBy(x => x.RB))
            {
                foreach (int l in z.Vucne.ToList()) Prati(z, l, PonudaOsoblja.UlogaMasinovodja, rucni);
                if (!z.Vucna.HasValue) continue;
                if (z.Vrsta == VrstaZadatka.Manevra) { Tacka(z, PonudaOsoblja.UlogaManevrista, z.OdID, z.Polazak, z.Dolazak, rucni); continue; }
                if (z.Vrsta != VrstaZadatka.Prevoz) continue;
                string vrsta = VrstaTaska(z);
                LokomotivaPlana lok = plan.Lok(z.Vucna.Value);
                bool prvi = z.Poslovi.Any(j => u.Prevozi.Any(x => x.Kljuc == j.Kljuc && x.OdID == z.OdID));
                foreach (PraviloMesta m in o.Pravila.Pravila.Where(x => x.VrstaTaska == vrsta && x.Uloga != PonudaOsoblja.UlogaMasinovodja).OrderBy(x => x.RB))
                {
                    if (m.Pogon != null && lok != null && lok.Serija != null && m.Pogon != (lok.Serija.Elektro ? "E" : "D")) continue;
                    if (m.Termin == RadnaMestaTaska.PrePolaska) { if (prvi) Tacka(z, m.Uloga, z.OdID, Kasnije(z.Polazak.AddMinutes(-m.TrajanjeMin), plan.Od), z.Polazak, rucni); }
                    else if (m.Termin == RadnaMestaTaska.PosleDolaska) { if (z.Krajnji) Tacka(z, m.Uloga, z.DoID, z.Dolazak, z.Dolazak.AddMinutes(m.TrajanjeMin), rucni); }
                    else Prati(z, z.Vucna.Value, m.Uloga, rucni);
                }
            }
            // Smena dežurnog i radnika na poziv teče od najranijeg zadatka, a on ne mora da bude prvi dodeljen.
            foreach (var g in plan.Osoblje.Where(x => x.DeSifra.HasValue && NaPoziv(x)).GroupBy(x => x.DeSifra.Value))
            {
                DateTime od = g.Min(x => x.Od);
                foreach (MestoOsoblja m in g) { m.SmenaOd = od; m.SmenaDo = od.AddHours(p.MaxRadPozivH); }
            }
            for (int i = 0; i < plan.Osoblje.Count; i++) plan.Osoblje[i].RB = i + 1;
            foreach (KeyValuePair<MestoOsoblja, MestoOsoblja> x in menja) x.Key.MenjaRB = plan.Osoblje.Contains(x.Value) ? x.Value.RB : (int?)null;
            menja.Clear();
            plan.Mere.Nepopunjeno = plan.Osoblje.Count(x => x.Nedostaje);
            plan.Mere.BezMasinovodje = plan.Osoblje.Count(x => x.Nedostaje && x.Uloga == PonudaOsoblja.UlogaMasinovodja);
        }

        private readonly Dictionary<MestoOsoblja, MestoOsoblja> menja = new Dictionary<MestoOsoblja, MestoOsoblja>();

        private static bool NaPoziv(MestoOsoblja m) { return m.Izvor == IzvorOsobe.Dezurstvo || m.Izvor == IzvorOsobe.NaPoziv; }

        private static DateTime Kasnije(DateTime a, DateTime b) { return a > b ? a : b; }

        private string VrstaTaska(ZadatakPlana z)
        {
            PrevozPosla x = u.Prevozi.FirstOrDefault(q => z.Poslovi.Any(j => j.Kljuc == q.Kljuc));
            int od = x != null && x.OdID.HasValue ? x.OdID.Value : z.OdID, doS = x != null && x.DoID.HasValue ? x.DoID.Value : z.DoID;
            bool a = o.Pravila.Granicne.Contains(od), b = o.Pravila.Granicne.Contains(doS);
            return a && b ? RadnaMestaTaska.Tranzit : a ? RadnaMestaTaska.PrijemGr : b ? RadnaMestaTaska.PredajaGr : RadnaMestaTaska.PrijemUn;
        }

        private void Upisi(MestoOsoblja r, RadnikTmp kod)
        {
            plan.Osoblje.Add(r);
            if (r.DeSifra.HasValue) RadOsobe(r.DeSifra.Value).Add(new Rad { Od = r.Od, Do = r.Do, StanicaOd = r.StanicaOdID, StanicaDo = r.StanicaDoID, Uloga = r.Uloga, R = kod });
        }

        private static MestoOsoblja Red(ZadatakPlana z, int? lok, string uloga, Clan c, DateTime od, DateTime doV, int stOd, int stDo)
        {
            return new MestoOsoblja
            {
                ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, DeSifra = c.R.Osoba.DeSifra, Osoba = c.R.Osoba.Naziv, OJStanicaID = c.R.OJ, UdaljenostKm = c.Km, Korak = c.Korak, KrugKm = c.KrugKm,
                Od = od, Do = doV, SmenaOd = c.SmenaOd, SmenaDo = c.SmenaDo, StanicaOdID = stOd, StanicaDoID = stDo, Izvor = c.R.Izvor
            };
        }

        private void Fali(ZadatakPlana z, int? lok, string uloga, DateTime od, DateTime doV, int stOd, int stDo, string razlog, MestoOsoblja koga)
        {
            var r = new MestoOsoblja { ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, Od = od, Do = doV, StanicaOdID = stOd, StanicaDoID = stDo, Izvor = IzvorOsobe.Nedostaje, Razlog = razlog };
            plan.Osoblje.Add(r);
            if (koga != null) menja[r] = koga;
            plan.Problemi.Add(new ProblemPlana
            {
                Vrsta = VrstaProblema.Osoblje, Razlog = "NEDOSTAJE " + MestoOsoblja.NazivUloge(uloga), ZadatakRB = z.RB, LokomotivaID = lok ?? z.Vucna, JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(),
                Grupa = z.Poslovi.Select(j => (int?)j.Grupa).FirstOrDefault(), Opis = "St. " + mreza.Naziv(stOd) + " u " + od.ToString("dd.MM. HH:mm") + ": " + razlog + "."
            });
        }

        // Mesto vezano za stanicu (pregledač, manevrista).
        private void Tacka(ZadatakPlana z, string uloga, int st, DateTime od, DateTime doV, List<MestoOsoblja> rucni)
        {
            if (rucni.Any(x => x.ZadatakRB == z.RB && x.Uloga == uloga)) return;
            string razlog;
            Clan c = Nadji(uloga, null, null, 0, st, od, doV, null, out razlog);
            if (c == null) { Fali(z, null, uloga, od, doV, st, st, razlog, null); return; }
            Upisi(Red(z, null, uloga, c, od, doV, st, st), c.R);
        }

        // Posada koja ide sa lokomotivom (mašinovođa, vozovođa, pomoćnik): ostaje dok joj traje smena, a smena posade se planira kad istekne.
        private void Prati(ZadatakPlana z, int lok, string uloga, List<MestoOsoblja> rucni)
        {
            string kljuc = lok + "|" + uloga;
            MestoOsoblja rucno = rucni.FirstOrDefault(x => x.ZadatakRB == z.RB && x.Uloga == uloga && (x.LokomotivaID ?? lok) == lok);
            if (rucno != null) { posada.Remove(kljuc); poslednji[kljuc] = rucno; return; }
            bool masinovodja = uloga == PonudaOsoblja.UlogaMasinovodja;
            LokomotivaPlana l = plan.Lok(lok);
            SerijaLok s = masinovodja && l != null ? l.Serija : null;
            List<KeyValuePair<int, DateTime>> pr = z.Prolasci();
            int mesto = 0;
            for (int korak = 0; korak < 12; korak++)
            {
                DateTime t = korak == 0 ? z.Polazak : pr[mesto].Value;
                int st = korak == 0 ? z.OdID : pr[mesto].Key;
                Clan c;
                posada.TryGetValue(kljuc, out c);
                MestoOsoblja prethodni;
                poslednji.TryGetValue(kljuc, out prethodni);
                string razlog = null;
                if (c != null && !c.R.Redovni) c.SmenaDo = KrajSmene(c.R, t);
                if (c != null && !MozeDalje(c, s, z, mesto, t)) c = null;
                if (c != null && c.SmenaDo < z.Dolazak && mesto == 0)
                {
                    // Smena bi istekla usred puta: ako zamena može da preuzme na početku i odradi ceo put, menja se u stanici (u pauzi).
                    Clan n = Nadji(uloga, s, z.Deonice, 0, st, t, z.Dolazak, new HashSet<int> { c.R.Osoba.DeSifra }, out razlog);
                    if (n != null && n.SmenaDo >= z.Dolazak && !(prethodni == null || prethodni.ZadatakRB == z.RB)) c = null;
                    if (c == null) { posada[kljuc] = c = n; }
                }
                if (c == null)
                {
                    c = Nadji(uloga, s, z.Deonice, mesto, st, t, z.Dolazak, null, out razlog);
                    if (c == null)
                    {
                        Fali(z, lok, uloga, t, z.Dolazak, st, z.DoID, razlog, prethodni);
                        posada.Remove(kljuc);
                        poslednji[kljuc] = plan.Osoblje[plan.Osoblje.Count - 1];
                        if (masinovodja && mesto == 0) foreach (JobNaZadatku j in z.Poslovi) BezMasinovodje.Add(lok + "|" + j.Kljuc);
                        return;
                    }
                    posada[kljuc] = c;
                }
                bool nov = prethodni == null || prethodni.DeSifra != c.R.Osoba.DeSifra;
                if (c.SmenaDo >= z.Dolazak)
                {
                    MestoOsoblja r = Red(z, lok, uloga, c, t, z.Kraj < c.SmenaDo ? z.Kraj : c.SmenaDo, st, z.DoID);
                    // Pauza ne prelazi u posao koji je osobi već dodeljen (pregled posle voza koji je krenuo ranije); u drugoj stanici rad se završava dolaskom.
                    Rad sledeci = Sledeci(c.R.Osoba.DeSifra, z.Dolazak);
                    if (sledeci != null && sledeci.Od < r.Do) r.Do = sledeci.Od;
                    if (r.Do < z.Dolazak || (sledeci != null && sledeci.StanicaOd != z.DoID)) r.Do = z.Dolazak;
                    Upisi(r, c.R);
                    if (nov && prethodni != null) menja[r] = prethodni;
                    poslednji[kljuc] = r;
                    return;
                }
                // Smena ističe usred puta: poslednja stanica do koje posada stiže, a među poslednjima ona sa najbližom zamenom.
                int izabrano = -1;
                Clan zamena = null;
                for (int i = pr.Count - 2; i > mesto; i--)
                {
                    if (pr[i].Value > c.SmenaDo || !mreza.MozeDaStane(pr[i].Key)) continue;
                    if (izabrano < 0) izabrano = i;
                    if ((c.SmenaDo - pr[i].Value).TotalHours > ProzorSmeneH) break;
                    string x;
                    Clan n = Nadji(uloga, s, z.Deonice, i, pr[i].Key, pr[i].Value, z.Dolazak, new HashSet<int> { c.R.Osoba.DeSifra }, out x);
                    if (n != null && (zamena == null || n.Km < zamena.Km)) { zamena = n; izabrano = i; }
                }
                if (izabrano < 0)
                {
                    // Nema stanice pre isteka smene: posada ne može ni da krene, traži se druga od početka.
                    posada.Remove(kljuc);
                    Clan n = Nadji(uloga, s, z.Deonice, mesto, st, t, z.Dolazak, new HashSet<int> { c.R.Osoba.DeSifra }, out razlog);
                    if (n != null) { posada[kljuc] = n; if (n.SmenaDo >= z.Dolazak) { mesto = Math.Max(mesto, 0); continue; } }
                    Fali(z, lok, uloga, t, z.Dolazak, st, z.DoID, razlog ?? "smena ističe pre prve stanice na kojoj voz može da stane", prethodni);
                    poslednji[kljuc] = plan.Osoblje[plan.Osoblje.Count - 1];
                    posada.Remove(kljuc);
                    if (masinovodja && mesto == 0) foreach (JobNaZadatku j in z.Poslovi) BezMasinovodje.Add(lok + "|" + j.Kljuc);
                    return;
                }
                MestoOsoblja deo = Red(z, lok, uloga, c, t, pr[izabrano].Value, st, pr[izabrano].Key);
                Upisi(deo, c.R);
                if (nov && prethodni != null) menja[deo] = prethodni;
                poslednji[kljuc] = deo;
                mesto = izabrano;
                if (zamena != null) posada[kljuc] = zamena; else posada.Remove(kljuc);
            }
        }

        // Radnik koji je već na lokomotivi nastavlja ako mu traje smena, nije odsutan, nije uzet drugde i zna seriju i put do svog kraja.
        private bool MozeDalje(Clan c, SerijaLok s, ZadatakPlana z, int mesto, DateTime t)
        {
            if (c.SmenaDo <= t) return false;
            DateTime doV = c.SmenaDo < z.Dolazak ? c.SmenaDo : z.Dolazak;
            int sifra = c.R.Osoba.DeSifra;
            if (o.Kontekst.Odsustva.Any(x => x.DeSifra == sifra && x.Od.Date <= doV.Date && x.Do.Date >= t.Date)) return false;
            if (RadOsobe(sifra).Any(x => x.Od < doV && x.Do > t && x.Od >= t)) return false;
            Rad pre = RadOsobe(sifra).Where(x => x.Od <= t).OrderByDescending(x => x.Od).FirstOrDefault();
            int st = mesto == 0 ? z.OdID : z.Prolasci()[mesto].Key;
            if (pre != null && (pre.Do > t || !Stize(pre.StanicaDo, st, pre.Do, t))) return false;
            Rad posle = Sledeci(sifra, doV);
            if (posle != null && doV == z.Dolazak && !Stize(z.DoID, posle.StanicaOd, doV, posle.Od)) return false;
            return s == null || Nezna(c.R.Osoba, s, z.Deonice, mesto, t) == null;
        }

        // Da li se osoba sme ručno staviti na zadatak: jedina zabrana je da bude na dva mesta; ostalo se samo prijavljuje.
        internal static string NaDvaMesta(PlanTmp plan, ZadatakPlana z, int deSifra, MestoOsoblja osim)
        {
            MestoOsoblja d = plan.Osoblje.FirstOrDefault(x => x != osim && x.DeSifra == deSifra && x.Od < z.Dolazak && x.Do > z.Polazak && x.ZadatakRB != z.RB);
            return d == null ? null : d.Osoba + " je u to vreme na drugom zadatku (" + d.Od.ToString("dd.MM. HH:mm") + "–" + d.Do.ToString("HH:mm") + ").";
        }
    }
}
