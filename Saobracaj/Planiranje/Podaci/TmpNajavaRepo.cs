using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;

namespace Saobracaj.Planiranje.Podaci
{
    // Veza CIM posla agenta (planiranje.tmpJobs) sa najavom: najave i teretnice već prebačene ranije („Prebaci u najavu“, PROMPT_PrebaciUNajavu) – za prikaz
    // na formi CIM poslovi. Novi prenos ide u JOBS (zahtev 005, CimUJobsRepo); pravo za dugme ostaje isto kao za unos najava.

    /// <summary>Teretnice izabranog posla za red ispod trake: prebačene (grupa → dbo.Teretnica.ID) i promene posle prebacivanja.</summary>
    internal sealed class StanjeTeretnica
    {
        internal List<KeyValuePair<int, int>> Prebacene = new List<KeyValuePair<int, int>>();
        internal List<string> Promene = new List<string>();
    }

    internal static class TmpNajavaRepo
    {
        // Pravo za dugme: isto kao za unos nove najave u frmNajava – grupa korisnika ima formu „frmNajava“ sa pravom Upis („Novi“) i Izmena („Sačuvaj“).
        internal const string KodFormeNajava = "frmNajava";

        internal static bool MozeDaUnosiNajave()
        {
            PravaForme p = PravaRepo.Ucitaj(KodFormeNajava);
            return p.Pristup && p.Upis && p.Izmena;
        }

        internal static bool ImaVezu()
        {
            using (var c = Db.Open()) return NajavaIzTmpBaza.ImaVezu(c, null);
        }

        /// <summary>Najave već upisane iz posla (NajavaID1/2), za red ispod trake i dugme „Otvori najavu“; bez OP_927 – prazno.</summary>
        internal static Dictionary<int, int> Prebaceno(int jobId)
        {
            var d = new Dictionary<int, int>();
            using (var c = Db.Open())
            {
                if (!NajavaIzTmpBaza.ImaVezu(c, null)) return d;
                DataTable t = Db.Table(c, null, "SELECT NajavaID1, NajavaID2 FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
                if (t.Rows.Count == 0) return d;
                if (!t.Rows[0].IsNull("NajavaID1")) d[1] = Convert.ToInt32(t.Rows[0]["NajavaID1"]);
                if (!t.Rows[0].IsNull("NajavaID2")) d[2] = Convert.ToInt32(t.Rows[0]["NajavaID2"]);
            }
            return d;
        }

        /// <summary>Prebačene teretnice i promene posle prebacivanja (bez OP_930 – prazno).</summary>
        internal static StanjeTeretnica Teretnice(int jobId)
        {
            var r = new StanjeTeretnica();
            using (var c = Db.Open())
            {
                if (!NajavaIzTmpTeretnicaUpis.ImaVezu(c, null)) return r;
                var p = NajavaIzTmpBaza.Posao(c, null, jobId);
                if (p == null) return r;
                var sve = NajavaIzTmpTeretnicaUpis.Teretnice(c, null, jobId);
                r.Prebacene = NajavaIzTmpTeretnica.Prebacene(p, sve);
                r.Promene = NajavaIzTmpTeretnica.PromenePosle(p, sve);
            }
            return r;
        }
    }
}
