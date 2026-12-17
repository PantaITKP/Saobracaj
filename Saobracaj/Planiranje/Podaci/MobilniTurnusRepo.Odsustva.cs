using System;
using System.Data;
using System.Data.SqlClient;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Zahtev za slobodan dan / godišnji odmor (dbo.EvidencijaZahteva, samo kroz dbo.UpdateEvidencijaZahteva) i obaveštenje zaposlenom
    // o odluci (ugovor 10.4: planiranje.Mobile_ZahtevOdsustvaObavestenje sprečava dvostruko slanje).
    internal sealed class ZahtevOdsustva
    {
        internal int ID;
        internal int Zaposleni;
        internal string Radnik;
        internal int VrstaZahtevaID;
        internal DateTime Od, Do;
        internal int Status;            // 0 novo, 1 odbijeno, 2 odobreno
        internal string Napomena;       // napomena zaposlenog iz zahteva

        // VrstaZahtevaID 1 = slobodni dani (SD), 2 = godišnji odmor (GO), ostalo OS – isto kao pogled OP_vOdsustvoPlan (OP_065).
        internal string Kod { get { return VrstaZahtevaID == 1 ? "SD" : VrstaZahtevaID == 2 ? "GO" : "OS"; } }

        // „godišnji odmor od 05.01. do 09.01.” / „slobodan dan 05.01.” / „slobodne dane od 05.01. do 06.01.”
        internal string Opis
        {
            get
            {
                bool jedan = Od.Date == Do.Date;
                string period = jedan ? Od.ToString("dd.MM.") : "od " + Od.ToString("dd.MM.") + " do " + Do.ToString("dd.MM.");
                string vrsta = VrstaZahtevaID == 2 ? "godišnji odmor" : VrstaZahtevaID == 1 ? (jedan ? "slobodan dan" : "slobodne dane") : "odsustvo";
                return vrsta + " " + period;
            }
        }
    }

    internal sealed class RezultatOdlukeOdsustva
    {
        internal int? NotifikacijaID;   // null = odluka nije javljena (stari zahtev bez reda u Mobile_ZahtevOdsustvaObavestenje ili već javljena)
        internal string Javljeno;
    }

    internal static partial class MobilniTurnus
    {
        internal static ZahtevOdsustva ZahtevOdsustvaPoId(int id)
        {
            using (var c = Db.Open()) return ZahtevOdsustvaPoId(c, null, id);
        }

        private static ZahtevOdsustva ZahtevOdsustvaPoId(SqlConnection c, SqlTransaction tx, int id)
        {
            DataTable t = Db.Table(c, tx,
                "SELECT z.ID, z.Zaposleni, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Radnik, z.VrstaZahtevaID, z.DatumOd, z.DatumDo, ISNULL(z.Status, 0) AS Status, z.Napomena " +
                "FROM dbo.EvidencijaZahteva z LEFT JOIN dbo.Delavci d ON d.DeSifra = z.Zaposleni WHERE z.ID = @id", "@id", id);
            if (t.Rows.Count == 0) return null;
            DataRow r = t.Rows[0];
            return new ZahtevOdsustva
            {
                ID = id, Zaposleni = Convert.ToInt32(r["Zaposleni"]), Radnik = r.IsNull("Radnik") ? "" : Convert.ToString(r["Radnik"]),
                VrstaZahtevaID = r.IsNull("VrstaZahtevaID") ? 0 : Convert.ToInt32(r["VrstaZahtevaID"]),
                Od = Convert.ToDateTime(r["DatumOd"]).Date, Do = Convert.ToDateTime(r["DatumDo"]).Date, Status = Convert.ToInt32(r["Status"]),
                Napomena = r.IsNull("Napomena") ? "" : Convert.ToString(r["Napomena"]).Trim()
            };
        }

        // Odluka nadređenog u jednoj transakciji: dbo.UpdateEvidencijaZahteva (kao frmSlobodniDani do sada), pa – ako je zahtev javljen
        // nadređenom preko servera i odluka još nije javljena – Mobile_ZahtevOdsustvaObavestenje i OdsustvoOdgovor zaposlenom.
        // Plan turnusa se menja posle, u posebnoj transakciji (TurnusPlanRepo.UpisiOdobrenZahtev / UkloniOdobrenZahtev): ako ne uspe, odluka ostaje.
        // Mobile 010: promenjena odluka (odobreno → odbijeno ili obrnuto) se javlja ponovo (OdlukaStatus <> nova); ista odluka nikad dvaput.
        internal static RezultatOdlukeOdsustva OdluciOdsustvo(int zahtevId, int status, string napomenaZahteva, int odobrio, string napomenaZaposlenom)
        {
            if (status != 1 && status != 2) throw new ArgumentOutOfRangeException("status");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    ZahtevOdsustva z = ZahtevOdsustvaPoId(c, tx, zahtevId);
                    if (z == null) throw new InvalidOperationException("Zahtev " + zahtevId + " ne postoji.");
                    ProveriDozvoljen(z.Zaposleni);
                    string nap = napomenaZahteva ?? "";
                    if (nap.Length > 250) nap = nap.Substring(0, 250);
                    using (var cmd = new SqlCommand("dbo.UpdateEvidencijaZahteva", c, tx) { CommandType = CommandType.StoredProcedure, CommandTimeout = 60 })
                    {
                        cmd.Parameters.Add("@ID", SqlDbType.Int).Value = zahtevId;
                        cmd.Parameters.Add("@Napomena", SqlDbType.NVarChar, 250).Value = nap;
                        cmd.Parameters.Add("@Odobrio", SqlDbType.Int).Value = odobrio;
                        cmd.Parameters.Add("@Status", SqlDbType.Int).Value = status;
                        cmd.ExecuteNonQuery();
                    }
                    var rez = new RezultatOdlukeOdsustva();
                    int n;
                    using (var cmd = Db.Command(c, tx,
                        "UPDATE planiranje.Mobile_ZahtevOdsustvaObavestenje SET OdlukaStatus = @s, OdlukaJavljena = SYSDATETIME(), OdlukuJavio = @k " +
                        "WHERE ZahtevID = @id AND (OdlukaJavljena IS NULL OR ISNULL(OdlukaStatus, 0) <> @s)",
                        "@s", status, "@k", PlaniranjeDb.Korisnik, "@id", zahtevId))
                        n = cmd.ExecuteNonQuery();
                    if (n == 1)
                    {
                        string poruka = (z.Status == 2 && status == 1 ? "Odobreni zahtev za " : "Zahtev za ") + z.Opis +
                                        (status == 2 ? " je odobren." : (z.Status == 2 ? " je naknadno odbijen" : " je odbijen") +
                                                                        (string.IsNullOrWhiteSpace(napomenaZaposlenom) ? "." : ": " + napomenaZaposlenom.Trim()));
                        rez.NotifikacijaID = Obavesti(c, tx, odobrio, z.Zaposleni, "OdsustvoOdgovor", poruka, "kp://odsustvo-zahtev/" + zahtevId);
                        if (rez.NotifikacijaID > 0)
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.Mobile_ZahtevOdsustvaObavestenje SET OdlukaNotifikacijaID = @n WHERE ZahtevID = @id",
                                                        "@n", rez.NotifikacijaID.Value, "@id", zahtevId))
                                cmd.ExecuteNonQuery();
                        rez.Javljeno = "Zaposleni je obavešten (Notifikacije ID " + rez.NotifikacijaID + ").";
                    }
                    else
                    {
                        bool postoji = Db.Table(c, tx, "SELECT 1 FROM planiranje.Mobile_ZahtevOdsustvaObavestenje WHERE ZahtevID = @id", "@id", zahtevId).Rows.Count > 0;
                        rez.Javljeno = postoji ? "Odluka je zaposlenom već javljena ranije – novo obaveštenje se ne šalje."
                                               : "Zahtev nije stigao preko servera (stariji zahtev) – obaveštenje se ne šalje.";
                    }
                    tx.Commit();
                    OperationalDiagnostics.Write("Mobilni turnus, zahtev odsustva " + zahtevId + " status " + status + " (" + PlaniranjeDb.Korisnik + "): " + rez.Javljeno);
                    return rez;
                }
                catch { tx.Rollback(); throw; }
            }
        }
    }
}
