using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // „Kod kuće“ (stavka JednomUPeriodu) – jedan pun blok po kalendarskom mesecu, početak dan posle noćne (OP_066, Pravila\KodKuce.cs):
    // simulacija po radniku za generator, prikaz i izmene, pomeranje bloka (OP_TurnusPeriodRadnik) i provera ručnih izmena.
    internal static partial class TurnusPlanRepo
    {
        internal const string RadnjaKodKuce = "KODKUCE";

        private static bool? imaPeriodRadnika;

        internal static bool ImaPeriodRadnika(SqlConnection c, SqlTransaction tx)
        {
            if (imaPeriodRadnika == true) return true;
            imaPeriodRadnika = !Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_TurnusPeriodRadnik', N'U') AS t").Rows[0].IsNull("t");
            return imaPeriodRadnika.Value;
        }

        // Početak bloka koji je planer pomerio: DeSifra → (ključ meseca → datum).
        private static Dictionary<int, Dictionary<int, DateTime>> PomereniPoceci(SqlConnection c, SqlTransaction tx, IList<int> radnici)
        {
            var d = new Dictionary<int, Dictionary<int, DateTime>>();
            if (radnici.Count == 0 || !ImaPeriodRadnika(c, tx)) return d;
            foreach (DataRow r in Db.Table(c, tx, "SELECT DeSifra, PocetakJednom FROM planiranje.OP_TurnusPeriodRadnik WHERE DeSifra IN (" + Lista(radnici) + ")").Rows)
            {
                int s = Convert.ToInt32(r["DeSifra"]);
                DateTime p = Convert.ToDateTime(r["PocetakJednom"]).Date;
                Dictionary<int, DateTime> m;
                if (!d.TryGetValue(s, out m)) d[s] = m = new Dictionary<int, DateTime>();
                m[KodKuce.Kljuc(p)] = p;
            }
            return d;
        }

        // Ulaz simulacije za radnike stanice sa turnusom „kod kuće“.
        //  sviStanice: aktivni radnici stanice (mesto u rasporedu se računa među radnicima istog turnusa, po imenu);
        //  za: radnici za koje se simulira; fiksan: red plana koji generator ne menja; danas: dan bez reda pre danas se ne simulira.
        private static Dictionary<int, KodKuce.Ulaz> UlaziKodKuce(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, IList<RadnikTurnusa> sviStanice,
                                                                  IDictionary<int, int> pomaci, DateTime? pocetak, IList<int> za, Func<DanPlana, bool> fiksan,
                                                                  DateTime? danas, DateTime doIskljucivo)
        {
            var rez = new Dictionary<int, KodKuce.Ulaz>();
            if (!pocetak.HasValue) return rez;
            TurnusDef t0;
            List<RadnikTurnusa> trazeni = sviStanice.Where(r => za.Contains(r.DeSifra) && r.TurnusID.HasValue && turnusi.TryGetValue(r.TurnusID.Value, out t0) && t0.JeKodKuce
                                                                && pomaci.ContainsKey(r.DeSifra)).ToList();
            if (trazeni.Count == 0) return rez;
            List<int> ids = trazeni.Select(r => r.DeSifra).ToList();
            Dictionary<int, List<PromenaPomaka>> promene = Promene(c, tx, ids);
            Dictionary<int, Dictionary<DateTime, DanPlana>> redovi = Dani(c, tx, "pd.DeSifra IN (" + Lista(ids) + ") AND pd.Datum >= @od AND pd.Datum < @do",
                                                                          "@od", pocetak.Value.Date, "@do", doIskljucivo)
                .GroupBy(x => x.DeSifra).ToDictionary(g => g.Key, g => g.GroupBy(x => x.Datum).ToDictionary(x => x.Key, x => x.First()));
            Dictionary<int, Dictionary<int, DateTime>> pomereni = PomereniPoceci(c, tx, ids);
            Dictionary<int, List<KalendarKodKuce>> kalendari = KalendariPoRadniku(c, tx, ids);   // 020
            foreach (RadnikTurnusa r in trazeni)
            {
                TurnusDef t = turnusi[r.TurnusID.Value];
                List<RadnikTurnusa> istog = sviStanice.Where(x => x.TurnusID == r.TurnusID)
                    .OrderBy(x => x.Naziv, StringComparer.Create(SrpskiIzmena, true)).ThenBy(x => x.DeSifra).ToList();
                List<PromenaPomaka> lp;
                promene.TryGetValue(r.DeSifra, out lp);
                Dictionary<DateTime, DanPlana> rr;
                if (!redovi.TryGetValue(r.DeSifra, out rr)) rr = new Dictionary<DateTime, DanPlana>();
                Dictionary<int, DateTime> pm;
                pomereni.TryGetValue(r.DeSifra, out pm);
                int tid = t.ID, ciklus = t.Ciklus, pomak0 = pomaci[r.DeSifra];
                DateTime osnova = pocetak.Value.Date;
                Func<DateTime, bool> van = d =>
                {
                    PromenaPomaka v = TurnusPlan.Vazeca(lp, d);
                    if (v != null && v.TurnusID != tid) return true;
                    return danas.HasValue && d < danas.Value.Date && !rr.ContainsKey(d.Date);
                };
                Func<DateTime, int?> nova = d =>
                {
                    PromenaPomaka v = lp == null ? null : lp.FirstOrDefault(x => x.OdDatuma.Date == d.Date);
                    if (v != null && v.TurnusID == tid) return v.Pomak;
                    if (d > osnova && !van(d) && van(d.AddDays(-1)))
                    {
                        PromenaPomaka w = TurnusPlan.Vazeca(lp, d);
                        return TurnusPlan.DanCiklusa(w == null ? osnova : w.OdDatuma, w == null ? pomak0 : w.Pomak, d, ciklus);
                    }
                    return null;
                };
                Func<DateTime, FiksniDan> fiksni = d =>
                {
                    DanPlana e;
                    return rr.TryGetValue(d.Date, out e) && fiksan(e) ? new FiksniDan { Datum = e.Datum, StavkaRB = e.StavkaRB, Tip = e.Tip } : null;
                };
                rez[r.DeSifra] = new KodKuce.Ulaz
                {
                    Osnovne = t.Osnovne, Pocetak = osnova, Pomak = pomak0, DoIskljucivo = doIskljucivo, Fiksni = fiksni, NovaPozicija = nova, VanTurnusa = van,
                    Indeks = Math.Max(0, istog.FindIndex(x => x.DeSifra == r.DeSifra)), Broj = Math.Max(1, istog.Count), Pomereni = pm
                };
                List<KalendarKodKuce> kl;
                if (kalendari.TryGetValue(r.DeSifra, out kl))
                {
                    rez[r.DeSifra].Kalendar = FunkcijaKalendara(kl);
                    rez[r.DeSifra].KalendarPrviD = kl.OrderByDescending(x => x.VaziOd).First().PrviDanPosle != KalendarKodKuce.PrviPrvaStavka;
                }
            }
            return rez;
        }

        private static Dictionary<int, SimulacijaKodKuce> SimulacijeKodKuce(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, IList<RadnikTurnusa> sviStanice,
                                                                           IDictionary<int, int> pomaci, DateTime? pocetak, IList<int> za, Func<DanPlana, bool> fiksan,
                                                                           DateTime? danas, DateTime doIskljucivo)
        {
            return UlaziKodKuce(c, tx, turnusi, sviStanice, pomaci, pocetak, za, fiksan, danas, doIskljucivo)
                .ToDictionary(x => x.Key, x => KodKuce.Simuliraj(x.Value));
        }

        // Kraj simulacije: posle sledećeg meseca i posle poslednjeg upisanog dana radnika.
        private static DateTime KrajSimulacije(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime danas)
        {
            DateTime k = KrajSledeceg(danas).AddDays(31);
            if (radnici.Count == 0) return k;
            object max = Db.Table(c, tx, "SELECT MAX(Datum) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (" + Lista(radnici) + ")").Rows[0][0];
            if (max != DBNull.Value && Convert.ToDateTime(max).Date.AddDays(32) > k) k = Convert.ToDateTime(max).Date.AddDays(32);
            return k;
        }

        // Simulacija jednog radnika (prikaz, izmene, vraćanje na plan): fiksni su redovi koje generator ne menja.
        private static SimulacijaKodKuce SimulacijaRadnika(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, int deSifra, DateTime sada,
                                                           IDictionary<int, DateTime> drugiPocetak = null)
        {
            KodKuce.Ulaz u = UlazRadnika(c, tx, turnusi, deSifra, sada, e => !Prepisiv(e, sada.Date, sada, false));
            if (u == null) return null;
            if (drugiPocetak != null)
            {
                var pm = u.Pomereni == null ? new Dictionary<int, DateTime>() : new Dictionary<int, DateTime>(u.Pomereni);
                foreach (var x in drugiPocetak) pm[x.Key] = x.Value;
                u.Pomereni = pm;
            }
            return KodKuce.Simuliraj(u);
        }

        private static KodKuce.Ulaz UlazRadnika(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, int deSifra, DateTime sada, Func<DanPlana, bool> fiksan)
        {
            RadnikIzmene r = Radnik(c, tx, deSifra);
            TurnusDef t;
            if (!r.StanicaID.HasValue || !r.DatumPocetka.HasValue || !r.TurnusID.HasValue || !r.Pomak.HasValue || !turnusi.TryGetValue(r.TurnusID.Value, out t) || !t.JeKodKuce) return null;
            List<RadnikTurnusa> svi = Radnici(c, tx, r.StanicaID.Value);
            var pomaci = svi.Where(x => x.Pomak.HasValue).ToDictionary(x => x.DeSifra, x => x.Pomak.Value);
            pomaci[deSifra] = r.Pomak.Value;
            if (!svi.Any(x => x.DeSifra == deSifra)) svi.Add(new RadnikTurnusa { DeSifra = deSifra, Naziv = r.Naziv, TurnusID = r.TurnusID, Pomak = r.Pomak });
            KodKuce.Ulaz u;
            UlaziKodKuce(c, tx, turnusi, svi, pomaci, r.DatumPocetka, new[] { deSifra }, fiksan, sada.Date, KrajSimulacije(c, tx, new[] { deSifra }, sada.Date))
                .TryGetValue(deSifra, out u);
            return u;
        }

        // ---------- Provera ručne izmene ----------

        // Prekršaji pravila „kod kuće“ u planu radnika (od 62 dana pre danas): prazno ako turnus radnika nema stavku „jednom“.
        private static List<PrekrsajKodKuce> PrekrsajiKodKuce(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, int deSifra, DateTime danas)
        {
            RadnikIzmene r = Radnik(c, tx, deSifra);
            TurnusDef t;
            if (!r.TurnusID.HasValue || !turnusi.TryGetValue(r.TurnusID.Value, out t) || !t.JeKodKuce) return new List<PrekrsajKodKuce>();
            List<DanPlana> dani = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od", "@d", deSifra, "@od", danas.Date.AddDays(-62));
            List<KalendarKodKuce> kl;
            KalendariPoRadniku(c, tx, new[] { deSifra }).TryGetValue(deSifra, out kl);
            return KodKuce.Proveri(dani.Where(x => x.TurnusID == t.ID).Select(x => new FiksniDan { Datum = x.Datum, StavkaRB = x.StavkaRB, Tip = x.Tip }).ToList(), t.Osnovne,
                                   FunkcijaKalendara(kl));
        }

        // Stanje pre ručne izmene (po radniku) – posle izmene nova kršenja odbijaju izmenu.
        private sealed class KodKucePre
        {
            internal Dictionary<int, HashSet<string>> Kljucevi = new Dictionary<int, HashSet<string>>();
            internal Dictionary<int, TurnusDef> Turnusi;
        }

        private static KodKucePre KodKuceSnimak(SqlConnection c, SqlTransaction tx, DateTime danas, params int[] radnici)
        {
            var s = new KodKucePre { Turnusi = Turnusi(c, tx) };
            foreach (int d in radnici.Distinct())
                s.Kljucevi[d] = new HashSet<string>(PrekrsajiKodKuce(c, tx, s.Turnusi, d, danas).Select(x => x.Kljuc));
            return s;
        }

        // Ručna izmena (prevlačenje, pomeranje, zamena, „Promeni u“, odsustvo, vraćanje) ne sme da napravi novo kršenje pravila „kod kuće“.
        private static void ProveriKodKuce(SqlConnection c, SqlTransaction tx, KodKucePre pre, DateTime danas)
        {
            foreach (var x in pre.Kljucevi)
            {
                List<PrekrsajKodKuce> nova = PrekrsajiKodKuce(c, tx, pre.Turnusi, x.Key, danas).Where(p => !p.SamoInfo && !x.Value.Contains(p.Kljuc)).ToList();
                if (nova.Count == 0) continue;
                PrekrsajKodKuce p0 = nova.OrderBy(p => p.Datum).First();
                string naziv = NazivRadnika(c, tx, x.Key);
                throw new InvalidOperationException(naziv + ": izmena nije dozvoljena – " + p0.Poruka + "." +
                    (p0.DozvoljenOd.HasValue ? " Sledeći blok kod kuće je dozvoljen od " + p0.DozvoljenOd.Value.ToString("dd.MM.yyyy.") + " (dan posle noćne)." : "") +
                    "\nPravilo: jedan pun blok kod kuće po kalendarskom mesecu, početak dan posle noćne, između dva bloka bar ceo osnovni ciklus rada.");
            }
        }

        // ---------- Pomeranje bloka ----------

        // „Pomeri kod kuće na…“ (desni klik ili prevlačenje bloka) i „Promeni u → Kod kuće“ za turnus sa blokom: početak bloka meseca na dan.
        // Samo dan posle noćne, otključani dani i pravilo meseca; izbor se čuva (OP_TurnusPeriodRadnik) i ponovno generisanje ga ne prepisuje.
        //  noviBlok = true: u mesecu ne sme već da počinje blok („Promeni u → Kod kuće“ ne pravi drugi blok).
        internal static RezultatIzmenePlana PomeriKodKuce(int deSifra, DateTime dan, bool noviBlok, char uloga, DateTime sada)
        {
            return UTransakciji((c, tx) => PomeriKodKuce(c, tx, deSifra, dan, noviBlok, uloga, sada));
        }

        internal static RezultatIzmenePlana PomeriKodKuce(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, bool noviBlok, char uloga, DateTime sada)
        {
            dan = dan.Date;
            Pripremi(c, tx, deSifra);
            if (!ImaPeriodRadnika(c, tx)) throw new InvalidOperationException("Pomeranje bloka kod kuće traži skriptu OP_066_Osoblje_OJ_potvrda_kod_kuce.sql.");
            RadnikIzmene r = Radnik(c, tx, deSifra);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            TurnusDef t;
            if (!r.TurnusID.HasValue || !turnusi.TryGetValue(r.TurnusID.Value, out t) || !t.JeKodKuce)
                throw new InvalidOperationException(r.Naziv + ": turnus radnika nema blok kod kuće (stavka „jednom“).");
            List<KalendarKodKuce> kal;
            if (KalendariPoRadniku(c, tx, new[] { deSifra }).TryGetValue(deSifra, out kal) && kal.Any(x => x.VaziNa(dan)))
                throw new InvalidOperationException(r.Naziv + ": kod kuće je po kalendaru (" + kal.First(x => x.VaziNa(dan)).Opis + " svakog meseca) – izmenite kalendar na formi Osoblje.");
            DanPlana e = DanRadnika(c, tx, deSifra, dan);
            ProveriMenjiv(dan, e, sada, r.Naziv);
            int mesec = KodKuce.Kljuc(dan);
            SimulacijaKodKuce sad = SimulacijaRadnika(c, tx, turnusi, deSifra, sada);
            if (sad == null) throw new InvalidOperationException(r.Naziv + ": matična stanica nema plan ili radnik nema pomak – prvo „Generiši“.");
            // Blok meseca u stvarnom planu (postojeći dani): početak i kraj.
            List<FiksniDan> stvarni = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od AND pd.Datum < @do", "@d", deSifra, "@od", KodKuce.IzKljuca(mesec).AddDays(-1),
                                           "@do", KodKuce.IzKljuca(mesec).AddMonths(1)).Select(x => new FiksniDan { Datum = x.Datum, StavkaRB = x.StavkaRB, Tip = x.Tip }).ToList();
            DateTime? postojeci = PocetakBloka(stvarni, t.Osnovne, mesec);
            if (noviBlok && postojeci.HasValue)
                throw new InvalidOperationException(r.Naziv + ": u " + KodKuce.NazivMeseca(mesec).TrimEnd('.') + " već počinje blok kod kuće (" + postojeci.Value.ToString("dd.MM.") +
                                                    ") – dozvoljen je jedan po kalendarskom mesecu. Za drugi početak: desni klik „Pomeri kod kuće na…“ ili prevlačenje bloka.");
            if (postojeci.HasValue && postojeci.Value == dan) throw new InvalidOperationException(r.Naziv + ": blok već počinje " + dan.ToString("dd.MM.") + ".");
            var izbor = new Dictionary<int, DateTime> { { mesec, dan } };
            SimulacijaKodKuce novi = SimulacijaRadnika(c, tx, turnusi, deSifra, sada, izbor);
            BlokKodKuce b = novi.BlokMeseca(dan);
            if (b == null || b.Pocetak != dan)
            {
                KodKuce.Ulaz u = UlazRadnika(c, tx, turnusi, deSifra, sada, x => !Prepisiv(x, sada.Date, sada, false));
                throw new InvalidOperationException(r.Naziv + ": blok kod kuće ne može da počne " + dan.ToString("dd.MM.yyyy.") + " – " + KodKuce.ZastoNije(u, sad, dan) +
                                                    "\nPravilo: jedan pun blok (" + KodKuce.Dana(KodKuce.Blok(t.Osnovne)) + " dana) po kalendarskom mesecu, početak dan posle noćne, " +
                                                    "između dva bloka bar ceo osnovni ciklus rada; zaključani dani se ne menjaju.");
            }
            DateTime od = postojeci.HasValue && postojeci.Value < dan ? postojeci.Value : dan;
            DateTime prvi = TurnusPlan.PrviMenjiv(DanRadnika(c, tx, deSifra, sada.Date) == null ? null : DanRadnika(c, tx, deSifra, sada.Date).Od, sada);
            if (od < prvi) od = prvi;
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { deSifra }, od) };
            KodKucePre pre = KodKuceSnimak(c, tx, sada.Date, deSifra);
            Izvrsi(c, tx,
                "IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPeriodRadnik WHERE DeSifra = @d AND Godina = @g AND Mesec = @m) " +
                "UPDATE planiranje.OP_TurnusPeriodRadnik SET PocetakJednom = @p, Izmenio = @k, DatumIzmene = GETDATE() WHERE DeSifra = @d AND Godina = @g AND Mesec = @m " +
                "ELSE INSERT planiranje.OP_TurnusPeriodRadnik (DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene) VALUES (@d, @g, @m, @p, @k, GETDATE())",
                "@d", deSifra, "@g", dan.Year, "@m", dan.Month, "@p", dan, "@k", PlaniranjeDb.Korisnik);
            using (IzmenaPlana.Podrazumevani("Kod kuće od " + dan.ToString("dd.MM.")))
                Preracunaj(c, tx, deSifra, od, sada, rez);
            ProveriKodKuce(c, tx, pre, sada.Date);
            rez.Opis = r.Naziv + ": kod kuće " + KodKuce.NazivMeseca(mesec).TrimEnd('.') + " od " + dan.ToString("dd.MM.") + " do " + b.Kraj.ToString("dd.MM.") +
                       (postojeci.HasValue ? " (bilo od " + postojeci.Value.ToString("dd.MM.") + ")" : "");
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Početak bloka koji počinje u mesecu (stvarni plan).
        private static DateTime? PocetakBloka(IList<FiksniDan> dani, IList<PraviloDana> osnovne, int mesec)
        {
            List<FiksniDan> l = dani.OrderBy(x => x.Datum).ToList();
            for (int i = 0; i < l.Count; i++)
            {
                if (KodKuce.Kljuc(l[i].Datum) != mesec || !KodKuce.JeBlok(osnovne, l[i].StavkaRB, l[i].Tip)) continue;
                bool juce = i > 0 && l[i - 1].Datum == l[i].Datum.AddDays(-1) && KodKuce.JeBlok(osnovne, l[i - 1].StavkaRB, l[i - 1].Tip);
                if (!juce) return l[i].Datum;
            }
            return null;
        }

        // Dan potvrđen (V) ili zaključan: izmena nije moguća.
        private static void ProveriMenjiv(DateTime dan, DanPlana e, DateTime sada, string ko)
        {
            ProveriOtkljucan(dan, e, sada, ko);
            if (e != null && e.Status == TurnusPlan.Potvrdjeno)
                throw new InvalidOperationException((ko == null ? "" : ko + ": ") + "dan " + Dat(dan) + " – " + PotvrdaSmene.PorukaZakljucano);
        }
    }
}
