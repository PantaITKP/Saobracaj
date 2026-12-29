using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.8 (C1, UID 2682 → 2789 → 2793 / posao 3703): natovaren spisak bez tovarnog lista u mailu, a kola su deo posla koji već postoji – posao ima dva CIM-a
    /// (11 + 10 kola), teretnicu samo za jedan, a spisak (ZAHTEV ZA OM BROJ … drugi deo.xlsx, OM 4600 …xlsx) je drugi deo istog voza. Spisak dopunjuje
    /// aktivnu teretnicu tog posla (11 + 10 = 21) umesto da postane teretnica bez posla. Znaci (bar jedan) + iste stanice:
    /// (a) bar jedna ista kola sa aktivnom teretnicom posla; (b) list posla bez brojeva kola sa istim brojem kola i neto ±0,5 % (1.1.2).
    /// Uvek: zbir kola teretnice i novih kola ne sme da pređe broj kola grupe (invarijanta C2), i kandidat mora biti tačno jedan.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        internal const string ZnakListaBezKola = "tovarni list posla bez brojeva kola";

        internal sealed class ListBezKola { public int BrojKola; public double? NetoKg; }

        /// <summary>
        /// v3.3.8 (C1): da li je spisak deo posla – razlog ili null. <paramref name="istihSaTeretnicom"/> = kola spiska koja su već u aktivnoj teretnici grupe,
        /// <paramref name="kolaTeretnice"/> = stavke te teretnice, <paramref name="brojKolaGrupe"/> = BrojKola grupe posla.
        /// </summary>
        internal static string DeoSpiska(int kolaSpiska, double netoSpiskaKg, int istihSaTeretnicom, int kolaTeretnice, int? brojKolaGrupe,
                                         IEnumerable<ListBezKola> listoviBezKola, bool isteStanice)
        {
            if (kolaSpiska == 0 || !isteStanice) return null;
            var novih = kolaSpiska - istihSaTeretnicom;
            if (novih <= 0) return null;   // sva kola su već u teretnici – to nije dopuna (obrađuje je PoveziSpisak)
            if (!brojKolaGrupe.HasValue || kolaTeretnice + novih > brojKolaGrupe.Value) return null;
            if (istihSaTeretnicom >= 1)
                return istihSaTeretnicom + " kola spiska su već u teretnici posla, iste stanice";
            foreach (var l in listoviBezKola ?? Enumerable.Empty<ListBezKola>())
            {
                if (l.BrojKola != kolaSpiska) continue;
                if (l.NetoKg.HasValue && l.NetoKg.Value > 0)
                {
                    if (netoSpiskaKg <= 0 || Math.Abs(netoSpiskaKg - l.NetoKg.Value) > 0.005 * l.NetoKg.Value) continue;
                    return ZnakListaBezKola + ": " + l.BrojKola + " kola, neto " + (l.NetoKg.Value / 1000).ToString("0.###", CultureInfo.InvariantCulture)
                           + " t = spisak; iste stanice; teretnica " + kolaTeretnice + " + " + novih + " = " + brojKolaGrupe + " kola";
                }
            }
            return null;
        }

        /// <summary>v3.3.8 (C1): kandidat posla čiji je spisak deo (tačno jedan) – posao, grupa, aktivna teretnica (0 = nema), opis; inače false i opis.</summary>
        private bool PosaoDelaSpiska(SpisakKola s, DateTime primljeno, out int jobId, out int grupa, out int tid, out string opis)
        {
            jobId = 0; grupa = 1; tid = 0; opis = "";
            if (pk == null || s == null || s.Kola.Count == 0 || !ImaKolonu("tmpJobs", "StanjeGrupe1")) return false;
            var otp = string.IsNullOrWhiteSpace(s.OtpravnaTekst) ? null : pk.Stanica(s.OtpravnaTekst);
            var up = string.IsNullOrWhiteSpace(s.UputnaTekst) ? null : pk.Stanica(s.UputnaTekst);
            int? O(Pogodak x) => x?.Id != null && x.Pouzdanost >= 85 ? GlavnaStanica(x.Id) : null;
            var otpId = O(otp); var upId = O(up);
            // stanice spiska nepoznate (Excel OM zahtev bez zaglavlja stanica): veza samo po listu posla bez brojeva kola (isti broj kola i neto ±0,5 %)
            var bezStanica = !otpId.HasValue && !upId.HasValue;
            var kolaS = s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12).Distinct().ToList();
            var neto = s.Kola.Sum(k => k.NetoKg ?? 0);
            var nadjeni = new List<(int j, int g, int t, string zasto)>();
            var od = primljeno == default(DateTime) ? DateTime.Now.AddDays(-30) : primljeno.AddDays(-30);
            foreach (var j in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE 1 = 1" + Aktivan()
                                     + " AND ISNULL(Izmenjeno, Kreirano) >= @od" + Iz(), "@od", od).Select(int.Parse))
            {
                var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                int? G(string k) => r.TryGetValue(k, out var v) && v is int i ? GlavnaStanica(i) : null;
                var ulaz = new[] { G("Stanica1ID"), G("OtpravnaID") }; var cilj = new[] { G("Stanica2ID"), G("UputnaID"), G("Stanica3ID") };
                var isteStanice = (otpId.HasValue && ulaz.Contains(otpId) || !otpId.HasValue) && (upId.HasValue && cilj.Contains(upId) || !upId.HasValue);
                if (!isteStanice) continue;
                var tl = ZapisiTl(j).Values.ToList();
                for (int g = 1; g <= 2; g++)
                {
                    var bk = r.TryGetValue("BrojKola" + g, out var bko) && bko is int bki ? bki : (int?)null;
                    if (!bk.HasValue) continue;
                    var t = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0 AND ISNULL(Grupa, @g) = @g ORDER BY ID DESC", "@j", j, "@g", (byte)g)
                        .Select(int.Parse).ToList();
                    if (t.Count > 1) continue;   // više aktivnih teretnica grupe – nije jasno koju dopuniti
                    var kolaT = t.Count == 1 ? Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t[0]).Select(BrojKolaUic.Cifre).ToList() : new List<string>();
                    var iste = kolaS.Intersect(kolaT).Count();
                    var listovi = tl.Where(z => z.GrupaPosla == g && (z.Kola == null || z.Kola.Count == 0)).Select(z => new ListBezKola { BrojKola = z.BrojKola, NetoKg = z.Neto }).ToList();
                    var zasto = DeoSpiska(kolaS.Count, neto, iste, kolaT.Count, bk, listovi, true);
                    if (zasto != null && bezStanica && !zasto.StartsWith(ZnakListaBezKola, StringComparison.Ordinal)) zasto = null;
                    if (zasto != null) nadjeni.Add((j, g, t.Count == 1 ? t[0] : 0, bezStanica ? zasto.Replace("iste stanice", "stanice spiska nisu navedene") : zasto));
                }
            }
            if (nadjeni.Count == 1) { (jobId, grupa, tid, opis) = nadjeni[0]; return true; }
            opis = nadjeni.Count == 0 ? "nema posla čiji je spisak deo" : "više kandidata: " + string.Join(", ", nadjeni.Select(x => x.j + "/g" + x.g));
            return false;
        }

        /// <summary>
        /// v3.3.9 (B1, #136, V5 – GG058 / GG059: oba Excel spiska voza 46960 stigla su uz najavu, a CIM-ovi kasnije): naknadno povezan spisak koji je drugi deo voza
        /// (druga kola, zbir ≤ broj kola grupe, prva teretnica nije početna iz r18/r21) dopisuje se u jedinu drugu aktivnu teretnicu iste grupe posla – stavke se
        /// premeštaju (RB se nastavlja, uputna po kolima ostaje), a spisak ostaje kao zamenjena teretnica (Zamenjena, ZamenjenaTeretnicaID). Vraća true kada je spojen.
        /// </summary>
        private bool SpojiNaknadnoPovezan(int jobId, int tid, IshodUpisa ishod)
        {
            var gT = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid);
            int? g = gT is byte b ? b : gT is int i ? i : (int?)null;
            var druge = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ID <> @t AND ISNULL(Zamenjena, 0) = 0 AND (Grupa IS NULL OR @g = 0 OR Grupa = @g)",
                "@j", jobId, "@t", tid, "@g", g ?? 0).Select(int.Parse).ToList();
            if (druge.Count != 1) return false;
            var cilj = druge[0];
            var gC = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", cilj);
            var grupa = g ?? (gC is byte bc ? bc : gC is int ic ? ic : 1);
            var kolaC = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", cilj).Select(BrojKolaUic.Cifre).ToList();
            var kolaT = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).Select(BrojKolaUic.Cifre).ToList();
            var bk = Skalar("SELECT BrojKola" + grupa + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) is int bkg ? bkg : (int?)null;
            var r18 = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Napomena LIKE N'%r18%'", "@t", cilj) != null;
            var odluka = OdlukaDrugogSpiska(kolaC, kolaT, bk, r18, ListovaGrupe(jobId, grupa));
            if (odluka == null) return false;
            var rb = Convert.ToInt32(Skalar("SELECT ISNULL(MAX(RB), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", cilj));
            Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = @c, RB = RB + @rb WHERE BrojTeretnice = @t", "@c", cilj, "@rb", rb, "@t", tid);
            // v3.5.0 (A4.4, N29 – 5813: 4 teretnice, stavke samo u 5748): spisak čije su stavke premeštene ostaje prazan – odvezuje se od posla (posao nema praznih teretnica)
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @c, Izmenjeno = SYSDATETIME(), JobID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = @t) THEN JobID ELSE NULL END WHERE ID = @t", "@c", cilj, "@t", tid);
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @c", "@c", cilj);
            Izvrsi("UPDATE planiranje.tmpDokument SET TeretnicaID = @c WHERE TeretnicaID = @t", "@c", cilj, "@t", tid);
            Istorija(jobId, cilj, "BrojKola", kolaC.Count.ToString(CultureInfo.InvariantCulture), (kolaC.Count + kolaT.Count).ToString(CultureInfo.InvariantCulture), null, "SPISAK_KOLA",
                PodaciPosla.Skrati("teretnica " + tid + " (" + kolaT.Count + " kola) dopisana u teretnicu " + cilj + " – " + odluka + " (v3.3.9 B1)", 400));
            ishod.Napomene.Add("Teretnica " + tid + " (" + kolaT.Count + " kola) dopisana je u teretnicu " + cilj + " posla " + jobId + ", grupa " + grupa + " – sada " + (kolaC.Count + kolaT.Count) + " kola (" + odluka + ").");
            return true;
        }

        /// <summary>v3.3.8 (C1): dopuna aktivne teretnice posla kolima spiska (redom spiska, posle postojećih); dokumenti spiska dobijaju teretnicu i posao.</summary>
        private void DopuniTeretnicuDelom(int jobId, int grupa, int tid, SpisakKola s, IList<int?> dokIds, string fajl, string zasto, IshodUpisa ishod)
        {
            var stara = new HashSet<string>(Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).Select(BrojKolaUic.Cifre));
            var nova = Stavke(s, NhmZaKola(jobId, s.Kola.Select(k => k.Broj)), NhmPoKolima(jobId, s.Kola.Select(k => k.Broj))).Where(x => !stara.Contains(BrojKolaUic.Cifre(x.BrojKola))).ToList();
            var dokId = dokIds.FirstOrDefault(x => x.HasValue);
            var rb = Convert.ToInt32(Skalar("SELECT ISNULL(MAX(RB), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid));
            foreach (var st in nova) { st.Rb = ++rb; DodajStavku(tid, st, dokId); Istorija(jobId, tid, "BrojKola", null, st.BrojKola, dokId, "SPISAK_KOLA", "dopuna teretnice delom voza (v3.3.8 C1)"); }
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @t", "@t", tid);
            foreach (var d in dokIds) if (d is int di) Izvrsi("UPDATE planiranje.tmpDokument SET TeretnicaID = @t, JobID = ISNULL(JobID, @j) WHERE ID = @d", "@t", tid, "@j", jobId, "@d", di);
            ishod.Teretnica++; ishod.Stavki += nova.Count;
            var ukupno = rb;
            ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(fajl ?? "") + "“ (" + s.Kola.Count + " kola) dopunio je teretnicu " + tid + " posla " + jobId + ", grupa " + grupa
                               + " – sada " + ukupno.ToString(CultureInfo.InvariantCulture) + " kola (" + zasto + ").");
        }
    }
}
