using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Nov matični podatak (artikal prevoza) u Largu, kao na ekranu „Unos i ažuriranje matičnih podataka“ (odluka korisnika 08.12.2026).
    // Polja koja korisnik unosi: naziv (MpNaziv, do 35 znakova) i puni naziv (MpDoNaziv, do 60), jedinica mere 1 (VOZ) i prodajna grupa
    // (1 = usluge prevoza). Ostalo je kao kod artikala prevoza od 2025 (1.462 od 1.463): Kod = šifra, oznaka i karakterni ključ S
    // (usluga), EAN je slučajan broj od 18 cifara, opis (RTF) i nule iz poslednjeg artikla prevoza. Šifra je MAX + 1.
    internal static class MaticniPodaciRepo
    {
        internal const int DuzinaNaziva = 35, DuzinaPunogNaziva = 60;
        private static readonly Random Slucajan = new Random();

        // Naziv rute od naziva stanica u Largu: velika slova, bez tačke na kraju („Šid gr.“ → „ŠID GR“), stanice spojene crticom.
        internal static string NazivRelacije(IEnumerable<StanicaPonude> stanice)
        {
            return string.Join("-", stanice.Select(s => (s.NazivLargo ?? s.Naziv ?? "").Trim().TrimEnd('.').Trim().ToUpper(new System.Globalization.CultureInfo("sr-Latn-RS"))));
        }

        // Šifarnici za dijalog: jedinice mere (MerskeEnote) i prodajne grupe (ProdSkup).
        internal static Tuple<DataTable, DataTable> Sifarnici()
        {
            using (var c = Db.Open())
                return Tuple.Create(
                    Db.Table(c, null, "SELECT RTRIM(MeSifra) AS ID, RTRIM(MeSifra) + ' · ' + RTRIM(ISNULL(MeNaziv, '')) AS Naziv FROM dbo.MerskeEnote ORDER BY MeSifra"),
                    Db.Table(c, null, "SELECT CAST(PsSifra AS int) AS ID, CAST(PsSifra AS varchar(10)) + ' · ' + RTRIM(ISNULL(PsOpis, '')) AS Naziv FROM dbo.ProdSkup ORDER BY PsSifra"));
        }

        // Postojeći artikli sa istim nazivom ili punim nazivom (upozorenje pre upisa).
        internal static List<string> IstiNaziv(string naziv, string puniNaziv)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT CAST(MpSifra AS varchar(10)) + ' · ' + RTRIM(MpNaziv) FROM dbo.MaticniPodatki WHERE RTRIM(MpNaziv) = @n OR RTRIM(MpDoNaziv) = @p OR RTRIM(MpNaziv) = @p",
                    "@n", naziv, "@p", puniNaziv).Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToList();
        }

        // probni = true: upis se izvrši pa poništi. Vraća šifru novog artikla i opis.
        internal static Tuple<int, string> NoviArtikalPrevoza(string naziv, string puniNaziv, string jm1, int prodajnaGrupa, bool probni)
        {
            naziv = (naziv ?? "").Trim();
            puniNaziv = (puniNaziv ?? "").Trim();
            jm1 = (jm1 ?? "").Trim().ToUpperInvariant();
            if (naziv.Length == 0) throw new FormatException("Unesite naziv artikla.");
            if (naziv.Length > DuzinaNaziva) throw new FormatException("Naziv ima " + naziv.Length + " znakova, a u Largu staje " + DuzinaNaziva + ": skratite ga (npr. „DIMITROV. GR“).");
            if (puniNaziv.Length == 0) puniNaziv = naziv;
            if (puniNaziv.Length > DuzinaPunogNaziva) throw new FormatException("Puni naziv ima " + puniNaziv.Length + " znakova, a u Largu staje " + DuzinaPunogNaziva + ".");
            if (jm1.Length == 0 || jm1.Length > 3) throw new FormatException("Jedinica mere 1 je šifra do 3 znaka (npr. VOZ).");

            string korisnik = PlaniranjeDb.Korisnik;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (Db.Table(c, tx, "SELECT 1 FROM dbo.MerskeEnote WHERE RTRIM(MeSifra) = @j", "@j", jm1).Rows.Count == 0)
                        throw new FormatException("Jedinica mere „" + jm1 + "“ ne postoji u Largu (dbo.MerskeEnote).");
                    if (Db.Table(c, tx, "SELECT 1 FROM dbo.ProdSkup WHERE PsSifra = @g", "@g", prodajnaGrupa).Rows.Count == 0)
                        throw new FormatException("Prodajna grupa " + prodajnaGrupa + " ne postoji u Largu (dbo.ProdSkup).");
                    Db.Lock(c, tx, "LARGO_BROJACI_MP");
                    int sifra = PonudeLargoRepo.Najveci(c, tx, "MaticniPodatki", "MpSifra") + 1;
                    DataRow sablon = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.MaticniPodatki WHERE MpSifProdSkup = @g AND RTRIM(MpSifKarKlj) = 'S' ORDER BY MpSifra DESC", "@g", prodajnaGrupa)
                        .Rows.Cast<DataRow>().FirstOrDefault()
                        ?? Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.MaticniPodatki WHERE RTRIM(MpSifKarKlj) = 'S' ORDER BY MpSifra DESC").Rows.Cast<DataRow>().FirstOrDefault();
                    if (sablon == null) throw new InvalidOperationException("U Largu nema nijedne usluge (MpSifKarKlj = S) koja može da posluži kao šablon.");
                    DateTime danas = DateTime.Today;
                    var red = new Dictionary<string, object>
                    {
                        { "NameOper", Skrati(korisnik, 20) }, { "Datum", danas }, { "fNameOper", Skrati(korisnik, 20) }, { "fDatum", danas },
                        { "MpSifra", sifra }, { "MpStaraSif", sifra.ToString() }, { "MpNaziv", naziv }, { "MpDoNaziv", puniNaziv },
                        { "MpSifKarKlj", "S" }, { "MpSifKarKljInt", "S" }, { "MpSifEnoteMere1", jm1 }, { "MpSifProdSkup", prodajnaGrupa },
                        { "MpBarCode", Ean(c, tx) }
                    };
                    // Iz šablona samo opis (prazan RTF) i podrazumevane nule; naziv, kodovi i jedinice su novi.
                    string[] kopiraj = { "MpOpis", "MpFaktPretEM12", "MpVodCas", "MpVodCasRez", "MpProc", "MpTeza", "MpSuhaTeza", "MpPrevzemDan", "MpGostota", "MpBrutoTeza", "Mp_Custom7", "Mp_Custom8", "Mp_Custom9" };
                    var nedostaju = new List<string>();
                    PonudeLargoRepo.Ubaci(c, tx, "dbo.MaticniPodatki", sablon, kopiraj, red, nedostaju);
                    DataTable prov = Db.Table(c, tx, "SELECT RTRIM(MpNaziv) AS N, RTRIM(MpDoNaziv) AS D, RTRIM(MpBarCode) AS E, MpSifProdSkup AS G FROM dbo.MaticniPodatki WHERE MpSifra = @s", "@s", sifra);
                    if (prov.Rows.Count != 1) throw new InvalidOperationException("Artikal " + sifra + " posle upisa nije nađen.");
                    string opis = (probni ? "PROBNO (ništa se ne čuva): " : "Upisano u Largo: ") + "artikal " + sifra + " · " + prov.Rows[0]["N"]
                        + Environment.NewLine + "Puni naziv: " + prov.Rows[0]["D"] + Environment.NewLine + "Kod: " + sifra + ", JM1: " + jm1 + ", prodajna grupa: " + prov.Rows[0]["G"]
                        + ", oznaka: usluga (S), EAN: " + prov.Rows[0]["E"] + "."
                        + (nedostaju.Count > 0 ? Environment.NewLine + "Napomena: " + string.Join("; ", nedostaju) : "");
                    if (probni) tx.Rollback(); else tx.Commit();
                    return Tuple.Create(sifra, opis);
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    throw;
                }
            }
        }

        // EAN kao u Largu: 18 slučajnih cifara (vodeće nule dozvoljene); ponavlja se dok nije jedinstven.
        private static string Ean(System.Data.SqlClient.SqlConnection c, System.Data.SqlClient.SqlTransaction tx)
        {
            for (int pokusaj = 0; pokusaj < 20; pokusaj++)
            {
                var sb = new StringBuilder(18);
                lock (Slucajan) for (int i = 0; i < 18; i++) sb.Append((char)('0' + Slucajan.Next(10)));
                string ean = sb.ToString();
                if (Db.Table(c, tx, "SELECT 1 FROM dbo.MaticniPodatki WHERE RTRIM(MpBarCode) = @e", "@e", ean).Rows.Count == 0) return ean;
            }
            throw new InvalidOperationException("Nije nađen slobodan EAN kod.");
        }

        private static string Skrati(string s, int n)
        {
            return s == null ? null : s.Length <= n ? s : s.Substring(0, n);
        }
    }
}
