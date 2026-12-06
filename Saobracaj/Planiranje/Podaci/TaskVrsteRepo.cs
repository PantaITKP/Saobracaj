using System;
using System.Data;
using System.Data.SqlClient;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Vrste taska i pravila radnih mesta (OP_054), granične stanice i vuča lokomotiva za predlog radnih mesta.
    internal static class TaskVrsteRepo
    {
        // OP_054 puštena: pravila, vrsta na tasku i Izvor/LokomotivaID na radnom mestu. Bez nje nema automatskih mesta.
        internal static bool Ima(SqlConnection c, SqlTransaction tx = null)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_TaskOsoblje', 'LokomotivaID') AS a").Rows[0].IsNull("a");
        }

        // Null dok OP_054 nije puštena.
        internal static PravilaOsoblja Ucitaj()
        {
            using (var c = Db.Open())
                return Ima(c) ? Ucitaj(c, null) : null;
        }

        internal static PravilaOsoblja Ucitaj(SqlConnection c, SqlTransaction tx)
        {
            var p = new PravilaOsoblja();
            foreach (DataRow r in Db.Table(c, tx, "SELECT Sifra, Naziv, Grupa, RB FROM planiranje.OP_TaskVrsta WHERE Aktivna = 1 ORDER BY RB, Sifra").Rows)
                p.Vrste.Add(new VrstaTaskaOP { Sifra = Convert.ToString(r["Sifra"]), Naziv = Convert.ToString(r["Naziv"]), Grupa = Convert.ToString(r["Grupa"]), RB = Convert.ToInt32(r["RB"]) });
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT VrstaTaska, Uloga, Broj, Stanica, Termin, TrajanjeMin, Pogon, RB, Napomena FROM planiranje.OP_TaskVrstaOsoblje WHERE Aktivno = 1 ORDER BY VrstaTaska, RB").Rows)
                p.Pravila.Add(new PraviloMesta
                {
                    VrstaTaska = Convert.ToString(r["VrstaTaska"]),
                    Uloga = Convert.ToString(r["Uloga"]),
                    Broj = Convert.ToInt32(r["Broj"]),
                    Stanica = Convert.ToString(r["Stanica"]),
                    Termin = Convert.ToString(r["Termin"]),
                    TrajanjeMin = Convert.ToInt32(r["TrajanjeMin"]),
                    Pogon = r.IsNull("Pogon") ? null : Convert.ToString(r["Pogon"]).Trim(),
                    RB = Convert.ToInt32(r["RB"]),
                    Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"])
                });
            // Granična je samo granični prelaz („… gr.“, kolona iz registra, OP_009); stara oznaka Granična (npr. Dimitrovgrad, Šid)
            // važi samo na bazi bez te kolone (odluka 6.12.2026).
            bool prelaz = !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_Stanice', 'GranicniPrelaz') AS a").Rows[0].IsNull("a");
            foreach (DataRow r in Db.Table(c, tx, "SELECT ID FROM planiranje.OP_Stanice WHERE " + (prelaz ? "GranicniPrelaz = 1" : "Granicna = 1")).Rows)
                p.Granicne.Add(Convert.ToInt32(r["ID"]));
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT l.ID, s.VrstaVuce FROM planiranje.OP_Lokomotive l JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = l.SerijaID WHERE s.VrstaVuce IS NOT NULL").Rows)
                p.PogonLokomotive[Convert.ToInt32(r["ID"])] = Convert.ToString(r["VrstaVuce"]).Trim();
            return p;
        }
    }
}
