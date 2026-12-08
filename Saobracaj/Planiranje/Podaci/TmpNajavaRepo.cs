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
    // PROMPT_PrebaciUNajavu_teretnica: u istoj transakciji i aktivne teretnice grupe → dbo.Teretnica / TeretnicaStavke (procedure forme frmTeretnica,
    // Saobracaj.Common.NajavaIzTmpTeretnica / NajavaIzTmpTeretnicaUpis) i veza planiranje.tmpTeretnica.TeretnicaID (OP_930).
    internal sealed class PodaciZaNajavu
    {
        internal TmpPosaoZaNajavu Posao;
        internal SifarnikNajave Sifarnik;
        internal List<GrupaZaNajavu> Grupe = new List<GrupaZaNajavu>();
        internal List<PredlogNajave> Predlozi = new List<PredlogNajave>();
        internal bool ImaVezu;
        // PROMPT_PrebaciUNajavu_teretnica: teretnice grupe (aktivne tmp teretnice → dbo.Teretnica) – ključ = grupa
        internal Dictionary<int, TeretniceGrupe> Teretnice = new Dictionary<int, TeretniceGrupe>();
        /// <summary>Grupe koje su već u najavi, a njihova aktivna teretnica još nije prebačena (grupa → najava): prenosi se samo teretnica.</summary>
        internal Dictionary<int, int> SamoTeretnica = new Dictionary<int, int>();
        internal bool ImaVezuTeretnice;
        // Dopuna 1: stanice grupe iz dbo.Stanice (predlog; korisnik ih menja u potvrdi) – ključ = grupa; sve tmp teretnice posla
        internal Dictionary<int, StaniceGrupe> Stanice = new Dictionary<int, StaniceGrupe>();
        internal List<TmpTeretnicaZaNajavu> SveTeretnice = new List<TmpTeretnicaZaNajavu>();
    }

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
                r.ImaVezuTeretnice = NajavaIzTmpTeretnicaUpis.ImaVezu(c, null);
                var sve = NajavaIzTmpTeretnicaUpis.Teretnice(c, null, jobId);
                r.SveTeretnice = sve;
                foreach (GrupaZaNajavu g in r.Grupe)
                {
                    if (!g.Prebacuje) continue;
                    // najava sa istim komentarom (veza izgubljena ili upisana pre OP_927) – ne prebacuje se ponovo
                    int? ranije = NajavaIzTmpBaza.NajavaPoKomentaru(c, null, jobId, g.Grupa);
                    if (ranije.HasValue) { g.Prebacuje = false; g.NajavaID = ranije; g.Razlog = "već prebačeno: najava " + ranije.Value; continue; }
                    // Dopuna 1: stanice najave i teretnice iz dbo.Stanice (isti izbor za oba)
                    r.Stanice[g.Grupa] = NajavaIzTmpStanice.Predlozi(r.Posao, g.Grupa, r.Sifarnik, sve, true);
                    r.Predlozi.Add(NajavaIzTmp.Predlog(r.Posao, g.Grupa, r.Sifarnik, PlaniranjeDb.Korisnik, r.Stanice[g.Grupa]));
                }
                // teretnice: za svaku grupu koja se prebacuje i za grupu koja je već u najavi a ima neprebačenu aktivnu teretnicu
                DateTime sada = DateTime.Now;
                foreach (PredlogNajave n in r.Predlozi)
                    r.Teretnice[n.Grupa] = NajavaIzTmpTeretnicaUpis.Pripremi(c, null, r.Posao, n.Grupa, r.Sifarnik, PlaniranjeDb.Korisnik, sada, sve, r.Stanice[n.Grupa]);
                if (r.ImaVezuTeretnice)
                    foreach (GrupaZaNajavu g in r.Grupe)
                    {
                        if (g.Prebacuje || !g.NajavaID.HasValue || r.Teretnice.ContainsKey(g.Grupa)) continue;
                        var stg = NajavaIzTmpStanice.Predlozi(r.Posao, g.Grupa, r.Sifarnik, sve, false);
                        var tg = NajavaIzTmpTeretnicaUpis.Pripremi(c, null, r.Posao, g.Grupa, r.Sifarnik, PlaniranjeDb.Korisnik, sada, sve, stg);
                        if (tg.Predlozi.Count == 0) continue;
                        r.Stanice[g.Grupa] = stg;
                        r.Teretnice[g.Grupa] = tg;
                        r.SamoTeretnica[g.Grupa] = g.NajavaID.Value;
                    }
            }
            return r;
        }

        /// <summary>
        /// Dopuna 1: posle izbora stanica u potvrdi – najave i teretnice se ponovo pripremaju sa izabranim stanicama (dbo.Stanice); ostalo kao pri učitavanju.
        /// </summary>
        internal static void Preracunaj(PodaciZaNajavu d)
        {
            using (var c = Db.Open())
            {
                DateTime sada = DateTime.Now;
                for (int i = 0; i < d.Predlozi.Count; i++)
                {
                    int g = d.Predlozi[i].Grupa;
                    d.Predlozi[i] = NajavaIzTmp.Predlog(d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, d.Stanice[g]);
                }
                foreach (int g in d.Teretnice.Keys.ToList())
                    d.Teretnice[g] = NajavaIzTmpTeretnicaUpis.Pripremi(c, null, d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, sada, d.SveTeretnice,
                        d.Stanice.TryGetValue(g, out var st) ? st : null);
            }
        }

        /// <summary>Stanice za padajuće liste potvrde – isti upit kao frmTeretnica / frmNajava (ID, Opis iz dbo.Stanice, po nazivu).</summary>
        internal static List<StanicaNajave> SifarnikStanica(PodaciZaNajavu d)
            => d.Sifarnik.Stanice.Where(x => (x.Naziv ?? "").Trim().Length > 0).OrderBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.ID).ToList();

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

        /// <summary>
        /// Upis jedne grupe – najava, log, veza, teretnice sa stavkama i istorija u JEDNOJ transakciji (greška bilo gde = ništa od te grupe);
        /// svaka grupa u svojoj transakciji (greška u jednoj ne poništava već upisanu drugu). najava = null: grupa je već u najavi, prenosi se samo teretnica.
        /// </summary>
        internal static NajavaIzTmpTeretnicaUpis.RezultatGrupe Upisi(PredlogNajave n, int? postojecaNajava, TeretniceGrupe teretnice)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                var rez = NajavaIzTmpTeretnicaUpis.UpisiGrupu(c, tx, n, postojecaNajava, teretnice, PlaniranjeDb.Korisnik);
                tx.Commit();
                return rez;
            }
        }
    }
}
