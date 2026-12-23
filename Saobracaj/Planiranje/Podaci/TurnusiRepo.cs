using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    internal static class TurnusiRepo
    {
        // Šema posle OP_060: pravila (OP_TurnusPraviloMesec, OP_TurnusPraviloDan), stavke (OP_TurnusStavka),
        // OP_Turnus.MesecPraviloID i OP_OsobljePlan.TurnusID. Bez nje forma Turnusi samo javlja da treba pokrenuti skriptu.
        internal static bool ImaPravila(SqlConnection c, SqlTransaction tx)
        {
            DataRow r = Db.Table(c, tx,
                "SELECT OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') AS s, OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') AS d, " +
                "COL_LENGTH('planiranje.OP_Turnus', 'MesecPraviloID') AS m, COL_LENGTH('planiranje.OP_OsobljePlan', 'TurnusID') AS o").Rows[0];
            return !r.IsNull("s") && !r.IsNull("d") && !r.IsNull("m") && !r.IsNull("o");
        }

        internal static bool ImaPravila()
        {
            using (var c = Db.Open())
                return ImaPravila(c, null);
        }

        internal const string PorukaSema = "Turnusi po pravilima traže skriptu OP_060_Turnus_pravila.sql (planiranje.OP_TurnusPraviloMesec, OP_TurnusPraviloDan, OP_TurnusStavka).";

        // Šema posle OP_061: ograničenja (OP_TurnusOgranicenje, OP_TurnusOgranicenjeVeza) i smena po izboru (tip I, VarijantaAID/BID, Podrazumevana).
        internal static bool ImaOgranicenja(SqlConnection c, SqlTransaction tx)
        {
            DataRow r = Db.Table(c, tx,
                "SELECT OBJECT_ID(N'planiranje.OP_TurnusOgranicenje', N'U') AS o, OBJECT_ID(N'planiranje.OP_TurnusOgranicenjeVeza', N'U') AS v, " +
                "COL_LENGTH('planiranje.OP_TurnusPraviloDan', 'VarijantaAID') AS a").Rows[0];
            return !r.IsNull("o") && !r.IsNull("v") && !r.IsNull("a");
        }

        internal static bool ImaOgranicenja()
        {
            using (var c = Db.Open())
                return ImaOgranicenja(c, null);
        }

        // Šema posle OP_065: OP_TurnusStavka.JednomUPeriodu (stavka jednom u periodu).
        internal static bool ImaJednomUPeriodu(SqlConnection c, SqlTransaction tx)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_TurnusStavka', 'JednomUPeriodu') AS j").Rows[0].IsNull("j");
        }

        internal const string PorukaSemaOgranicenja = "Ograničenja i smena po izboru (dan ili noć) traže skriptu OP_061_Turnus_ogranicenja.sql.";

        // ---------- Šifarnik pravila ----------

        internal static DataTable PravilaMeseca()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ID, Naziv, BrojDana, BrojSmena, Opis, Aktivan FROM planiranje.OP_TurnusPraviloMesec ORDER BY Aktivan DESC, Naziv");
        }

        // Pocetak kao tekst „07:00“ (unos u tabeli); TrajanjeH u satima.
        // Bez OP_061 kolone varijanti su prazne.
        internal static DataTable PravilaDana()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ID, Naziv, Tip, CONVERT(varchar(5), Pocetak, 108) AS Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan, " +
                    (ImaOgranicenja(c, null) ? "VarijantaAID, VarijantaBID, Podrazumevana " : "CAST(NULL AS int) AS VarijantaAID, CAST(NULL AS int) AS VarijantaBID, CAST(NULL AS char(1)) AS Podrazumevana ") +
                    "FROM planiranje.OP_TurnusPraviloDan ORDER BY Aktivan DESC, Naziv");
        }

        // Sva pravila dana po ID, sa povezanim varijantama (za obrazac i provere).
        internal static Dictionary<int, PraviloDana> PravilaDanaPoId(SqlConnection c, SqlTransaction tx)
        {
            bool izbor = ImaOgranicenja(c, tx);
            var d = new Dictionary<int, PraviloDana>();
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan, " +
                (izbor ? "VarijantaAID, VarijantaBID, Podrazumevana " : "CAST(NULL AS int) AS VarijantaAID, CAST(NULL AS int) AS VarijantaBID, CAST(NULL AS char(1)) AS Podrazumevana ") +
                "FROM planiranje.OP_TurnusPraviloDan").Rows)
            {
                string pod = r.IsNull("Podrazumevana") ? "" : Convert.ToString(r["Podrazumevana"]).Trim();
                d[Convert.ToInt32(r["ID"])] = new PraviloDana
                {
                    ID = Convert.ToInt32(r["ID"]),
                    Naziv = Convert.ToString(r["Naziv"]),
                    Tip = Convert.ToString(r["Tip"]).Trim()[0],
                    Pocetak = r.IsNull("Pocetak") ? (TimeSpan?)null : (TimeSpan)r["Pocetak"],
                    TrajanjeH = r.IsNull("TrajanjeH") ? (decimal?)null : Convert.ToDecimal(r["TrajanjeH"]),
                    BrojDana = Convert.ToInt32(r["BrojDana"]),
                    Smena = Convert.ToBoolean(r["Smena"]),
                    Aktivan = Convert.ToBoolean(r["Aktivan"]),
                    VarijantaAID = r.IsNull("VarijantaAID") ? (int?)null : Convert.ToInt32(r["VarijantaAID"]),
                    VarijantaBID = r.IsNull("VarijantaBID") ? (int?)null : Convert.ToInt32(r["VarijantaBID"]),
                    Podrazumevana = pod.Length == 1 ? pod[0] : (char?)null
                };
            }
            TurnusStavke.PoveziVarijante(d);
            return d;
        }

        internal sealed class PraviloMeseca
        {
            internal int? ID;
            internal string Naziv;
            internal int BrojDana;
            internal int BrojSmena;
            internal string Opis;
            internal bool Aktivan = true;
        }

        // Novi i izmenjeni redovi u jednoj transakciji; naziv mora biti jedinstven.
        internal static void SacuvajPravilaMeseca(IList<PraviloMeseca> lista)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (PraviloMeseca p in lista)
                    {
                        ProveriNaziv(c, tx, "OP_TurnusPraviloMesec", p.Naziv, p.ID, "Mesečno pravilo");
                        object[] a = { "@n", p.Naziv, "@d", p.BrojDana, "@s", p.BrojSmena, "@o", (object)p.Opis, "@a", p.Aktivan, "@k", PlaniranjeDb.Korisnik, "@id", (object)p.ID };
                        if (p.ID.HasValue)
                        {
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TurnusPraviloMesec SET Naziv=@n, BrojDana=@d, BrojSmena=@s, Opis=@o, Aktivan=@a, " +
                                                               "Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", a))
                                if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Mesečno pravilo „" + p.Naziv + "“ više ne postoji (osvežite listu).");
                        }
                        else
                            Izvrsi(c, tx, "INSERT planiranje.OP_TurnusPraviloMesec (Naziv, BrojDana, BrojSmena, Opis, Aktivan, Izmenio, DatumIzmene) " +
                                          "VALUES (@n, @d, @s, @o, @a, @k, GETDATE())", a);
                    }
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Vraća broj turnusa kojima je obrazac dana ponovo izračunat (koriste izmenjeno pravilo).
        internal static int SacuvajPravilaDana(IList<PraviloDana> lista)
        {
            string napravljeno;
            return SacuvajPravilaDana(lista, out napravljeno);
        }

        // OP_077: novo pravilo tipa N (noćna), a nema aktivnog pravila tipa R – u istoj transakciji se pravi „Odmor iz noćne“ (R, ceo dan,
        // nije smena, 1 dan). napravljeno = naziv napravljenog pravila ili null.
        internal const string NazivOdmora = "Odmor iz noćne";

        internal static int SacuvajPravilaDana(IList<PraviloDana> lista, out string napravljeno)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int turnusa = SacuvajPravilaDana(c, tx, lista, out napravljeno);
                    tx.Commit();
                    return turnusa;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // U pozivaočevoj transakciji (bez COMMIT-a).
        internal static int SacuvajPravilaDana(SqlConnection c, SqlTransaction tx, IList<PraviloDana> lista, out string napravljeno)
        {
            napravljeno = null;
            bool izbor = ImaOgranicenja(c, tx);
            if (!izbor && lista.Any(x => x.Izbor)) throw new InvalidOperationException(PorukaSemaOgranicenja);
            string varijante = izbor ? ", VarijantaAID=@va, VarijantaBID=@vb, Podrazumevana=@pz" : "";
            lista = lista.ToList();
            if (lista.Any(x => x.ID <= 0 && x.Tip == 'N') && !lista.Any(x => x.Tip == TurnusStavke.OdmorIzNocne && x.Aktivan) &&
                Convert.ToInt32(Db.Table(c, tx, "SELECT COUNT(*) FROM planiranje.OP_TurnusPraviloDan WHERE Tip = 'R' AND Aktivan = 1").Rows[0][0]) == 0)
            {
                string naziv = NazivOdmora;
                if (Convert.ToInt32(Db.Table(c, tx, "SELECT COUNT(*) FROM planiranje.OP_TurnusPraviloDan WHERE Naziv = @n", "@n", naziv).Rows[0][0]) > 0 ||
                    lista.Any(x => string.Equals(x.Naziv, naziv, StringComparison.CurrentCultureIgnoreCase)))
                    naziv = NazivOdmora + " (R)";
                lista.Add(new PraviloDana { Naziv = naziv, Tip = TurnusStavke.OdmorIzNocne, BrojDana = 1, Smena = false, Aktivan = true,
                                            Opis = "Dan posle noćne (07–24), neradni; napravljeno uz noćnu" });
                napravljeno = naziv;
            }
            foreach (PraviloDana p in lista)
            {
                int? id = p.ID > 0 ? p.ID : (int?)null;
                ProveriNaziv(c, tx, "OP_TurnusPraviloDan", p.Naziv, id, "Pravilo dana");
                object[] a = { "@n", p.Naziv, "@t", p.Tip.ToString(), "@p", (object)p.Pocetak, "@h", (object)p.TrajanjeH, "@d", p.BrojDana, "@s", p.Smena,
                               "@op", (object)p.Opis, "@a", p.Aktivan, "@k", PlaniranjeDb.Korisnik, "@id", (object)id,
                               "@va", (object)p.VarijantaAID, "@vb", (object)p.VarijantaBID, "@pz", p.Podrazumevana.HasValue ? (object)p.Podrazumevana.Value.ToString() : null };
                if (id.HasValue)
                {
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TurnusPraviloDan SET Naziv=@n, Tip=@t, Pocetak=@p, TrajanjeH=@h, BrojDana=@d, Smena=@s, " +
                                                       "Opis=@op, Aktivan=@a, Izmenio=@k, DatumIzmene=GETDATE()" + varijante + " WHERE ID=@id", a))
                        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Pravilo dana „" + p.Naziv + "“ više ne postoji (osvežite listu).");
                }
                else
                    Izvrsi(c, tx, "INSERT planiranje.OP_TurnusPraviloDan (Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan, Izmenio, DatumIzmene" +
                                  (izbor ? ", VarijantaAID, VarijantaBID, Podrazumevana" : "") + ") " +
                                  "VALUES (@n, @t, @p, @h, @d, @s, @op, @a, @k, GETDATE()" + (izbor ? ", @va, @vb, @pz" : "") + ")", a);
            }
            // Varijante su pravila tipa D ili N (CHECK ne vidi drugi red): i kada se izmeni tip pravila koje je nečija varijanta.
            if (izbor)
            {
                DataTable lose = Db.Table(c, tx,
                    "SELECT i.Naziv, v.Naziv AS Varijanta FROM planiranje.OP_TurnusPraviloDan i " +
                    "JOIN planiranje.OP_TurnusPraviloDan v ON v.ID IN (i.VarijantaAID, i.VarijantaBID) WHERE i.Tip = 'I' AND v.Tip NOT IN ('D', 'N')");
                if (lose.Rows.Count > 0)
                    throw new InvalidOperationException("Varijanta smene po izboru mora biti dnevna ili noćna: " +
                        string.Join(", ", lose.Rows.Cast<DataRow>().Select(r => "„" + r["Naziv"] + "“ → „" + r["Varijanta"] + "“").ToArray()) + ".");
            }
            return PreracunajObrasce(c, tx, lista.Where(x => x.ID > 0).Select(x => x.ID).ToList());
        }

        // Turnusi koji koriste neko od pravila: obrazac dana i ostala polja starog modela ponovo iz stavki (TurnusStavke.Obrazac).
        private static int PreracunajObrasce(SqlConnection c, SqlTransaction tx, IList<int> pravila)
        {
            if (pravila.Count == 0) return 0;
            Dictionary<int, PraviloDana> sva = PravilaDanaPoId(c, tx);
            // I pravila čija je varijanta izmenjena (stavka po izboru = podrazumevana varijanta u obrascu).
            var izmenjena = new HashSet<int>(pravila);
            foreach (PraviloDana p in sva.Values)
                if (p.Izbor && ((p.VarijantaAID.HasValue && izmenjena.Contains(p.VarijantaAID.Value)) || (p.VarijantaBID.HasValue && izmenjena.Contains(p.VarijantaBID.Value))))
                    izmenjena.Add(p.ID);
            string lista = string.Join(",", izmenjena.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
            DataTable st = Db.Table(c, tx,
                "SELECT s.TurnusID, s.PraviloDanID, " + (ImaJednomUPeriodu(c, tx) ? "s.JednomUPeriodu" : "CAST(0 AS bit) AS JednomUPeriodu") + " FROM planiranje.OP_TurnusStavka s " +
                "WHERE s.TurnusID IN (SELECT x.TurnusID FROM planiranje.OP_TurnusStavka x WHERE x.PraviloDanID IN (" + lista + ")) ORDER BY s.TurnusID, s.RB");
            int broj = 0;
            foreach (var g in st.Rows.Cast<DataRow>().GroupBy(r => Convert.ToInt32(r["TurnusID"])))
            {
                List<PraviloDana> stavke = g.Select(r =>
                {
                    PraviloDana k = sva[Convert.ToInt32(r["PraviloDanID"])].Kopija();
                    k.JednomUPeriodu = Convert.ToBoolean(r["JednomUPeriodu"]);
                    return k;
                }).ToList();
                ObrazacIzStavki ob = TurnusStavke.Obrazac(stavke);
                Izvrsi(c, tx, "UPDATE planiranje.OP_Turnus SET Pocetak=@p, TrajanjeMin=@t, DanaRada=@r, DanaOdmora=@o, Nocna=@no, Obrazac=@ob, Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id",
                    "@p", ob.Pocetak, "@t", ob.TrajanjeMin, "@r", ob.DanaRada, "@o", ob.DanaOdmora, "@no", ob.Nocna, "@ob", (object)ob.Obrazac, "@k", PlaniranjeDb.Korisnik, "@id", g.Key);
                broj++;
            }
            return broj;
        }

        // Pravilo se ne briše (turnusi ga koriste), samo se deaktivira: ne nudi se za nove turnuse i stavke.
        internal static void DeaktivirajPraviloMeseca(int id)
        {
            using (var c = Db.Open())
                Izvrsi(c, null, "UPDATE planiranje.OP_TurnusPraviloMesec SET Aktivan = 0, Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        internal static void DeaktivirajPraviloDana(int id)
        {
            using (var c = Db.Open())
                Izvrsi(c, null, "UPDATE planiranje.OP_TurnusPraviloDan SET Aktivan = 0, Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        // ---------- Ograničenja ----------

        internal static DataTable Ogranicenja()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ID, Naziv, RTRIM(Tip) AS Tip, BrojSmena, BrojDana, Sati, Opis, Aktivan FROM planiranje.OP_TurnusOgranicenje ORDER BY Aktivan DESC, Naziv");
        }

        internal static void SacuvajOgranicenja(IList<OgranicenjeTurnusa> lista)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (!ImaOgranicenja(c, tx)) throw new InvalidOperationException(PorukaSemaOgranicenja);
                    foreach (OgranicenjeTurnusa o in lista)
                    {
                        int? id = o.ID > 0 ? o.ID : (int?)null;
                        ProveriNaziv(c, tx, "OP_TurnusOgranicenje", o.Naziv, id, "Ograničenje");
                        object[] a = { "@n", o.Naziv, "@t", o.Tip, "@s", (object)o.BrojSmena, "@d", (object)o.BrojDana, "@h", (object)o.Sati, "@op", (object)o.Opis,
                                       "@a", o.Aktivan, "@k", PlaniranjeDb.Korisnik, "@id", (object)id };
                        if (id.HasValue)
                        {
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TurnusOgranicenje SET Naziv=@n, Tip=@t, BrojSmena=@s, BrojDana=@d, Sati=@h, Opis=@op, Aktivan=@a, " +
                                                               "Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", a))
                                if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Ograničenje „" + o.Naziv + "“ više ne postoji (osvežite listu).");
                        }
                        else
                            Izvrsi(c, tx, "INSERT planiranje.OP_TurnusOgranicenje (Naziv, Tip, BrojSmena, BrojDana, Sati, Opis, Aktivan, Izmenio, DatumIzmene) " +
                                          "VALUES (@n, @t, @s, @d, @h, @op, @a, @k, GETDATE())", a);
                    }
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Ograničenje se ne briše (turnusi ga koriste), samo se deaktivira: ne nudi se za nove turnuse.
        internal static void DeaktivirajOgranicenje(int id)
        {
            using (var c = Db.Open())
                Izvrsi(c, null, "UPDATE planiranje.OP_TurnusOgranicenje SET Aktivan = 0, Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        // ID ograničenja koja važe za turnus.
        internal static List<int> OgranicenjaTurnusa(int turnusId)
        {
            var l = new List<int>();
            using (var c = Db.Open())
            {
                if (!ImaOgranicenja(c, null)) return l;
                foreach (DataRow r in Db.Table(c, null, "SELECT OgranicenjeID FROM planiranje.OP_TurnusOgranicenjeVeza WHERE TurnusID = @t", "@t", turnusId).Rows)
                    l.Add(Convert.ToInt32(r["OgranicenjeID"]));
            }
            return l;
        }

        private static void ProveriNaziv(SqlConnection c, SqlTransaction tx, string tabela, string naziv, int? id, string sta)
        {
            if (Db.Table(c, tx, "SELECT 1 AS x FROM planiranje." + tabela + " WHERE Naziv = @n AND (@id IS NULL OR ID <> @id)", "@n", naziv, "@id", (object)id).Rows.Count > 0)
                throw new InvalidOperationException(sta + " sa nazivom „" + naziv + "“ već postoji (i neaktivno). Izaberite drugi naziv.");
        }

        // ---------- Turnusi ----------

        // Lista turnusa: Grupa = naziv mesečnog pravila; Dodeljen = turnus ima neki radnik (OP_OsobljePlan.TurnusID ili stara dodela).
        internal static DataTable Svi()
        {
            using (var c = Db.Open())
            {
                bool pravila = ImaPravila(c, null);
                return Db.Table(c, null,
                    "SELECT t.ID, t.Naziv, " + (pravila ? "m.Naziv AS Grupa, t.MesecPraviloID, " : "CAST(NULL AS nvarchar(100)) AS Grupa, CAST(NULL AS int) AS MesecPraviloID, ") +
                    "t.Aktivan, t.Opis, CONVERT(varchar(5), t.Pocetak, 108) AS Pocetak, t.TrajanjeMin, t.DanaRada, t.DanaOdmora, t.Nocna, t.Obrazac, " +
                    (TurnusVrsteRepo.ImaVrste(c, null)
                        ? "CASE ISNULL(v.Vrsta, 'Redovni') WHEN 'NaPoziv' THEN N'Na poziv' WHEN 'Dezurstvo24h' THEN N'Dežurstvo 24h' ELSE N'Redovni' END AS Vrsta, "
                        : "N'Redovni' AS Vrsta, ") +
                    (pravila ? "(SELECT COUNT(*) FROM planiranje.OP_TurnusStavka s WHERE s.TurnusID = t.ID) AS BrojStavki, " : "0 AS BrojStavki, ") +
                    "CAST(CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_OsobljeTurnus ot WHERE ot.TurnusID = t.ID) " +
                    (pravila ? "OR EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan op WHERE op.TurnusID = t.ID) " : "") +
                    "THEN 1 ELSE 0 END AS bit) AS Dodeljen " +
                    "FROM planiranje.OP_Turnus t " + (pravila ? "LEFT JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID " : "") +
                    (TurnusVrsteRepo.ImaVrste(c, null) ? "LEFT JOIN planiranje.OP_TurnusVrsta v ON v.TurnusID = t.ID " : "") +
                    "ORDER BY t.Naziv");
            }
        }

        // ID pravila dana po RB.
        internal static List<int> Stavke(int turnusId)
        {
            return StavkeSaJednom(turnusId).Select(x => x.Key).ToList();
        }

        // ID pravila dana po RB i „jednom u periodu“ (OP_065; bez kolone – false).
        internal static List<KeyValuePair<int, bool>> StavkeSaJednom(int turnusId)
        {
            var l = new List<KeyValuePair<int, bool>>();
            using (var c = Db.Open())
            {
                bool j = ImaJednomUPeriodu(c, null);
                foreach (DataRow r in Db.Table(c, null, "SELECT PraviloDanID, " + (j ? "JednomUPeriodu" : "CAST(0 AS bit) AS JednomUPeriodu") +
                                                        " FROM planiranje.OP_TurnusStavka WHERE TurnusID = @t ORDER BY RB", "@t", turnusId).Rows)
                    l.Add(new KeyValuePair<int, bool>(Convert.ToInt32(r["PraviloDanID"]), Convert.ToBoolean(r["JednomUPeriodu"])));
            }
            return l;
        }

        // U jednoj transakciji OP_Turnus (naziv, opis, grupa i polja starog modela izračunata iz stavki, da postojeći generator smena
        // i dalje radi) i OP_TurnusStavka (RB 1…N: postojeći RB se menjaju, novi dodaju, višak – stavka uklonjena u editoru – briše).
        // ogranicenja = ID čekiranih ograničenja (null = veza se ne menja, npr. bez OP_061).
        // jednom = „jednom u periodu“ po stavci (OP_065; null = sve 0 / kolona ne postoji).
        // posle = dodatni upis u istoj transakciji (017: vrsta turnusa, TurnusVrsteRepo.SacuvajVrstu) sa ID-em turnusa.
        internal static int SacuvajTurnus(int? id, string naziv, string opis, bool aktivan, int? mesecPraviloId, IList<int> pravilaDana, ObrazacIzStavki ob, IList<int> ogranicenja,
                                          IList<bool> jednom = null, Action<SqlConnection, SqlTransaction, int> posle = null)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (!ImaPravila(c, tx)) throw new InvalidOperationException(PorukaSema);
                    ProveriNaziv(c, tx, "OP_Turnus", naziv, id, "Turnus");
                    object[] p = { "@n", naziv, "@op", (object)opis, "@a", aktivan, "@m", (object)mesecPraviloId, "@p", ob.Pocetak, "@t", ob.TrajanjeMin,
                                   "@r", ob.DanaRada, "@o", ob.DanaOdmora, "@no", ob.Nocna, "@ob", (object)ob.Obrazac, "@k", PlaniranjeDb.Korisnik, "@id", (object)id };
                    int turnusId;
                    if (id.HasValue)
                    {
                        using (var cmd = Db.Command(c, tx,
                            "UPDATE planiranje.OP_Turnus SET Naziv=@n, Opis=@op, Aktivan=@a, MesecPraviloID=@m, Pocetak=@p, TrajanjeMin=@t, DanaRada=@r, DanaOdmora=@o, " +
                            "Nocna=@no, Obrazac=@ob, Izmenio=@k, DatumIzmene=GETDATE() WHERE ID=@id", p))
                            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Turnus više ne postoji (osvežite listu).");
                        turnusId = id.Value;
                    }
                    else
                        using (var cmd = Db.Command(c, tx,
                            "INSERT planiranje.OP_Turnus (Naziv, Opis, Aktivan, MesecPraviloID, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna, Obrazac, Izmenio, DatumIzmene) " +
                            "VALUES (@n, @op, @a, @m, @p, @t, @r, @o, @no, @ob, @k, GETDATE()); SELECT CAST(SCOPE_IDENTITY() AS int);", p))
                            turnusId = Convert.ToInt32(cmd.ExecuteScalar());
                    bool imaJednom = ImaJednomUPeriodu(c, tx);
                    if (!imaJednom && jednom != null && jednom.Any(x => x))
                        throw new InvalidOperationException("Stavka „jednom u periodu“ traži skriptu OP_065_Turnus_period_i_zahtevi.sql.");
                    for (int i = 0; i < pravilaDana.Count; i++)
                        if (imaJednom)
                            Izvrsi(c, tx,
                                "IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka WHERE TurnusID=@id AND RB=@rb) " +
                                "UPDATE planiranje.OP_TurnusStavka SET PraviloDanID=@pd, JednomUPeriodu=@j WHERE TurnusID=@id AND RB=@rb " +
                                "ELSE INSERT planiranje.OP_TurnusStavka (TurnusID, RB, PraviloDanID, JednomUPeriodu) VALUES (@id, @rb, @pd, @j)",
                                "@id", turnusId, "@rb", i + 1, "@pd", pravilaDana[i], "@j", jednom != null && i < jednom.Count && jednom[i]);
                        else
                            Izvrsi(c, tx,
                                "IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka WHERE TurnusID=@id AND RB=@rb) " +
                                "UPDATE planiranje.OP_TurnusStavka SET PraviloDanID=@pd WHERE TurnusID=@id AND RB=@rb " +
                                "ELSE INSERT planiranje.OP_TurnusStavka (TurnusID, RB, PraviloDanID) VALUES (@id, @rb, @pd)",
                                "@id", turnusId, "@rb", i + 1, "@pd", pravilaDana[i]);
                    Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusStavka WHERE TurnusID=@id AND RB > @n", "@id", turnusId, "@n", pravilaDana.Count);
                    // Ograničenja koja važe: odčekirana se uklanjaju iz veze, nova dodaju (šifarnik ograničenja se ne menja).
                    if (ogranicenja != null && ImaOgranicenja(c, tx))
                    {
                        var ostaju = new HashSet<int>(ogranicenja);
                        foreach (DataRow r in Db.Table(c, tx, "SELECT OgranicenjeID FROM planiranje.OP_TurnusOgranicenjeVeza WHERE TurnusID=@id", "@id", turnusId).Rows)
                        {
                            int o = Convert.ToInt32(r["OgranicenjeID"]);
                            if (!ostaju.Remove(o))
                                Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusOgranicenjeVeza WHERE TurnusID=@id AND OgranicenjeID=@o", "@id", turnusId, "@o", o);
                        }
                        foreach (int o in ostaju)
                            Izvrsi(c, tx, "INSERT planiranje.OP_TurnusOgranicenjeVeza (TurnusID, OgranicenjeID) VALUES (@id, @o)", "@id", turnusId, "@o", o);
                    }
                    if (posle != null) posle(c, tx, turnusId);
                    tx.Commit();
                    return turnusId;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Turnus se ne briše (radnici i smene ga čuvaju); samo se deaktivira i ne nudi se za nove dodele.
        internal static void Deaktiviraj(int id)
        {
            using (var c = Db.Open())
                Izvrsi(c, null, "UPDATE planiranje.OP_Turnus SET Aktivan = 0 WHERE ID=@id", "@id", id);
        }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (var cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
        }

        // Turnus po obrascu sa datom oznakom (uvoz iz Excela traži „D,N,-,-“).
        internal static int? SaObrascem(string obrazac)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT TOP 1 ID FROM planiranje.OP_Turnus WHERE Obrazac = @o AND Aktivan = 1 ORDER BY ID", "@o", obrazac);
                return t.Rows.Count == 0 ? (int?)null : Convert.ToInt32(t.Rows[0]["ID"]);
            }
        }

        // Uvoz iz Excela: svi zaposleni (ime „Prezime Ime“ kao u Delavci), uloge i matična stanica iz OP_OsobljePlan.
        internal static DataTable OsobeZaUvoz()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT o.DeSifra, o.Naziv, p.MaticnaStanicaID, s.Naziv AS Stanica, CAST(ISNULL(p.Aktivan, 0) AS bit) AS Aktivan, " +
                    "CAST(ISNULL(p.Masinovodja, 0) AS bit) AS Masinovodja, CAST(ISNULL(p.PomocnikMasinovodje, 0) AS bit) AS Pomocnik " +
                    "FROM planiranje.OP_vOsoblje o LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = o.DeSifra " +
                    "LEFT JOIN planiranje.OP_Stanice s ON s.ID = p.MaticnaStanicaID ORDER BY o.Naziv");
        }

        // Uvoz: poznavanje serija po radniku (OP_OsobljeLokomotiva, LokomotivaID = ID serije) i dizel serije za „sve dizel serije“.
        internal static DataTable SerijeOsoba()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT k.DeSifra, RTRIM(s.Oznaka) AS Oznaka FROM planiranje.OP_OsobljeLokomotiva k JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = k.LokomotivaID " +
                    "WHERE k.VaziDo IS NULL OR k.VaziDo >= CAST(GETDATE() AS date) " +
                    "UNION ALL SELECT NULL, RTRIM(Oznaka) FROM planiranje.OP_SerijeLokomotiva WHERE VrstaVuce = 'D' AND Aktivna = 1");
        }

        // Važeće dodele svih radnika (za uvoz: da li radnik već ima isti turnus u istoj fazi).
        internal static DataTable OtvoreneDodele()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ot.ID, ot.DeSifra, ot.TurnusID, ot.[Od], ot.[Do], t.Obrazac FROM planiranje.OP_OsobljeTurnus ot JOIN planiranje.OP_Turnus t ON t.ID = ot.TurnusID " +
                    "WHERE ot.[Do] IS NULL OR ot.[Do] >= CAST(GETDATE() AS date)");
        }

        internal static DataTable DodeleOsobe(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ot.ID, ot.DeSifra, ot.TurnusID, t.Naziv AS Turnus, ot.[Od], ot.[Do] FROM planiranje.OP_OsobljeTurnus ot " +
                    "JOIN planiranje.OP_Turnus t ON t.ID = ot.TurnusID WHERE ot.DeSifra=@d ORDER BY ot.[Od] DESC",
                    "@d", deSifra);
        }

        // Nova dodela zatvara prethodnu otvorenu, da osoba nema dva turnusa istog dana.
        internal static void Dodeli(int deSifra, int turnusId, DateTime od, DateTime? doDatuma)
        {
            OsobljeRepo.ObezbediPlan(deSifra);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    using (var cmd = Db.Command(c, tx,
                        "UPDATE planiranje.OP_OsobljeTurnus SET [Do]=@pre WHERE DeSifra=@d AND [Do] IS NULL AND [Od] < @od",
                        "@pre", od.AddDays(-1), "@d", deSifra, "@od", od))
                        cmd.ExecuteNonQuery();
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_OsobljeTurnus (DeSifra, TurnusID, [Od], [Do]) VALUES (@d, @t, @od, @do)",
                        "@d", deSifra, "@t", turnusId, "@od", od, "@do", (object)doDatuma))
                        cmd.ExecuteNonQuery();
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Pravilo 8.8: smene iz turnusa; ručno unete (Izvor = RUCNO) se ne prepisuju.
        internal static int GenerisiSmene(DateTime od, DateTime doDatuma, IList<int> osobe)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int upisano = GenerisiSmene(c, tx, od, doDatuma, osobe);
                    tx.Commit();
                    return upisano;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Isto u postojećoj transakciji (npr. „Vrati na turnus“ na gantogramu osoblja, posle brisanja ručne smene).
        internal static int GenerisiSmene(SqlConnection c, SqlTransaction tx, DateTime od, DateTime doDatuma, IList<int> osobe)
        {
            int upisano = 0;
            DataTable dodele = Db.Table(c, tx,
                "SELECT ot.DeSifra, ot.[Od] AS DodelaOd, ot.[Do] AS DodelaDo, t.Pocetak, t.TrajanjeMin, t.DanaRada, t.DanaOdmora, t.Nocna, t.Obrazac " +
                "FROM planiranje.OP_OsobljeTurnus ot JOIN planiranje.OP_Turnus t ON t.ID = ot.TurnusID " +
                "WHERE ot.[Od] <= @do AND (ot.[Do] IS NULL OR ot.[Do] >= @od)",
                "@od", od, "@do", doDatuma);
            var izabrani = osobe == null ? null : new HashSet<int>(osobe);
            foreach (DataRow r in dodele.Rows)
            {
                int osoba = Convert.ToInt32(r["DeSifra"]);
                if (izabrani != null && !izabrani.Contains(osoba)) continue;
                var turnus = new TurnusPodaci
                {
                    Pocetak = (TimeSpan)r["Pocetak"],
                    TrajanjeMin = Convert.ToInt32(r["TrajanjeMin"]),
                    DanaRada = Convert.ToInt32(r["DanaRada"]),
                    DanaOdmora = Convert.ToInt32(r["DanaOdmora"]),
                    Nocna = Convert.ToBoolean(r["Nocna"]),
                    Obrazac = r.IsNull("Obrazac") ? null : Convert.ToString(r["Obrazac"]).Trim()
                };
                DateTime dodelaOd = Convert.ToDateTime(r["DodelaOd"]);
                DateTime? dodelaDo = r.IsNull("DodelaDo") ? (DateTime?)null : Convert.ToDateTime(r["DodelaDo"]);
                foreach (SmenaDana s in Turnusi.Smene(turnus, dodelaOd, dodelaDo, od, doDatuma))
                {
                    using (var cmd = Db.Command(c, tx,
                        "IF EXISTS (SELECT 1 FROM planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat) " +
                        "UPDATE planiranje.OP_Smena SET Vrsta=@v, [Od]=@od, [Do]=@do, Izmenio=@k WHERE DeSifra=@d AND Datum=@dat AND Izvor <> N'RUCNO' " +
                        "ELSE INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, Izmenio) VALUES (@d, @dat, @v, @od, @do, N'TURNUS', @k)",
                        "@d", osoba, "@dat", s.Datum, "@v", s.Vrsta, "@od", (object)s.Od, "@do", (object)s.Do, "@k", PlaniranjeDb.Korisnik))
                        upisano += cmd.ExecuteNonQuery();
                }
            }
            return upisano;
        }
    }
}
