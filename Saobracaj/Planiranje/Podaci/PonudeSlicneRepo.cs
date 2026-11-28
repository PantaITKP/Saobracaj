using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class RezultatSlicnih
    {
        internal DataTable Tabela;
        internal int LargoUkupno;       // stavki ponuda u Largu (pogled OP_vPonudaLargo), bez filtera
        internal int LargoSaNHM;        // od toga sa prepoznatim NHM-om
        internal bool ImaOsnovu;        // pogled ima KmOsnov (OP_037), pa se daljina poredi samo sa km iste osnove
        internal bool Odseceno;         // nađeno je više od NajviseRedova: prikazane su najnovije
        internal bool OdsecenoCitanje;  // uz filter relacije pregledano je samo najnovijih NajviseZaRelaciju stavki
    }

    // Pretraga sličnih ponuda (odeljak 8.2 specifikacije ponuda): naše stavke i stavke iz Larga (OP_vPonudaSlicne).
    internal static class PonudeSlicneRepo
    {
        internal const int NajviseRedova = 3000;
        internal const int NajviseZaRelaciju = 50000;

        // Partneri koji imaju ponude (naše ili iz Larga), sa brojem stavki, za listu sa čekiranjem.
        internal static DataTable Partneri()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT PartnerID AS ID, MAX(Partner) AS Naziv, COUNT(*) AS Broj FROM planiranje.OP_vPonudaSlicne " +
                    "WHERE PartnerID IS NOT NULL GROUP BY PartnerID ORDER BY MAX(Partner)");
        }

        // Svaki uslov je opcion (null = ne traži po njemu); partneri: null ili prazno = svi.
        // Daljina se poredi sa km iste osnove (osnov: MREZNI ili KOMERCIJALNI, DORADA_KOMERCIJALNI_KM.md, odeljak 5).
        // Largo stavke nemaju km, a stavke druge osnove nemaju uporediv km: uz „bez km“ filter po daljini ih ne isključuje.
        // NHM se poredi po zajedničkom početku (2810 nalazi 28100000 i obrnuto).
        // Relacija se traži po rečima normalizovanog naziva, bez obzira na redosled i na „gr“ uz graničnu stanicu.
        internal static RezultatSlicnih Trazi(IList<int> partneri, decimal? kmOd, decimal? kmDo, bool bezKm, string nhm, string relacija, string osnov)
        {
            string nhmCifre = nhm == null ? null : new string(nhm.Where(char.IsDigit).ToArray());
            if (nhmCifre != null && nhmCifre.Length == 0) nhmCifre = null;
            var args = new List<object> { "@od", (object)kmOd, "@do", (object)kmDo, "@bez", bezKm, "@nhm", (object)nhmCifre, "@osn", osnov ?? PonudaStavkaOP.OsnovMrezni };
            string uslovPartnera = "";
            if (partneri != null && partneri.Count > 0)
            {
                var imena = new List<string>();
                for (int i = 0; i < partneri.Count; i++)
                {
                    imena.Add("@p" + i);
                    args.Add("@p" + i);
                    args.Add(partneri[i]);
                }
                uslovPartnera = "AND PartnerID IN (" + string.Join(", ", imena) + ") ";
            }

            // Relacija se filtrira u programu (normalizovani nazivi), pa se tada čita širi skup, a prikaz se ograničava posle filtera.
            HashSet<string> reci = Reci(relacija);
            int citaj = reci.Count > 0 ? NajviseZaRelaciju : NajviseRedova;
            var r = new RezultatSlicnih();
            using (var c = Db.Open())
            {
                r.ImaOsnovu = !Db.Table(c, null, "SELECT COL_LENGTH(N'planiranje.OP_vPonudaSlicne', N'KmOsnov') AS K").Rows[0].IsNull("K");
                string uslovDaljine = r.ImaOsnovu
                    ? "AND ((@od IS NULL AND @do IS NULL) OR (@bez = 1 AND (Km IS NULL OR ISNULL(KmOsnov, N'') <> @osn)) " +
                      "OR (Km IS NOT NULL AND KmOsnov = @osn AND (@od IS NULL OR Km >= @od) AND (@do IS NULL OR Km <= @do))) "
                    : "AND ((@od IS NULL AND @do IS NULL) OR (Km IS NULL AND @bez = 1) OR (Km IS NOT NULL AND (@od IS NULL OR Km >= @od) AND (@do IS NULL OR Km <= @do))) ";
                r.Tabela = Db.Table(c, null,
                    "SELECT TOP " + (citaj + 1) + " Izvor, Ponuda, Datum, Partner, Relacija, Km, " +
                    (r.ImaOsnovu ? "CASE KmOsnov WHEN N'KOMERCIJALNI' THEN N'komercijalni' WHEN N'MREZNI' THEN N'mrežni' END" : "CAST(NULL AS nvarchar(12))") + " AS [Osnova km], " +
                    "NHM, Bruto, EUR, Valuta, PonudaID, StavkaID, LargoPonStPon " +
                    "FROM planiranje.OP_vPonudaSlicne " +
                    "WHERE 1 = 1 " + uslovPartnera + uslovDaljine +
                    "AND (@nhm IS NULL OR NHM LIKE @nhm + N'%' OR (LEN(NHM) >= 4 AND @nhm LIKE NHM + N'%')) " +
                    "ORDER BY Datum DESC, Ponuda DESC",
                    args.ToArray());
                DataRow u = Db.Table(c, null,
                    "SELECT COUNT(*) AS Ukupno, SUM(CASE WHEN NHM IS NULL THEN 0 ELSE 1 END) AS SaNHM FROM planiranje.OP_vPonudaLargo").Rows[0];
                r.LargoUkupno = Convert.ToInt32(u["Ukupno"]);
                r.LargoSaNHM = u.IsNull("SaNHM") ? 0 : Convert.ToInt32(u["SaNHM"]);
            }

            // Red više od granice kaže da li ima još (TOP n + 1), pa poruka o odsecanju nije pogađanje po broju redova.
            if (r.Tabela.Rows.Count > citaj)
            {
                r.Tabela.Rows.RemoveAt(r.Tabela.Rows.Count - 1);
                if (reci.Count == 0) r.Odseceno = true; else r.OdsecenoCitanje = true;
            }
            if (reci.Count == 0) return r;
            DataTable filtrirano = r.Tabela.Clone();
            foreach (DataRow red in r.Tabela.Rows)
            {
                if (!reci.All(Reci(Convert.ToString(red["Relacija"])).Contains)) continue;
                if (filtrirano.Rows.Count >= NajviseRedova) { r.Odseceno = true; break; }
                filtrirano.ImportRow(red);
            }
            r.Tabela = filtrirano;
            return r;
        }

        // Reči normalizovanog naziva; „gr“ se ne traži, jer ga neke ponude pišu, a neke ne.
        internal static HashSet<string> Reci(string tekst)
        {
            return new HashSet<string>(StationNames.Normalize(tekst).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "gr"));
        }

        // Sve stavke jedne Largo ponude, za „Otvori“.
        internal static DataTable LargoStavke(int ponStPon)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT RB, ArtikalSifra AS Artikal, Relacija, Masa, Cena, Valuta, NHM, Napomena, Datum, Partner, Status " +
                    "FROM planiranje.OP_vPonudaLargo WHERE PonStPon = @p ORDER BY RB", "@p", ponStPon);
        }
    }
}
