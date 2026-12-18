using System;
using System.Data;
using System.Data.SqlClient;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // 015: odluka o zahtevu (odsustvo i izmena smene) ide samo kroz procedure baze (OP_080), iste za Saobracaj, telefon i web:
    // planiranje.OP_OdluciZahtevOdsustva i planiranje.OP_OdluciZahtevTurnusa (ugovor Mobile/UGOVOR_odluke.md).
    // Procedura proverava nadređenog (Delavci.DeOdobrava), stanje zahteva, menja plan uz istoriju, zaključava / otključava dane
    // i šalje obaveštenje – sve u jednoj transakciji. Test režim (KpServer:TestSamoZaposleni) proverava pozivalac (ovde).
    internal sealed class RezultatProcedure
    {
        internal bool Uspeh;
        internal string Poruka;
        internal int? NotifikacijaID;
        internal int DanaPromenjeno;
    }

    internal static partial class MobilniTurnus
    {
        internal const string IzvorOdluke = "Saobracaj";   // Forma u istoriji plana (OP_TurnusPlanDanIstorija.Forma)

        // Odsustvo: odluka 2 = odobri, 1 = odbij; zahtev koji je već odobren + odluka 1 = naknadno odbijanje (dani se otključavaju i vraćaju),
        // već odobren bez reda u evidenciji + odluka 2 = dopuna (bez obaveštenja).
        internal static RezultatProcedure OdluciOdsustvoProcedurom(ZahtevOdsustva z, int odluka, int odlucio, string napomena)
        {
            if (odluka != 1 && odluka != 2) throw new ArgumentOutOfRangeException("odluka");
            ProveriDozvoljen(z.Zaposleni);
            RezultatProcedure r = Pozovi("planiranje.OP_OdluciZahtevOdsustva", p =>
            {
                p.Add("@ZahtevID", SqlDbType.Int).Value = z.ID;
                p.Add("@Odluka", SqlDbType.Int).Value = odluka;
                p.Add("@OdlucioDeSifra", SqlDbType.Int).Value = odlucio;
                p.Add("@Napomena", SqlDbType.NVarChar, 250).Value = Tekst(napomena, 250);
            });
            OperationalDiagnostics.Write("Odluka o zahtevu odsustva " + z.ID + " (" + odluka + ", " + PlaniranjeDb.Korisnik + "): " + (r.Uspeh ? "" : "ODBIJENO – ") + r.Poruka);
            return r;
        }

        // Izmena smene: 'O' = odobri (pravilo dana koje je planer izabrao), 'N' = odbij; odobren zahtev + 'N' = naknadno odbijanje.
        internal static RezultatProcedure OdluciTurnusProcedurom(ZahtevSmene z, bool odobri, int odlucio, string napomena, int? praviloDanId, char? varijanta)
        {
            ProveriDozvoljen(z.DeSifra);
            RezultatProcedure r = Pozovi("planiranje.OP_OdluciZahtevTurnusa", p =>
            {
                p.Add("@ZahtevID", SqlDbType.Int).Value = z.ID;
                p.Add("@Odluka", SqlDbType.Char, 1).Value = odobri ? "O" : "N";
                p.Add("@OdlucioDeSifra", SqlDbType.Int).Value = odlucio;
                p.Add("@Napomena", SqlDbType.NVarChar, 1000).Value = Tekst(napomena, 1000);
                p.Add("@PraviloDanID", SqlDbType.Int).Value = praviloDanId.HasValue ? (object)praviloDanId.Value : DBNull.Value;
                p.Add("@Varijanta", SqlDbType.Char, 1).Value = varijanta.HasValue ? (object)varijanta.Value.ToString() : DBNull.Value;
            });
            OperationalDiagnostics.Write("Odluka o zahtevu smene #" + z.ID + " (" + (odobri ? "O" : "N") + ", " + PlaniranjeDb.Korisnik + "): " + (r.Uspeh ? "" : "ODBIJENO – ") + r.Poruka);
            return r;
        }

        private static object Tekst(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return DBNull.Value;
            s = s.Trim();
            return s.Length <= max ? s : s.Substring(0, max);
        }

        private static RezultatProcedure Pozovi(string procedura, Action<SqlParameterCollection> parametri)
        {
            using (var c = Db.Open())
            using (var cmd = new SqlCommand(procedura, c) { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 })
            {
                parametri(cmd.Parameters);
                cmd.Parameters.Add("@Izvor", SqlDbType.NVarChar, 20).Value = IzvorOdluke;
                cmd.Parameters.Add("@Korisnik", SqlDbType.NVarChar, 100).Value = (object)PlaniranjeDb.Korisnik ?? DBNull.Value;
                cmd.Parameters.Add("@TestOznaka", SqlDbType.Bit).Value = TestRezim;
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) throw new InvalidOperationException(procedura + " nije vratila rezultat.");
                    return new RezultatProcedure
                    {
                        Uspeh = Convert.ToBoolean(r["Uspeh"]),
                        Poruka = Convert.ToString(r["Poruka"]),
                        NotifikacijaID = r.IsDBNull(r.GetOrdinal("NotifikacijaID")) ? (int?)null : Convert.ToInt32(r["NotifikacijaID"]),
                        DanaPromenjeno = r.IsDBNull(r.GetOrdinal("DanaPromenjeno")) ? 0 : Convert.ToInt32(r["DanaPromenjeno"])
                    };
                }
            }
        }
    }
}
