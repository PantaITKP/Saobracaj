using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;

namespace Saobracaj.Planiranje.Podaci
{
    // „Prebaci u najavu“ (PROMPT_PrebaciUNajavu, faza 2; odluka 30.11.: bez pregleda – jedna potvrda, pa upis): podaci i upis grupa tmp posla u dbo.Najava.
    // Pravila su u Saobracaj.Common.NajavaIzTmp (testirana bez baze); upis: Saobracaj.Common.NajavaIzTmpUpis (dbo.InsertNajava + NajavaLog +
    // planiranje.tmpJobs.NajavaID1/2 + istorija, jedna transakcija). Ništa u dbo se ne menja osim novih redova Najava i NajavaLog.
    internal sealed class PodaciZaNajavu
    {
        internal TmpPosaoZaNajavu Posao;
        internal SifarnikNajave Sifarnik;
        internal List<GrupaZaNajavu> Grupe = new List<GrupaZaNajavu>();
        internal List<PredlogNajave> Predlozi = new List<PredlogNajave>();
        internal bool ImaVezu;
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

        internal static PodaciZaNajavu Ucitaj(int jobId)
        {
            var r = new PodaciZaNajavu();
            using (var c = Db.Open())
            {
                r.ImaVezu = NajavaIzTmpBaza.ImaVezu(c, null);
                r.Posao = NajavaIzTmpBaza.Posao(c, null, jobId);
                if (r.Posao == null) return r;
                r.Sifarnik = NajavaIzTmpBaza.Sifarnik(c, null);
                r.Grupe = NajavaIzTmp.Grupe(r.Posao);
                foreach (GrupaZaNajavu g in r.Grupe)
                {
                    if (!g.Prebacuje) continue;
                    // najava sa istim komentarom (veza izgubljena ili upisana pre OP_927) – ne prebacuje se ponovo
                    int? ranije = NajavaIzTmpBaza.NajavaPoKomentaru(c, null, jobId, g.Grupa);
                    if (ranije.HasValue) { g.Prebacuje = false; g.NajavaID = ranije; g.Razlog = "već prebačeno: najava " + ranije.Value; continue; }
                    r.Predlozi.Add(NajavaIzTmp.Predlog(r.Posao, g.Grupa, r.Sifarnik, PlaniranjeDb.Korisnik));
                }
            }
            return r;
        }

        /// <summary>Upis jedne grupe – svaka grupa u svojoj transakciji (greška u jednoj ne poništava već upisanu drugu). Vraća ID nove najave.</summary>
        internal static int Upisi(PredlogNajave n)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                int id = NajavaIzTmpUpis.Upisi(c, tx, n, PlaniranjeDb.Korisnik, true);
                tx.Commit();
                return id;
            }
        }
    }
}
