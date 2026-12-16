using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    /// <summary>
    /// „Prebaci u najavu“: čitanje podataka za <see cref="NajavaIzTmp"/> – SAMO SELECT (planiranje.tmp*, planiranje.OP_Stanice, planiranje.tmpNHM i
    /// dbo šifarnici). Upis (dbo.InsertNajava) radi aplikacija Saobracaj.
    /// </summary>
    public static class NajavaIzTmpBaza
    {
        private static DataTable Tabela(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx) { CommandTimeout = 60 })
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var t = new DataTable();
                using (var da = new SqlDataAdapter(cmd)) da.Fill(t);
                return t;
            }
        }

        private static int? Int(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToInt32(r[k], CultureInfo.InvariantCulture) : (int?)null;
        private static decimal? Dec(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToDecimal(r[k], CultureInfo.InvariantCulture) : (decimal?)null;
        private static string Str(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k], CultureInfo.InvariantCulture).Trim() : null;

        /// <summary>Postoje li kolone planiranje.tmpJobs.NajavaID1/2 (skripta OP_927_tmp_NajavaVeza.sql).</summary>
        public static bool ImaVezu(SqlConnection c, SqlTransaction tx)
        {
            var t = Tabela(c, tx, "SELECT CASE WHEN COL_LENGTH('planiranje.tmpJobs', 'NajavaID1') IS NOT NULL AND COL_LENGTH('planiranje.tmpJobs', 'NajavaID2') IS NOT NULL " +
                "AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition LIKE N'%PREBACENO_U_NAJAVU%') THEN 1 ELSE 0 END AS d");
            return Convert.ToInt32(t.Rows[0]["d"], CultureInfo.InvariantCulture) == 1;
        }

        public static SifarnikNajave Sifarnik(SqlConnection c, SqlTransaction tx)
        {
            var s = new SifarnikNajave();
            foreach (DataRow r in Tabela(c, tx, "SELECT ID, RTRIM(ISNULL(Opis, '')) AS Opis, RTRIM(ISNULL(Drzava, '')) AS Drzava, RTRIM(ISNULL(Kod, '')) AS Kod FROM dbo.stanice").Rows)
                s.Stanice.Add(new StanicaNajave(Convert.ToInt32(r["ID"]), Convert.ToString(r["Opis"]), Convert.ToString(r["Drzava"]), Convert.ToString(r["Kod"])));
            // Dopuna 1 – praksa: izbori stanica u poslednjih 650 najava i teretnica (samo čitanje)
            const string ter = "SELECT StanicaOd AS S FROM (SELECT TOP 650 StanicaOd, StanicaDo FROM dbo.Teretnica ORDER BY ID DESC) t " +
                "UNION ALL SELECT StanicaDo FROM (SELECT TOP 650 StanicaOd, StanicaDo FROM dbo.Teretnica ORDER BY ID DESC) t";
            const string naj = "(SELECT TOP 650 Otpravna, Uputna, Otpravnagr, Uputnagr FROM dbo.Najava ORDER BY ID DESC) n";
            foreach (DataRow r in Tabela(c, tx, "SELECT S, COUNT(*) AS Broj FROM (" + ter + " UNION ALL SELECT Otpravnagr FROM " + naj + " UNION ALL SELECT Uputnagr FROM " + naj +
                ") x WHERE S IS NOT NULL GROUP BY S").Rows)
                s.PraksaGranica[Convert.ToInt32(r["S"])] = Convert.ToInt32(r["Broj"]);
            foreach (DataRow r in Tabela(c, tx, "SELECT S, COUNT(*) AS Broj FROM (" + ter + " UNION ALL SELECT Otpravna FROM " + naj + " UNION ALL SELECT Uputna FROM " + naj +
                ") x WHERE S IS NOT NULL GROUP BY S").Rows)
                s.PraksaStanica[Convert.ToInt32(r["S"])] = Convert.ToInt32(r["Broj"]);
            foreach (DataRow r in Tabela(c, tx, "SELECT ID, RTRIM(Naziv) AS Naziv, IzvorniID, RTRIM(ISNULL(Drzava, N'')) AS Drzava FROM planiranje.OP_Stanice").Rows)
                s.OpStanice[Convert.ToInt32(r["ID"])] = new OpStanicaNajave { ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]), IzvorniID = Int(r, "IzvorniID"), Drzava = Convert.ToString(r["Drzava"]) };
            foreach (DataRow r in Tabela(c, tx, "SELECT ID, Kod8 FROM planiranje.tmpNHM").Rows)
                s.TmpNhmKod8[Convert.ToInt32(r["ID"])] = Convert.ToString(r["Kod8"]).Trim();
            foreach (DataRow r in Tabela(c, tx, "SELECT ID, RTRIM(ISNULL(Broj, '')) AS Broj FROM dbo.NHM").Rows)
                s.Nhm[Convert.ToInt32(r["ID"])] = Convert.ToString(r["Broj"]);
            foreach (DataRow r in Tabela(c, tx, "SELECT DISTINCT RTRIM(Serija) AS Serija FROM dbo.VagoniSerije WHERE Serija IS NOT NULL").Rows)
                s.Serije.Add(Convert.ToString(r["Serija"]).Trim());
            foreach (DataRow r in Tabela(c, tx, "SELECT PaSifra, RTRIM(PaNaziv) AS PaNaziv, CASE WHEN Posiljalac = 1 THEN 1 ELSE 0 END AS Pos, " +
                "CASE WHEN Prevoznik = 1 THEN 1 ELSE 0 END AS Prev, CASE WHEN Primalac = 1 THEN 1 ELSE 0 END AS Prim FROM dbo.Partnerji").Rows)
            {
                int id = Convert.ToInt32(r["PaSifra"]);
                s.Partneri[id] = Convert.ToString(r["PaNaziv"]);
                if (Convert.ToInt32(r["Pos"]) == 1) s.OznakaPosiljalac.Add(id);
                if (Convert.ToInt32(r["Prev"]) == 1) s.OznakaPrevoznik.Add(id);
                if (Convert.ToInt32(r["Prim"]) == 1) s.OznakaPrimalac.Add(id);
            }
            return s;
        }

        private static readonly Regex JsonO = new Regex("\"o\"\\s*:\\s*\"([^\"]*)\""), JsonP = new Regex("\"p\"\\s*:\\s*(true|false)"),
            JsonSm = new Regex("\"sm\"\\s*:\\s*(\\d+)"), JsonVl = new Regex("\"vl\"\\s*:\\s*\"([^\"]*)\"");

        /// <summary>Zapis „TL:“ (JSON agenta) → obrazac, prazna kola, smer, vrsta lista.</summary>
        public static TmpListZaNajavu ListIzJsona(string json)
        {
            json = json ?? "";
            var l = new TmpListZaNajavu();
            var m = JsonO.Match(json); if (m.Success) l.Obrazac = m.Groups[1].Value;
            m = JsonP.Match(json); if (m.Success) l.Prazna = m.Groups[1].Value == "true";
            m = JsonSm.Match(json); if (m.Success) l.Smer = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            m = JsonVl.Match(json); if (m.Success) l.VrstaLista = m.Groups[1].Value;
            m = System.Text.RegularExpressions.Regex.Match(json, "\"pos\"\\s*:\\s*(\\d+)"); if (m.Success) l.Posiljalac = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            m = System.Text.RegularExpressions.Regex.Match(json, "\"pri\"\\s*:\\s*(\\d+)"); if (m.Success) l.Primalac = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return l;
        }

        /// <summary>Tmp posao sa tovarnim listovima i događajima; null kada posao ne postoji.</summary>
        public static TmpPosaoZaNajavu Posao(SqlConnection c, SqlTransaction tx, int id)
        {
            var t = Tabela(c, tx, "SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (t.Rows.Count == 0) return null;
            DataRow r = t.Rows[0];
            var p = new TmpPosaoZaNajavu
            {
                ID = id, Referenca = Str(r, "Referenca"), VrstaPosla = Str(r, "VrstaPosla"), StanjeGrupe1 = Str(r, "StanjeGrupe1"), StanjeGrupe2 = Str(r, "StanjeGrupe2"),
                Izvor = Str(r, "Izvor"),
                PlatilacID = Int(r, "PlatilacID"), PreuzimaOdID = Int(r, "PreuzimaOdID"), PredajeOperateruID = Int(r, "PredajeOperateruID"), PredajePartneruID = Int(r, "PredajePartneruID"),
                OtpravnaID = Int(r, "OtpravnaID"), UputnaID = Int(r, "UputnaID"), Stanica1ID = Int(r, "Stanica1ID"), Stanica2ID = Int(r, "Stanica2ID"), Stanica3ID = Int(r, "Stanica3ID"),
                NHM1 = Int(r, "NHM1"), NHM2 = Int(r, "NHM2"), BrojKola1 = Int(r, "BrojKola1"), BrojKola2 = Int(r, "BrojKola2"),
                Bruto1 = Dec(r, "Bruto1"), Neto1 = Dec(r, "Neto1"), Tara1 = Dec(r, "Tara1"), Duzina1 = Dec(r, "Duzina1"),
                Bruto2 = Dec(r, "Bruto2"), Neto2 = Dec(r, "Neto2"), Tara2 = Dec(r, "Tara2"), Duzina2 = Dec(r, "Duzina2"),
                SerijaKola1 = Str(r, "SerijaKola1"), SerijaKola2 = Str(r, "SerijaKola2"), RIDBroj1 = Str(r, "RIDBroj1"), RIDBroj2 = Str(r, "RIDBroj2"),
                OMBroj1 = Str(r, "OMBroj1"), OMBroj2 = Str(r, "OMBroj2"),
                NajavaID1 = Int(r, "NajavaID1"), NajavaID2 = Int(r, "NajavaID2"),
                UtovarnoMesto1ID = Int(r, "UtovarnoMesto1ID"), UtovarnoMesto2ID = Int(r, "UtovarnoMesto2ID"), UtovarnoMesto1Tekst = Str(r, "UtovarnoMesto1Tekst"), UtovarnoMesto2Tekst = Str(r, "UtovarnoMesto2Tekst"),
                PosiljalacID1 = Int(r, "PosiljalacID1"), PosiljalacID2 = Int(r, "PosiljalacID2"), PrimalacID1 = Int(r, "PrimalacID1"), PrimalacID2 = Int(r, "PrimalacID2"),
            };
            foreach (DataRow x in Tabela(c, tx, "SELECT TekstIzDokumenta FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona LIKE N'TL:%' ORDER BY ID", "@id", id).Rows)
                p.Listovi.Add(ListIzJsona(x.IsNull(0) ? "" : Convert.ToString(x[0])));
            // Dopuna 1: tekst sa dokumenta za stanice (šifra i naziv za dbo.Stanice); poslednji zapis po koloni
            foreach (DataRow x in Tabela(c, tx, "SELECT Kolona, CAST(TekstIzDokumenta AS nvarchar(max)) AS Tekst, Rubrika, Pouzdanost, CAST(ISNULL(RucnoIzmenjeno, 0) AS int) AS Rucno " +
                "FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona IN (N'OtpravnaID', N'UputnaID', N'Stanica1ID', N'Stanica2ID', N'Stanica3ID', N'KPTovarniList') ORDER BY ID",
                "@id", id).Rows)
                p.PoljaStanica[Str(x, "Kolona") ?? ""] = new PoljeStanice
                {
                    Kolona = Str(x, "Kolona") ?? "", Tekst = Str(x, "Tekst") ?? "", Rubrika = Str(x, "Rubrika") ?? "", Pouzdanost = Int(x, "Pouzdanost"),
                    Rucno = Convert.ToInt32(x["Rucno"], CultureInfo.InvariantCulture) != 0,
                };
            bool grupa = Convert.ToInt32(Tabela(c, tx, "SELECT CASE WHEN COL_LENGTH('planiranje.tmpJobsDogadjaj', 'Grupa') IS NULL THEN 0 ELSE 1 END AS d").Rows[0]["d"]) == 1;
            foreach (DataRow x in Tabela(c, tx, "SELECT ID, Tip, MestoID, Vreme, Vrednost, " + (grupa ? "Grupa" : "CAST(NULL AS tinyint) AS Grupa") +
                " FROM planiranje.tmpJobsDogadjaj WHERE JobID = @id", "@id", id).Rows)
                p.Dogadjaji.Add(new TmpDogadjajZaNajavu
                {
                    ID = Convert.ToInt32(x["ID"]), Tip = Str(x, "Tip") ?? "", MestoID = Int(x, "MestoID"),
                    Vreme = x.IsNull("Vreme") ? (DateTime?)null : Convert.ToDateTime(x["Vreme"], CultureInfo.InvariantCulture),
                    Vrednost = Str(x, "Vrednost") ?? "", Grupa = Int(x, "Grupa"),
                });
            return p;
        }

        /// <summary>Najava upisana iz ove grupe (po komentaru „Iz agenta CimProvera: tmp posao N, grupa G“) – kada veza u tmpJobs ne postoji ili je izgubljena.</summary>
        public static int? NajavaPoKomentaru(SqlConnection c, SqlTransaction tx, int jobId, int grupa)
        {
            var t = Tabela(c, tx, "SELECT MAX(ID) AS ID FROM dbo.Najava WHERE Komentar LIKE @k AND Status <> 8",
                "@k", NajavaIzTmp.KomentarZaPretragu(jobId, grupa).Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%");
            return t.Rows[0].IsNull("ID") ? (int?)null : Convert.ToInt32(t.Rows[0]["ID"]);
        }
    }
}
