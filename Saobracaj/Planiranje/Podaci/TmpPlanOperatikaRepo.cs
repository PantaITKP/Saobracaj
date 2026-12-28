using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Plan-Operatika: šifarnik za čitanje teksta, nalepljen tekst uz plan i nazivi koje je korisnik potvrdio.
    internal static class TmpPlanOperatikaRepo
    {
        // Redovi koje uz tekst upisuje program (Rucno = 0); ostale vrste su ispravke korisnika (VrstaIspravke).
        private const string Redosled = "REDOSLED", Rasprema = "RASPREMA", Recenica = "RECENICA", Zadataka = "ZADATAKA", Izostavljeno = "IZOSTAVLJENO", MasaVozaRed = "MASA_VOZA";
        private const string Oblik = "yyyyMMddHHmm";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static int Ceo(string s) { return int.Parse(s, Inv); }

        // ---------- čitanje teksta ----------

        // Šifarnik bez najava; najave zavise od teksta (SaNajavama).
        internal static SifarnikOperatike Sifarnik(UlazPlana u, IDictionary<int, string> genitivi)
        {
            var s = new SifarnikOperatike { Lokomotive = u.Lokomotive, StaniceNajava = u.StaniceNajava, Parametri = u.Parametri, Km = new TmpMreza(u.Kontekst, u.Trase, u.Vremena, u.Parametri).Km };
            var uMrezi = new HashSet<int>(u.Kontekst.Veze.SelectMany(v => new[] { v.A, v.B }));
            using (SqlConnection c = Db.Open())
            {
                // Između istih naziva odlučuje stanica koja se u najavama zaista koristi.
                var upotreba = new Dictionary<int, int>();
                foreach (DataRow r in Db.Table(c, null, "SELECT x.Stanica, COUNT(*) AS N FROM (SELECT Otpravna AS Stanica FROM dbo.Najava WITH (NOLOCK) UNION ALL SELECT Uputna FROM dbo.Najava WITH (NOLOCK) UNION ALL SELECT Otpravnagr FROM dbo.Najava WITH (NOLOCK) UNION ALL SELECT Uputnagr FROM dbo.Najava WITH (NOLOCK)) x WHERE x.Stanica > 0 GROUP BY x.Stanica").Rows)
                {
                    StanicaNajave n;
                    if (!u.StaniceNajava.TryGetValue(Convert.ToInt32(r["Stanica"]), out n) || !n.PlanID.HasValue) continue;
                    int bilo;
                    upotreba.TryGetValue(n.PlanID.Value, out bilo);
                    upotreba[n.PlanID.Value] = bilo + Convert.ToInt32(r["N"]);
                }
                foreach (DataRow r in Db.Table(c, null, "SELECT ID, RTRIM(Naziv) AS Naziv FROM planiranje.OP_Stanice WHERE Naziv IS NOT NULL AND DuplikatOd IS NULL").Rows)
                {
                    int id = Convert.ToInt32(r["ID"]), n;
                    string g;
                    s.Stanice.Add(new StanicaTeksta { ID = id, Naziv = Convert.ToString(r["Naziv"]), Genitiv = genitivi != null && genitivi.TryGetValue(id, out g) ? g : null, UMrezi = uMrezi.Contains(id), Upotreba = upotreba.TryGetValue(id, out n) ? n : 0 });
                }
                foreach (DataRow r in Db.Table(c, null, "SELECT Pojam, StanicaID FROM planiranje.tmpPlanOperatikaPojam").Rows) s.Pojmovi.Add(new KeyValuePair<string, int>(Convert.ToString(r["Pojam"]), Convert.ToInt32(r["StanicaID"])));
            }
            return s;
        }

        // Najave se čitaju samo za brojeve koje šifarnik još nema, pa ponovno čitanje posle svake ispravke ne ide u bazu.
        internal static PregledOperatike Procitaj(string tekst, DateTime pocetak, SifarnikOperatike s, IList<IspravkaTeksta> ispravke, HashSet<int> procitani)
        {
            List<int> novi = TmpOperatika.Brojevi(tekst, ispravke).Where(n => !procitani.Contains(n)).ToList();
            if (novi.Count > 0)
            {
                using (SqlConnection c = Db.Open())
                    foreach (NajavaTmp n in TmpPlanNajavaRepo.SaBrojem(c, novi)) if (s.Najave.All(q => q.ID != n.ID)) s.Najave.Add(n);
                procitani.UnionWith(novi);
            }
            return TmpOperatika.Procitaj(tekst, pocetak, s, ispravke);
        }

        // Sačuvan plan: vozovi se prave ponovo iz teksta i sačuvanih ispravki, da spisak poslova i ručne izmene rade.
        internal static void PostaviVozove(UlazPlana u, PlanTmp p, IDictionary<int, string> genitivi)
        {
            if (p.Operatika == null) return;
            u.PostaviTekst(Procitaj(p.Operatika.Tekst, p.Operatika.Pocetak, Sifarnik(u, genitivi), p.Operatika.Ispravke, new HashSet<int>()));
        }

        // ---------- tekst uz plan ----------

        internal static void Upisi(SqlConnection c, SqlTransaction tx, int plan, TekstPlana t)
        {
            foreach (string x in new[] { "tmpPlanOperatikaStavka", "tmpPlanOperatika" })
                using (SqlCommand cmd = Db.Command(c, tx, "DELETE FROM planiranje." + x + " WHERE PlanID = @id", "@id", plan)) cmd.ExecuteNonQuery();
            if (t == null) return;
            using (SqlCommand cmd = Db.Command(c, tx, "INSERT planiranje.tmpPlanOperatika (PlanID, Tekst, Pocetak) VALUES (@id, @t, @p)", "@id", plan, "@t", t.Tekst, "@p", t.Pocetak)) cmd.ExecuteNonQuery();
            var d = new DataTable();
            d.Columns.Add("PlanID", typeof(int));
            foreach (string k in new[] { "Vrsta", "Kljuc", "Vrednost" }) d.Columns.Add(k);
            d.Columns.Add("Rucno", typeof(bool));
            Action<string, string, string, bool> red = (vrsta, kljuc, vrednost, rucno) => d.Rows.Add(plan, vrsta, kljuc, vrednost, rucno);
            foreach (IspravkaTeksta x in t.Ispravke) red(x.Vrsta, x.Kljuc, x.Vrednost, true);
            for (int i = 0; i < t.Lokomotive.Count; i++) red(Redosled, i.ToString(Inv), t.Lokomotive[i].ToString(Inv), false);
            foreach (KeyValuePair<int, ZavrsnaRasprema> x in t.Rasprema) red(Rasprema, x.Key.ToString(Inv), (x.Value.Do.HasValue ? x.Value.Do.Value.ToString(Oblik, Inv) : "") + "|" + (x.Value.NaPoziv ? "1" : "0"), false);
            foreach (RecenicaPlana x in t.Recenice.Values) red(Recenica, x.RB.ToString(Inv), x.Od.ToString(Inv) + "|" + x.Duzina.ToString(Inv), false);
            Func<decimal?, string> br = x => x.HasValue ? x.Value.ToString("0.###", Inv) : "";
            foreach (KeyValuePair<int, MasaVoza> x in t.Mase) red(MasaVozaRed, x.Key.ToString(Inv), Skrati(x.Value.Izvor + "|" + br(x.Value.T) + "|" + br(x.Value.NajmanjeT) + "|" + x.Value.Voz.ToString(Inv) + "|" + x.Value.Opis), false);
            red(Zadataka, "", t.Zadataka.ToString(Inv), false);
            for (int i = 0; i < t.Izostavljeno.Count; i++) red(Izostavljeno, i.ToString(Inv), Skrati(t.Izostavljeno[i]), false);
            TmpPlanRepo.Upisi(c, tx, "tmpPlanOperatikaStavka", d);
        }

        private static string Skrati(string s) { return s.Length > 1000 ? s.Substring(0, 999) + "…" : s; }

        internal static TekstPlana Ucitaj(SqlConnection c, int plan)
        {
            DataRow g = Db.Table(c, null, "SELECT Tekst, Pocetak FROM planiranje.tmpPlanOperatika WHERE PlanID = @id", "@id", plan).Rows.Cast<DataRow>().FirstOrDefault();
            if (g == null) return null;
            var t = new TekstPlana { Tekst = Convert.ToString(g["Tekst"]), Pocetak = Convert.ToDateTime(g["Pocetak"]) };
            foreach (DataRow r in Db.Table(c, null, "SELECT Vrsta, Kljuc, Vrednost, Rucno FROM planiranje.tmpPlanOperatikaStavka WHERE PlanID = @id ORDER BY ID", "@id", plan).Rows)
            {
                string vrsta = Convert.ToString(r["Vrsta"]), k = Convert.ToString(r["Kljuc"]), v = r.IsNull("Vrednost") ? null : Convert.ToString(r["Vrednost"]);
                if (Convert.ToBoolean(r["Rucno"])) { t.Ispravke.Add(new IspravkaTeksta { Vrsta = vrsta, Kljuc = k, Vrednost = v }); continue; }
                string[] d = (v ?? "").Split('|');
                if (vrsta == Redosled) t.Lokomotive.Add(Ceo(v));
                else if (vrsta == Rasprema) t.Rasprema[Ceo(k)] = new ZavrsnaRasprema { Do = d[0].Length == 0 ? (DateTime?)null : DateTime.ParseExact(d[0], Oblik, Inv), NaPoziv = d[1] == "1" };
                else if (vrsta == Recenica) t.Recenice[Ceo(k)] = new RecenicaPlana { RB = Ceo(k), Od = Ceo(d[0]), Duzina = Ceo(d[1]) };
                else if (vrsta == MasaVozaRed)
                {
                    string[] q = v.Split(new[] { '|' }, 5);
                    Func<string, decimal?> br = x => x.Length == 0 ? (decimal?)null : decimal.Parse(x, Inv);
                    t.Mase[Ceo(k)] = new MasaVoza { Izvor = q[0].Length == 0 ? null : q[0], T = br(q[1]), NajmanjeT = br(q[2]), Voz = Ceo(q[3]), Opis = q[4] };
                }
                else if (vrsta == Zadataka) t.Zadataka = Ceo(v);
                else if (vrsta == Izostavljeno) t.Izostavljeno.Add(v);
            }
            return t;
        }

        // Potvrđen naziv važi i za sledeće tekstove, kod svih korisnika.
        internal static void ZapamtiPojmove(IEnumerable<IspravkaTeksta> ispravke)
        {
            List<IspravkaTeksta> l = ispravke.Where(x => x.Pamti && x.Vrsta == VrstaIspravke.Stanica && x.Kljuc.Length > 0 && x.Kljuc.Length <= 120).ToList();
            if (l.Count == 0) return;
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                foreach (IspravkaTeksta x in l)
                    using (SqlCommand cmd = Db.Command(c, tx, "UPDATE planiranje.tmpPlanOperatikaPojam SET StanicaID = @s, Uneo = @k, Uneto = GETDATE() WHERE Pojam = @p; IF @@ROWCOUNT = 0 INSERT planiranje.tmpPlanOperatikaPojam (Pojam, StanicaID, Uneo) VALUES (@p, @s, @k);",
                        "@p", x.Kljuc, "@s", Ceo(x.Vrednost), "@k", PlaniranjeDb.Korisnik)) cmd.ExecuteNonQuery();
                tx.Commit();
            }
        }
    }
}
