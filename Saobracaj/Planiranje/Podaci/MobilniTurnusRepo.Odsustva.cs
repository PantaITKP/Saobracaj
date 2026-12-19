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

        // 015: odluka o zahtevu (status, obaveštenje, odsustvo, plan, zaključavanje) je u proceduri planiranje.OP_OdluciZahtevOdsustva –
        // poziva je MobilniTurnus.OdluciOdsustvoProcedurom (MobilniTurnusRepo.Odluke.cs).
    }
}
