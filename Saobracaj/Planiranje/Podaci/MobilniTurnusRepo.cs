using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.KpKlijent;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Dorada mobile 009: turnus i zahtevi zaposlenih preko servera kPrevozKP (ugovor integracija-saobracaj.md, odeljak 10).
    // Tabele planiranje.Mobile_* pravi kPrevozKP; Saobracaj upisuje objavu, odluke i obaveštenja (dbo.InsertNotifikacije).
    // Sve radi samo kad je KpServer:Enabled = true. Lokalni ključ KpServer:TestSamoZaposleni (Lozinke.config, van git-a)
    // ograničava svaki upis na navedene DeSifre i dodaje „[TEST]” na početak obaveštenja.
    internal static partial class MobilniTurnus
    {
        internal const string FormaZahteva = "Mobilna – zahtev";
        internal static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");

        internal static bool Ukljuceno
        {
            get
            {
                try { return KpSesija.Instanca.Ukljuceno; }
                catch { return false; }
            }
        }

        private static HashSet<int> samoZaposleni;
        private static bool procitano;

        // null = bez ograničenja (produkcija).
        internal static HashSet<int> SamoZaposleni
        {
            get
            {
                if (procitano) return samoZaposleni;
                procitano = true;
                try
                {
                    string v = (ConfigurationManager.AppSettings["KpServer:TestSamoZaposleni"] ?? "").Trim();
                    if (v.Length > 0)
                    {
                        var s = new HashSet<int>();
                        foreach (string deo in v.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int x;
                            if (int.TryParse(deo, NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) s.Add(x);
                        }
                        // Pogrešno upisan ključ ne sme da ukine zaštitu: prazan skup znači „nikome”.
                        samoZaposleni = s;
                    }
                }
                catch { samoZaposleni = new HashSet<int>(); }
                return samoZaposleni;
            }
        }

        internal static bool TestRezim { get { return SamoZaposleni != null; } }

        internal static bool Dozvoljen(int deSifra) { return SamoZaposleni == null || SamoZaposleni.Contains(deSifra); }

        internal static void ProveriDozvoljen(int deSifra)
        {
            if (!Dozvoljen(deSifra))
                throw new InvalidOperationException("Test režim (KpServer:TestSamoZaposleni): upis za zaposlenog " + deSifra + " nije dozvoljen.");
        }

        internal static string TekstObavestenja(string tekst)
        {
            string t = (TestRezim ? "[TEST] " : "") + (tekst ?? "").Trim();
            return t.Length <= 500 ? t : t.Substring(0, 497) + "…";
        }

        // Korisnik Saobracaja (Korisnici.Korisnik) i njegov DeSifra; null = korisnik nije vezan za zaposlenog.
        internal static int? MojDeSifra(SqlConnection c, SqlTransaction tx)
        {
            DataTable t = Db.Table(c, tx, "SELECT TOP 1 DeSifra FROM dbo.Korisnici WHERE RTRIM(Korisnik) = @k AND DeSifra IS NOT NULL", "@k", PlaniranjeDb.Korisnik);
            return t.Rows.Count == 0 ? (int?)null : Convert.ToInt32(t.Rows[0]["DeSifra"]);
        }

        internal static int? MojDeSifra()
        {
            using (var c = Db.Open()) return MojDeSifra(c, null);
        }

        // Obaveštenje zaposlenom samo kroz dbo.InsertNotifikacije (ugovor 5 i 10.5), u transakciji pozivaoca.
        // Procedura ne vraća ID (MAX + 1): red je u ovoj transakciji zaključan, pa je poslednji red sa istim primaocem, vrstom i putanjom naš.
        internal static int Obavesti(SqlConnection c, SqlTransaction tx, int kreirao, int zaposleni, string vrsta, string poruka, string putanja)
        {
            ProveriDozvoljen(zaposleni);
            DateTime sada = DateTime.Now;
            string tekst = TekstObavestenja(poruka);
            using (var cmd = new SqlCommand("dbo.InsertNotifikacije", c, tx) { CommandType = CommandType.StoredProcedure, CommandTimeout = 60 })
            {
                cmd.Parameters.Add("@Kreirao", SqlDbType.Int).Value = kreirao;
                cmd.Parameters.Add("@Korisnik", SqlDbType.Int).Value = zaposleni;
                cmd.Parameters.Add("@Poruka", SqlDbType.NVarChar, 500).Value = tekst;
                cmd.Parameters.Add("@DatumSlanja", SqlDbType.DateTime).Value = sada;
                cmd.Parameters.Add("@Procitao", SqlDbType.Bit).Value = false;
                cmd.Parameters.Add("@DatumCitanja", SqlDbType.DateTime).Value = sada;
                cmd.Parameters.Add("@VrstaObavestenja", SqlDbType.NVarChar, 50).Value = vrsta;
                cmd.Parameters.Add("@Putanja", SqlDbType.NVarChar, 300).Value = putanja ?? "";
                cmd.Parameters.Add("@DatumVazenja", SqlDbType.DateTime).Value = new DateTime(2900, 1, 1);
                cmd.ExecuteNonQuery();
            }
            DataTable t = Db.Table(c, tx, "SELECT MAX(ID) AS ID FROM dbo.Notifikacije WHERE Korisnik = @z AND VrstaObavestenja = @v AND Putanja = @p",
                                   "@z", zaposleni, "@v", vrsta, "@p", putanja ?? "");
            int id = t.Rows.Count == 0 || t.Rows[0].IsNull("ID") ? 0 : Convert.ToInt32(t.Rows[0]["ID"]);
            OperationalDiagnostics.Write("Mobilni turnus: obavestenje " + vrsta + " za " + zaposleni + " (Notifikacije.ID " + id + ", " + putanja + ").");
            return id;
        }

        internal static string NazivMeseca(DateTime mesec)
        {
            return Srpski.DateTimeFormat.GetMonthName(mesec.Month) + " " + mesec.Year;
        }

        internal static string PutanjaMeseca(DateTime mesec)
        {
            return "kp://turnus/" + mesec.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }

        // „5.1” (dan.mesec bez vodećih nula), kao u primeru ugovora.
        internal static string KratakDatum(DateTime d)
        {
            return d.Day.ToString(CultureInfo.InvariantCulture) + "." + d.Month.ToString(CultureInfo.InvariantCulture);
        }

        // Naziv tipa dana u tekstovima obaveštenja (ugovor 10.3; O = ostalo u Saobracaju).
        internal static string NazivTipaMalo(char tip)
        {
            switch (tip)
            {
                case 'D': return "dnevna";
                case 'N': return "noćna";
                case 'S': return "slobodan";
                case 'K': return "kod kuće";
                case TurnusStavke.OdmorIzNocne: return "odmor iz noćne";
                default: return "ostalo";
            }
        }
    }
}
