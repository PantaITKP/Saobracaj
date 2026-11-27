using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class RezultatFaktura
    {
        internal DataTable Tabela;
        internal int Ukupno;            // stavki faktura u pogledu, bez filtera
        internal bool Odseceno;         // pročitano je najviše NajviseZaFilter redova
    }

    // Slične fakture (zahtev korisnika 26.11.2026): stavke Largo faktura iz planiranje.OP_vFakturaLargo (OP_039), samo čitanje.
    // Partner, datum i NHM se filtriraju u bazi; relacija, ista ruta i daljina u programu (ruta se čita iz naziva artikla).
    internal static class PonudeFaktureRepo
    {
        internal const int NajviseRedova = 3000;
        internal const int NajviseZaFilter = 50000;

        private const string BezPogleda = "IF OBJECT_ID(N'planiranje.OP_vFakturaLargo', N'V') IS NULL ";

        // Partneri koji imaju fakture, sa brojem stavki.
        internal static DataTable Partneri()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    BezPogleda + "SELECT CAST(NULL AS int) AS ID, CAST(NULL AS nvarchar(120)) AS Naziv WHERE 1 = 0 " +
                    "ELSE SELECT PartnerID AS ID, MAX(Partner) + N' (' + CAST(COUNT(*) AS nvarchar(10)) + N')' AS Naziv FROM planiranje.OP_vFakturaLargo " +
                    "WHERE PartnerID IS NOT NULL GROUP BY PartnerID ORDER BY MAX(Partner)");
        }

        // NHM se poredi po zajedničkom početku (2810 nalazi 28100000 i obrnuto), kao kod sličnih ponuda.
        internal static RezultatFaktura Trazi(int? partner, DateTime? od, DateTime? doDatuma, string nhm, int citaj)
        {
            string nhmCifre = nhm == null ? null : new string(nhm.Where(char.IsDigit).ToArray());
            if (nhmCifre != null && nhmCifre.Length == 0) nhmCifre = null;
            var r = new RezultatFaktura();
            using (var c = Db.Open())
            {
                r.Tabela = Db.Table(c, null,
                    BezPogleda + "SELECT CAST(NULL AS nvarchar(20)) AS Faktura WHERE 1 = 0 " +
                    "ELSE SELECT TOP " + (citaj + 1) + " Faktura, Datum, Partner, PartnerID, ArtikalSifra, NazivArtikla, NazivNaFakturi, Kolicina, JM, Kolicina2, JM2, Masa, Cena, Valuta, NHM " +
                    "FROM planiranje.OP_vFakturaLargo WHERE (@p IS NULL OR PartnerID = @p) AND (@od IS NULL OR Datum >= @od) AND (@do IS NULL OR Datum <= @do) " +
                    "AND (@nhm IS NULL OR NHM LIKE @nhm + N'%' OR (LEN(NHM) >= 4 AND @nhm LIKE NHM + N'%')) " +
                    "ORDER BY Datum DESC, Faktura DESC",
                    "@p", (object)partner, "@od", (object)od?.Date, "@do", (object)doDatuma?.Date, "@nhm", (object)nhmCifre);
                if (r.Tabela.Rows.Count > citaj)
                {
                    r.Odseceno = true;
                    r.Tabela.Rows.RemoveAt(r.Tabela.Rows.Count - 1);
                }
                r.Ukupno = Convert.ToInt32(Db.Table(c, null,
                    BezPogleda + "SELECT 0 AS N ELSE SELECT COUNT(*) AS N FROM planiranje.OP_vFakturaLargo").Rows[0]["N"]);
            }
            return r;
        }

        // Sve stavke jedne fakture, za „Otvori“.
        internal static DataTable Stavke(string faktura)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT RB, ArtikalSifra AS Artikal, NazivArtikla AS [Naziv artikla], NazivNaFakturi AS [Naziv na fakturi], Kolicina AS [Količina], JM, " +
                    "Kolicina2 AS [Količina 2], JM2 AS [JM 2], Masa AS [Bruto (t)], Cena, Valuta, NHM, Napomena, Datum, Partner FROM planiranje.OP_vFakturaLargo WHERE Faktura = @f ORDER BY RB",
                    "@f", faktura);
        }
    }
}
