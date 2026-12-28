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

    // Osoblje na zadacima. Mašinovođe su već izabrane uz raspored lokomotiva (TmpPosada, TmpSmene), pa se ovde samo upisuju redovi. Zatim se po
    // pravilima dorade v2 biraju pomoćnik i vozovođa za niz uzastopnih zadataka lokomotive, pa stanično osoblje (pregledač, manevrista).
    // Oni ne utiču na raspored: kad ih nema, mesto ostaje prazno (NEDOSTAJE).
    internal sealed class TmpOsoblje
    {
        private const int NajvisePokusaja = 40, NajvisePraznina = 10, Uporedo = 6;

        private sealed class Rad
        {
            internal MestoOsoblja M;
            internal RadnikTmp R;
        }

        private sealed class Kandidat
        {
            internal RadnikTmp R;
            internal double Sati;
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
            internal double BezH, Trosak;

            internal Pokusaj Kopija()
            {
                var x = new Pokusaj { Plan = Plan.Kopija() };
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
        private readonly TmpLjudi ljudi;
        private TmpPosada posada;
        internal HashSet<int> VozeKolege = new HashSet<int>();      // jedini mogu da odvezu mašinovođu, pa ne dobijaju drugi posao

        internal readonly HashSet<int> PauzaJeSmena = new HashSet<int>();      // kome je duga pauza u istom dežurstvu nova smena (TmpPlaner.Osoblje)

        // Ko posle smene nema povratak u OJ ostaje tamo, pa od tada ne dobija nov posao (TmpPlaner.Osoblje, dorada v6).
        internal readonly Dictionary<int, DateTime> Ostao = new Dictionary<int, DateTime>();
        private bool OstaoBezPovratka(int sifra, DateTime t) { DateTime od; return Ostao.TryGetValue(sifra, out od) && t >= od; }

        internal TmpOsoblje(UlazPlana ulaz, TmpMreza m, TmpLjudi osobe)
        {
            u = ulaz;
            o = ulaz.Osoblje;
            p = ulaz.Parametri;
            mreza = m;
            ljudi = osobe;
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
            DateTime t = mreza.StizeOsoblje(od, doS, krece, true);
            return t == DateTime.MaxValue ? (DateTime?)null : t;
        }

        // Sa jedne lokomotive na drugu: u istoj stanici ide samo primopredaja (dorada v4). Posle posla u stanici odmah ulazi na voz.
        private DateTime? Predje(int od, int? sa, int doS, IEnumerable<int> na, DateTime krece)
        {
            return od == doS && mreza.Putevi != null && sa.HasValue && na.Any() && !na.Contains(sa.Value) ? krece.AddMinutes(p.PrimopredajaMin) : Stize(od, doS, krece);
        }

        // Najraniji dolazak iz OJ na prvi zadatak: kasnije od početka smene i početka plana, pa put.
        private DateTime? IzOJ(RadnikTmp r, int st, bool ranije = false) { return r.OJ.HasValue ? Stize(r.OJ.Value, st, u.KreceIzOJ(r, ranije)) : null; }

        // Redovni sme da preuzme pre početka svoje smene samo od prethodne smene na toj lokomotivi, najviše SMENA_NAJRANIJE_MIN ranije (dorada v4).
        private bool Ranije(RadnikTmp r, MestoOsoblja pre, DateTime t)
        {
            return r.Od > t && r.Od.AddMinutes(-p.SmenaNajranijeMin) <= t && Prava(pre) && pre.DeSifra != r.Osoba.DeSifra && pre.Izvor == IzvorOsobe.Turnus && UlazPlana.NarednaSmena(r, pre.SmenaDo);
        }

        private static DateTime Kasnije(DateTime a, DateTime b) { return a > b ? a : b; }

        private bool Odsutan(int deSifra, DateTime od, DateTime doV) { return o.Kontekst.Odsustva.Any(x => x.DeSifra == deSifra && x.Od.Date <= doV.Date && x.Do.Date >= od.Date); }

        // Kraj rada kad radnik počne u trenutku t: redovnom iz turnusa, a dežurnom i na poziv najduže MAX_RAD_POZIV_H od prvog zadatka.
        private DateTime KrajRada(Pokusaj x, RadnikTmp r, DateTime t)
        {
            if (r.Redovni) return r.Do;
            foreach (Rad q in x.RadOsobe(r.Osoba.DeSifra)) if (q.R == r && q.M.Od < t) t = q.M.Od;
            // Vreme teče od dolaska u stanicu, a to je bar primopredaju pre preuzimanja (dorada v6).
            return t.AddMinutes(mreza.Putevi == null ? 0 : -p.PrimopredajaMin).AddHours(p.MaxRadPozivH);
        }

        // Odmor između dve smene i pravilo odmora dežurstva; računa se od stvarnog kraja rada (i posle produžene smene).
        private bool Odmoran(Pokusaj x, RadnikTmp r, DateTime od, DateTime doV, int st, int stKraj)
        {
            List<Rad> l = x.RadOsobe(r.Osoba.DeSifra);
            // Dežurstvo može da traje i kad je naredno već počelo: odmor se računa od kraja vožnje, a ne od reda koji se završio.
            // Ko u dugoj pauzi istog dežurstva ide kući, za prevoz i proveru počinje novu smenu: i pre nje treba odmor.
            bool nova = PauzaJeSmena.Contains(r.Osoba.DeSifra);
            Rad pre = !nova ? null : l.Where(q => q.R == r && q.M.Od <= od).OrderByDescending(q => RadiDo(x, q)).FirstOrDefault(), posle = !nova ? null : l.Where(q => q.R == r && q.M.Od >= doV).OrderBy(q => q.M.Od).FirstOrDefault();
            if (pre != null && (od - RadiDo(x, pre)).TotalHours < TmpPrevozPlana.NovaSmenaH) pre = null;
            if (posle != null && (posle.M.Od - doV).TotalHours < TmpPrevozPlana.NovaSmenaH) posle = null;
            if (l.Any(q => (q.R != r || q == pre || q == posle) && ((q.M.Od <= od && mreza.PosleOdmora(RadiDo(x, q), q.M.StanicaDoID, r.OJ ?? q.M.StanicaDoID, st, o.OdmorPosleSmeneH) > od) || (q.M.Od >= doV && mreza.PosleOdmora(doV, stKraj, r.OJ ?? stKraj, q.M.StanicaOdID, o.OdmorPosleSmeneH) > q.M.Od)))) return false;
            return r.Redovni || r.SatiU24h <= 0 || l.Any(q => q.R == r) || PraviloOdmora.Proveri(r.Osoba.DeSifra, o.Prijave.Where(q => q.DeSifra == r.Osoba.DeSifra), od, r.SatiU24h, r.MinOdmorH) == null;
        }

        // ---- posada na vozu -----------------------------------------------------------------------------------------------

        // Koliko sati niza zadataka radnik može redom; false = ne može ni prvi, sa razlogom. Voz se zbog njega ne deli i ne čeka.
        private bool Dokle(Pokusaj x, RadnikTmp r, List<ZadatakPlana> niz, bool drzi, out double sati, out string razlog, bool ranije = false)
        {
            ZadatakPlana z = niz[0];
            DateTime t = z.Polazak;
            int sifra = r.Osoba.DeSifra;
            sati = 0;
            if ((razlog = TmpLjudi.Sposoban(r.Osoba, t)) != null) return false;
            if (OstaoBezPovratka(sifra, t)) { razlog = "nema povratka u OJ"; return false; }
            List<Rad> rad = x.RadOsobe(sifra);
            if (!drzi)
            {
                if ((r.Od > t && !ranije) || r.Do <= t) { razlog = "nema smenu u to vreme"; return false; }
                Rad pre = rad.Where(q => q.M.Od <= t).OrderByDescending(q => q.M.Do).FirstOrDefault();
                bool ista = pre != null && pre.R == r;
                DateTime? stize = ista ? Predje(pre.M.StanicaDoID, pre.M.LokomotivaID, z.OdID, z.Vucne, pre.M.Do) : IzOJ(r, z.OdID, ranije);
                if (!stize.HasValue || stize.Value > t) { razlog = !ista ? "ne stiže iz OJ" : pre.M.Do > t ? "zauzet na drugom zadatku" : "ne stiže sa prethodnog zadatka"; return false; }
            }
            else
            {
                // Posada koja drži lokomotivu mogla je u međuvremenu da dobije drugu ulogu, na istom ili na drugom vozu.
                if (rad.Any(q => q.M.ZadatakRB == z.RB || (q.M.Od <= t && RadiDo(x, q) > t))) { razlog = "zauzet na drugom zadatku"; return false; }
                Rad pre = rad.Where(q => q.M.Od <= t).OrderByDescending(q => RadiDo(x, q)).FirstOrDefault();
                if (pre != null && !z.Vucne.Contains(pre.M.LokomotivaID ?? 0) && !(Predje(pre.M.StanicaDoID, pre.M.LokomotivaID, z.OdID, z.Vucne, RadiDo(x, pre)) <= t)) { razlog = "ne stiže sa prethodnog zadatka"; return false; }
            }
            DateTime kraj = KrajRada(x, r, t), produzeno = kraj.AddMinutes(p.ProduzenjeSmeneMin), slobodna = t;
            int kraj1 = z.DoID;
            // Raniji zadatak pomera početak smene dežurnog, pa i ono što je već dobio mora da stane u nju.
            if (!r.Redovni && rad.Any(q => q.R == r && q.M.Do > kraj)) { razlog = "smena mu ističe"; return false; }
            Rad posle = rad.Where(q => q.M.Od > t).OrderBy(q => q.M.Od).FirstOrDefault();
            for (int k = 0; k < niz.Count; k++)
            {
                ZadatakPlana q = niz[k];
                DateTime pocetak = Kasnije(q.Polazak, slobodna), dolazak = q.Dolazak + (pocetak - q.Polazak);
                string ne = pocetak >= kraj || !(dolazak <= kraj || (q.Voznja && dolazak < produzeno)) ? "smena mu ističe" : Odsutan(sifra, pocetak, dolazak) ? "odsutan" : null;
                if (ne == null && posle != null && !(Predje(q.DoID, posle.M.LokomotivaID, posle.M.StanicaOdID, posle.M.LokomotivaID.HasValue ? q.Vucne : new List<int>(), dolazak) <= posle.M.Od)) ne = posle.M.Od < dolazak ? "zauzet na drugom zadatku" : "ne stiže na sledeći zadatak";
                if (ne != null)
                {
                    if (k == 0) { razlog = ne; return false; }
                    break;
                }
                sati += (dolazak - pocetak).TotalHours;
                kraj1 = q.DoID;
                slobodna = dolazak.AddMinutes(q.PauzaMin);
                if (dolazak > kraj) break;
            }
            if ((!drzi || PauzaJeSmena.Contains(sifra)) && !Odmoran(x, r, t, t.AddHours(sati), z.OdID, kraj1)) { razlog = "nema odmor"; return false; }
            return true;
        }

        private bool MestoSmene(int stanica) { return u.MestaSmene.Count == 0 || u.MestaSmene.Contains(stanica); }

        private static bool Prava(MestoOsoblja m) { return m != null && m.DeSifra.HasValue; }

        // Kandidati za niz zadataka lokomotive, od najboljeg: redovni iz najbliže OJ, redovni po krugovima, dežurni i na poziv po krugovima;
        // u istom rangu prednost ima ko pokriva duži deo niza, pa bliži.
        private List<Kandidat> Nadji(Pokusaj x, string uloga, int lok, List<ZadatakPlana> niz, MestoOsoblja pre, DateTime? krajPre, HashSet<string> zabrane, out Dictionary<int, string> odbijeni)
        {
            ZadatakPlana z = niz[0];
            DateTime t = z.Polazak;
            string potreba = Potrebno(lok, uloga, z);
            var svi = new List<Kandidat>();
            odbijeni = new Dictionary<int, string>();
            decimal? najbliza = null;
            foreach (RadnikTmp r in SaUlogom(uloga))
            {
                decimal? km = r.OJ.HasValue ? mreza.KmOsoblja(r.OJ.Value, z.OdID) : null;
                if (!km.HasValue || km.Value > p.Krugovi.Max()) continue;
                bool uSmeni = r.Do > t && (r.Od <= t || Ranije(r, pre, t));
                if (uSmeni && (!najbliza.HasValue || km.Value < najbliza.Value)) najbliza = km;
                string ne = "nema smenu u to vreme";
                double sati = 0;
                bool moze = uSmeni && ZaKandidata(x, r, uloga, lok, niz, pre, krajPre, out sati, out ne);
                if (moze && zabrane != null && zabrane.Contains(potreba + "|" + r.Osoba.DeSifra)) { moze = false; ne = "zauzet na drugom zadatku"; }
                if (!moze)
                {
                    string stari;
                    if (!odbijeni.TryGetValue(r.Osoba.DeSifra, out stari) || stari == "nema smenu u to vreme") odbijeni[r.Osoba.DeSifra] = ne;
                    continue;
                }
                svi.Add(new Kandidat { R = r, Sati = sati, Km = Math.Round(km.Value, 1), Tu = x.RadOsobe(r.Osoba.DeSifra).Any(q => q.M.Do <= t && q.M.StanicaDoID == z.OdID) });
            }
            foreach (Kandidat c in svi) c.Rang = ljudi.Rang(c.R, c.Km, najbliza.HasValue ? Math.Round(najbliza.Value, 1) : (decimal?)null, out c.Korak, out c.KrugKm);
            return svi.OrderBy(c => c.Rang).ThenByDescending(c => Math.Round(c.Sati, 1)).ThenBy(c => c.Km).ThenBy(c => c.Tu ? 0 : 1).ThenByDescending(c => c.R.Do).ThenBy(c => c.R.Osoba.DeSifra).ToList();
        }

        private string Razlog(Dictionary<int, string> odbijeni)
        {
            string krug = p.Krugovi.Max().ToString("0") + " km";
            return odbijeni.Count == 0 ? "nijedan radnik sa tom ulogom i turnusom u krugu od " + krug
                : odbijeni.Count + " u krugu od " + krug + ": " + string.Join(", ", odbijeni.Values.GroupBy(q => q).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Count() + " " + Mnozina(g.Key, g.Count())));
        }

        private readonly ConcurrentDictionary<string, List<RadnikTmp>> saUlogom = new ConcurrentDictionary<string, List<RadnikTmp>>();
        private List<RadnikTmp> SaUlogom(string uloga) { return saUlogom.GetOrAdd(uloga, k => ljudi.Radnici.Where(q => ImaUlogu(q.Osoba, k)).ToList()); }


        private static string Potrebno(int lok, string uloga, ZadatakPlana z) { return lok + "|" + uloga + "|" + z.OdID + "|" + string.Join(",", z.Poslovi.Select(j => j.Kljuc + "/" + j.Deo)); }

        // Pravila smene (1.1) za jednog kandidata, pa njegov domet.
        private bool ZaKandidata(Pokusaj x, RadnikTmp r, string uloga, int lok, List<ZadatakPlana> niz, MestoOsoblja pre, DateTime? krajPre, out double sati, out string razlog)
        {
            int sifra = r.Osoba.DeSifra;
            DateTime t = niz[0].Polazak;
            sati = 0;
            bool ranije = Ranije(r, pre, t);
            if (VozeKolege.Contains(sifra)) { razlog = "vozi kolege"; return false; }
            if (x.RadOsobe(sifra).Any(m => m.M.ZadatakRB == niz[0].RB)) { razlog = "zauzet na drugom zadatku"; return false; }
            // Radnik koji drži drugu lokomotivu ostaje na njoj dok ona do kraja njegove smene ima posla.
            foreach (Potreba q in x.Red)
            {
                if (q.Lok == lok) continue;
                Kandidat c;
                bool drzi = x.Drzi.TryGetValue(q.Lok, out c) && c.R.Osoba.DeSifra == sifra;
                if ((drzi && q.Z.Polazak < KrajRada(x, c.R, t)) || (r.Redovni && q.Z.Polazak < r.Do && x.RadOsobe(sifra).Any(m => m.R == r && m.M.LokomotivaID == q.Lok && m.M.Uloga == uloga))) { razlog = "vezan za svoju lokomotivu"; return false; }
            }
            if (r.Redovni && x.Plan.Osoblje.Any(m => m.LokomotivaID == lok && m.Uloga == uloga && m.Izvor == IzvorOsobe.Turnus && m.DeSifra != sifra && m.SmenaOd < r.Do && m.SmenaDo > r.Od)) { razlog = "lokomotiva već ima redovnog u toj smeni"; return false; }
            if (Prava(pre) && pre.DeSifra != sifra && krajPre.HasValue && (t - krajPre.Value).TotalHours < p.RaspremaOdH)
            {
                // Van stanice nema primopredaje: nova posada preuzima tek lokomotivu koja je raspremljena.
                if (!MestoSmene(niz[0].OdID)) { razlog = "smena nije moguća van stanice"; return false; }
                if (krajPre.Value.AddMinutes(p.PrimopredajaMin) > t || (r.Redovni && pre.Izvor == IzvorOsobe.Turnus && pre.SmenaDo > t && !(UlazPlana.NarednaSmena(r, pre.SmenaDo) && r.Do > pre.SmenaDo && pre.SmenaDo.Value.AddMinutes(-p.SmenaNajranijeMin) <= t))) { razlog = "lokomotiva već ima redovnog u toj smeni"; return false; }
            }
            return Dokle(x, r, niz, false, out sati, out razlog, ranije);
        }

        private bool Trazi(string uloga, ZadatakPlana z, int lok)
        {
            if (z.Stajanje || !z.Vucne.Contains(lok)) return false;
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
            x.Trosak += Math.Round(x.BezH, 2) * 100;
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
            List<ZadatakPlana> niz = x.Red.Where(w => w.Lok == lok && (w == q || Pre(q, w))).Select(w => w.Z).OrderBy(w => w == z ? 0 : 1).ThenBy(w => w.Polazak).ThenBy(w => w.Dolazak).ToList();
            ZadatakPlana prethodni = pre == null ? null : x.Plan.Zadatak(pre.ZadatakRB);
            string razlog;
            double sati;
            Kandidat c;
            if (x.Drzi.TryGetValue(lok, out c) && !Dokle(x, c.R, niz, true, out sati, out razlog)) { x.Drzi.Remove(lok); c = null; }
            if (c == null)
            {
                Dictionary<int, string> odbijeni;
                c = Nadji(x, uloga, lok, niz, pre, prethodni == null ? (DateTime?)null : prethodni.Dolazak, zabrane, out odbijeni).FirstOrDefault();
                if (c == null)
                {
                    Fali(x, z, lok, uloga, Razlog(odbijeni), pre);
                    x.Drzi.Remove(lok);
                    return;
                }
                x.Izbor.Add(new KeyValuePair<string, int>(Potrebno(lok, uloga, z), c.R.Osoba.DeSifra));
                // Ko preuzme drugu lokomotivu više ne drži prethodnu.
                foreach (int l0 in x.Drzi.Where(d => d.Value.R.Osoba.DeSifra == c.R.Osoba.DeSifra).Select(d => d.Key).ToList()) x.Drzi.Remove(l0);
                x.Drzi[lok] = c;
            }
            MestoOsoblja r = Red(x, z, lok, uloga, c);
            r.MenjaRB = pre != null && pre.DeSifra != r.DeSifra ? pre.RB : (int?)null;
            x.Upisi(r, c.R);
            x.Poslednji[lok] = r;
        }

        private void Smena(Pokusaj x, RadnikTmp r, DateTime t, out DateTime od, out DateTime doV)
        {
            od = r.Od;
            doV = r.Do;
            if (r.Redovni) return;
            doV = KrajRada(x, r, t);
            od = doV.AddHours(-p.MaxRadPozivH);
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
            if (r.Do > z.Dolazak && Odsutan(c.R.Osoba.DeSifra, z.Dolazak, r.Do)) r.Do = z.Dolazak;
            return r;
        }

        private void Fali(Pokusaj x, ZadatakPlana z, int? lok, string uloga, string razlog, MestoOsoblja pre)
        {
            var r = new MestoOsoblja { ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, Izvor = IzvorOsobe.Nedostaje, Razlog = razlog, MenjaRB = pre == null ? (int?)null : pre.RB };
            x.Upisi(r, null);
            if (lok.HasValue) x.Poslednji[lok.Value] = r;
        }

        // Lokalna zamena: čovek koji bi mogao da vozi prazno mesto uskraćuje se na mestu gde je sada, pa se ceo raspored pravi ponovo.
        private Pokusaj Najbolji(Pokusaj osnova, string uloga)
        {
            Pokusaj naj = Rasporedi(osnova, uloga, null);
            var zabrane = new HashSet<string>();
            var probano = new HashSet<string>();
            int pokusaja = 0;
            for (bool promena = true; promena && naj.BezH > 0.01 && pokusaja < NajvisePokusaja;)
            {
                promena = false;
                foreach (MestoOsoblja f in naj.Plan.Osoblje.Where(m => m.Uloga == uloga && m.Nedostaje).OrderByDescending(m => m.Do - m.Od).ThenBy(m => m.RB).Take(NajvisePraznina).ToList())
                {
                    var mogu = new HashSet<int>(SaUlogom(uloga).Where(r => r.Do > f.Od && r.Od < f.Do && r.OJ.HasValue && mreza.KmOsoblja(r.OJ.Value, f.StanicaOdID) <= p.Krugovi.Max()).Select(r => r.Osoba.DeSifra));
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
            decimal najdalje = p.Krugovi.Max();
            decimal? najbliza = null;
            var odbijeni = new Dictionary<int, string>();
            var svi = new List<Kandidat>();
            foreach (RadnikTmp r in SaUlogom(uloga))
            {
                decimal? km = r.OJ.HasValue ? mreza.KmOsoblja(r.OJ.Value, st) : null;
                if (!km.HasValue || km.Value > najdalje) continue;
                if (r.Od <= od && r.Do > od && (!najbliza.HasValue || km.Value < najbliza.Value)) najbliza = km;
                string ne = OdbijaStanicnog(x, r, st, od, doV);
                if (ne == null) { svi.Add(new Kandidat { R = r, Km = Math.Round(km.Value, 1), Tu = x.RadOsobe(r.Osoba.DeSifra).Any(q => q.M.StanicaDoID == st) }); continue; }
                string stari;
                if (!odbijeni.TryGetValue(r.Osoba.DeSifra, out stari) || stari == "nema smenu u to vreme") odbijeni[r.Osoba.DeSifra] = ne;
            }
            foreach (Kandidat c in svi) c.Rang = ljudi.Rang(c.R, c.Km, najbliza.HasValue ? Math.Round(najbliza.Value, 1) : (decimal?)null, out c.Korak, out c.KrugKm);
            razlog = Razlog(odbijeni);
            return svi.OrderBy(c => c.Rang).ThenBy(c => c.Km).ThenBy(c => c.Tu ? 0 : 1).ThenByDescending(c => c.R.Do).ThenBy(c => c.R.Osoba.DeSifra).FirstOrDefault();
        }

        private string OdbijaStanicnog(Pokusaj x, RadnikTmp r, int st, DateTime od, DateTime doV)
        {
            string s = TmpLjudi.Sposoban(r.Osoba, od);
            if (s != null) return s;
            if (OstaoBezPovratka(r.Osoba.DeSifra, od)) return "nema povratka u OJ";
            if (r.Od > od || r.Do <= od) return "nema smenu u to vreme";
            if (VozeKolege.Contains(r.Osoba.DeSifra)) return "vozi kolege";
            List<Rad> l = x.RadOsobe(r.Osoba.DeSifra);
            DateTime kraj = KrajRada(x, r, od);
            if (doV > kraj || (!r.Redovni && l.Any(q => q.R == r && q.M.Do > kraj))) return "smena mu ističe";
            if (Odsutan(r.Osoba.DeSifra, od, doV)) return "odsutan";
            if (l.Any(q => q.M.Od < doV && RadiDo(x, q) > od)) return "zauzet na drugom zadatku";
            Rad pre = l.Where(q => RadiDo(x, q) <= od).OrderByDescending(q => RadiDo(x, q)).FirstOrDefault(), posle = l.Where(q => q.M.Od >= doV).OrderBy(q => q.M.Od).FirstOrDefault();
            DateTime? stize = pre != null && pre.R == r ? Stize(pre.M.StanicaDoID, st, RadiDo(x, pre)) : IzOJ(r, st);
            if (!stize.HasValue || stize.Value > od) return pre != null && pre.R == r ? "ne stiže sa prethodnog zadatka" : "ne stiže iz OJ";
            if (posle != null) { stize = Stize(st, posle.M.StanicaOdID, doV); if (!stize.HasValue || stize.Value > posle.M.Od) return "ne stiže na sledeći zadatak"; }
            return Odmoran(x, r, od, doV, st, st) ? null : "nema odmor";
        }

        // Pauza posade posle dolaska nije rad: u njoj sme da pregleda voz ili da pođe na drugi zadatak.
        private static DateTime RadiDo(Pokusaj x, Rad q)
        {
            ZadatakPlana z = q.M.LokomotivaID.HasValue ? x.Plan.Zadatak(q.M.ZadatakRB) : null;
            return z != null && z.Dolazak < q.M.Do ? z.Dolazak : q.M.Do;
        }

        internal static string Mnozina(string razlog, int n)
        {
            if (n == 1) return razlog;
            switch (razlog)
            {
                case "ne zna prugu": return "ne znaju prugu";
                case "ne zna seriju": return "ne znaju seriju";
                case "odsutan": return "odsutna";
                case "nije aktivan": return "nisu aktivni";
                case "već je sišao sa te lokomotive": return "već su sišli sa te lokomotive";
                case "vozi kolege": return "voze kolege";
                case "nema odmor": return "nemaju odmor";
                case "nema povratka u OJ": return "nemaju povratak u OJ";
                case "nema smenu u to vreme": return "nemaju smenu u to vreme";
                case "smena mu ističe": return "smena ističe";
                case "zauzet na drugom zadatku": return "zauzeta na drugom zadatku";
                case "vezan za svoju lokomotivu": return "vezana za svoju lokomotivu";
                case "zakasnio bi na polazak": return "zakasnila bi na polazak";
                case "slobodan je": return "slobodna su";
                case "ne stiže iz OJ": return "ne stižu iz OJ";
                case "ne stiže sa prethodnog zadatka": return "ne stižu sa prethodnog zadatka";
                case "ne stiže na sledeći zadatak": return "ne stižu na sledeći zadatak";
                default: return razlog.StartsWith("ne stiže za ") ? "ne stižu za " + razlog.Substring(12) : razlog;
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
            plan.Spojevi.Clear();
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
            posada = new TmpPosada(u, mreza, ljudi, plan.Lokomotive);
            Masinovodje(x0);
            Pokusaj naj = x0;
            foreach (string uloga in new[] { PonudaOsoblja.UlogaPomocnik, PonudaOsoblja.UlogaVozovodja }) naj = Najbolji(naj, uloga);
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
            foreach (var g in naj.Rad.Values.SelectMany(x => x).Where(x => x.R != null && !x.R.Redovni).GroupBy(x => x.R).Select(q => q.Select(x => x.M).ToList()).ToList())
            {
                DateTime od = g.Min(x => x.Od);
                foreach (MestoOsoblja m in g) { m.SmenaOd = od; m.SmenaDo = od.AddHours(p.MaxRadPozivH); }
            }
            Preuzmi(plan, naj.Plan);
        }

        // Redovi mašinovođa iz rasporeda. Čovek uz istu lokomotivu zadržava korak i udaljenost sa kojima je na nju došao.
        private void Masinovodje(Pokusaj x)
        {
            List<ZadatakPlana> zadaci = x.Plan.Zadaci.Where(z => !z.Stajanje).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.RB).ToList();
            var smene = new Dictionary<ValueTuple<int, int>, Smena>();
            foreach (int sifra in zadaci.SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value).Distinct())
            {
                Covek c;
                if (!ljudi.PoSifri.TryGetValue(sifra, out c)) continue;
                foreach (KeyValuePair<ZadatakPlana, Smena> s in posada.Smene(sifra, zadaci) ?? posada.SmeneUzKrsenje(c, zadaci)) smene[ValueTuple.Create(sifra, s.Key.RB)] = s.Value;
            }
            foreach (ZadatakPlana z in zadaci)
                foreach (LokNaZadatku l in z.Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe))
                {
                    MestoOsoblja pre, r = x.Plan.Osoblje.FirstOrDefault(m => m.ZadatakRB == z.RB && m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.Izvor == IzvorOsobe.Rucno && (m.LokomotivaID ?? l.LokomotivaID) == l.LokomotivaID);
                    x.Poslednji.TryGetValue(l.LokomotivaID, out pre);
                    if (r != null) { r.MenjaRB = Prava(pre) && pre.DeSifra != r.DeSifra ? pre.RB : (int?)null; x.Poslednji[l.LokomotivaID] = r; continue; }
                    Smena s;
                    if (!l.Vozac.HasValue || !smene.TryGetValue(ValueTuple.Create(l.Vozac.Value, z.RB), out s)) { Fali(x, z, l.LokomotivaID, PonudaOsoblja.UlogaMasinovodja, posada.ZastoFali(z, l.LokomotivaID, zadaci), pre); continue; }
                    Rad ranije = x.RadOsobe(l.Vozac.Value).Where(q => q.R == s.R).OrderByDescending(q => q.M.Od).FirstOrDefault();
                    var c = new Kandidat { R = s.R };
                    if (ranije != null && ranije.M.LokomotivaID == l.LokomotivaID) { c.Km = ranije.M.UdaljenostKm ?? 0; c.Korak = ranije.M.Korak ?? 1; c.KrugKm = ranije.M.KrugKm; }
                    else
                    {
                        c.Km = Math.Round(mreza.KmOsoblja(ranije == null ? s.R.OJ.Value : ranije.M.StanicaDoID, z.OdID) ?? 0, 1);
                        decimal? najbliza = ljudi.NajblizaOJ(z.OdID, z.Polazak);
                        ljudi.Rang(s.R, c.Km, najbliza.HasValue ? Math.Round(najbliza.Value, 1) : (decimal?)null, out c.Korak, out c.KrugKm);
                    }
                    r = Red(x, z, l.LokomotivaID, PonudaOsoblja.UlogaMasinovodja, c);
                    r.SmenaOd = s.R.Redovni ? s.R.Od : s.Pocetak;
                    r.SmenaDo = s.Kraj;
                    r.Do = z.Kraj <= s.Kraj && !Odsutan(l.Vozac.Value, z.Dolazak, z.Kraj) ? z.Kraj : z.Dolazak;
                    // Pauza ne prelazi u sledeći zadatak istog čoveka.
                    if (ranije != null && ranije.M.Do > r.Od) ranije.M.Do = r.Od;
                    if (ranije != null && ranije.M.StanicaDoID != z.OdID) ranije.M.Do = x.Plan.Zadatak(ranije.M.ZadatakRB).Dolazak;
                    r.MenjaRB = Prava(pre) && pre.DeSifra != r.DeSifra ? pre.RB : (int?)null;
                    if (!s.R.Redovni) r.ZastoPoziv = ranije != null && ranije.M.LokomotivaID == l.LokomotivaID ? ranije.M.ZastoPoziv : posada.ZastoPoziv(z, l.LokomotivaID, zadaci);
                    x.Upisi(r, s.R);
                    x.Poslednji[l.LokomotivaID] = r;
                }
            foreach (SpojPlana s in posada.Spojevi(zadaci)) x.Plan.Spojevi.Add(s);
        }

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
            plan.Spojevi = naj.Spojevi;
            foreach (MestoOsoblja m in l.Where(x => x.Nedostaje))
            {
                ZadatakPlana z = rb[m.ZadatakRB];
                plan.Problemi.Add(new ProblemPlana
                {
                    Vrsta = VrstaProblema.Osoblje, Razlog = "NEDOSTAJE " + MestoOsoblja.NazivUloge(m.Uloga), ZadatakRB = z.RB, LokomotivaID = m.LokomotivaID ?? z.Vucna, Izvor = z.Poslovi.Select(j => j.Izvor).FirstOrDefault(), JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(),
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
