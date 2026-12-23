using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Mobile 020 (B): „kod kuće“ po kalendaru (OP_OsobljeKodKuce, OP_084) – zaposleni je svakog meseca kod kuće istih dana.
    //  - generator (KodKuce.Simuliraj): dan iz kalendara je dan bloka „kod kuće“; automatski blok meseca se tada ne pravi;
    //    prvi radni dan posle kalendara je dnevna (PrviDanPosle = 'D'); fiksni dani (ručni, potvrđeni, otkazani, zaključani) ostaju;
    //    odsustvo ima prednost (oznaka odsustva na danu, kao i ranije);
    //  - važi samo za turnus sa stavkom „kod kuće“ (JednomUPeriodu); za drugi turnus generator javlja upozorenje i ne menja plan;
    //  - par (PAR): dan iz kalendara bilo kog od dvoje se ne preslikava na partnera („par razdvojen“).
    //  - unos, izmena i zatvaranje su sa istorijom; posle svake radnje plan radnika se preračunava od dana od kog promena važi.
    internal static partial class TurnusPlanRepo
    {
        internal const string PorukaSemaKalendar = "Kalendar „kod kuće“ traži skriptu OP_084_Osoblje_kod_kuce_kalendar.sql.";
        internal const string RazlogKalendar = "Kod kuće po kalendaru";
        private static volatile bool imaKalendar;

        internal static bool ImaKalendar(SqlConnection c, SqlTransaction tx)
        {
            if (imaKalendar) return true;
            DataRow r = Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_OsobljeKodKuce', N'U') AS k, OBJECT_ID(N'planiranje.OP_OsobljeKodKuceIstorija', N'U') AS i").Rows[0];
            imaKalendar = !r.IsNull("k") && !r.IsNull("i");
            return imaKalendar;
        }

        internal static bool ImaKalendar()
        {
            using (var c = Db.Open()) return ImaKalendar(c, null);
        }

        // Kalendari (radnici null = svi), najnoviji prvo.
        internal static List<KalendarKodKuce> Kalendari(SqlConnection c, SqlTransaction tx, IList<int> radnici, bool samoAktivni)
        {
            var l = new List<KalendarKodKuce>();
            if (!ImaKalendar(c, tx) || (radnici != null && radnici.Count == 0)) return l;
            string w = (samoAktivni ? " AND k.Aktivan = 1" : "") + (radnici != null ? " AND k.DeSifra IN (" + Lista(radnici) + ")" : "");
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT k.ID, k.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, k.DanOd, k.DanDo, k.VaziOd, k.VaziDo, k.PrviDanPosle, k.Napomena, k.Aktivan, " +
                "k.Kreirao, k.Kreirano FROM planiranje.OP_OsobljeKodKuce k LEFT JOIN dbo.Delavci d ON d.DeSifra = k.DeSifra WHERE 1 = 1" + w +
                " ORDER BY k.Aktivan DESC, k.VaziOd DESC, k.ID DESC").Rows)
                l.Add(new KalendarKodKuce
                {
                    ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]),
                    Naziv = r.IsNull("Naziv") ? Convert.ToString(r["DeSifra"]) : Convert.ToString(r["Naziv"]),
                    DanOd = Convert.ToInt32(r["DanOd"]), DanDo = r.IsNull("DanDo") ? (int?)null : Convert.ToInt32(r["DanDo"]),
                    VaziOd = Convert.ToDateTime(r["VaziOd"]).Date, VaziDo = r.IsNull("VaziDo") ? (DateTime?)null : Convert.ToDateTime(r["VaziDo"]).Date,
                    PrviDanPosle = Convert.ToString(r["PrviDanPosle"]).Trim().FirstOrDefault(), Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                    Aktivan = Convert.ToBoolean(r["Aktivan"]), Kreirao = Convert.ToString(r["Kreirao"]), Kreirano = Convert.ToDateTime(r["Kreirano"])
                });
            return l;
        }

        internal static List<KalendarKodKuce> Kalendari(IList<int> radnici, bool samoAktivni)
        {
            using (var c = Db.Open()) return Kalendari(c, null, radnici, samoAktivni);
        }

        // DeSifra → aktivni kalendari (za generator, par i proveru).
        private static Dictionary<int, List<KalendarKodKuce>> KalendariPoRadniku(SqlConnection c, SqlTransaction tx, IList<int> radnici)
        {
            return Kalendari(c, tx, radnici, true).GroupBy(k => k.DeSifra).ToDictionary(g => g.Key, g => g.ToList());
        }

        // Dan je „kod kuće“ po kalendaru radnika.
        internal static Func<DateTime, bool> FunkcijaKalendara(IList<KalendarKodKuce> l)
        {
            if (l == null || l.Count == 0) return null;
            List<KalendarKodKuce> k = l.Where(x => x.Aktivan).ToList();
            if (k.Count == 0) return null;
            return d => k.Any(x => x.Sadrzi(d));
        }

        private static void IstorijaKalendara(SqlConnection c, SqlTransaction tx, int id, string radnja, string razlog)
        {
            Izvrsi(c, tx,
                "INSERT planiranje.OP_OsobljeKodKuceIstorija (KodKuceID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Radnja, Razlog, Forma, Promenio) " +
                "SELECT ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, @r, @raz, @f, @k FROM planiranje.OP_OsobljeKodKuce WHERE ID = @id",
                "@r", radnja, "@raz", (object)Skrati(razlog, 300), "@f", (object)Skrati(IzmenaPlana.TekucaForma, 60), "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        private static string Skrati(string s, int n)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            return s.Length > n ? s.Substring(0, n) : s;
        }

        internal static DataTable IstorijaKalendara(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT Promenjeno, Promenio, Radnja, KodKuceID, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Aktivan, Razlog, Forma " +
                                         "FROM planiranje.OP_OsobljeKodKuceIstorija WHERE DeSifra = @d ORDER BY Promenjeno DESC, ID DESC", "@d", deSifra);
        }

        private static void ProveriKalendar(KalendarKodKuce k)
        {
            if (k.DanOd < 1 || k.DanOd > 31) throw new InvalidOperationException("Kod kuće „od“: dan u mesecu 1–31.");
            if (k.DanDo.HasValue && (k.DanDo.Value < 1 || k.DanDo.Value > 31)) throw new InvalidOperationException("Kod kuće „do“: dan u mesecu 1–31 ili „do kraja meseca“.");
            if (k.DanDo.HasValue && (k.DanDo.Value == k.DanOd - 1 || (k.DanOd == 1 && k.DanDo.Value == 31)))
                throw new InvalidOperationException("Kalendar ne sme da pokrije ceo mesec.");
            if (k.DanOd == 1 && !k.DanDo.HasValue) throw new InvalidOperationException("Kalendar ne sme da pokrije ceo mesec.");
            if (k.PrviDanPosle != KalendarKodKuce.PrviDnevna && k.PrviDanPosle != KalendarKodKuce.PrviPrvaStavka)
                throw new InvalidOperationException("Prvi dan posle: D (dnevna) ili X (prva stavka turnusa).");
            if (k.VaziDo.HasValue && k.VaziDo.Value.Date < k.VaziOd.Date) throw new InvalidOperationException("Važenje „do“ je pre „od“.");
        }

        // Nov kalendar: upis sa istorijom i preračun plana radnika od VaziOd (najranije sutra).
        internal static RezultatIzmenePlana DodajKalendar(KalendarKodKuce k, DateTime sada)
        {
            return UTransakciji((c, tx) => DodajKalendar(c, tx, k, sada));
        }

        internal static RezultatIzmenePlana DodajKalendar(SqlConnection c, SqlTransaction tx, KalendarKodKuce k, DateTime sada)
        {
            if (!ImaKalendar(c, tx)) throw new InvalidOperationException(PorukaSemaKalendar);
            k.VaziOd = k.VaziOd.Date;
            ProveriKalendar(k);
            if (k.VaziOd <= sada.Date) throw new InvalidOperationException("Kalendar važi od sutra ili kasnije (prošli i današnji dani se ne menjaju).");
            Pripremi(c, tx, k.DeSifra);
            if (Db.Table(c, tx, "SELECT 1 AS x FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", k.DeSifra).Rows.Count == 0)
                throw new InvalidOperationException("Zaposleni " + k.DeSifra + " nije u planiranju (Osoblje → Dodaj).");
            k.Aktivan = true;
            KalendarKodKuce sukob = Kalendari(c, tx, new[] { k.DeSifra }, true).FirstOrDefault(x => x.PreklapaVazenje(k));
            if (sukob != null)
                throw new InvalidOperationException(sukob.Naziv + " već ima kalendar #" + sukob.ID + " (" + sukob.Opis + ", od " + Dat(sukob.VaziOd) + ") u istom periodu – izmenite ga ili zatvorite.");
            int id;
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_OsobljeKodKuce (DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao) " +
                "VALUES (@d, @od, @do, @vod, @vdo, @p, @n, 1, @k); SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@d", k.DeSifra, "@od", k.DanOd, "@do", (object)k.DanDo, "@vod", k.VaziOd, "@vdo", k.VaziDo.HasValue ? (object)k.VaziDo.Value.Date : null,
                "@p", k.PrviDanPosle.ToString(), "@n", (object)Skrati(k.Napomena, 300), "@k", PlaniranjeDb.Korisnik))
                id = Convert.ToInt32(cmd.ExecuteScalar());
            k.ID = id;
            IstorijaKalendara(c, tx, id, "UNOS", null);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { k.DeSifra }, k.VaziOd) };
            PreracunajZbogKalendara(c, tx, k.DeSifra, k.VaziOd, sada, rez);
            rez.Opis = NazivRadnika(c, tx, k.DeSifra) + ": kod kuće " + k.Opis + " svakog meseca, od " + Dat(k.VaziOd) + (k.VaziDo.HasValue ? " do " + Dat(k.VaziDo.Value) : "");
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Izmena: stari kalendar važi do dan pre odDatuma (IZMENA), nov od odDatuma (UNOS) – istorija čuva oba.
        internal static RezultatIzmenePlana IzmeniKalendar(int id, int danOd, int? danDo, char prviDanPosle, string napomena, DateTime odDatuma, DateTime sada)
        {
            return UTransakciji((c, tx) => IzmeniKalendar(c, tx, id, danOd, danDo, prviDanPosle, napomena, odDatuma, sada));
        }

        internal static RezultatIzmenePlana IzmeniKalendar(SqlConnection c, SqlTransaction tx, int id, int danOd, int? danDo, char prviDanPosle, string napomena,
                                                           DateTime odDatuma, DateTime sada)
        {
            if (!ImaKalendar(c, tx)) throw new InvalidOperationException(PorukaSemaKalendar);
            KalendarKodKuce s = Kalendari(c, tx, null, false).FirstOrDefault(x => x.ID == id);
            if (s == null) throw new InvalidOperationException("Kalendar više ne postoji (osvežite listu).");
            if (!s.Aktivan) throw new InvalidOperationException("Kalendar je zatvoren – unesite nov.");
            odDatuma = odDatuma.Date;
            if (odDatuma <= sada.Date) odDatuma = sada.Date.AddDays(1);
            if (odDatuma < s.VaziOd) odDatuma = s.VaziOd;
            var n = new KalendarKodKuce { DeSifra = s.DeSifra, DanOd = danOd, DanDo = danDo, PrviDanPosle = prviDanPosle, Napomena = napomena, VaziOd = odDatuma, VaziDo = s.VaziDo };
            ProveriKalendar(n);
            Pripremi(c, tx, s.DeSifra);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { s.DeSifra }, odDatuma) };
            if (odDatuma == s.VaziOd)
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeKodKuce SET DanOd = @od, DanDo = @do, PrviDanPosle = @p, Napomena = @n, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@od", danOd, "@do", (object)danDo, "@p", prviDanPosle.ToString(), "@n", (object)Skrati(napomena, 300), "@k", PlaniranjeDb.Korisnik, "@id", id);
            else
            {
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeKodKuce SET VaziDo = @do, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@do", odDatuma.AddDays(-1), "@k", PlaniranjeDb.Korisnik, "@id", id);
                IstorijaKalendara(c, tx, id, "ZATVARANJE", "izmena od " + Dat(odDatuma));
                using (var cmd = Db.Command(c, tx,
                    "INSERT planiranje.OP_OsobljeKodKuce (DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao) " +
                    "VALUES (@d, @od, @do, @vod, @vdo, @p, @n, 1, @k); SELECT CAST(SCOPE_IDENTITY() AS int);",
                    "@d", s.DeSifra, "@od", danOd, "@do", (object)danDo, "@vod", odDatuma, "@vdo", s.VaziDo.HasValue ? (object)s.VaziDo.Value : null,
                    "@p", prviDanPosle.ToString(), "@n", (object)Skrati(napomena, 300), "@k", PlaniranjeDb.Korisnik))
                    id = Convert.ToInt32(cmd.ExecuteScalar());
            }
            IstorijaKalendara(c, tx, id, "IZMENA", null);
            PreracunajZbogKalendara(c, tx, s.DeSifra, odDatuma, sada, rez);
            rez.Opis = s.Naziv + ": kod kuće " + n.Opis + " od " + Dat(odDatuma) + " (bilo " + s.Opis + ")";
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Zatvaranje: kalendar važi do datuma (najranije danas); od sledećeg dana plan radnika se preračunava po turnusu.
        internal static RezultatIzmenePlana ZatvoriKalendar(int id, DateTime doDatuma, string razlog, DateTime sada)
        {
            return UTransakciji((c, tx) => ZatvoriKalendar(c, tx, id, doDatuma, razlog, sada));
        }

        internal static RezultatIzmenePlana ZatvoriKalendar(SqlConnection c, SqlTransaction tx, int id, DateTime doDatuma, string razlog, DateTime sada)
        {
            if (!ImaKalendar(c, tx)) throw new InvalidOperationException(PorukaSemaKalendar);
            KalendarKodKuce s = Kalendari(c, tx, null, false).FirstOrDefault(x => x.ID == id);
            if (s == null) throw new InvalidOperationException("Kalendar više ne postoji (osvežite listu).");
            if (!s.Aktivan) throw new InvalidOperationException("Kalendar je već zatvoren.");
            doDatuma = doDatuma.Date < sada.Date ? sada.Date : doDatuma.Date;
            Pripremi(c, tx, s.DeSifra);
            DateTime od = doDatuma.AddDays(1) < s.VaziOd ? s.VaziOd : doDatuma.AddDays(1);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { s.DeSifra }, od) };
            if (doDatuma < s.VaziOd)
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeKodKuce SET Aktivan = 0, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id", "@k", PlaniranjeDb.Korisnik, "@id", id);
            else
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeKodKuce SET VaziDo = @do, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@do", doDatuma, "@k", PlaniranjeDb.Korisnik, "@id", id);
            IstorijaKalendara(c, tx, id, "ZATVARANJE", razlog);
            PreracunajZbogKalendara(c, tx, s.DeSifra, od, sada, rez);
            rez.Opis = s.Naziv + ": kalendar kod kuće " + s.Opis + " zatvoren (važi do " + Dat(doDatuma) + ")";
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Preračun plana radnika posle promene kalendara (samo kada matična grupa već ima plan); turnus bez stavke „kod kuće“ – upozorenje.
        private static void PreracunajZbogKalendara(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime sada, RezultatIzmenePlana rez)
        {
            RadnikIzmene r = Radnik(c, tx, deSifra);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            TurnusDef t;
            if (!r.TurnusID.HasValue || !turnusi.TryGetValue(r.TurnusID.Value, out t) || !t.JeKodKuce)
                rez.Neslaganja.Add(r.Naziv + ": turnus nema stavku „kod kuće“ – kalendar se primenjuje tek na turnusu sa tom stavkom.");
            if (!r.StanicaID.HasValue || !r.DatumPocetka.HasValue) return;
            DateTime x = od.Date <= sada.Date ? sada.Date.AddDays(1) : od.Date;
            using (IzmenaPlana.Podrazumevani(RazlogKalendar))
                Preracunaj(c, tx, deSifra, x, sada, rez);
        }
    }
}
