using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class SifarniciPonude
    {
        internal DataTable Platioci;            // ID, Naziv (dbo.Partnerji, kao platilac na JOBS-u)
        internal DataTable NHM;                 // Broj, Prikaz, Naziv, RID (planiranje.tmpNHM, bez nje dbo.NHM)
        internal DataTable StaniceIzbor;        // ID, Naziv (stanice u mreži)
        internal List<StanicaPonude> Stanice;
        internal List<ArtikalLargo> Artikli;          // svi artikli (usluge)

        // Artikli za prevoz: grupa proizvoda 1; dok grupa nije poznata (pre OP_040), svi.
        internal List<ArtikalLargo> ArtikliPrevoz
        {
            get
            {
                return Artikli.Any(a => a.ProdSkup.HasValue) ? Artikli.Where(a => a.ProdSkup == ArtikalLargo.GrupaPrevoz).ToList() : Artikli;
            }
        }
        internal DataTable StaniceMape;         // za KontrolaMape
        internal DataTable VezeMape;
        internal DataTable Referenti;           // ID, Naziv (dbo.Delavci: referent Tražnje i Ponude)
        internal DataTable UsloviIsporuke;      // ID, Naziv (dbo.DobavPogoji)
        internal readonly List<string> Upozorenja = new List<string>();
    }

    // Podrazumevani podaci zaglavlja Leada iz poslednje Tražnje (PovKupcev) istog partnera, ili iz njegove poslednje ponude (Ponudba).
    internal sealed class PodrazumevanoLeada
    {
        internal string Izvor;                  // „Tražnja 8928“, „ponuda 9491“ ili null kad partner nema nijednu
        internal string KontaktOsoba, MestoTroska, Modul;
        internal int? ReferentSifra, UsloviIsporukeSifra;
    }

    // Sve što obračun traži, učitano jednom: mreža, oba cenovnika i parametri.
    internal sealed class PodaciObracuna
    {
        internal Graf Mreza;
        internal CenovnikPodaci Jeftina;
        internal CenovnikPodaci Rid;
        internal KomercijalnaRastojanja Kom;     // DIUM (OP_036); Ucitana = false kad skripta nije puštena
        internal Dictionary<string, List<ParametarRed>> Parametri = new Dictionary<string, List<ParametarRed>>();

        internal CenovnikPodaci Cenovnik(bool jeRid)
        {
            return jeRid ? Rid : Jeftina;
        }

        // Koeficijent iz parametra; bez parametra važi pravilo cene (CenovnikObracun.PraviloKoeficijenta), a ne 1.
        internal decimal? Koeficijent(SlucajPrevoza slucaj, DateTime datum)
        {
            string kljuc = CenovnikObracun.KljucKoeficijenta(slucaj);
            List<ParametarRed> redovi;
            decimal? v = kljuc != null && Parametri.TryGetValue(kljuc, out redovi) ? ParametriPravila.Nadji(redovi, datum) : null;
            return v ?? CenovnikObracun.PraviloKoeficijenta(slucaj);
        }

        // Razdvojeno puno-prazno: udeo pun (2/3) ili prazan (1/3) pravac; bez parametra važi pravilo.
        internal decimal? KoeficijentDela(bool puno, DateTime datum)
        {
            List<ParametarRed> redovi;
            string kljuc = puno ? CenovnikObracun.KljucRazdvojenoPuno : CenovnikObracun.KljucRazdvojenoPrazno;
            decimal? v = Parametri.TryGetValue(kljuc, out redovi) ? ParametriPravila.Nadji(redovi, datum) : null;
            return v ?? CenovnikObracun.PraviloUdela(puno);
        }

        // Prazno u jednom pravcu: masa po kojoj se čita cenovnik (1600 t, i bez OP_043).
        internal int MasaPrazno(DateTime datum)
        {
            List<ParametarRed> redovi;
            decimal? v = Parametri.TryGetValue(CenovnikObracun.KljucMasaPrazno, out redovi) ? ParametriPravila.Nadji(redovi, datum) : null;
            return v.HasValue && v.Value > 0 ? (int)v.Value : CenovnikObracun.PodrazumevanaMasaPrazno;
        }

        internal decimal KmTolerancija(DateTime datum)
        {
            List<ParametarRed> redovi;
            return (Parametri.TryGetValue(PonudeRepo.KljucTolerancije, out redovi) ? ParametriPravila.Nadji(redovi, datum) : null) ?? 15;
        }
    }

    // Ponude kupcima (SPECIFIKACIJA_PONUDE.md). Upis je samo u planiranje.OP_Ponuda*, a dbo (Partnerji, NHM, stanice, Largo) se samo čita.
    internal static class PonudeRepo
    {
        internal const string KljucTolerancije = "PONUDA_KM_TOLERANCIJA";
        internal const string KljucNajblizaMaxKm = "PONUDA_KOM_NAJBLIZA_MAX_KM";

        // ---------- Šifarnici i obračun ----------

        internal static SifarniciPonude Sifarnici()
        {
            var s = new SifarniciPonude();
            using (var c = Db.Open())
            {
                s.Platioci = Db.Table(c, null,
                    "IF OBJECT_ID(N'dbo.Partnerji', N'U') IS NOT NULL SELECT PaSifra AS ID, RTRIM(PaNaziv) AS Naziv FROM dbo.Partnerji WHERE Primalac = 1 ORDER BY PaNaziv " +
                    "ELSE SELECT CAST(NULL AS int) AS ID, CAST(NULL AS nvarchar(100)) AS Naziv WHERE 1 = 0");
                if (s.Platioci.Rows.Count == 0) s.Upozorenja.Add("Nema platilaca (dbo.Partnerji).");
                s.NHM = NHM(c, s.Upozorenja);

                // Stanica sa duplikatom: veza sa dbo.stanice može biti na duplikatu (DuplikatOd = ova stanica).
                DataTable st = Db.Table(c, null,
                    "SELECT s.ID, s.Naziv, COALESCE(s.IzvorniID, d.IzvorniID) AS IzvorniID, RTRIM(ds.Opis) AS NazivLargo, CAST(ISNULL(ds.Granicna, s.Granicna) AS bit) AS Granicna " +
                    "FROM planiranje.OP_Stanice s " +
                    "OUTER APPLY (SELECT TOP 1 x.IzvorniID FROM planiranje.OP_Stanice x WHERE x.DuplikatOd = s.ID AND x.IzvorniID IS NOT NULL ORDER BY x.ID) d " +
                    "LEFT JOIN dbo.stanice ds ON ds.ID = COALESCE(s.IzvorniID, d.IzvorniID) " +
                    "WHERE s.Aktivna = 1 AND s.DuplikatOd IS NULL " +
                    "AND EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v WHERE v.Aktivna = 1 AND v.KiM = 0 AND (v.StanicaAID = s.ID OR v.StanicaBID = s.ID)) " +
                    "ORDER BY s.Naziv");
                s.Stanice = st.Rows.Cast<DataRow>().Select(r => new StanicaPonude
                {
                    ID = Convert.ToInt32(r["ID"]),
                    Naziv = Convert.ToString(r["Naziv"]),
                    IzvorniID = PlanRepo.Ceo(r, "IzvorniID"),
                    NazivLargo = r.IsNull("NazivLargo") ? null : Convert.ToString(r["NazivLargo"]),
                    Granicna = !r.IsNull("Granicna") && Convert.ToBoolean(r["Granicna"])
                }).ToList();
                s.StaniceIzbor = st.DefaultView.ToTable(false, "ID", "Naziv");

                // Šifarnici Larga za zaglavlje Leada (isti kao RelSel u ponudba.bdf / povpkup.bdf); bez tabele lista je prazna.
                s.Referenti = SifarnikLarga(c, "dbo.Delavci", "DeSifra", "RTRIM(DeIme) + N'' '' + RTRIM(DePriimek)", "DeIme", "DePriimek");
                s.UsloviIsporuke = SifarnikLarga(c, "dbo.DobavPogoji", "DobPSifra", "RTRIM(DobPOpis)", "DobPOpis");
            }
            s.Artikli = Artikli();
            s.StaniceMape = StaniceRepo.Sve(false);
            s.VezeMape = StaniceRepo.Veze();
            return s;
        }

        // ID, Naziv iz šifarnika Larga. Tabela i izrazi su konstante iz koda (izraz naziva sa udvojenim navodnicima za EXEC);
        // kolone se proveravaju pre upita, pa šifarnik koji na bazi ne postoji daje praznu listu umesto greške.
        private static DataTable SifarnikLarga(SqlConnection c, string tabela, string kolonaSifre, string izrazNaziva, params string[] kolone)
        {
            string uslov = string.Join(" AND ", new[] { kolonaSifre }.Concat(kolone).Select(k => "COL_LENGTH(N'" + tabela + "', N'" + k + "') IS NOT NULL"));
            // ID je int (izbor u formi poredi int); šifra koja nije ceo broj se ne nudi.
            string id = "CASE WHEN LTRIM(RTRIM(CAST(" + kolonaSifre + " AS varchar(20)))) NOT LIKE ''%[^0-9]%'' AND LEN(LTRIM(RTRIM(CAST(" + kolonaSifre + " AS varchar(20))))) BETWEEN 1 AND 9 " +
                "THEN CAST(" + kolonaSifre + " AS int) END";
            return Db.Table(c, null,
                "IF " + uslov + " EXEC (N'SELECT ID, Naziv FROM (SELECT " + id + " AS ID, CAST(" + izrazNaziva + " AS nvarchar(100)) AS Naziv FROM " + tabela + ") x " +
                "WHERE ID IS NOT NULL ORDER BY Naziv') " +
                "ELSE SELECT CAST(NULL AS int) AS ID, CAST(NULL AS nvarchar(100)) AS Naziv WHERE 1 = 0");
        }

        // Podrazumevani podaci zaglavlja Leada: poslednja Tražnja istog partnera (PovKupcev), a bez nje njegova poslednja ponuda (Ponudba).
        // Kolone se čitaju ako postoje (SELECT *), pa nepoznata ili drugačija šema Larga ne obara ekran.
        internal static PodrazumevanoLeada Podrazumevano(int partner)
        {
            var p = new PodrazumevanoLeada();
            using (var c = Db.Open())
            {
                Func<string, string, string, DataRow> poslednji = (tabela, kolonaPartnera, kolonaBroja) =>
                    Db.Table(c, null,
                        "IF COL_LENGTH(N'" + tabela + "', N'" + kolonaPartnera + "') IS NOT NULL AND COL_LENGTH(N'" + tabela + "', N'" + kolonaBroja + "') IS NOT NULL " +
                        "EXEC (N'SELECT TOP 1 * FROM " + tabela + " WHERE " + kolonaPartnera + " = " + partner + " ORDER BY " + kolonaBroja + " DESC') " +
                        "ELSE SELECT 1 AS Nema WHERE 1 = 0").Rows.Cast<DataRow>().FirstOrDefault();
                Func<DataRow, string, string> txt = (r, k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k]).Trim() : null;
                Func<DataRow, string, int?> ceo = (r, k) => { int v; return int.TryParse(txt(r, k), out v) ? v : (int?)null; };

                DataRow t = poslednji("dbo.PovKupcev", "PkPart", "PkStPov");
                if (t != null)
                {
                    p.Izvor = "Tražnja " + txt(t, "PkStPov");
                    p.KontaktOsoba = txt(t, "PkKontOseba");
                    p.ReferentSifra = ceo(t, "PkRefer");
                    p.MestoTroska = txt(t, "PkSmSifra");
                    p.Modul = txt(t, "PkModul");
                    p.UsloviIsporukeSifra = ceo(t, "PkDobPogoji");
                    return p;
                }
                DataRow o = poslednji("dbo.Ponudba", "PonPart", "PonStPon");
                if (o != null)
                {
                    p.Izvor = "ponuda " + txt(o, "PonStPon");
                    p.KontaktOsoba = txt(o, "PonKontOseba");
                    p.ReferentSifra = ceo(o, "PonRefer");
                    p.MestoTroska = txt(o, "PonSmSifra");
                    p.Modul = txt(o, "PonModul");
                    p.UsloviIsporukeSifra = ceo(o, "PonDobPogoji");
                }
            }
            return p;
        }

        // NHM iz planiranje.tmpNHM (tarifa Srbija Kargo, isti šifarnik kao agent CimProvera, OP_916/OP_917); Broj je šifra od 8 cifara.
        // RID roba (cenovnik RID) je tarifni razred 2 (odluka korisnika 26.11.2026); NHM bez tarifnog razreda (glave) nema predlog.
        // Bez tmpNHM važi dbo.NHM, kao ranije.
        private static DataTable NHM(SqlConnection c, List<string> upozorenja)
        {
            if (!Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.tmpNHM', N'U') AS Tmp").Rows[0].IsNull("Tmp"))
                return Db.Table(c, null,
                    "SELECT RTRIM(t.Kod8) AS Broj, t.Kod4 + N' ' + SUBSTRING(t.Kod8, 5, 2) + N' ' + SUBSTRING(t.Kod8, 7, 2) + N' · ' + ISNULL(t.NazivLat, N'') " +
                    "+ ISNULL(N' (tarifni razred ' + CAST(t.TarifniRazred AS nvarchar(3)) + CASE WHEN t.TarifniRazred = 2 THEN N', RID)' ELSE N')' END, N'') AS Prikaz, " +
                    "t.NazivLat AS Naziv, CAST(CASE WHEN t.TarifniRazred IS NULL THEN NULL WHEN t.TarifniRazred = 2 THEN 1 ELSE 0 END AS bit) AS RID " +
                    "FROM planiranje.tmpNHM t ORDER BY t.Kod8");
            upozorenja.Add("Nema šifarnika NHM iz tarife (planiranje.tmpNHM, skripte OP_916 i OP_917): koristi se dbo.NHM.");
            return Db.Table(c, null,
                "IF OBJECT_ID(N'dbo.NHM') IS NOT NULL SELECT RTRIM(Broj) AS Broj, RTRIM(Broj) + N' · ' + RTRIM(Naziv) AS Prikaz, RTRIM(Naziv) AS Naziv, CAST(ISNULL(RID, 0) AS bit) AS RID FROM dbo.NHM ORDER BY Broj " +
                "ELSE SELECT CAST(NULL AS nvarchar(24)) AS Broj, CAST(NULL AS nvarchar(80)) AS Prikaz, CAST(NULL AS nvarchar(50)) AS Naziv, CAST(NULL AS bit) AS RID WHERE 1 = 0");
        }

        // Grupa proizvoda (ProdSkup) postoji posle OP_040; pre toga je null.
        internal static List<ArtikalLargo> Artikli()
        {
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null, "SELECT * FROM planiranje.OP_vPonudaArtikal WHERE Sifra IS NOT NULL AND Naziv IS NOT NULL ORDER BY Sifra");
            bool grupa = t.Columns.Contains("ProdSkup");
            return t.Rows.Cast<DataRow>().Select(r => new ArtikalLargo
            {
                Sifra = Convert.ToInt32(r["Sifra"]),
                Naziv = Convert.ToString(r["Naziv"]).Trim(),
                DoNaziv = r.IsNull("DoNaziv") ? "" : Convert.ToString(r["DoNaziv"]).Trim(),
                ProdSkup = grupa ? PlanRepo.Ceo(r, "ProdSkup") : null
            }).ToList();
        }

        internal static PodaciObracuna Obracun(DateTime datum)
        {
            var p = new PodaciObracuna
            {
                Mreza = Mreza(),
                Jeftina = CenovnikRepo.ZaObracun(CenovnikPodaci.Jeftina, datum),
                Rid = CenovnikRepo.ZaObracun(CenovnikPodaci.Rid, datum),
                Kom = KomRastojanja()
            };
            foreach (string k in CenovnikObracun.KljuceviKoeficijenata.Concat(new[] { KljucTolerancije, KljucNajblizaMaxKm }))
                p.Parametri[k] = ParametriRepo.ZaKljuc(k);
            p.Kom.NajblizaMaxKm = ParametriPravila.Nadji(p.Parametri[KljucNajblizaMaxKm], datum) ?? KomercijalnaRastojanja.PodrazumevanoNajblizaMaxKm;
            // ST 34 tamo gde se slaže sa DIUM (OP_038); nazivi se proveravaju po mreži.
            Graf mreza = p.Mreza;
            p.Kom.NalaziST34.AddRange(KomercijalnoST34.Izvedi(p.Kom, RedoviST34(), (a, b) => PonudeKm.Km(mreza, a, b)));
            return p;
        }

        // Očišćen ST 34 (OP_vKomST34); bez OP_038 prazno.
        internal static List<RedST34> RedoviST34()
        {
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null,
                    "IF OBJECT_ID(N'planiranje.OP_vKomST34', N'V') IS NULL SELECT CAST(NULL AS int) AS Nema WHERE 1 = 0 " +
                    "ELSE SELECT Pruga, Duzina, Km, Vrsta, GranicaSifra, StanicaID, Naziv FROM planiranje.OP_vKomST34");
            if (!t.Columns.Contains("Pruga")) return new List<RedST34>();
            return t.Rows.Cast<DataRow>().Select(r => new RedST34
            {
                Pruga = Convert.ToString(r["Pruga"]),
                Duzina = Convert.ToInt32(r["Duzina"]),
                Km = Convert.ToInt32(r["Km"]),
                Vrsta = Convert.ToString(r["Vrsta"]),
                Granica = r.IsNull("GranicaSifra") ? null : Convert.ToString(r["GranicaSifra"]).Trim(),
                StanicaID = PlanRepo.Ceo(r, "StanicaID"),
                Naziv = Convert.ToString(r["Naziv"])
            }).ToList();
        }

        // Aktivne veze mreže bez KiM, kao planiranje (PlanRepo.Ucitaj).
        internal static Graf Mreza()
        {
            var veze = new List<VezaMreze>();
            using (var c = Db.Open())
                foreach (DataRow r in Db.Table(c, null,
                    "SELECT v.ID, v.StanicaAID, v.StanicaBID, v.DuzinaKm, v.PrugaID, COALESCE(v.Elektrificirana, p.Elektrificirana) AS Elektrificirana " +
                    "FROM planiranje.OP_MrezaVeza v LEFT JOIN planiranje.OP_Pruga p ON p.ID = v.PrugaID " +
                    "WHERE v.Aktivna = 1 AND v.KiM = 0 AND v.DuzinaKm IS NOT NULL").Rows)
                    veze.Add(new VezaMreze
                    {
                        ID = Convert.ToInt32(r["ID"]),
                        A = Convert.ToInt32(r["StanicaAID"]),
                        B = Convert.ToInt32(r["StanicaBID"]),
                        Km = Convert.ToDecimal(r["DuzinaKm"]),
                        PrugaID = PlanRepo.Ceo(r, "PrugaID"),
                        Elektrificirana = r.IsNull("Elektrificirana") ? (bool?)null : Convert.ToBoolean(r["Elektrificirana"])
                    });
            return new Graf(veze);
        }

        // Komercijalna rastojanja DIUM (OP_vKomRastojanje): samo povezani redovi (StanicaID), granice sa povezanom stanicom
        // i tranzit između granica. Bez OP_036 vraća prazno (Ucitana = false), pa ponuda nudi samo mrežni km.
        internal static KomercijalnaRastojanja KomRastojanja()
        {
            var k = new KomercijalnaRastojanja();
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null,
                    "IF OBJECT_ID(N'planiranje.OP_vKomRastojanje', N'V') IS NULL SELECT CAST(NULL AS int) AS Nema WHERE 1 = 0 " +
                    "ELSE SELECT UIC, Naziv, JeGranica, StanicaID, GranicaSifra, GranicaNaziv, GranicaStanicaID, Km FROM planiranje.OP_vKomRastojanje " +
                    // Stanica sa dva reda za istu granicu (izveštaj OP_036): važi sopstveni DIUM red pre dodatnog, pa manji ID, uvek isto.
                    "ORDER BY CASE WHEN Naziv LIKE N'% (po DIUM %' THEN 1 ELSE 0 END, ID");
            if (!t.Columns.Contains("UIC")) return k;
            k.Ucitana = true;
            // Crna Gora nema DIUM: deo rute u CG ide po tarifnim km iz ST 34 (OP_052), a bez njih po mrežnom km (odluka korisnika 04.12.2026).
            using (var c = Db.Open())
            {
                // RegKljuc CG: i za stanice CG koje su preuzete iz dbo.stanice i zadržale svoju oznaku države (OP_049).
                foreach (DataRow r in Db.Table(c, null, "SELECT ID FROM planiranje.OP_Stanice WHERE Drzava = N'MNE' OR RegKljuc LIKE N'CG:%'").Rows)
                    k.StaniceBezDium.Add(Convert.ToInt32(r["ID"]));
                // Tarifni km deonica u CG iz ST 34 (OP_052); bez OP_052 prazno, pa deo u CG ide po mrežnom km.
                foreach (DataRow r in Db.Table(c, null,
                    "SELECT ID, KmKomercijalno FROM planiranje.OP_MrezaVeza WHERE Aktivna = 1 AND KmKomIzvor = N'ST34_CG' AND KmKomercijalno IS NOT NULL").Rows)
                    k.TarifaVezeCG[Convert.ToInt32(r["ID"])] = Convert.ToDecimal(r["KmKomercijalno"]);
            }
            foreach (DataRow r in t.Rows)
            {
                string g = Convert.ToString(r["GranicaSifra"]).Trim();
                k.NazivGranice[g] = Convert.ToString(r["GranicaNaziv"]);
                int? granicaStanica = PlanRepo.Ceo(r, "GranicaStanicaID");
                if (granicaStanica.HasValue) k.GranicaStanice[granicaStanica.Value] = g;
                int? km = PlanRepo.Ceo(r, "Km");
                if (Convert.ToBoolean(r["JeGranica"]))
                    k.Tranzit[KomercijalnaRastojanja.KljucTranzita(Convert.ToString(r["UIC"]).Trim(), g)] = km;
                else if (!r.IsNull("StanicaID"))
                {
                    int s = Convert.ToInt32(r["StanicaID"]);
                    string kljuc = KomercijalnaRastojanja.Kljuc(s, g);
                    if (k.Rastojanje.ContainsKey(kljuc)) continue;
                    k.Rastojanje[kljuc] = km;
                    if (!k.NazivStanice.ContainsKey(s)) k.NazivStanice[s] = Convert.ToString(r["Naziv"]);
                }
            }
            return k;
        }

        // Koeficijent za slučaj na dan ponude (kalkulator); bez parametra važi pravilo cene, a ne 1.
        internal static decimal? Koeficijent(SlucajPrevoza slucaj, DateTime datum)
        {
            string kljuc = CenovnikObracun.KljucKoeficijenta(slucaj);
            if (kljuc == null) return null;
            return ParametriPravila.Nadji(ParametriRepo.ZaKljuc(kljuc), datum, null, null, null) ?? CenovnikObracun.PraviloKoeficijenta(slucaj);
        }

        // ---------- Lista i učitavanje ----------

        internal static DataTable Lista(string status, int? platilac, DateTime? od, DateTime? doDatuma)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT p.ID, N'L-' + RIGHT(N'000' + CAST(p.ID AS nvarchar(10)), CASE WHEN p.ID > 9999 THEN LEN(CAST(p.ID AS nvarchar(10))) ELSE 4 END) AS Lead, " +
                    "p.Datum, p.PlatilacNaziv AS Platilac, p.Status, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_PonudaStavka s WHERE s.PonudaID = p.ID) AS Stavki, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_PonudaStavka s WHERE s.PonudaID = p.ID AND s.ArtikalStatus = N'NEMA') AS [Čeka artikal], " +
                    "(SELECT SUM(COALESCE(s.CenaRucna, s.CenaIzracunata)) FROM planiranje.OP_PonudaStavka s WHERE s.PonudaID = p.ID) AS [Ukupno EUR], " +
                    "(SELECT TOP 1 s1.Naziv + ISNULL(N'-' + s2.Naziv, N'') + N'-' + s3.Naziv FROM planiranje.OP_PonudaStavka s " +
                    " JOIN planiranje.OP_Stanice s1 ON s1.ID = s.Stanica1ID LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = s.Stanica2ID JOIN planiranje.OP_Stanice s3 ON s3.ID = s.Stanica3ID " +
                    " WHERE s.PonudaID = p.ID AND s.Tip = N'PREVOZ' ORDER BY s.RB) AS Relacija, " +
                    "p.Napomena, p.LargoPonStPon AS [Largo broj], p.Izmenio, p.Izmenjeno " +
                    "FROM planiranje.OP_Ponuda p " +
                    "WHERE (@st IS NULL OR p.Status = @st) AND (@pl IS NULL OR p.PlatilacID = @pl) " +
                    "AND (@od IS NULL OR p.Datum >= @od) AND (@do IS NULL OR p.Datum <= @do) ORDER BY p.ID DESC",
                    "@st", (object)status, "@pl", (object)platilac, "@od", (object)od?.Date, "@do", (object)doDatuma?.Date);
        }

        internal static PonudaOP Ucitaj(int id)
        {
            using (var c = Db.Open())
            {
                DataTable z = Db.Table(c, null, "SELECT * FROM planiranje.OP_Ponuda WHERE ID = @id", "@id", id);
                if (z.Rows.Count == 0) throw new InvalidOperationException("Ponuda " + PonudaOP.BrojZa(id) + " ne postoji.");
                DataRow r = z.Rows[0];
                var p = new PonudaOP
                {
                    ID = id,
                    Datum = Convert.ToDateTime(r["Datum"]),
                    PlatilacID = Convert.ToInt32(r["PlatilacID"]),
                    PlatilacNaziv = Convert.ToString(r["PlatilacNaziv"]),
                    Status = Convert.ToString(r["Status"]),
                    Valuta = Convert.ToString(r["Valuta"]).Trim(),
                    Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                    LargoPonStPon = PlanRepo.Ceo(r, "LargoPonStPon"),
                    RowVer = (byte[])r["RowVer"]
                };
                // Lead (OP_044): kolone su opcione, bez skripte polja ostaju prazna.
                Func<string, string> txt = k => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k]) : null;
                Func<string, int?> ceo = k => r.Table.Columns.Contains(k) ? PlanRepo.Ceo(r, k) : null;
                p.TekstMaila = txt("TekstMaila");
                p.KontaktOsoba = txt("KontaktOsoba");
                p.ReferentSifra = ceo("ReferentSifra");
                p.MestoTroska = txt("MestoTroska");
                p.Modul = txt("Modul");
                p.UsloviIsporukeSifra = ceo("UsloviIsporukeSifra");
                p.PrimalacID = ceo("PrimalacID");
                p.LargoTraznjaStPov = ceo("LargoTraznjaStPov");
                foreach (DataRow s in Db.Table(c, null,
                    "SELECT s.*, (SELECT COUNT(*) FROM planiranje.OP_PonudaJob j WHERE j.PonudaStavkaID = s.ID) AS BrojJobova " +
                    "FROM planiranje.OP_PonudaStavka s WHERE s.PonudaID = @id ORDER BY s.RB", "@id", id).Rows)
                    p.Stavke.Add(Stavka(s));
                return p;
            }
        }

        private static PonudaStavkaOP Stavka(DataRow s)
        {
            Func<string, string> txt = k => s.IsNull(k) ? null : Convert.ToString(s[k]);
            Func<string, bool?> bit = k => s.IsNull(k) ? (bool?)null : Convert.ToBoolean(s[k]);
            return new PonudaStavkaOP
            {
                ID = Convert.ToInt32(s["ID"]), RB = Convert.ToInt32(s["RB"]), Tip = Convert.ToString(s["Tip"]),
                Stanica1ID = PlanRepo.Ceo(s, "Stanica1ID"), Stanica2ID = PlanRepo.Ceo(s, "Stanica2ID"), Stanica3ID = PlanRepo.Ceo(s, "Stanica3ID"),
                Km1 = PlanRepo.Dec(s, "Km1"), Km2 = PlanRepo.Dec(s, "Km2"), NHM = txt("NHM"), JeRID = Convert.ToBoolean(s["JeRID"]),
                MasaT = Convert.ToInt32(s["MasaT"]), Pravac1Puno = bit("Pravac1Puno"), Pravac2Puno = bit("Pravac2Puno"),
                CenovnikID = PlanRepo.Ceo(s, "CenovnikID"), KmZaCenu = PlanRepo.Ceo(s, "KmZaCenu"), OsnovnaCena = PlanRepo.Dec(s, "OsnovnaCena"),
                Koeficijent = PlanRepo.Dec(s, "Koeficijent"), CenaIzracunata = PlanRepo.Dec(s, "CenaIzracunata"), CenaRucna = PlanRepo.Dec(s, "CenaRucna"),
                RazlogRucne = txt("RazlogRucne"), ObjasnjenjeCene = txt("ObjasnjenjeCene"), ArtikalSifra = PlanRepo.Ceo(s, "ArtikalSifra"),
                ArtikalNaziv = txt("ArtikalNaziv"), ArtikalStatus = Convert.ToString(s["ArtikalStatus"]), Opis = txt("Opis"),
                BrojJobova = s.Table.Columns.Contains("BrojJobova") ? Convert.ToInt32(s["BrojJobova"]) : 0,
                // Bez OP_037 kolona osnove nema: cena je do tada računata po mrežnom km.
                KmOsnov = s.Table.Columns.Contains("KmOsnov") ? Convert.ToString(s["KmOsnov"]) : PonudaStavkaOP.OsnovMrezni,
                KmKom1 = s.Table.Columns.Contains("KmKom1") ? PlanRepo.Dec(s, "KmKom1") : null,
                KmKom2 = s.Table.Columns.Contains("KmKom2") ? PlanRepo.Dec(s, "KmKom2") : null,
                KmKomIzvor = s.Table.Columns.Contains("KmKomIzvor") ? txt("KmKomIzvor") : null,
                RazdvojeniPravac = s.Table.Columns.Contains("RazdvojeniPravac") ? PlanRepo.Ceo(s, "RazdvojeniPravac") : null
            };
        }

        // ---------- Čuvanje ----------

        // Nova ili izmenjena predponuda sa stavkama i događajima u jednoj transakciji; vraća ID.
        internal static int Sacuvaj(PonudaOP p)
        {
            if (p.SamoCitanje) throw new InvalidOperationException("Ponuda " + p.Broj + " je " + (p.Status == PonudaOP.Upisana ? "upisana u Largo" : "otkazana") + " i ne menja se.");
            if (p.PlatilacID <= 0) throw new FormatException("Izaberite platioca.");
            if (p.Stavke.Count == 0) throw new FormatException("Ponuda nema nijednu stavku.");
            for (int i = 0; i < p.Stavke.Count; i++) p.Stavke[i].RB = i + 1;
            string status = p.IzvediStatus();

            bool nova = p.ID == 0;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (Db.Table(c, tx, "SELECT COL_LENGTH(N'planiranje.OP_PonudaStavka', N'KmOsnov') AS K").Rows[0].IsNull("K"))
                        throw new InvalidOperationException("U bazi nema kolona za osnovu km (mrežni ili komercijalni): pustite OP_037_PonudaKmOsnov.sql.");
                    // Razdvojeno puno-prazno (OP_043): kolona je opciona, pa se upisuje posebno; bez skripte se razdvojena ponuda ne čuva.
                    bool imaRazdvoji = !Db.Table(c, tx, "SELECT COL_LENGTH(N'planiranje.OP_PonudaStavka', N'RazdvojeniPravac') AS K").Rows[0].IsNull("K");
                    if (!imaRazdvoji && p.Stavke.Any(s => s.RazdvojeniPravac.HasValue))
                        throw new InvalidOperationException("Razdvajanje punog od praznog traži skriptu OP_043_PonudaRazdvoji.sql na bazi.");
                    if (nova)
                    {
                        using (var cmd = Db.Command(c, tx,
                            "INSERT planiranje.OP_Ponuda (Datum, PlatilacID, PlatilacNaziv, Status, Valuta, Napomena, Izmenio) VALUES (@d, @pl, @pn, @st, @v, @n, @k); SELECT CAST(SCOPE_IDENTITY() AS int);",
                            "@d", p.Datum.Date, "@pl", p.PlatilacID, "@pn", Skrati(p.PlatilacNaziv, 100), "@st", status, "@v", p.Valuta, "@n", (object)Skrati(p.Napomena, 500), "@k", PlaniranjeDb.Korisnik))
                            p.ID = Convert.ToInt32(cmd.ExecuteScalar());
                        Db.Lock(c, tx, "OP_Ponuda_" + p.ID);
                        foreach (PonudaStavkaOP s in p.Stavke) Dodaj(c, tx, p.ID, s);
                        Dogadjaj(c, tx, p.ID, null, "NACRT_NAPRAVLJEN", "Predponuda " + p.Broj + ": " + p.Stavke.Count + " stavki, platilac " + p.PlatilacNaziv + ".");
                        foreach (PonudaStavkaOP s in p.Stavke) DogadjajiStavke(c, tx, p.ID, null, s);
                    }
                    else
                    {
                        Db.Lock(c, tx, "OP_Ponuda_" + p.ID);
                        DataTable trenutno = Db.Table(c, tx, "SELECT Status FROM planiranje.OP_Ponuda WHERE ID = @id", "@id", p.ID);
                        if (trenutno.Rows.Count == 0) throw new InvalidOperationException("Ponuda " + p.Broj + " ne postoji.");
                        string bio = Convert.ToString(trenutno.Rows[0]["Status"]);
                        if (bio == PonudaOP.Upisana || bio == PonudaOP.Otkazana) throw new InvalidOperationException("Ponuda " + p.Broj + " je u međuvremenu " + (bio == PonudaOP.Upisana ? "upisana u Largo" : "otkazana") + ".");
                        PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                            "UPDATE planiranje.OP_Ponuda SET Datum = @d, PlatilacID = @pl, PlatilacNaziv = @pn, Status = @st, Napomena = @n, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv",
                            "@d", p.Datum.Date, "@pl", p.PlatilacID, "@pn", Skrati(p.PlatilacNaziv, 100), "@st", status, "@n", (object)Skrati(p.Napomena, 500), "@k", PlaniranjeDb.Korisnik, "@id", p.ID, "@rv", p.RowVer);

                        var stare = Db.Table(c, tx,
                            "SELECT s.*, (SELECT COUNT(*) FROM planiranje.OP_PonudaJob j WHERE j.PonudaStavkaID = s.ID) AS BrojJobova FROM planiranje.OP_PonudaStavka s WHERE s.PonudaID = @id",
                            "@id", p.ID).Rows.Cast<DataRow>().Select(Stavka).ToDictionary(s => s.ID);
                        // Redni brojevi se prvo pomeraju u negativne, da preraspodela ne udari u jedinstveni (PonudaID, RB).
                        using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_PonudaStavka SET RB = -RB WHERE PonudaID = @id AND RB > 0", "@id", p.ID))
                            cmd.ExecuteNonQuery();
                        // Deo koji postaje ceo prevoz u jednom pravcu ne sme da zadrži pravac dok se menja (CK_OP_PonudaStavka_Razdvojeni);
                        // pravac se upisuje ponovo posle izmene stavki.
                        if (imaRazdvoji)
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_PonudaStavka SET RazdvojeniPravac = NULL WHERE PonudaID = @id AND RazdvojeniPravac IS NOT NULL", "@id", p.ID))
                                cmd.ExecuteNonQuery();
                        foreach (PonudaStavkaOP stara in stare.Values.Where(x => !p.Stavke.Any(s => s.ID == x.ID)))
                        {
                            if (stara.BrojJobova > 0) throw new InvalidOperationException("Stavka " + Opis(stara) + " je vezana za Job i ne može da se obriše.");
                            using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_PonudaStavka WHERE ID = @id", "@id", stara.ID))
                                cmd.ExecuteNonQuery();
                            Dogadjaj(c, tx, p.ID, null, "STAVKA_IZMENJENA", "Obrisana stavka " + Opis(stara) + ".");
                        }
                        foreach (PonudaStavkaOP s in p.Stavke)
                        {
                            PonudaStavkaOP stara;
                            if (s.ID == 0 || !stare.TryGetValue(s.ID, out stara))
                            {
                                s.ID = 0;
                                Dodaj(c, tx, p.ID, s);
                                Dogadjaj(c, tx, p.ID, s.ID, "STAVKA_IZMENJENA", "Dodata stavka " + Opis(s) + ".");
                                DogadjajiStavke(c, tx, p.ID, null, s);
                                continue;
                            }
                            Izmeni(c, tx, s);
                            string razlike = Razlike(stara, s);
                            if (razlike.Length > 0) Dogadjaj(c, tx, p.ID, s.ID, "STAVKA_IZMENJENA", "Stavka " + Opis(s) + ": " + razlike);
                            DogadjajiStavke(c, tx, p.ID, stara, s);
                        }
                        Dogadjaj(c, tx, p.ID, null, "PONUDA_IZMENJENA", "Predponuda " + p.Broj + " sačuvana: " + p.Stavke.Count + " stavki, status " + status + ".");
                    }
                    if (imaRazdvoji)
                        foreach (PonudaStavkaOP s in p.Stavke.Where(x => x.RazdvojeniPravac.HasValue))
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_PonudaStavka SET RazdvojeniPravac = @r WHERE ID = @id", "@r", (object)s.RazdvojeniPravac ?? DBNull.Value, "@id", s.ID))
                                cmd.ExecuteNonQuery();
                    SacuvajLead(c, tx, p);
                    var rowVer = (byte[])Db.Table(c, tx, "SELECT RowVer FROM planiranje.OP_Ponuda WHERE ID = @id", "@id", p.ID).Rows[0]["RowVer"];
                    tx.Commit();
                    p.Status = status;
                    p.RowVer = rowVer;
                    return p.ID;
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    if (nova) p.ID = 0;
                    throw;
                }
            }
        }

        // Lead (OP_044): tekst mejla i podaci zaglavlja Tražnje. Kolone su opcione; bez skripte se Lead čuva bez njih,
        // osim kad je tekst mejla upisan (tada se traži skripta, da se tekst ne izgubi).
        internal static bool ImaLeadKolone(SqlConnection c, SqlTransaction tx)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH(N'planiranje.OP_Ponuda', N'TekstMaila') AS K").Rows[0].IsNull("K");
        }

        private static void SacuvajLead(SqlConnection c, SqlTransaction tx, PonudaOP p)
        {
            if (!ImaLeadKolone(c, tx))
            {
                if (!string.IsNullOrWhiteSpace(p.TekstMaila))
                    throw new InvalidOperationException("Tekst mejla traži skriptu OP_044_Lead.sql na bazi.");
                return;
            }
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_Ponuda SET TekstMaila = @tm, KontaktOsoba = @ko, ReferentSifra = @rf, MestoTroska = @sm, Modul = @mo, " +
                "UsloviIsporukeSifra = @dp, PrimalacID = @pr WHERE ID = @id",
                "@tm", (object)(string.IsNullOrWhiteSpace(p.TekstMaila) ? null : p.TekstMaila) ?? DBNull.Value,
                "@ko", (object)Skrati(p.KontaktOsoba, 35) ?? DBNull.Value, "@rf", (object)p.ReferentSifra ?? DBNull.Value,
                "@sm", (object)Skrati(p.MestoTroska, 8) ?? DBNull.Value, "@mo", (object)Skrati(p.Modul, 10) ?? DBNull.Value,
                "@dp", (object)p.UsloviIsporukeSifra ?? DBNull.Value, "@pr", (object)p.PrimalacID ?? DBNull.Value, "@id", p.ID))
                cmd.ExecuteNonQuery();
        }

        private static readonly string KoloneStavke =
            "Tip, Stanica1ID, Stanica2ID, Stanica3ID, Km1, Km2, NHM, JeRID, MasaT, Pravac1Puno, Pravac2Puno, CenovnikID, KmZaCenu, OsnovnaCena, Koeficijent, " +
            "CenaIzracunata, CenaRucna, RazlogRucne, ObjasnjenjeCene, ArtikalSifra, ArtikalNaziv, ArtikalStatus, Opis, KmOsnov, KmKom1, KmKom2, KmKomIzvor";

        private static object[] ParametriStavke(PonudaStavkaOP s)
        {
            Func<object, object> v = x => x ?? DBNull.Value;
            return new object[]
            {
                "@rb", s.RB, "@tip", s.Tip, "@s1", v(s.Stanica1ID), "@s2", v(s.Stanica2ID), "@s3", v(s.Stanica3ID), "@k1", v(Km(s.Km1)), "@k2", v(Km(s.Km2)),
                "@nhm", v(Skrati(s.NHM, 24)), "@rid", s.JeRID, "@m", s.MasaT, "@p1", v(s.Pravac1Puno), "@p2", v(s.Pravac2Puno), "@cen", v(s.CenovnikID), "@kz", v(s.KmZaCenu),
                "@osn", v(Iznos(s.OsnovnaCena)), "@koef", v(s.Koeficijent.HasValue ? (object)Math.Round(s.Koeficijent.Value, 4) : null), "@ci", v(Iznos(s.CenaIzracunata)),
                "@cr", v(Iznos(s.CenaRucna)), "@raz", v(Skrati(s.RazlogRucne, 200)), "@obj", v(Skrati(s.ObjasnjenjeCene, 500)), "@as", v(s.ArtikalSifra),
                "@an", v(Skrati(s.ArtikalNaziv, 100)), "@ast", s.ArtikalStatus, "@op", v(Skrati(s.Opis, 200)), "@k", PlaniranjeDb.Korisnik,
                "@ko", s.KmOsnov ?? PonudaStavkaOP.OsnovMrezni, "@kk1", v(Km(s.KmKom1)), "@kk2", v(Km(s.KmKom2)), "@kki", v(s.KmKomIzvor)
            };
        }

        private static void Dodaj(SqlConnection c, SqlTransaction tx, int ponudaId, PonudaStavkaOP s)
        {
            var args = new List<object>(ParametriStavke(s)) { "@p", ponudaId };
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_PonudaStavka (PonudaID, RB, " + KoloneStavke + ", Izmenio) VALUES (@p, @rb, @tip, @s1, @s2, @s3, @k1, @k2, @nhm, @rid, @m, @p1, @p2, @cen, @kz, " +
                "@osn, @koef, @ci, @cr, @raz, @obj, @as, @an, @ast, @op, @ko, @kk1, @kk2, @kki, @k); SELECT CAST(SCOPE_IDENTITY() AS int);", args.ToArray()))
                s.ID = Convert.ToInt32(cmd.ExecuteScalar());
        }

        private static void Izmeni(SqlConnection c, SqlTransaction tx, PonudaStavkaOP s)
        {
            var args = new List<object>(ParametriStavke(s)) { "@id", s.ID };
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_PonudaStavka SET RB = @rb, Tip = @tip, Stanica1ID = @s1, Stanica2ID = @s2, Stanica3ID = @s3, Km1 = @k1, Km2 = @k2, NHM = @nhm, JeRID = @rid, MasaT = @m, " +
                "Pravac1Puno = @p1, Pravac2Puno = @p2, CenovnikID = @cen, KmZaCenu = @kz, OsnovnaCena = @osn, Koeficijent = @koef, CenaIzracunata = @ci, CenaRucna = @cr, " +
                "RazlogRucne = @raz, ObjasnjenjeCene = @obj, ArtikalSifra = @as, ArtikalNaziv = @an, ArtikalStatus = @ast, Opis = @op, " +
                "KmOsnov = @ko, KmKom1 = @kk1, KmKom2 = @kk2, KmKomIzvor = @kki, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id",
                args.ToArray()))
                cmd.ExecuteNonQuery();
        }

        // Ručna cena i artikal dobijaju svoj događaj kad se promene.
        private static void DogadjajiStavke(SqlConnection c, SqlTransaction tx, int ponudaId, PonudaStavkaOP stara, PonudaStavkaOP s)
        {
            if (s.CenaRucna.HasValue && (stara == null || stara.CenaRucna != s.CenaRucna || stara.RazlogRucne != s.RazlogRucne))
                Dogadjaj(c, tx, ponudaId, s.ID, "RUCNA_CENA", "Stavka " + Opis(s) + ": ručna cena " + s.CenaRucna.Value.ToString("N2") + " EUR"
                    + (s.CenaIzracunata.HasValue ? " (izračunata " + s.CenaIzracunata.Value.ToString("N0") + ")" : "") + ", razlog: " + s.RazlogRucne);
            if (s.ImaArtikal && (stara == null || stara.ArtikalSifra != s.ArtikalSifra || stara.ArtikalStatus != s.ArtikalStatus))
                Dogadjaj(c, tx, ponudaId, s.ID, "ARTIKAL_DODELJEN", "Stavka " + Opis(s) + ": artikal " + s.ArtikalSifra + " " + s.ArtikalNaziv
                    + (s.ArtikalStatus == PonudaStavkaOP.ArtikalRucno ? " (ručno)" : " (nađen po relaciji)") + ".");
        }

        private static string Razlike(PonudaStavkaOP a, PonudaStavkaOP b)
        {
            var r = new List<string>();
            if (a.MasaT != b.MasaT) r.Add("masa " + a.MasaT + " → " + b.MasaT + " t");
            if (a.Stanica1ID != b.Stanica1ID || a.Stanica2ID != b.Stanica2ID || a.Stanica3ID != b.Stanica3ID) r.Add("relacija");
            if (a.Pravac1Puno != b.Pravac1Puno || a.Pravac2Puno != b.Pravac2Puno) r.Add("smer");
            if (a.RazdvojeniPravac != b.RazdvojeniPravac) r.Add((a.OpisRazdvojenog ?? "ceo prevoz") + " → " + (b.OpisRazdvojenog ?? "ceo prevoz"));
            if (a.JeRID != b.JeRID || a.NHM != b.NHM) r.Add("NHM / vrsta robe");
            if (a.KmOsnov != b.KmOsnov) r.Add("osnova km " + CenovnikObracun.OpisOsnove(a.KmOsnov) + " → " + CenovnikObracun.OpisOsnove(b.KmOsnov));
            if (Iznos(a.CenaIzracunata) != Iznos(b.CenaIzracunata)) r.Add("izračunata cena " + Tekst(a.CenaIzracunata) + " → " + Tekst(b.CenaIzracunata));
            if (Iznos(a.CenaRucna) != Iznos(b.CenaRucna) && !b.CenaRucna.HasValue) r.Add("ručna cena uklonjena");
            if (a.Opis != b.Opis) r.Add("opis");
            return string.Join(", ", r);
        }

        private static string Opis(PonudaStavkaOP s)
        {
            return "RB " + s.RB + (s.Tip == PonudaStavkaOP.Usluga ? " (usluga " + s.Opis + ")" : " (" + s.MasaT + " t" + (s.RazdvojeniPravac.HasValue ? ", " + s.OpisRazdvojenog : "") + ")");
        }

        private static string Tekst(decimal? v)
        {
            return v.HasValue ? v.Value.ToString("N0") : "—";
        }

        private static decimal? Iznos(decimal? v)
        {
            return v.HasValue ? Math.Round(v.Value, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        }

        private static decimal? Km(decimal? v)
        {
            return v.HasValue ? Math.Round(v.Value, 1, MidpointRounding.AwayFromZero) : (decimal?)null;
        }

        private static string Skrati(string s, int n)
        {
            return s == null ? null : s.Length <= n ? s : s.Substring(0, n);
        }

        internal static void Dogadjaj(SqlConnection c, SqlTransaction tx, int ponudaId, int? stavkaId, string vrsta, string opis, string json = null)
        {
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_PonudaDogadjaj (PonudaID, StavkaID, Vrsta, Opis, Json, Korisnik) VALUES (@p, @s, @v, @o, @j, @k)",
                "@p", ponudaId, "@s", (object)stavkaId, "@v", vrsta, "@o", (object)Skrati(opis, 500), "@j", (object)json, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // ---------- Ostale radnje ----------

        // Kanal obaveštenja (mejl ili samo oznaka u programu) još nije određen (pitanje 3): upisuje se događaj.
        internal static void ObavestiKomercijalistu(int ponudaId, IEnumerable<Tuple<int, string>> stavkeIRelacije)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Ponuda_" + ponudaId);
                    foreach (Tuple<int, string> s in stavkeIRelacije)
                        Dogadjaj(c, tx, ponudaId, s.Item1, "KOMERCIJALISTA_OBAVESTEN", "Treba otvoriti artikal (MaticniPodatak) za relaciju „" + s.Item2 + "“.");
                    tx.Commit();
                }
                catch { try { tx.Rollback(); } catch (InvalidOperationException) { } throw; }
            }
        }

        internal static void Otkazi(int ponudaId, byte[] rowVer)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Ponuda_" + ponudaId);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Ponuda SET Status = N'OTKAZANA', Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv AND Status <> N'UPISANA'",
                        "@k", PlaniranjeDb.Korisnik, "@id", ponudaId, "@rv", rowVer);
                    Dogadjaj(c, tx, ponudaId, null, "PONUDA_OTKAZANA", "Predponuda " + PonudaOP.BrojZa(ponudaId) + " je otkazana.");
                    tx.Commit();
                }
                catch { try { tx.Rollback(); } catch (InvalidOperationException) { } throw; }
            }
        }

        // ---------- Job iz stavke (odeljak 8.4) ----------

        // dbo.stanice.ID za stanicu planiranja (IzvorniID, ili sa duplikata), kao u JobsRepo.
        private static string IzvornaStanica(string kolona)
        {
            return "(SELECT TOP 1 COALESCE(x.IzvorniID, (SELECT TOP 1 d.IzvorniID FROM planiranje.OP_Stanice d WHERE d.DuplikatOd = x.ID AND d.IzvorniID IS NOT NULL ORDER BY d.ID)) " +
                   "FROM planiranje.OP_Stanice x WHERE x.ID = " + kolona + ")";
        }

        // Stavke za Job: prevoz sa artiklom iz ponuda SPREMNA ili UPISANA, i svaka stavka već vezana za neki Job
        // (da se veza ne izgubi kad se ponuda kasnije promeni). Naziv počinje platiocem, pa ga kucanje suzi na stavke platioca.
        internal static DataTable StavkeZaJob()
        {
            DataTable t;
            using (var c = Db.Open())
            {
                // Dva dela razdvojene stavke (OP_043) imaju istu masu i relaciju, pa ih naziv razlikuje po pravcu.
                string razdvojeni = Db.Table(c, null, "SELECT COL_LENGTH(N'planiranje.OP_PonudaStavka', N'RazdvojeniPravac') AS K").Rows[0].IsNull("K")
                    ? "CAST(NULL AS tinyint)" : "s.RazdvojeniPravac";
                t = Db.Table(c, null,
                    "IF OBJECT_ID(N'planiranje.OP_PonudaJob', N'U') IS NULL " +
                    "SELECT CAST(NULL AS int) AS ID, CAST(NULL AS nvarchar(300)) AS Naziv WHERE 1 = 0 " +
                    "ELSE SELECT s.ID, s.PonudaID, s.RB, p.Status, p.PlatilacID, p.PlatilacNaziv, s.MasaT, s.NHM, s.Pravac1Puno, s.Pravac2Puno, " + razdvojeni + " AS RazdvojeniPravac, " +
                    "COALESCE(s.CenaRucna, s.CenaIzracunata) AS Cena, o1.Naziv AS Stanica1, o2.Naziv AS Stanica2, o3.Naziv AS Stanica3, " +
                    IzvornaStanica("s.Stanica1ID") + " AS Stanica1Largo, " + IzvornaStanica("s.Stanica2ID") + " AS Stanica2Largo, " + IzvornaStanica("s.Stanica3ID") + " AS Stanica3Largo, " +
                    // JOBS čuva dbo.NHM.ID; NHM stavke je šifra iz tmpNHM (8 cifara), pa važi najduža šifra iz dbo.NHM kojom počinje.
                    "(SELECT TOP 1 n.ID FROM dbo.NHM n WHERE REPLACE(RTRIM(n.Broj), N' ', N'') <> N'' AND REPLACE(s.NHM, N' ', N'') LIKE REPLACE(RTRIM(n.Broj), N' ', N'') + N'%' " +
                    " ORDER BY LEN(REPLACE(RTRIM(n.Broj), N' ', N'')) DESC, n.ID) AS NHMID, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_PonudaJob j WHERE j.PonudaStavkaID = s.ID) AS BrojJobova " +
                    "FROM planiranje.OP_PonudaStavka s JOIN planiranje.OP_Ponuda p ON p.ID = s.PonudaID " +
                    "LEFT JOIN planiranje.OP_Stanice o1 ON o1.ID = s.Stanica1ID LEFT JOIN planiranje.OP_Stanice o2 ON o2.ID = s.Stanica2ID LEFT JOIN planiranje.OP_Stanice o3 ON o3.ID = s.Stanica3ID " +
                    "WHERE s.Tip = N'PREVOZ' AND ((p.Status IN (N'SPREMNA', N'UPISANA') AND s.ArtikalStatus <> N'NEMA') " +
                    "OR EXISTS (SELECT 1 FROM planiranje.OP_PonudaJob j WHERE j.PonudaStavkaID = s.ID)) " +
                    "ORDER BY p.PlatilacNaziv, s.PonudaID DESC, s.RB");
            }
            if (t.Columns.Contains("Naziv")) return t;
            t.Columns.Add("Naziv", typeof(string));
            foreach (DataRow r in t.Rows)
            {
                string relacija = Convert.ToString(r["Stanica1"]) + (r.IsNull("Stanica2") ? "" : "-" + r["Stanica2"]) + "-" + r["Stanica3"];
                string status = Convert.ToString(r["Status"]);
                string deo = r.IsNull("RazdvojeniPravac") ? "" : " · " + new PonudaStavkaOP
                {
                    RazdvojeniPravac = Convert.ToInt32(r["RazdvojeniPravac"]),
                    Pravac1Puno = r.IsNull("Pravac1Puno") ? (bool?)null : Convert.ToBoolean(r["Pravac1Puno"]),
                    Pravac2Puno = r.IsNull("Pravac2Puno") ? (bool?)null : Convert.ToBoolean(r["Pravac2Puno"])
                }.OpisRazdvojenog;
                r["Naziv"] = r["PlatilacNaziv"] + " · " + PonudaOP.BrojZa(Convert.ToInt32(r["PonudaID"])) + " / " + r["RB"] + " · " + relacija + " · " + r["MasaT"] + " t" + deo
                    + (r.IsNull("Cena") ? "" : " · " + Convert.ToDecimal(r["Cena"]).ToString("N0") + " EUR")
                    + (Convert.ToInt32(r["BrojJobova"]) > 0 ? " · Job-ova: " + r["BrojJobova"] : "")
                    + (status == PonudaOP.Spremna || status == PonudaOP.Upisana ? "" : " · ponuda: " + status);
            }
            return t;
        }

        internal static DataTable Dogadjaji(int ponudaId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT d.Vreme, d.Korisnik, d.Vrsta, s.RB AS [Stavka RB], d.Opis FROM planiranje.OP_PonudaDogadjaj d " +
                    "LEFT JOIN planiranje.OP_PonudaStavka s ON s.ID = d.StavkaID WHERE d.PonudaID = @p ORDER BY d.ID DESC", "@p", ponudaId);
        }
    }
}
