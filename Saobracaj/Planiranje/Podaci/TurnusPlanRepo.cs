using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Turnus sa stavkama (povezane varijante), mesečnim pravilom i ograničenjima.
    internal sealed class TurnusDef
    {
        internal int ID;
        internal string Naziv;
        internal bool Aktivan;
        // Stavke kako se koriste u planu: šablon perioda (OP_065; turnus bez stavke „jednom u periodu“ = osnovne stavke).
        internal List<PraviloDana> Stavke = new List<PraviloDana>();
        // Stavke turnusa redom (OP_TurnusStavka, Redni = 1…N, JednomUPeriodu).
        internal List<PraviloDana> Osnovne = new List<PraviloDana>();
        internal int? MesecDana;
        internal int? MesecSmena;
        internal List<OgranicenjeTurnusa> Ogranicenja = new List<OgranicenjeTurnusa>();
        // OP_066: turnus sa blokom „kod kuće“ (stavka jednom + stavke koje se ponavljaju): Stavke = osnovni ciklus (bez bloka), a plan daje
        // simulacija po kalendarskom mesecu (Pravila\KodKuce.cs) – jedan pun blok po mesecu, početak dan posle noćne.
        internal bool JeKodKuce;
        internal int Ciklus { get { return TurnusStavke.CiklusDana(Stavke); } }
        // 017 (OP_081): vrsta turnusa (Redovni / Na poziv / Dežurstvo 24h) i parametri odmora.
        internal VrstaTurnusa Vrsta = new VrstaTurnusa();
    }

    // Aktivan radnik grupe (OP_OsobljePlan): matične stanice ili OJ (OP_077).
    internal sealed class RadnikTurnusa
    {
        internal int DeSifra;
        internal string Naziv;
        internal int? TurnusID;
        internal int? Pomak;
        internal int? MaticnaID;        // OP_077: matična stanica radnika (upisuje se u OP_TurnusPlanDan.MaticnaStanicaID)
        internal int? OJID;             // OP_077: OJ radnika (upisuje se u OP_TurnusPlanDan.OJStanicaID)
        internal char Grupa = 'M';      // OP_077: grupa u kojoj je radnik generisan (OP_OsobljePlan.TurnusGrupa; NULL = 'M')
        internal int? Zvanje;           // 020 (D): šifra radnog mesta (dbo.Delavci.DeSifDelMes → dbo.DelovnaMesta) – filter prikaza po zvanju
    }

    // OP_077: grupa generisanja plana – po matičnoj stanici ('M') ili po organizacionoj jedinici ('O', OP_OsobljePlan.OJStanicaID).
    // U kodu je grupa jedan ceo broj (ključ): stanica za matičnu, −stanica za OJ (ID stanice je uvek pozitivan). Datum početka grupe je u
    // OP_TurnusStanica (Vrsta, MaticnaStanicaID). Radnik ima jedan plan: grupa u kojoj je poslednji put generisan je OP_OsobljePlan.TurnusGrupa.
    internal static class GrupaTurnusa
    {
        internal const char Maticna = 'M', OJ = 'O';
        internal static int Kljuc(char vrsta, int stanica) { return vrsta == OJ ? -Math.Abs(stanica) : Math.Abs(stanica); }
        internal static char Vrsta(int kljuc) { return kljuc < 0 ? OJ : Maticna; }
        internal static int Stanica(int kljuc) { return Math.Abs(kljuc); }
        // Kolona OP_OsobljePlan po kojoj radnik pripada grupi.
        internal static string Kolona(int kljuc) { return kljuc < 0 ? "OJStanicaID" : "MaticnaStanicaID"; }
        internal static string NazivVrste(char vrsta) { return vrsta == OJ ? "OJ" : "matična stanica"; }
        // SQL (alias p = OP_OsobljePlan): stanica grupe radnika i spoj sa datumom početka grupe (ts).
        internal const string SqlStanica = "CASE WHEN p.TurnusGrupa = 'O' THEN p.OJStanicaID ELSE p.MaticnaStanicaID END";
        internal const string SqlJoin = "LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.Vrsta = ISNULL(p.TurnusGrupa, 'M') AND ts.MaticnaStanicaID = " +
                                        "(CASE WHEN p.TurnusGrupa = 'O' THEN p.OJStanicaID ELSE p.MaticnaStanicaID END) ";
        // Ključ grupe radnika iz reda (kolone TurnusGrupa, MaticnaStanicaID, OJStanicaID); null kada stanica grupe nije uneta.
        internal static int? KljucRadnika(DataRow r)
        {
            bool oj = !r.IsNull("TurnusGrupa") && Convert.ToString(r["TurnusGrupa"]).Trim() == "O";
            string kol = oj ? "OJStanicaID" : "MaticnaStanicaID";
            return r.IsNull(kol) ? (int?)null : Kljuc(oj ? OJ : Maticna, Convert.ToInt32(r[kol]));
        }
    }

    // Red planiranje.OP_TurnusPlanDan (uz tip i „broji se“ pravila dana).
    internal sealed class DanPlana
    {
        internal int ID;
        internal int DeSifra;
        internal DateTime Datum;
        internal int TurnusID;
        internal int StavkaRB;
        internal int PraviloDanID;
        internal char? Varijanta;
        internal char Tip;
        internal DateTime? Od;
        internal DateTime? Do;
        internal char Status;
        internal char Uloga;
        internal string Izmenio;
        internal DateTime? DatumIzmene;
        internal string Napomena;
        internal int? StanicaID;
        internal char PraviloTip;       // tip pravila dana (I = smena po izboru)
        internal bool PraviloBroji;     // pravilo se broji kao smena (Smena = 1 ili tip I)
        internal string Odsustvo;       // OP_064: GO/SD/LP/BO/OS/IL/IP – radnik taj dan ne radi (sadržaj turnusa ostaje u redu)
        internal int? OJStanicaID;      // OP_077: OJ radnika u trenutku generisanja (pregled po OJ)
        // 015 (OP_080): dan zaključan odobrenim zahtevom (planiranje.OP_vTurnusPlanDanZakljucan). Menja ga samo naknadno odbijanje zahteva
        // (procedura); generator i preračun ga preskaču, ručne izmene se odbijaju porukom ZakljucanPoruka.
        internal string ZakljucanVrsta;     // 'odsustvo' | 'turnus'
        internal int? ZakljucanZahtevID;
        internal string ZakljucanPoruka;    // „Dan je zaključan: odobren zahtev #N (nadređeni Ime Prezime). Menja se samo naknadnim odbijanjem zahteva.“
        internal bool Zakljucan { get { return ZakljucanPoruka != null; } }

        // Odrađena / planirana smena: dnevna ili noćna sa vremenom (prvi dan stavke), pravilo se broji, radnik nije odsutan.
        internal bool JeSmena { get { return PraviloBroji && (Tip == 'D' || Tip == 'N') && Od.HasValue && Do.HasValue && Odsustvo == null; } }
        // Sadržaj dana ima smenu (bez obzira na odsustvo): dnevna / noćna sa vremenom.
        internal bool ImaSmenu { get { return (Tip == 'D' || Tip == 'N') && Od.HasValue && Do.HasValue; } }
        internal string Tekst { get { return Odsustvo != null && Status != TurnusPlan.Otkazano ? TurnusPlan.NazivOdsustva(Odsustvo) : TurnusPlan.Tekst(Tip, PraviloTip, Varijanta, Status, Od, Do); } }
    }

    // Stanica za combo na tabu Generisanje (OP_077: grupa po matičnoj stanici ili po OJ).
    internal sealed class StanicaTurnusa
    {
        internal char Vrsta = GrupaTurnusa.Maticna;
        internal int Kljuc { get { return GrupaTurnusa.Kljuc(Vrsta, ID); } }
        internal int ID;
        internal string Naziv;
        internal DateTime? DatumPocetka;
        internal int Radnika;
        internal int SaTurnusom;
        public override string ToString() { return Naziv + " (" + SaTurnusom + " / " + Radnika + " sa turnusom)"; }
    }

    // Promene plana jedne stanice (proba pre potvrde i rezultat upisa).
    internal sealed class PromenePlana
    {
        internal sealed class Stavka
        {
            internal DanPlana Postojeci;    // null = novi red
            internal int DeSifra;
            internal DateTime Datum;
            internal int TurnusID;
            internal GenerisanDan Gen;      // null = brisanje
            internal int? StanicaID;        // OP_077: matična stanica radnika (OP_TurnusPlanDan.MaticnaStanicaID)
            internal int? OJStanicaID;      // OP_077: OJ radnika
        }

        internal readonly List<Stavka> Novi = new List<Stavka>();
        internal readonly List<Stavka> Izmene = new List<Stavka>();
        internal readonly List<Stavka> Brisanje = new List<Stavka>();
        internal readonly Dictionary<int, int> NoviPomaci = new Dictionary<int, int>();   // DeSifra → pomak koji se upisuje
        internal bool PrvoGenerisanje;
        internal DateTime Od, DoIskljucivo;
        internal int Radnika;
        internal int SmenaUpisano, SmenaObrisano, SmenaPreskoceno;   // OP_Smena: RUCNO / stari TURNUS na istom danu se ne diraju
        internal readonly List<string> RucnaNaOdsustvu = new List<string>();   // OP_064: ručna smena na dan odsustva (ne dira se – sukob)
        internal int Odsutnih;          // novi / izmenjeni redovi sa oznakom odsustva
        internal readonly List<string> UpozorenjaKodKuce = new List<string>();   // OP_066: radnik i mesec bez dozvoljenog početka bloka kod kuće
        internal readonly List<string> Potvrdjeni = new List<string>();          // OP_066: potvrđeni (V) dani koje preračun preskače
        // OP_077: radnici grupe (posle generisanja TurnusGrupa = vrsta grupe) i radnici već generisani u drugoj grupi (upozorenje pre generisanja).
        internal readonly List<int> RadniciGrupe = new List<int>();
        internal readonly List<string> IzDrugeGrupe = new List<string>();
        internal readonly List<int> PreuzetiRadnici = new List<int>();

        internal int Promena { get { return Novi.Count + Izmene.Count + Brisanje.Count; } }
        internal int Prepisuje { get { return Izmene.Count + Brisanje.Count; } }
    }

    // Plan turnusa po radniku i danu (OP_062): generisanje po matičnoj stanici, izmene sa forme (istorija) i smene u OP_Smena.
    //  - Generator piše samo nedostajuće dane i prepisuje samo redove Datum >= danas, PromenioUloga = G, Status = P.
    //  - OP_Smena: iz redova sa Status <> X i tipom D/N sa vremenom (Izvor = TURNUS, PlanDanID); menja / briše se samo smena
    //    Izvor = TURNUS sa tim PlanDanID. RUCNO i stari TURNUS bez PlanDanID na istom danu ostaju (UX_OP_Smena: jedna smena po danu).
    internal static partial class TurnusPlanRepo
    {
        internal const string PorukaSema = "Generisanje plana turnusa traži skripte OP_062_Turnus_generisanje.sql (OP_TurnusStanica, OP_TurnusPlanDan), OP_064_Turnus_odsustva.sql (odsustva) i OP_077_Turnus_odmor_iz_nocne_i_OJ.sql (grupe matična / OJ).";
        private const string Kolone =
            "pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID, pd.Varijanta, pd.Tip, pd.[Od], pd.[Do], pd.Status, pd.PromenioUloga, " +
            "pd.Izmenio, pd.DatumIzmene, pd.Napomena, pd.MaticnaStanicaID, pd.Odsustvo, pd.OJStanicaID, r.Tip AS PraviloTip, CAST(CASE WHEN r.Smena = 1 OR r.Tip = 'I' THEN 1 ELSE 0 END AS bit) AS PraviloBroji ";

        internal static bool ImaPlan(SqlConnection c, SqlTransaction tx)
        {
            DataRow r = Db.Table(c, tx,
                "SELECT OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') AS p, OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') AS s, " +
                "COL_LENGTH('planiranje.OP_OsobljePlan', 'TurnusPomak') AS o, COL_LENGTH('planiranje.OP_Smena', 'PlanDanID') AS m, " +
                "COL_LENGTH('planiranje.OP_TurnusPlanDan', 'Odsustvo') AS a, OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') AS v, " +
                "COL_LENGTH('planiranje.OP_TurnusStanica', 'Vrsta') AS g, COL_LENGTH('planiranje.OP_OsobljePlan', 'TurnusGrupa') AS tg, COL_LENGTH('planiranje.OP_TurnusPlanDan', 'OJStanicaID') AS oj").Rows[0];
            return !r.IsNull("p") && !r.IsNull("s") && !r.IsNull("o") && !r.IsNull("m") && !r.IsNull("a") && !r.IsNull("v") && !r.IsNull("g") && !r.IsNull("tg") && !r.IsNull("oj");
        }

        internal static bool ImaPlan()
        {
            using (var c = Db.Open())
                return ImaPlan(c, null);
        }

        // Prvi dan tekućeg meseca i prvi dan posle sledećeg meseca.
        internal static DateTime PrviTekuceg(DateTime danas) { return new DateTime(danas.Year, danas.Month, 1); }
        internal static DateTime KrajSledeceg(DateTime danas) { return PrviTekuceg(danas).AddMonths(2); }

        // ---------- Čitanje ----------

        // Stanice sa bar jednim aktivnim radnikom (OP_OsobljePlan.MaticnaStanicaID, a za OJ OP_OsobljePlan.OJStanicaID) i datum početka grupe ako ga ima.
        internal static List<StanicaTurnusa> Stanice() { return Stanice(GrupaTurnusa.Maticna); }

        internal static List<StanicaTurnusa> Stanice(char vrsta)
        {
            string kol = GrupaTurnusa.Kolona(GrupaTurnusa.Kljuc(vrsta, 1));
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT s.ID, s.Naziv, ts.DatumPocetka, COUNT(*) AS Radnika, SUM(CASE WHEN p.TurnusID IS NOT NULL THEN 1 ELSE 0 END) AS SaTurnusom " +
                    "FROM planiranje.OP_OsobljePlan p JOIN planiranje.OP_Stanice s ON s.ID = p." + kol + " " +
                    "LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.Vrsta = @v AND ts.MaticnaStanicaID = s.ID " +
                    "WHERE p.Aktivan = 1 GROUP BY s.ID, s.Naziv, ts.DatumPocetka ORDER BY s.Naziv", "@v", vrsta.ToString()).Rows.Cast<DataRow>()
                    .Select(r => new StanicaTurnusa
                    {
                        Vrsta = vrsta, ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]),
                        DatumPocetka = r.IsNull("DatumPocetka") ? (DateTime?)null : Convert.ToDateTime(r["DatumPocetka"]),
                        Radnika = Convert.ToInt32(r["Radnika"]), SaTurnusom = Convert.ToInt32(r["SaTurnusom"])
                    }).ToList();
        }

        // stanicaId = ključ grupe (GrupaTurnusa: stanica za matičnu, −stanica za OJ).
        internal static DateTime? DatumPocetka(SqlConnection c, SqlTransaction tx, int stanicaId)
        {
            DataTable t = Db.Table(c, tx, "SELECT DatumPocetka FROM planiranje.OP_TurnusStanica WHERE Vrsta = @v AND MaticnaStanicaID = @s",
                                   "@v", GrupaTurnusa.Vrsta(stanicaId).ToString(), "@s", GrupaTurnusa.Stanica(stanicaId));
            return t.Rows.Count == 0 ? (DateTime?)null : Convert.ToDateTime(t.Rows[0]["DatumPocetka"]);
        }

        // Svi turnusi sa stavkama, mesečnim pravilom i ograničenjima.
        internal static Dictionary<int, TurnusDef> Turnusi(SqlConnection c, SqlTransaction tx)
        {
            Dictionary<int, PraviloDana> pravila = TurnusiRepo.PravilaDanaPoId(c, tx);
            var d = new Dictionary<int, TurnusDef>();
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT t.ID, t.Naziv, t.Aktivan, m.BrojDana, m.BrojSmena FROM planiranje.OP_Turnus t " +
                "LEFT JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID").Rows)
                d[Convert.ToInt32(r["ID"])] = new TurnusDef
                {
                    ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]), Aktivan = Convert.ToBoolean(r["Aktivan"]),
                    MesecDana = r.IsNull("BrojDana") ? (int?)null : Convert.ToInt32(r["BrojDana"]),
                    MesecSmena = r.IsNull("BrojSmena") ? (int?)null : Convert.ToInt32(r["BrojSmena"])
                };
            TurnusDef t;
            bool jednom = TurnusiRepo.ImaJednomUPeriodu(c, tx);
            foreach (DataRow r in Db.Table(c, tx, "SELECT TurnusID, PraviloDanID, " + (jednom ? "JednomUPeriodu" : "CAST(0 AS bit) AS JednomUPeriodu") +
                                                  " FROM planiranje.OP_TurnusStavka ORDER BY TurnusID, RB").Rows)
            {
                PraviloDana p;
                if (d.TryGetValue(Convert.ToInt32(r["TurnusID"]), out t) && pravila.TryGetValue(Convert.ToInt32(r["PraviloDanID"]), out p))
                {
                    PraviloDana k = p.Kopija();
                    k.Redni = t.Osnovne.Count + 1;
                    k.JednomUPeriodu = Convert.ToBoolean(r["JednomUPeriodu"]);
                    t.Osnovne.Add(k);
                }
            }
            foreach (TurnusDef x in d.Values)
            {
                x.JeKodKuce = KodKuce.Vazi(x.Osnovne);
                x.Stavke = x.JeKodKuce ? KodKuce.Ciklus(x.Osnovne) : TurnusStavke.SablonPerioda(x.Osnovne, x.MesecDana);
            }
            if (TurnusiRepo.ImaOgranicenja(c, tx))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT v.TurnusID, o.ID, o.Naziv, RTRIM(o.Tip) AS Tip, o.BrojSmena, o.BrojDana, o.Sati, o.Aktivan FROM planiranje.OP_TurnusOgranicenjeVeza v " +
                    "JOIN planiranje.OP_TurnusOgranicenje o ON o.ID = v.OgranicenjeID").Rows)
                    if (d.TryGetValue(Convert.ToInt32(r["TurnusID"]), out t))
                        t.Ogranicenja.Add(new OgranicenjeTurnusa
                        {
                            ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]), Tip = Convert.ToString(r["Tip"]),
                            BrojSmena = r.IsNull("BrojSmena") ? (int?)null : Convert.ToInt32(r["BrojSmena"]),
                            BrojDana = r.IsNull("BrojDana") ? (int?)null : Convert.ToInt32(r["BrojDana"]),
                            Sati = r.IsNull("Sati") ? (decimal?)null : Convert.ToDecimal(r["Sati"]), Aktivan = Convert.ToBoolean(r["Aktivan"])
                        });
            foreach (var v in TurnusVrsteRepo.Vrste(c, tx))
                if (d.TryGetValue(v.Key, out t)) t.Vrsta = v.Value;
            return d;
        }

        // Aktivni radnici grupe (ključ: matična stanica ili −OJ; svi; turnus i pomak mogu biti prazni).
        internal static List<RadnikTurnusa> Radnici(SqlConnection c, SqlTransaction tx, int stanicaId)
        {
            return Db.Table(c, tx,
                "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, p.TurnusID, p.TurnusPomak, p.MaticnaStanicaID, p.OJStanicaID, p.TurnusGrupa, d.DeSifDelMes " +
                "FROM planiranje.OP_OsobljePlan p JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra WHERE p.Aktivan = 1 AND p." + GrupaTurnusa.Kolona(stanicaId) + " = @s",
                "@s", GrupaTurnusa.Stanica(stanicaId)).Rows.Cast<DataRow>()
                .Select(r => new RadnikTurnusa
                {
                    DeSifra = Convert.ToInt32(r["DeSifra"]), Naziv = Convert.ToString(r["Naziv"]),
                    TurnusID = r.IsNull("TurnusID") ? (int?)null : Convert.ToInt32(r["TurnusID"]),
                    Pomak = r.IsNull("TurnusPomak") ? (int?)null : Convert.ToInt32(r["TurnusPomak"]),
                    MaticnaID = r.IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(r["MaticnaStanicaID"]),
                    OJID = r.IsNull("OJStanicaID") ? (int?)null : Convert.ToInt32(r["OJStanicaID"]),
                    Grupa = !r.IsNull("TurnusGrupa") && Convert.ToString(r["TurnusGrupa"]).Trim() == "O" ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna,
                    Zvanje = ZvanjeOsoblja.Sifra(r["DeSifDelMes"])
                }).ToList();
        }

        private static DanPlana Dan(DataRow r)
        {
            string v = r.IsNull("Varijanta") ? "" : Convert.ToString(r["Varijanta"]).Trim();
            return new DanPlana
            {
                ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]), Datum = Convert.ToDateTime(r["Datum"]).Date,
                TurnusID = Convert.ToInt32(r["TurnusID"]), StavkaRB = Convert.ToInt32(r["StavkaRB"]), PraviloDanID = Convert.ToInt32(r["PraviloDanID"]),
                Varijanta = v.Length == 1 ? v[0] : (char?)null, Tip = Convert.ToString(r["Tip"]).Trim()[0],
                Od = r.IsNull("Od") ? (DateTime?)null : Convert.ToDateTime(r["Od"]), Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]),
                Status = Convert.ToString(r["Status"]).Trim()[0], Uloga = Convert.ToString(r["PromenioUloga"]).Trim()[0],
                Izmenio = r.IsNull("Izmenio") ? null : Convert.ToString(r["Izmenio"]),
                DatumIzmene = r.IsNull("DatumIzmene") ? (DateTime?)null : Convert.ToDateTime(r["DatumIzmene"]),
                Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                StanicaID = r.IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(r["MaticnaStanicaID"]),
                PraviloTip = Convert.ToString(r["PraviloTip"]).Trim()[0], PraviloBroji = Convert.ToBoolean(r["PraviloBroji"]),
                Odsustvo = r.IsNull("Odsustvo") ? null : Convert.ToString(r["Odsustvo"]).Trim(),
                OJStanicaID = r.IsNull("OJStanicaID") ? (int?)null : Convert.ToInt32(r["OJStanicaID"]),
                ZakljucanVrsta = !r.Table.Columns.Contains("ZkPoruka") || r.IsNull("ZkPoruka") ? null : Convert.ToString(r["ZkVrsta"]),
                ZakljucanZahtevID = !r.Table.Columns.Contains("ZkPoruka") || r.IsNull("ZkPoruka") ? (int?)null : Convert.ToInt32(r["ZkZahtevID"]),
                ZakljucanPoruka = !r.Table.Columns.Contains("ZkPoruka") || r.IsNull("ZkPoruka") ? null : Convert.ToString(r["ZkPoruka"])
            };
        }

        // Redovi plana po uslovu (pd = OP_TurnusPlanDan, r = pravilo dana). 015: uz aktivno zaključavanje dana (OP_080), ako postoji.
        private static List<DanPlana> Dani(SqlConnection c, SqlTransaction tx, string uslov, params object[] args)
        {
            bool zk = ImaZakljucavanje(c, tx);
            return Db.Table(c, tx, "SELECT " + Kolone +
                                   (zk ? ", zk.ZahtevVrsta AS ZkVrsta, zk.ZahtevID AS ZkZahtevID, zk.Poruka AS ZkPoruka " : "") +
                                   "FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = pd.PraviloDanID " +
                                   (zk ? "LEFT JOIN planiranje.OP_vTurnusPlanDanZakljucan zk ON zk.DeSifra = pd.DeSifra AND zk.Datum = pd.Datum " : "") +
                                   "WHERE " + uslov, args)
                .Rows.Cast<DataRow>().Select(Dan).ToList();
        }

        private static volatile bool imaZakljucavanje;

        // 015: postoji li zaključavanje dana (OP_080). Pamti se samo „postoji“ (skripta se ne vraća).
        internal static bool ImaZakljucavanje(SqlConnection c, SqlTransaction tx)
        {
            if (imaZakljucavanje) return true;
            imaZakljucavanje = !Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_vTurnusPlanDanZakljucan', N'V') AS v").Rows[0].IsNull("v");
            return imaZakljucavanje;
        }

        // 015: poruka zaključanog dana radnika (null = dan nije zaključan).
        internal static string PorukaZakljucanog(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            if (!ImaZakljucavanje(c, tx)) return null;
            DataTable t = Db.Table(c, tx, "SELECT TOP 1 Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = @d AND Datum = @dat", "@d", deSifra, "@dat", dan.Date);
            return t.Rows.Count == 0 ? null : Convert.ToString(t.Rows[0]["Poruka"]);
        }

        // ---------- Generisanje ----------

        // Šta bi generisanje promenilo u stanici, bez upisa. pocetak = datum početka (nov ili postojeći); samoNedostajuci = automatska dopuna
        // (ništa se ne prepisuje); samoRadnik = samo jedan radnik (promena pomaka); pomakRadnika = nov pomak tog radnika.
        internal static PromenePlana Planiraj(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, int stanicaId, DateTime pocetak,
                                             DateTime danas, bool samoNedostajuci, int? samoRadnik = null, int? pomakRadnika = null, DateTime? odDatuma = null)
        {
            // danas sa vremenom je i „sada“: današnji dan menja samo ručna izmena od danas (022).
            DateTime sada = danas;
            DateTime granica = odDatuma.HasValue ? odDatuma.Value.Date : DateTime.MinValue;   // preračun samo od ovog dana (ručna izmena)
            danas = danas.Date;
            // OP_066: današnji red menja samo ručna izmena od danas (preračun uz razlog); generisanje i dopuna menjaju od sutra.
            bool danasMoze = odDatuma.HasValue && odDatuma.Value.Date <= danas;
            pocetak = pocetak.Date;
            var p = new PromenePlana { PrvoGenerisanje = !DatumPocetka(c, tx, stanicaId).HasValue };
            p.Od = pocetak > PrviTekuceg(danas) ? pocetak : PrviTekuceg(danas);
            p.DoIskljucivo = KrajSledeceg(danas);
            if (samoRadnik.HasValue)
            {
                // Preračun jednog radnika obuhvata i sve njegove već upisane buduće dane posle tog horizonta (OP_063).
                object max = Db.Table(c, tx, "SELECT MAX(Datum) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = @d", "@d", samoRadnik.Value).Rows[0][0];
                if (max != DBNull.Value && Convert.ToDateTime(max).AddDays(1) > p.DoIskljucivo) p.DoIskljucivo = Convert.ToDateTime(max).Date.AddDays(1);
            }

            // Radnici sa turnusom koji ima stavke.
            TurnusDef def;
            char vrsta = GrupaTurnusa.Vrsta(stanicaId);
            List<RadnikTurnusa> svi0 = Radnici(c, tx, stanicaId);
            List<RadnikTurnusa> radnici = svi0.Where(r => r.TurnusID.HasValue && turnusi.TryGetValue(r.TurnusID.Value, out def) && def.Ciklus > 0).ToList();
            // 017: radnik „Na poziv“ (osnovni turnus bez stavki) sa izmenom turnusa na turnus sa stavkama (par, naslednik dežurstva) – plan po izmenama.
            List<int> bezCiklusa = svi0.Where(r => !radnici.Contains(r) && r.TurnusID.HasValue).Select(r => r.DeSifra).ToList();
            var saCiklusomIzmene = new HashSet<int>();
            if (bezCiklusa.Count > 0)
            {
                foreach (KeyValuePair<int, List<PromenaPomaka>> kv in Promene(c, tx, bezCiklusa))
                    if (kv.Value.Any(x => turnusi.TryGetValue(x.TurnusID, out def) && def.Ciklus > 0)) saCiklusomIzmene.Add(kv.Key);
                radnici.AddRange(svi0.Where(r => saCiklusomIzmene.Contains(r.DeSifra)));
            }
            // OP_077: radnik ima jedan plan. Automatska dopuna (i preračun) dira samo radnike generisane u ovoj grupi; „Generiši“ preuzima i radnike
            // druge grupe (posle upozorenja): od sutra važe datum početka ove grupe i nov pomak, prošli dani ostaju.
            if (samoNedostajuci) radnici = radnici.Where(r => r.Grupa == vrsta).ToList();
            else if (!samoRadnik.HasValue)
            {
                List<RadnikTurnusa> drugi = radnici.Where(r => r.Grupa != vrsta).ToList();
                if (drugi.Count > 0)
                {
                    HashSet<int> saPlanom = new HashSet<int>(Db.Table(c, tx, "SELECT DISTINCT DeSifra FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @d AND DeSifra IN (" +
                        string.Join(",", drugi.Select(r => r.DeSifra.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + ")", "@d", danas)
                        .Rows.Cast<DataRow>().Select(x => Convert.ToInt32(x[0])));
                    foreach (RadnikTurnusa r in drugi.OrderBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase))
                    {
                        p.PreuzetiRadnici.Add(r.DeSifra);
                        if (saPlanom.Contains(r.DeSifra))
                            p.IzDrugeGrupe.Add(r.Naziv + " – generisan po " + (r.Grupa == GrupaTurnusa.OJ ? "OJ" : "matičnoj stanici"));
                        r.Pomak = null;     // nov pomak u ovoj grupi
                    }
                }
            }
            p.RadniciGrupe.AddRange(radnici.Select(r => r.DeSifra));

            // Pomaci: prvo generisanje – redom po imenu u okviru turnusa; kasnije – samo radnici bez pomaka dobijaju najmanje zauzet dan ciklusa.
            var pomak = new Dictionary<int, int>();
            if (p.PrvoGenerisanje)
            {
                List<RadnikTurnusa> saCiklusom = radnici.Where(r => !saCiklusomIzmene.Contains(r.DeSifra)).ToList();
                Dictionary<int, int> pocetni = TurnusPlan.PocetniPomaci(saCiklusom.Select(r => Tuple.Create(r.DeSifra, r.Naziv, r.TurnusID.Value)),
                                                                        saCiklusom.Select(r => r.TurnusID.Value).Distinct().ToDictionary(t => t, t => turnusi[t].Ciklus));
                foreach (RadnikTurnusa r in saCiklusom) { pomak[r.DeSifra] = pocetni[r.DeSifra]; p.NoviPomaci[r.DeSifra] = pocetni[r.DeSifra]; }
            }
            else
            {
                foreach (RadnikTurnusa r in radnici.Where(x => x.Pomak.HasValue)) pomak[r.DeSifra] = r.Pomak.Value;
                // 017: osnovni turnus bez stavki (Na poziv) – bez pomaka; dani idu samo po izmenama turnusa.
                foreach (RadnikTurnusa r in radnici.Where(x => !x.Pomak.HasValue && !saCiklusomIzmene.Contains(x.DeSifra)).OrderBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase))
                {
                    int c0 = turnusi[r.TurnusID.Value].Ciklus;
                    int s = TurnusPlan.SlobodanPomak(radnici.Where(x => x.TurnusID == r.TurnusID && pomak.ContainsKey(x.DeSifra)).Select(x => pomak[x.DeSifra]), c0);
                    pomak[r.DeSifra] = s;
                    p.NoviPomaci[r.DeSifra] = s;
                }
            }
            if (samoRadnik.HasValue && pomakRadnika.HasValue)
            {
                pomak[samoRadnik.Value] = pomakRadnika.Value;
                p.NoviPomaci[samoRadnik.Value] = pomakRadnika.Value;
            }
            List<RadnikTurnusa> sviStanice = radnici.ToList();
            if (samoRadnik.HasValue)
            {
                radnici = radnici.Where(r => r.DeSifra == samoRadnik.Value).ToList();
                // Preračun jednog radnika ne dodeljuje pomake drugima.
                foreach (int k in p.NoviPomaci.Keys.Where(k => k != samoRadnik.Value).ToList()) p.NoviPomaci.Remove(k);
            }
            p.Radnika = radnici.Count;
            // Izmene turnusa / pomaka od datuma (OP_TurnusPomakPromena): za dan važi poslednji red sa OdDatuma <= dan.
            Dictionary<int, List<PromenaPomaka>> promene = Promene(c, tx, radnici.Select(r => r.DeSifra).ToList());
            // OP_077: radnik preuzet iz druge grupe – ranije izmene važe do danas, od sutra pozicija po datumu početka ove grupe i novom pomaku
            // (isti red Generisi upisuje u OP_TurnusPomakPromena).
            foreach (int d in p.PreuzetiRadnici)
            {
                List<PromenaPomaka> lp0;
                if (!promene.TryGetValue(d, out lp0) || lp0.Count == 0 || saCiklusomIzmene.Contains(d)) continue;
                RadnikTurnusa r = radnici.FirstOrDefault(x => x.DeSifra == d);
                if (r == null) continue;
                DateTime sutra = danas.AddDays(1);
                lp0.RemoveAll(x => x.OdDatuma >= sutra);
                lp0.Add(new PromenaPomaka { DeSifra = d, OdDatuma = sutra, TurnusID = r.TurnusID.Value,
                                            Pomak = TurnusPlan.DanCiklusa(pocetak, pomak[d], sutra, turnusi[r.TurnusID.Value].Ciklus) });
            }
            // Odsustva i istek lekarskog (OP_064): dan odsustva ostaje u ciklusu (StavkaRB / Tip), ali dobija oznaku i nema smenu.
            Dictionary<int, List<OdsustvoRadnika>> odsustva = Odsustva(c, tx, radnici.Select(r => r.DeSifra).ToList(), p.Od.AddDays(-1), p.DoIskljucivo);
            Dictionary<int, DateTime> istek = IstekLekarskih(c, tx, radnici.Select(r => r.DeSifra).ToList());

            // Postojeći redovi: radnici grupe (bilo koja stanica u redu) i redovi upisani za ovu grupu (radnik koji je otišao iz grupe).
            // OP_077: za matičnu stanicu bez radnika koji su generisani po OJ, a za OJ po OJ upisanom u red plana.
            DateTime min = danas < p.Od ? danas : p.Od;
            string kolGrupe = GrupaTurnusa.Kolona(stanicaId);
            var postojeci = Dani(c, tx,
                "pd.Datum >= @od AND pd.Datum < @do AND (pd.DeSifra IN (SELECT x.DeSifra FROM planiranje.OP_OsobljePlan x WHERE x.Aktivan = 1 AND x." + kolGrupe + " = @s) OR " +
                (vrsta == GrupaTurnusa.OJ
                    ? "(pd.OJStanicaID = @s AND pd.DeSifra IN (SELECT y.DeSifra FROM planiranje.OP_OsobljePlan y WHERE y.TurnusGrupa = 'O')))"
                    : "(pd.MaticnaStanicaID = @s AND pd.DeSifra NOT IN (SELECT y.DeSifra FROM planiranje.OP_OsobljePlan y WHERE y.TurnusGrupa = 'O')))"),
                "@od", min, "@do", p.DoIskljucivo, "@s", GrupaTurnusa.Stanica(stanicaId))
                .ToDictionary(d => Tuple.Create(d.DeSifra, d.Datum));

            // OP_066: turnus sa blokom „kod kuće“ – simulacija po kalendarskom mesecu; dani koje generator ne menja su činjenice.
            Dictionary<int, SimulacijaKodKuce> kodKuce = SimulacijeKodKuce(c, tx, turnusi, sviStanice, pomak, pocetak, radnici.Select(r => r.DeSifra).ToList(),
                e => samoNedostajuci || e.Datum < granica || !Prepisiv(e, danas, sada, danasMoze), danas, p.DoIskljucivo.AddDays(31));
            foreach (var x in kodKuce)
            {
                string naziv = radnici.First(r => r.DeSifra == x.Key).Naziv;
                foreach (var u in x.Value.Upozorenja.Where(u => u.Key >= KodKuce.Kljuc(p.Od) && u.Key < KodKuce.Kljuc(p.DoIskljucivo)).OrderBy(u => u.Key))
                    p.UpozorenjaKodKuce.Add(naziv + " – " + u.Value);
            }
            // 020: kalendar „kod kuće“ važi samo za turnus sa stavkom „kod kuće“ – za drugi turnus plan se ne menja, planer dobija upozorenje.
            foreach (var kv in KalendariPoRadniku(c, tx, radnici.Select(r => r.DeSifra).ToList()))
                if (!kodKuce.ContainsKey(kv.Key) && kv.Value.Any(x => !x.VaziDo.HasValue || x.VaziDo.Value >= p.Od))
                    p.UpozorenjaKodKuce.Add(radnici.First(r => r.DeSifra == kv.Key).Naziv + " – kalendar kod kuće (" + kv.Value[0].Opis +
                                            ") se ne primenjuje: turnus radnika nema stavku „kod kuće“.");

            var planirani = new HashSet<Tuple<int, DateTime>>();
            foreach (RadnikTurnusa r in radnici)
            {
                SimulacijaKodKuce sk;
                kodKuce.TryGetValue(r.DeSifra, out sk);
                List<PromenaPomaka> lp;
                promene.TryGetValue(r.DeSifra, out lp);
                List<OdsustvoRadnika> lo;
                odsustva.TryGetValue(r.DeSifra, out lo);
                DateTime ist;
                DateTime? istekR = istek.TryGetValue(r.DeSifra, out ist) ? ist : (DateTime?)null;
                for (DateTime d = p.Od; d < p.DoIskljucivo; d = d.AddDays(1))
                {
                    var kljuc = Tuple.Create(r.DeSifra, d);
                    // Prošli dan se nikad ne piše (OP_066): ni nov red, ni izmena.
                    if (d < granica || d < danas) { planirani.Add(kljuc); continue; }
                    TurnusDef t;
                    GenerisanDan g;
                    int danCiklusa;
                    int pm0;
                    if (!PredlogDana(turnusi, lp, r.TurnusID, pomak.TryGetValue(r.DeSifra, out pm0) ? pm0 : (int?)null, pocetak, d, out t, out g, out danCiklusa, sk)) continue;
                    g.Odsustvo = TurnusPlan.Blokira(lo, istekR, d, g.Od, g.Do, g.Tip);
                    planirani.Add(kljuc);
                    DanPlana e;
                    var st = new PromenePlana.Stavka { DeSifra = r.DeSifra, Datum = d, TurnusID = t.ID, Gen = g, StanicaID = r.MaticnaID, OJStanicaID = r.OJID };
                    if (!postojeci.TryGetValue(kljuc, out e)) p.Novi.Add(st);
                    else if (!samoNedostajuci && Prepisiv(e, danas, sada, danasMoze) && Razlikuje(e, g, t.ID, r.MaticnaID, r.OJID))
                    { st.Postojeci = e; p.Izmene.Add(st); }
                    else if (!samoNedostajuci && e.Status == TurnusPlan.Potvrdjeno && NeSlazeSe(e, t, g))
                        p.Potvrdjeni.Add(r.Naziv + " " + d.ToString("dd.MM.") + " (potvrđen – preskočen; skini potvrdu da bi menjao)");
                    else if (samoNedostajuci && Prepisiv(e, danas, sada, danasMoze) && e.Odsustvo != TurnusPlan.Blokira(lo, istekR, d, e.Od, e.Do, e.Tip))
                    {
                        // Dopuna: odsustvo uneto (ili uklonjeno) u kadrovskoj posle generisanja – menja se samo oznaka, sadržaj reda ostaje.
                        st.Postojeci = e;
                        st.TurnusID = e.TurnusID;
                        st.StanicaID = e.StanicaID;
                        st.OJStanicaID = e.OJStanicaID;
                        st.Gen = new GenerisanDan { StavkaRB = e.StavkaRB, PraviloDanID = e.PraviloDanID, Tip = e.Tip, Od = e.Od, Do = e.Do,
                                                    Odsustvo = TurnusPlan.Blokira(lo, istekR, d, e.Od, e.Do, e.Tip) };
                        p.Izmene.Add(st);
                    }
                }
            }
            if (!samoNedostajuci)
                foreach (DanPlana e in postojeci.Values)
                    // Budući dan generatora koji više nije u planu: radnik bez turnusa, neaktivan, premešten, ili dan pre (novog) datuma početka.
                    if (Prepisiv(e, danas, sada, danasMoze) && e.Datum >= granica && !planirani.Contains(Tuple.Create(e.DeSifra, e.Datum)) && (!samoRadnik.HasValue || e.DeSifra == samoRadnik.Value))
                        p.Brisanje.Add(new PromenePlana.Stavka { Postojeci = e, DeSifra = e.DeSifra, Datum = e.Datum, TurnusID = e.TurnusID, StanicaID = e.StanicaID, OJStanicaID = e.OJStanicaID });
            return p;
        }

        // Generator sme da prepiše samo budući dan koji je sam napravio i koji je planiran (nije potvrđen ni otkazan). Prošli dan nikad;
        // današnji samo pri ručnoj izmeni od danas (danasMoze, uz razlog u istoriji) – i kada je smena već počela (022).
        // 015: dan zaključan odobrenim zahtevom nikad (menja ga samo naknadno odbijanje zahteva).
        private static bool Prepisiv(DanPlana e, DateTime danas, DateTime sada, bool danasMoze)
        {
            if (e.Zakljucan) return false;
            if (e.Datum < danas.Date || (e.Datum == danas.Date && !danasMoze)) return false;
            return e.Uloga == TurnusPlan.UlogaGenerator && e.Status == TurnusPlan.Planirano;
        }

        private static bool Razlikuje(DanPlana e, GenerisanDan g, int turnusId, int? stanicaId, int? ojId)
        {
            return e.TurnusID != turnusId || e.StavkaRB != g.StavkaRB || e.PraviloDanID != g.PraviloDanID || e.Tip != g.Tip || e.Od != g.Od || e.Do != g.Do
                || e.Varijanta.HasValue || e.StanicaID != stanicaId || e.OJStanicaID != ojId || e.Odsustvo != g.Odsustvo;
        }

        // Proba pre potvrde: šta bi „Generiši“ promenilo (ništa se ne upisuje).
        internal static PromenePlana Proba(int stanicaId, DateTime pocetak, DateTime danas)
        {
            using (var c = Db.Open())
                return Planiraj(c, null, Turnusi(c, null), stanicaId, pocetak, danas, false);
        }

        // Generisanje (tekući + sledeći mesec): datum početka stanice, pomaci radnika bez pomaka, plan i smene. Jedna transakcija.
        internal static PromenePlana Generisi(int stanicaId, DateTime pocetak, DateTime danas)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    PromenePlana p = Generisi(c, tx, stanicaId, pocetak, danas);
                    tx.Commit();
                    return p;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static PromenePlana Generisi(SqlConnection c, SqlTransaction tx, int stanicaId, DateTime pocetak, DateTime danas)
        {
            if (!ImaPlan(c, tx)) throw new InvalidOperationException(PorukaSema);
            Db.Lock(c, tx, "OP_TurnusPlan_" + stanicaId);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            PromenePlana p = Planiraj(c, tx, turnusi, stanicaId, pocetak, danas, false);
            Izvrsi(c, tx,
                "IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusStanica WHERE Vrsta = @v AND MaticnaStanicaID = @s) " +
                "UPDATE planiranje.OP_TurnusStanica SET DatumPocetka = @d, Izmenio = @k, DatumIzmene = GETDATE() WHERE Vrsta = @v AND MaticnaStanicaID = @s AND DatumPocetka <> @d " +
                "ELSE INSERT planiranje.OP_TurnusStanica (Vrsta, MaticnaStanicaID, DatumPocetka, Izmenio, DatumIzmene) VALUES (@v, @s, @d, @k, GETDATE())",
                "@v", GrupaTurnusa.Vrsta(stanicaId).ToString(), "@s", GrupaTurnusa.Stanica(stanicaId), "@d", pocetak.Date, "@k", PlaniranjeDb.Korisnik);
            PreuzmiRadnike(c, tx, p, turnusi, stanicaId, pocetak, danas);
            Primeni(c, tx, p, stanicaId, "GENERISANJE");
            UskladiParoveGrupe(c, tx, p.RadniciGrupe, danas);   // 017: PAR – partner dobija iste dane
            return p;
        }

        // OP_077: posle „Generiši“ radnici grupe pripadaju ovoj grupi (OP_OsobljePlan.TurnusGrupa). Radnik preuzet iz druge grupe koji ima izmene
        // turnusa / pomaka od datuma (OP_TurnusPomakPromena) dobija izmenu od sutra sa pozicijom po novom datumu početka i pomaku – inače bi
        // stara izmena i dalje važila; prošli dani i ranije izmene ostaju.
        private static void PreuzmiRadnike(SqlConnection c, SqlTransaction tx, PromenePlana p, Dictionary<int, TurnusDef> turnusi, int stanicaId, DateTime pocetak, DateTime danas)
        {
            string vrsta = GrupaTurnusa.Vrsta(stanicaId).ToString();
            foreach (int d in p.RadniciGrupe)
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljePlan SET TurnusGrupa = @v, Izmenio = @k WHERE DeSifra = @d AND ISNULL(TurnusGrupa, 'M') <> @v",
                    "@v", vrsta, "@k", PlaniranjeDb.Korisnik, "@d", d);
            if (p.PreuzetiRadnici.Count == 0) return;
            DateTime sutra = danas.Date.AddDays(1);
            Dictionary<int, List<PromenaPomaka>> promene = Promene(c, tx, p.PreuzetiRadnici);
            foreach (int d in p.PreuzetiRadnici)
            {
                List<PromenaPomaka> lp;
                int pomak;
                if (!promene.TryGetValue(d, out lp) || lp.Count == 0 || !p.NoviPomaci.TryGetValue(d, out pomak)) continue;
                DataRow r = Db.Table(c, tx, "SELECT TurnusID FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", d).Rows[0];
                TurnusDef t;
                if (r.IsNull("TurnusID") || !turnusi.TryGetValue(Convert.ToInt32(r["TurnusID"]), out t) || t.Ciklus <= 0) continue;
                int poz = TurnusPlan.DanCiklusa(pocetak, pomak, sutra, t.Ciklus);
                UpisiPromenu(c, tx, d, sutra, t.ID, poz, "Generisanje po " + (vrsta == "O" ? "OJ" : "matičnoj stanici") + " – nov datum početka i pomak", TurnusPlan.UlogaPlaner, RadnjaPromena);
            }
        }

        // Automatska dopuna (pokretanje aplikacije, otvaranje forme Turnusi): za svaku stanicu iz OP_TurnusStanica samo nedostajući dani
        // tekućeg i sledećeg meseca; ništa se ne prepisuje. Greška jedne stanice ne prekida ostale; vraća broj upisanih dana.
        internal static int DopuniSve(DateTime danas, Action<string> log)
        {
            int ukupno = 0;
            using (var c = Db.Open())
            {
                if (!ImaPlan(c, null)) return 0;
                // OP_077: grupe po matičnoj stanici i po OJ (Vrsta 'M' / 'O').
                DataTable stanice = Db.Table(c, null, "SELECT Vrsta, MaticnaStanicaID, DatumPocetka FROM planiranje.OP_TurnusStanica");
                Dictionary<int, TurnusDef> turnusi = null;
                foreach (DataRow r in stanice.Rows)
                {
                    int s = GrupaTurnusa.Kljuc(Convert.ToString(r["Vrsta"]).Trim() == "O" ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna, Convert.ToInt32(r["MaticnaStanicaID"]));
                    try
                    {
                        if (turnusi == null) turnusi = Turnusi(c, null);
                        // Brza provera bez zaključavanja: ako ništa ne nedostaje, transakcija se ne otvara.
                        if (Planiraj(c, null, turnusi, s, Convert.ToDateTime(r["DatumPocetka"]), danas, true).Promena == 0) continue;
                        using (var tx = c.BeginTransaction())
                        {
                            try
                            {
                                ukupno += Dopuni(c, tx, s, danas);
                                tx.Commit();
                            }
                            catch { tx.Rollback(); throw; }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log("Turnus plan, stanica " + s + ": " + ex.Message);
                    }
                }
            }
            // OP_065: oznake odsustva od danas prema evidenciji (zahtev potvrđen / vraćen, kadrovska izmenjena) – i za stanice bez nedostajućih dana.
            UskladiOdsustvaTiho(danas.Date == DateTime.Today ? DateTime.Now : danas, log);
            return ukupno;
        }

        internal static int Dopuni(SqlConnection c, SqlTransaction tx, int stanicaId, DateTime danas)
        {
            Db.Lock(c, tx, "OP_TurnusPlan_" + stanicaId);
            DateTime? pocetak = DatumPocetka(c, tx, stanicaId);
            if (!pocetak.HasValue) return 0;
            PromenePlana p = Planiraj(c, tx, Turnusi(c, tx), stanicaId, pocetak.Value, danas, true);
            Primeni(c, tx, p, stanicaId, "GENERISANJE");
            if (p.Promena > 0) UskladiParoveGrupe(c, tx, p.RadniciGrupe, danas);   // 017
            return p.Novi.Count + p.Izmene.Count;
        }

        // Upis promena: pomaci, novi / izmenjeni / obrisani redovi (istorija pre izmene i brisanja) i smene u OP_Smena.
        private static void Primeni(SqlConnection c, SqlTransaction tx, PromenePlana p, int stanicaId, string radnja)
        {
            foreach (var x in p.NoviPomaci)
                Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljePlan SET TurnusPomak = @p, Izmenio = @k WHERE DeSifra = @d AND ISNULL(TurnusPomak, -1) <> @p",
                    "@p", x.Value, "@k", PlaniranjeDb.Korisnik, "@d", x.Key);
            List<PromenePlana.Stavka> sve = p.Novi.Concat(p.Izmene).Concat(p.Brisanje).ToList();
            if (sve.Count == 0) return;
            Dictionary<Tuple<int, DateTime>, SmenaRed> smene = SmenePlana(c, tx, sve.Select(x => x.DeSifra).Distinct().ToList(),
                                                                         sve.Min(x => x.Datum), sve.Max(x => x.Datum).AddDays(1));

            foreach (var x in p.Novi)
            {
                int id;
                using (var cmd = Db.Command(c, tx,
                    "INSERT planiranje.OP_TurnusPlanDan (DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, MaticnaStanicaID, Odsustvo) " +
                    "VALUES (@d, @dat, @t, @rb, @p, NULL, @tip, @od, @do, 'P', 'G', @k, GETDATE(), @s, @o); " +
                    "UPDATE planiranje.OP_TurnusPlanDan SET OJStanicaID = @oj WHERE ID = SCOPE_IDENTITY(); SELECT CAST(SCOPE_IDENTITY() AS int);",
                    "@d", x.DeSifra, "@dat", x.Datum, "@t", x.TurnusID, "@rb", x.Gen.StavkaRB, "@p", x.Gen.PraviloDanID, "@tip", x.Gen.Tip.ToString(),
                    "@od", (object)x.Gen.Od, "@do", (object)x.Gen.Do, "@k", PlaniranjeDb.Korisnik, "@s", (object)StanicaStavke(x, stanicaId), "@o", (object)x.Gen.Odsustvo,
                    "@oj", (object)x.OJStanicaID))
                    id = Convert.ToInt32(cmd.ExecuteScalar());
                if (x.Gen.Odsustvo != null) p.Odsutnih++;
                UskladiSmenu(c, tx, p, smene, id, x.DeSifra, x.Datum, x.Gen.Tip, x.Gen.Od, x.Gen.Do, TurnusPlan.Planirano, x.Gen.Odsustvo);
            }
            foreach (var x in p.Izmene)
            {
                Istorija(c, tx, x.Postojeci.ID, radnja, TurnusPlan.UlogaGenerator);
                // Uslov G / P i u UPDATE: ako je red u međuvremenu ručno menjan, ostaje kako jeste.
                int n;
                using (var cmd = Db.Command(c, tx,
                    "UPDATE planiranje.OP_TurnusPlanDan SET TurnusID = @t, StavkaRB = @rb, PraviloDanID = @p, Varijanta = NULL, Tip = @tip, [Od] = @od, [Do] = @do, " +
                    "Izmenio = @k, DatumIzmene = GETDATE(), MaticnaStanicaID = @s, Odsustvo = @o, OJStanicaID = @oj WHERE ID = @id AND PromenioUloga = 'G' AND Status = 'P'",
                    "@t", x.TurnusID, "@rb", x.Gen.StavkaRB, "@p", x.Gen.PraviloDanID, "@tip", x.Gen.Tip.ToString(), "@od", (object)x.Gen.Od, "@do", (object)x.Gen.Do,
                    "@k", PlaniranjeDb.Korisnik, "@s", (object)StanicaStavke(x, stanicaId), "@o", (object)x.Gen.Odsustvo, "@oj", (object)x.OJStanicaID, "@id", x.Postojeci.ID))
                    n = cmd.ExecuteNonQuery();
                if (n == 1 && x.Gen.Odsustvo != null) p.Odsutnih++;
                if (n == 1) UskladiSmenu(c, tx, p, smene, x.Postojeci.ID, x.DeSifra, x.Datum, x.Gen.Tip, x.Gen.Od, x.Gen.Do, TurnusPlan.Planirano, x.Gen.Odsustvo);
            }
            foreach (var x in p.Brisanje)
            {
                Istorija(c, tx, x.Postojeci.ID, "BRISANJE", TurnusPlan.UlogaGenerator);
                UskladiSmenu(c, tx, p, smene, x.Postojeci.ID, x.DeSifra, x.Datum, 'S', null, null, TurnusPlan.Otkazano, null);
                // Ručna smena koja pokazuje na ovaj red zadržava se, bez veze.
                Izvrsi(c, tx, "UPDATE planiranje.OP_Smena SET PlanDanID = NULL WHERE PlanDanID = @id", "@id", x.Postojeci.ID);
                Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusPlanDan WHERE ID = @id AND PromenioUloga = 'G' AND Status = 'P'", "@id", x.Postojeci.ID);
            }
        }

        // OP_077: matična stanica u redu plana = matična radnika (i kada se generiše po OJ); stari poziv bez nje – stanica matične grupe.
        private static int? StanicaStavke(PromenePlana.Stavka x, int stanicaId)
        {
            if (x.StanicaID.HasValue) return x.StanicaID;
            return GrupaTurnusa.Vrsta(stanicaId) == GrupaTurnusa.Maticna ? GrupaTurnusa.Stanica(stanicaId) : (int?)null;
        }

        // ---------- OP_Smena ----------

        private sealed class SmenaRed
        {
            internal int ID;
            internal string Izvor;
            internal int? PlanDanID;
        }

        private static Dictionary<Tuple<int, DateTime>, SmenaRed> SmenePlana(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od, DateTime doIskljucivo)
        {
            var d = new Dictionary<Tuple<int, DateTime>, SmenaRed>();
            foreach (var deo in radnici.Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT ID, DeSifra, Datum, Izvor, PlanDanID FROM planiranje.OP_Smena WHERE Datum >= @od AND Datum < @do AND DeSifra IN (" +
                    string.Join(",", deo.Select(z => z.x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + ")",
                    "@od", od, "@do", doIskljucivo).Rows)
                    d[Tuple.Create(Convert.ToInt32(r["DeSifra"]), Convert.ToDateTime(r["Datum"]).Date)] = new SmenaRed
                    {
                        ID = Convert.ToInt32(r["ID"]), Izvor = Convert.ToString(r["Izvor"]),
                        PlanDanID = r.IsNull("PlanDanID") ? (int?)null : Convert.ToInt32(r["PlanDanID"])
                    };
            return d;
        }

        // Smena iz reda plana: postoji samo za Status <> X i D/N sa vremenom. Menja se / briše samo smena Izvor = TURNUS sa ovim PlanDanID;
        // ručna (RUCNO) i stari TURNUS bez PlanDanID na istom danu se ne diraju (broji se kao preskočeno).
        private static void UskladiSmenu(SqlConnection c, SqlTransaction tx, PromenePlana p, Dictionary<Tuple<int, DateTime>, SmenaRed> smene,
                                         int planId, int deSifra, DateTime datum, char tip, DateTime? od, DateTime? @do, char status, string odsustvo)
        {
            var kljuc = Tuple.Create(deSifra, datum.Date);
            SmenaRed s;
            smene.TryGetValue(kljuc, out s);
            int r = UskladiSmenu(c, tx, s, planId, deSifra, datum, tip, od, @do, status, odsustvo);
            if (r == 1) { p.SmenaUpisano++; smene.Remove(kljuc); }
            else if (r == -1) { p.SmenaObrisano++; smene.Remove(kljuc); }
            else if (r == 2) p.SmenaPreskoceno++;
            else if (r == 3) p.RucnaNaOdsustvu.Add(deSifra + "|" + datum.ToString("yyyy-MM-dd") + "|" + odsustvo);
        }

        // 1 = upisana / izmenjena, -1 = obrisana, 2 = preskočena (tuđa smena na tom danu), 3 = ručna smena na dan odsustva (sukob, ne dira se), 0 = ništa.
        // Dan sa oznakom odsustva (OP_064) nema smenu: TURNUS smena tog reda se briše.
        private static int UskladiSmenu(SqlConnection c, SqlTransaction tx, SmenaRed s, int planId, int deSifra, DateTime datum, char tip, DateTime? od, DateTime? @do, char status,
                                        string odsustvo)
        {
            bool treba = status != TurnusPlan.Otkazano && (tip == 'D' || tip == 'N') && od.HasValue && @do.HasValue && odsustvo == null;
            bool nasa = s != null && s.Izvor == "TURNUS" && s.PlanDanID == planId;
            if (s != null && !nasa) return treba ? 2 : odsustvo != null && status != TurnusPlan.Otkazano && s.Izvor != "TURNUS" ? 3 : 0;
            string vrsta = tip == 'N' ? "NOCNA" : "DNEVNA";
            if (treba && s == null)
            {
                Izvrsi(c, tx, "INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, Izmenio, PlanDanID) VALUES (@d, @dat, @v, @od, @do, N'TURNUS', @k, @p)",
                    "@d", deSifra, "@dat", datum.Date, "@v", vrsta, "@od", od.Value, "@do", @do.Value, "@k", PlaniranjeDb.Korisnik, "@p", planId);
                return 1;
            }
            if (treba)
            {
                Izvrsi(c, tx, "UPDATE planiranje.OP_Smena SET Vrsta = @v, [Od] = @od, [Do] = @do, Izmenio = @k WHERE ID = @id AND Izvor = N'TURNUS' AND PlanDanID = @p",
                    "@v", vrsta, "@od", od.Value, "@do", @do.Value, "@k", PlaniranjeDb.Korisnik, "@id", s.ID, "@p", planId);
                return 1;
            }
            if (nasa)
            {
                Izvrsi(c, tx, "DELETE FROM planiranje.OP_Smena WHERE ID = @id AND Izvor = N'TURNUS' AND PlanDanID = @p", "@id", s.ID, "@p", planId);
                return -1;
            }
            return 0;
        }

        // Smena za jedan dan iz plana (gantogram osoblja „Vrati na turnus“): true ako dan ima red plana.
        internal static bool UpisiSmenuIzPlana(SqlConnection c, SqlTransaction tx, int deSifra, DateTime datum)
        {
            if (!ImaPlan(c, tx)) return false;
            List<DanPlana> d = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum = @dat", "@d", deSifra, "@dat", datum.Date);
            if (d.Count == 0) return false;
            DanPlana x = d[0];
            DataTable t = Db.Table(c, tx, "SELECT ID, Izvor, PlanDanID FROM planiranje.OP_Smena WHERE DeSifra = @d AND Datum = @dat", "@d", deSifra, "@dat", datum.Date);
            SmenaRed s = t.Rows.Count == 0 ? null : new SmenaRed
            {
                ID = Convert.ToInt32(t.Rows[0]["ID"]), Izvor = Convert.ToString(t.Rows[0]["Izvor"]),
                PlanDanID = t.Rows[0].IsNull("PlanDanID") ? (int?)null : Convert.ToInt32(t.Rows[0]["PlanDanID"])
            };
            UskladiSmenu(c, tx, s, x.ID, x.DeSifra, x.Datum, x.Tip, x.Od, x.Do, x.Status, x.Odsustvo);
            return true;
        }

        // ---------- Izmene sa gantograma ----------

        internal const string RadnjaIzbor = "IZBOR", RadnjaPotvrda = "POTVRDA", RadnjaOtkaz = "OTKAZ", RadnjaVrati = "VRATI", RadnjaNapomena = "NAPOMENA";

        // Izmena jednog dana (samo Datum >= danas): izbor varijante ('A'/'B'), potvrda, otkaz (uz napomenu), vraćanje na plan, napomena.
        // Kopija reda ide u istoriju pre izmene; uloga P/R se upisuje u red (osim za samu napomenu). Smena se usklađuje.
        internal static DanPlana Izmeni(int planId, string radnja, char uloga, char? varijanta, string napomena, DateTime danas)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    DanPlana d = Izmeni(c, tx, planId, radnja, uloga, varijanta, napomena, danas);
                    // 017: ručna izmena dana se preslikava na partnera (PAR); potvrda današnje smene važi samo za radnika.
                    if (radnja != RadnjaPotvrda) PreslikajNaPar(c, tx, d.DeSifra, d.Datum, DateTime.Now);
                    tx.Commit();
                    return d;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static DanPlana Izmeni(SqlConnection c, SqlTransaction tx, int planId, string radnja, char uloga, char? varijanta, string napomena, DateTime danas)
        {
            List<DanPlana> l = Dani(c, tx, "pd.ID = @id", "@id", planId);
            if (l.Count == 0) throw new InvalidOperationException("Dan plana više ne postoji (osvežite prikaz).");
            DanPlana e = l[0];
            Db.Lock(c, tx, "OP_Osoba_" + e.DeSifra);
            if (e.Datum < danas.Date) throw new InvalidOperationException("Prošli dani se ne menjaju.");
            // OP_066: potvrda samo za današnji dan (servis potvrde); potvrđen dan se menja tek posle „Skini potvrdu“ (napomena je dozvoljena).
            if (radnja == RadnjaPotvrda)
            {
                if (e.Datum != danas.Date) throw new InvalidOperationException("Potvrđuje se samo današnja smena.");
                PotvrdiDanas(c, tx, e.DeSifra, IzmenaPlana.TekucaForma, danas);
                return Dani(c, tx, "pd.ID = @id", "@id", planId)[0];
            }
            if (e.Status == TurnusPlan.Potvrdjeno && radnja != RadnjaNapomena)
                throw new InvalidOperationException(e.Datum.ToString("dd.MM.") + ": " + PotvrdaSmene.PorukaZakljucano);
            // 015: dan zaključan odobrenim zahtevom – izbor, otkaz i vraćanje na plan se odbijaju (napomena je dozvoljena).
            if (e.Zakljucan && radnja != RadnjaNapomena)
                throw new InvalidOperationException(e.Datum.ToString("dd.MM.") + ": " + e.ZakljucanPoruka);
            string nap = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (nap != null && nap.Length > 500) nap = nap.Substring(0, 500);

            GenerisanDan g = new GenerisanDan { StavkaRB = e.StavkaRB, PraviloDanID = e.PraviloDanID, Tip = e.Tip, Od = e.Od, Do = e.Do, Odsustvo = e.Odsustvo };
            // Dan odsustva (OP_064): smena se ne bira i ne potvrđuje; otkaz, napomena i vraćanje na plan su dozvoljeni.
            if (e.Odsustvo != null && (radnja == RadnjaIzbor || radnja == RadnjaPotvrda))
                throw new InvalidOperationException("Radnik je " + e.Datum.ToString("dd.MM.") + " odsutan (" + TurnusPlan.NazivOdsustva(e.Odsustvo) + ") – smena se ne planira.");
            List<OdsustvoRadnika> ods;
            Odsustva(c, tx, new[] { e.DeSifra }, e.Datum.AddDays(-1), e.Datum.AddDays(2)).TryGetValue(e.DeSifra, out ods);
            DateTime istekL;
            DateTime? istek = IstekLekarskih(c, tx, new[] { e.DeSifra }).TryGetValue(e.DeSifra, out istekL) ? istekL : (DateTime?)null;
            char? var = e.Varijanta;
            char status = e.Status, ulogaReda = uloga;
            int turnusId = e.TurnusID;
            int? stanica = e.StanicaID;
            string tekstNapomene = e.Napomena;
            switch (radnja)
            {
                case RadnjaIzbor:
                    {
                        PraviloDana p;
                        if (!TurnusiRepo.PravilaDanaPoId(c, tx).TryGetValue(e.PraviloDanID, out p) || !p.Izbor)
                            throw new InvalidOperationException("Varijanta se bira samo za smenu po izboru (dan ili noć).");
                        if (!varijanta.HasValue) throw new InvalidOperationException("Izaberite varijantu.");
                        g = TurnusPlan.Varijanta(p, varijanta.Value, e.StavkaRB, e.Datum);
                        string blok = TurnusPlan.Blokira(ods, istek, e.Datum, g.Od, g.Do);
                        if (blok != null)
                            throw new InvalidOperationException("Varijanta se preklapa sa odsustvom radnika (" + TurnusPlan.NazivOdsustva(blok) +
                                                                (blok == "LP" ? ", ± " + TurnusPlan.LekarskiRezervaSati + " h" : "") + ").");
                        var = varijanta.Value;
                        break;
                    }
                case RadnjaOtkaz:
                    status = TurnusPlan.Otkazano;
                    if (nap != null) tekstNapomene = nap;
                    break;
                case RadnjaNapomena:
                    tekstNapomene = nap;
                    ulogaReda = e.Uloga;
                    break;
                case RadnjaVrati:
                    {
                        DataTable t = Db.Table(c, tx, "SELECT p.TurnusID, p.TurnusPomak, p.MaticnaStanicaID, p.OJStanicaID, ts.DatumPocetka FROM planiranje.OP_OsobljePlan p " +
                                                      GrupaTurnusa.SqlJoin + "WHERE p.DeSifra = @d", "@d", e.DeSifra);
                        DataRow r = t.Rows.Count == 0 ? null : t.Rows[0];
                        if (r == null || r.IsNull("TurnusID") || r.IsNull("TurnusPomak") || r.IsNull("DatumPocetka"))
                            throw new InvalidOperationException("Radnik nema turnus, pomak ili stanica nema plan – dan ne može da se vrati na plan.");
                        // OP_065: sadržaj po predlogu (važeća izmena turnusa / pomaka od datuma i šablon perioda), isto kao generator.
                        TurnusDef td;
                        int dcV;
                        List<PromenaPomaka> lpV;
                        Promene(c, tx, new[] { e.DeSifra }).TryGetValue(e.DeSifra, out lpV);
                        Dictionary<int, TurnusDef> tv = Turnusi(c, tx);
                        if (!PredlogDana(tv, lpV, Convert.ToInt32(r["TurnusID"]), Convert.ToInt32(r["TurnusPomak"]), Convert.ToDateTime(r["DatumPocetka"]), e.Datum,
                                         out td, out g, out dcV, SimulacijaRadnika(c, tx, tv, e.DeSifra, DateTime.Now)))
                            throw new InvalidOperationException("Turnus radnika nema stavke.");
                        g.Odsustvo = TurnusPlan.Blokira(ods, istek, e.Datum, g.Od, g.Do, g.Tip);
                        turnusId = td.ID;
                        stanica = r.IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(r["MaticnaStanicaID"]);
                        var = null;
                        status = TurnusPlan.Planirano;
                        ulogaReda = TurnusPlan.UlogaGenerator;
                        break;
                    }
                default: throw new ArgumentException("Nepoznata izmena: " + radnja);
            }

            Istorija(c, tx, e.ID, radnja, uloga);
            Izvrsi(c, tx,
                "UPDATE planiranje.OP_TurnusPlanDan SET TurnusID = @t, StavkaRB = @rb, PraviloDanID = @p, Varijanta = @v, Tip = @tip, [Od] = @od, [Do] = @do, Status = @st, " +
                "PromenioUloga = @u, Izmenio = @k, DatumIzmene = GETDATE(), Napomena = @n, MaticnaStanicaID = @s, Odsustvo = @o WHERE ID = @id",
                "@t", turnusId, "@rb", g.StavkaRB, "@p", g.PraviloDanID, "@v", var.HasValue ? (object)var.Value.ToString() : null, "@tip", g.Tip.ToString(),
                "@od", (object)g.Od, "@do", (object)g.Do, "@st", status.ToString(), "@u", ulogaReda.ToString(), "@k", PlaniranjeDb.Korisnik,
                "@n", (object)tekstNapomene, "@s", (object)stanica, "@o", (object)g.Odsustvo, "@id", e.ID);
            UpisiSmenuIzPlana(c, tx, e.DeSifra, e.Datum);
            return Dani(c, tx, "pd.ID = @id", "@id", planId)[0];
        }

        // Istorija jednog dana (tooltip / pregled), najnovije prvo.
        internal static DataTable IstorijaDana(int planId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT Promenjeno, Promenio, Uloga, Radnja, Status, Tip, Varijanta, Napomena, Odsustvo, " +
                    (ImaRazlogIstorije(c, null) ? "Razlog, Forma" : "CAST(NULL AS nvarchar(300)) AS Razlog, CAST(NULL AS nvarchar(30)) AS Forma") +
                    " FROM planiranje.OP_TurnusPlanDanIstorija WHERE PlanDanID = @id ORDER BY Promenjeno DESC, ID DESC",
                    "@id", planId);
        }

        // ---------- Prikaz ----------

        internal sealed class PodaciPrikaza
        {
            internal Dictionary<int, TurnusDef> Turnusi;
            internal List<RadnikTurnusa> Radnici = new List<RadnikTurnusa>();
            internal List<DanPlana> Dani = new List<DanPlana>();      // i dani oko perioda (provera ograničenja)
            internal DateTime? DatumPocetka;
            internal Dictionary<int, List<PromenaPomaka>> Promene = new Dictionary<int, List<PromenaPomaka>>();   // OP_TurnusPomakPromena po radniku
            internal Dictionary<int, List<OdsustvoRadnika>> Odsustva = new Dictionary<int, List<OdsustvoRadnika>>();   // OP_vOdsustvoPlan po radniku
            internal Dictionary<int, List<ZahtevNaCekanju>> Zahtevi = new Dictionary<int, List<ZahtevNaCekanju>>();            // 023: zahtevi za odsustvo koji čekaju odluku
            internal Dictionary<int, DateTime> IstekLekarskog = new Dictionary<int, DateTime>();                       // dbo.ZdravPreg po radniku
            internal Dictionary<int, PraviloDana> Pravila = new Dictionary<int, PraviloDana>();                       // OP_065: šifarnik pravila dana („Promeni u →“)
            internal Dictionary<int, SimulacijaKodKuce> KodKuce = new Dictionary<int, SimulacijaKodKuce>();          // OP_066: predlog „kod kuće“ po radniku
            // 017 (OP_081): aktivni parovi, potvrđeni radni dani (Na poziv / Dežurstvo 24h) i prekršaji odmora po prijavama (dežurstvo).
            internal List<ParTurnusa> Parovi = new List<ParTurnusa>();
            internal Dictionary<Tuple<int, DateTime>, PotvrdjenDan> Potvrdjeni = new Dictionary<Tuple<int, DateTime>, PotvrdjenDan>();
            internal Dictionary<int, List<PrekrsajOdmora>> PrekrsajiOdmora = new Dictionary<int, List<PrekrsajOdmora>>();
            internal Dictionary<int, List<KalendarKodKuce>> Kalendari = new Dictionary<int, List<KalendarKodKuce>>();  // 020: „kod kuće“ po kalendaru
        }

        // 017: parovi, potvrđeni dani i prekršaji odmora za prikaz (bez OP_081 – prazno).
        private static void Dopuni017(SqlConnection c, SqlTransaction tx, PodaciPrikaza p, DateTime od, DateTime doIskljucivo)
        {
            if (!TurnusVrsteRepo.ImaVrste(c, tx)) return;
            List<int> radnici = p.Radnici.Select(r => r.DeSifra).ToList();
            p.Parovi = TurnusVrsteRepo.Parovi(c, tx, true).Where(x => radnici.Contains(x.DeSifraA) || radnici.Contains(x.DeSifraB)).ToList();
            p.Kalendari = KalendariPoRadniku(c, tx, p.Parovi.SelectMany(x => new[] { x.DeSifraA, x.DeSifraB }).Concat(radnici).Distinct().ToList());   // 020
            foreach (PotvrdjenDan x in TurnusVrsteRepo.PotvrdjeniDani(c, tx, radnici, od, doIskljucivo))
                p.Potvrdjeni[Tuple.Create(x.DeSifra, x.Datum)] = x;
            var turnus = new Dictionary<int, int>();
            foreach (RadnikTurnusa r in p.Radnici.Where(x => x.TurnusID.HasValue)) turnus[r.DeSifra] = r.TurnusID.Value;
            // Radnik na dežurstvu po izmeni turnusa (red plana u periodu) – turnus dana plana ima prednost.
            foreach (DanPlana d in p.Dani.Where(x => x.Datum >= od && x.Datum < doIskljucivo))
            {
                TurnusDef t;
                if (p.Turnusi.TryGetValue(d.TurnusID, out t) && t.Vrsta.SatiRadaU24h.HasValue) turnus[d.DeSifra] = d.TurnusID;
            }
            DateTime kraj = doIskljucivo > DateTime.Now ? DateTime.Now.AddDays(1) : doIskljucivo;
            if (kraj <= od) return;
            // Odluka 22.12.: novo pravilo odmora važi samo za prijavu na dan dežurstva (dan plana sa pravilom dežurstva, nije otkazan);
            // ostale prijave proverava server starim pravilom (14 h / 6 h).
            var daniDezurstva = new HashSet<Tuple<int, DateTime>>();
            foreach (DanPlana d in p.Dani)
            {
                TurnusDef t;
                if (p.Turnusi.TryGetValue(d.TurnusID, out t) && t.Vrsta.JeDezurstvo && d.PraviloDanID == t.Vrsta.DezurstvoPraviloID && d.Status != TurnusPlan.Otkazano)
                    daniDezurstva.Add(Tuple.Create(d.DeSifra, d.Datum.Date));
            }
            p.PrekrsajiOdmora = TurnusVrsteRepo.PrekrsajiOdmora(c, tx, turnus, od, kraj)
                .Select(x => new { x.Key, L = x.Value.Where(z => daniDezurstva.Contains(Tuple.Create(x.Key, z.Prijava.Date))).ToList() })
                .Where(x => x.L.Count > 0).ToDictionary(x => x.Key, x => x.L);
        }

        // Mesečni minimum radnika (KP-26-12-14; formula samo u TurnusPlan.MesecniMinimum): dani plana u kalendarskom mesecu i dani odsustva
        // koji ga smanjuju. uMesecu = redovi plana radnika u tom mesecu. null = turnus bez mesečnog pravila ili mesec bez plana.
        internal static MinimumMeseca MinimumMeseca(TurnusDef t, DateTime mesec, IList<DanPlana> uMesecu, IEnumerable<OdsustvoRadnika> odsustva)
        {
            if (t == null || !t.MesecSmena.HasValue || uMesecu == null || uMesecu.Count == 0) return null;
            int odsustvo = uMesecu.Count(d => d.Odsustvo != null && TurnusPlan.OdsustvoUmanjujeMinimum(d.Odsustvo, d.Datum, odsustva));
            return TurnusPlan.MinimumZaMesec(t.MesecSmena.Value, new DateTime(mesec.Year, mesec.Month, 1), uMesecu.Count, odsustvo);
        }

        // OP_077: zbir smena radnika u kalendarskom mesecu kao u evidenciji (noćna 0,5 u danu početka i 0,5 u sledećem danu, TurnusPlan.UdeoUMesecu).
        // dani = plan radnika (i dan pre meseca, zbog noćne prethodnog meseca); otkazane i smene na dan odsustva se ne broje.
        internal static decimal SmenaMeseca(IEnumerable<DanPlana> dani, DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1);
            return dani.Where(d => d.JeSmena && d.Status != TurnusPlan.Otkazano && d.Datum >= od.AddDays(-1) && d.Datum < od.AddMonths(1))
                       .Sum(d => TurnusPlan.UdeoUMesecu(d.Datum, d.Tip, od));
        }

        // Tab Generisanje: radnici stanice sa turnusom i njihov plan u [od, doIskljucivo), uz 31 dan pre i posle za proveru ograničenja.
        internal static PodaciPrikaza ZaGenerisanje(int stanicaId, DateTime od, DateTime doIskljucivo)
        {
            using (var c = Db.Open()) return ZaGenerisanje(c, null, stanicaId, od, doIskljucivo);
        }

        internal static PodaciPrikaza ZaGenerisanje(SqlConnection c, SqlTransaction tx, int stanicaId, DateTime od, DateTime doIskljucivo)
        {
            var p = new PodaciPrikaza { Turnusi = Turnusi(c, tx), DatumPocetka = DatumPocetka(c, tx, stanicaId) };
            p.Radnici = Radnici(c, tx, stanicaId).Where(r => r.TurnusID.HasValue).ToList();
            p.Promene = Promene(c, tx, p.Radnici.Select(r => r.DeSifra).ToList());
            p.Dani = Dani(c, tx,
                "pd.Datum >= @od AND pd.Datum < @do AND pd.DeSifra IN (SELECT x.DeSifra FROM planiranje.OP_OsobljePlan x WHERE x.Aktivan = 1 AND x." +
                GrupaTurnusa.Kolona(stanicaId) + " = @s AND x.TurnusID IS NOT NULL)",
                "@od", od.AddDays(-31), "@do", doIskljucivo.AddDays(31), "@s", GrupaTurnusa.Stanica(stanicaId));
            p.Odsustva = Odsustva(c, tx, p.Radnici.Select(r => r.DeSifra).ToList(), od.AddDays(-31), doIskljucivo.AddDays(31));
            p.IstekLekarskog = IstekLekarskih(c, tx, p.Radnici.Select(r => r.DeSifra).ToList());
            p.Zahtevi = ZahteviNaCekanju(c, tx, p.Radnici.Select(r => r.DeSifra).ToList(), od, doIskljucivo);
            p.Pravila = TurnusiRepo.PravilaDanaPoId(c, tx);
            // OP_066: predlog „kod kuće“ (simulacija po mesecu; dani koje generator ne menja su činjenice).
            DateTime sada = DateTime.Now;
            List<RadnikTurnusa> svi = Radnici(c, tx, stanicaId);
            var pomaci = svi.Where(r => r.Pomak.HasValue).ToDictionary(r => r.DeSifra, r => r.Pomak.Value);
            p.KodKuce = SimulacijeKodKuce(c, tx, p.Turnusi, svi, pomaci, p.DatumPocetka, p.Radnici.Select(r => r.DeSifra).ToList(),
                                          e => !Prepisiv(e, sada.Date, sada, false), sada.Date, doIskljucivo.AddDays(31));
            Dopuni017(c, tx, p, od, doIskljucivo);
            return p;
        }

        // OP_077: uslov reda plana (alias) za grupu na Pregledu – matična: stanica upisana u red; OJ: OJ upisan u red (OP_077), za starije redove
        // bez njega trenutni OJ radnika.
        private static string UslovGrupe(int kljuc, string a)
        {
            return GrupaTurnusa.Vrsta(kljuc) == GrupaTurnusa.OJ
                ? "ISNULL(" + a + ".OJStanicaID, (SELECT oj.OJStanicaID FROM planiranje.OP_OsobljePlan oj WHERE oj.DeSifra = " + a + ".DeSifra)) = @s"
                : a + ".MaticnaStanicaID = @s";
        }

        // Tab Pregled: radnici koji u mesecu imaju plan upisan za stanicu (OP_TurnusPlanDan.MaticnaStanicaID), i njihov plan ±31 dan.
        internal static PodaciPrikaza ZaPregled(int stanicaId, DateTime mesec)
        {
            using (var c = Db.Open()) return ZaPregled(c, null, stanicaId, mesec);
        }

        internal static PodaciPrikaza ZaPregled(SqlConnection c, SqlTransaction tx, int stanicaId, DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1), @do = od.AddMonths(1);
            var p = new PodaciPrikaza { Turnusi = Turnusi(c, tx), DatumPocetka = DatumPocetka(c, tx, stanicaId) };
            p.Radnici = Db.Table(c, tx,
                "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, " +
                "(SELECT TOP 1 x.TurnusID FROM planiranje.OP_TurnusPlanDan x WHERE x.DeSifra = p.DeSifra AND " + UslovGrupe(stanicaId, "x") + " AND x.Datum >= @od AND x.Datum < @do ORDER BY x.Datum DESC) AS TurnusID, d.DeSifDelMes " +
                "FROM (SELECT DISTINCT y.DeSifra FROM planiranje.OP_TurnusPlanDan y WHERE " + UslovGrupe(stanicaId, "y") + " AND y.Datum >= @od AND y.Datum < @do) p " +
                "JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra", "@s", GrupaTurnusa.Stanica(stanicaId), "@od", od, "@do", @do).Rows.Cast<DataRow>()
                .Select(r => new RadnikTurnusa { DeSifra = Convert.ToInt32(r["DeSifra"]), Naziv = Convert.ToString(r["Naziv"]), TurnusID = Convert.ToInt32(r["TurnusID"]),
                                                  Zvanje = ZvanjeOsoblja.Sifra(r["DeSifDelMes"]) }).ToList();
            p.Dani = Dani(c, tx,
                "pd.Datum >= @od AND pd.Datum < @do AND pd.DeSifra IN (SELECT DISTINCT x.DeSifra FROM planiranje.OP_TurnusPlanDan x WHERE " + UslovGrupe(stanicaId, "x") +
                " AND x.Datum >= @mod AND x.Datum < @mdo)",
                "@od", od.AddDays(-31), "@do", @do.AddDays(31), "@s", GrupaTurnusa.Stanica(stanicaId), "@mod", od, "@mdo", @do);
            // Pregled stare stanice: dani kada je radnik bio u drugoj stanici (OJ) se ne prikazuju u ovom mesecu.
            int s0 = GrupaTurnusa.Stanica(stanicaId);
            if (GrupaTurnusa.Vrsta(stanicaId) == GrupaTurnusa.OJ)
            {
                Dictionary<int, int?> ojSada = Db.Table(c, tx, "SELECT DeSifra, OJStanicaID FROM planiranje.OP_OsobljePlan").Rows.Cast<DataRow>()
                    .ToDictionary(r => Convert.ToInt32(r["DeSifra"]), r => r.IsNull("OJStanicaID") ? (int?)null : Convert.ToInt32(r["OJStanicaID"]));
                int? oj0;
                p.Dani.RemoveAll(d => d.Datum >= od && d.Datum < @do && (d.OJStanicaID ?? (ojSada.TryGetValue(d.DeSifra, out oj0) ? oj0 : null)) != s0);
            }
            else p.Dani.RemoveAll(d => d.Datum >= od && d.Datum < @do && d.StanicaID != s0);
            p.Odsustva = Odsustva(c, tx, p.Radnici.Select(r => r.DeSifra).ToList(), od.AddDays(-31), @do.AddDays(31));
            p.IstekLekarskog = IstekLekarskih(c, tx, p.Radnici.Select(r => r.DeSifra).ToList());
            p.Zahtevi = ZahteviNaCekanju(c, tx, p.Radnici.Select(r => r.DeSifra).ToList(), od, @do);
            Dopuni017(c, tx, p, od, @do);
            return p;
        }

        // Prošli meseci (pre tekućeg) za koje postoji plan.
        internal static List<DateTime> MeseciPregleda(DateTime danas)
        {
            using (var c = Db.Open()) return MeseciPregleda(c, null, danas);
        }

        internal static List<DateTime> MeseciPregleda(SqlConnection c, SqlTransaction tx, DateTime danas)
        {
            return Db.Table(c, tx,
                "SELECT DISTINCT YEAR(Datum) AS G, MONTH(Datum) AS M FROM planiranje.OP_TurnusPlanDan WHERE Datum < @od",
                "@od", PrviTekuceg(danas)).Rows.Cast<DataRow>()
                .Select(r => new DateTime(Convert.ToInt32(r["G"]), Convert.ToInt32(r["M"]), 1)).OrderByDescending(x => x).ToList();
        }

        // Stanice sa planom u mesecu (po stanici u trenutku generisanja); OP_077: po OJ – OJ upisan u red, inače trenutni OJ radnika.
        internal static DataTable StaniceMeseca(DateTime mesec)
        {
            return StaniceMeseca(GrupaTurnusa.Maticna, mesec);
        }

        internal static DataTable StaniceMeseca(char vrsta, DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1);
            string kol = vrsta == GrupaTurnusa.OJ
                ? "ISNULL(pd.OJStanicaID, (SELECT oj.OJStanicaID FROM planiranje.OP_OsobljePlan oj WHERE oj.DeSifra = pd.DeSifra))"
                : "pd.MaticnaStanicaID";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT s.ID, s.Naziv FROM planiranje.OP_Stanice s WHERE s.ID IN (SELECT DISTINCT " + kol + " FROM planiranje.OP_TurnusPlanDan pd WHERE pd.Datum >= @od AND pd.Datum < @do) ORDER BY s.Naziv",
                    "@od", od, "@do", od.AddMonths(1));
        }

        // Smena danas i sutra po radniku (tab Osobe na Osoblju): DeSifra → (tekst, tip za boju) za oba dana.
        internal static Dictionary<int, DanPlana[]> DanasSutra(DateTime danas)
        {
            using (var c = Db.Open()) return DanasSutra(c, null, danas);
        }

        internal static Dictionary<int, DanPlana[]> DanasSutra(SqlConnection c, SqlTransaction tx, DateTime danas)
        {
            var d = new Dictionary<int, DanPlana[]>();
            if (!ImaPlan(c, tx)) return d;
            foreach (DanPlana x in Dani(c, tx, "pd.Datum >= @od AND pd.Datum <= @do", "@od", danas.Date, "@do", danas.Date.AddDays(1)))
            {
                DanPlana[] a;
                if (!d.TryGetValue(x.DeSifra, out a)) d[x.DeSifra] = a = new DanPlana[2];
                a[x.Datum == danas.Date ? 0 : 1] = x;
            }
            return d;
        }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (var cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
        }
    }
}
