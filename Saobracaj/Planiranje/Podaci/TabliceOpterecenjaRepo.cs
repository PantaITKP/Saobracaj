using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Jedna vrednost tablice opterećenja (OP_076): tip 7a = horizontala, 7b = po usponu; BrzinaKmh NULL za „V30min“.
    internal sealed class TackaTablice
    {
        internal string TipTablice;
        internal decimal UsponPromil;
        internal decimal? BrzinaKmh;
        internal int OpterecenjeT;
    }

    // Tablice opterećenja lokomotiva (planiranje.OP_TabliceOpterecenja, OP_076) – samo čitanje.
    internal static class TabliceOpterecenjaRepo
    {
        internal const string PorukaBezTabele = "Na bazi nije puštena skripta OP_076_TabliceOpterecenja.sql – tablice opterećenja nisu dostupne. Pokrenuti OP_076.";

        internal static bool ImaTabelu(SqlConnection c)
        {
            return !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_TabliceOpterecenja', N'U') AS a").Rows[0].IsNull("a");
        }

        internal static bool ImaTabelu()
        {
            using (var c = Db.Open()) return ImaTabelu(c);
        }

        // Serije i podserije sa tablicom; Status = najgori (Privremeno > Procena > Kopija > Original).
        internal static DataTable Serije()
        {
            using (var c = Db.Open())
            {
                if (!ImaTabelu(c)) throw new InvalidOperationException(PorukaBezTabele);
                return Db.Table(c, null,
                    "SELECT t.SerijaID, t.SerijaOznaka, t.Podserija, " +
                    "t.SerijaOznaka + CASE WHEN t.Podserija = N'' THEN N'' ELSE N'-' + t.Podserija END AS Prikaz, " +
                    "CASE MAX(CASE t.Status WHEN N'Privremeno' THEN 4 WHEN N'Procena' THEN 3 WHEN N'Kopija' THEN 2 ELSE 1 END) " +
                    "  WHEN 4 THEN N'Privremeno' WHEN 3 THEN N'Procena' WHEN 2 THEN N'Kopija' ELSE N'Original' END AS Status, " +
                    "MAX(t.Izvor) AS Izvor, MAX(t.Napomena) AS Napomena, " +
                    "s.VrstaVuce, CASE s.VrstaVuce WHEN 'E' THEN N'Elektro' WHEN 'D' THEN N'Dizel' ELSE N'' END AS Pogon, " +
                    "s.Opis, s.MasaT, s.SnagaKW, s.VmaxKmh, COUNT(*) AS Vrednosti " +
                    "FROM planiranje.OP_TabliceOpterecenja t " +
                    "LEFT JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = t.SerijaID " +
                    "GROUP BY t.SerijaID, t.SerijaOznaka, t.Podserija, s.VrstaVuce, s.Opis, s.MasaT, s.SnagaKW, s.VmaxKmh " +
                    "ORDER BY t.SerijaOznaka, t.Podserija");
            }
        }

        internal static DataTable Vrednosti(string serija, string podserija)
        {
            using (var c = Db.Open())
            {
                if (!ImaTabelu(c)) throw new InvalidOperationException(PorukaBezTabele);
                return Db.Table(c, null,
                    "SELECT ID, SerijaID, SerijaOznaka, Podserija, TipTablice, UsponPromil, BrzinaKmh, BrzinaOznaka, OpterecenjeT, Status, Izvor, Napomena " +
                    "FROM planiranje.OP_TabliceOpterecenja WHERE SerijaOznaka = @s AND Podserija = @p " +
                    "ORDER BY TipTablice, UsponPromil, CASE WHEN BrzinaKmh IS NULL THEN 0 ELSE 1 END, BrzinaKmh",
                    "@s", serija ?? "", "@p", podserija ?? "");
            }
        }

        // Najveće opterećenje (t) za seriju, uspon i brzinu; NULL kada nema podataka (ili tabela nije puštena).
        // Podserija "" = osnovna serija; kada SerijaID ima samo jednu podseriju (647-100 je posebna serija u šifarniku), uzima se ona.
        internal static int? MaxOpterecenje(int serijaId, string podserija, decimal usponPromil, decimal brzinaKmh)
        {
            using (var c = Db.Open())
            {
                if (!ImaTabelu(c)) return null;
                DataTable t = Db.Table(c, null,
                    "SELECT Podserija, TipTablice, UsponPromil, BrzinaKmh, OpterecenjeT FROM planiranje.OP_TabliceOpterecenja WHERE SerijaID = @id",
                    "@id", serijaId);
                var redovi = t.Rows.Cast<DataRow>().ToList();
                string p = podserija ?? "";
                var podserije = redovi.Select(r => Convert.ToString(r["Podserija"])).Distinct().ToList();
                if (!podserije.Contains(p) && podserije.Count == 1) p = podserije[0];
                return Izracunaj(Tacke(redovi.Where(r => Convert.ToString(r["Podserija"]) == p)), usponPromil, brzinaKmh);
            }
        }

        internal static List<TackaTablice> Tacke(IEnumerable<DataRow> redovi)
        {
            return redovi.Select(r => new TackaTablice
            {
                TipTablice = Convert.ToString(r["TipTablice"]).Trim(),
                UsponPromil = Convert.ToDecimal(r["UsponPromil"]),
                BrzinaKmh = r.IsNull("BrzinaKmh") ? (decimal?)null : Convert.ToDecimal(r["BrzinaKmh"]),
                OpterecenjeT = Convert.ToInt32(r["OpterecenjeT"])
            }).ToList();
        }

        // Uspon: prvi jednak ili veći uspon iz tablice (konzervativno); 0 ‰ iz tablice 7a kada postoji, inače 7b.
        // Brzina: linearna interpolacija između susednih kolona tog reda (zaokruženo naniže); manja od prve kolone = prva kolona;
        // veća od poslednje popunjene kolone = NULL (tablica ne daje opterećenje za tu brzinu). Kolona bez brzine (V30min) se ne koristi.
        internal static int? Izracunaj(IList<TackaTablice> tacke, decimal usponPromil, decimal brzinaKmh)
        {
            if (tacke == null || tacke.Count == 0 || usponPromil < 0 || brzinaKmh < 0) return null;
            var sBrzinom = tacke.Where(x => x.BrzinaKmh.HasValue).ToList();
            List<TackaTablice> red = null;
            if (usponPromil == 0)
            {
                red = sBrzinom.Where(x => x.TipTablice == "7a" && x.UsponPromil == 0).ToList();
                if (red.Count == 0) red = null;
            }
            if (red == null)
            {
                var usponi = sBrzinom.Where(x => x.TipTablice == "7b" && x.UsponPromil >= usponPromil).Select(x => x.UsponPromil).ToList();
                if (usponi.Count == 0)
                {
                    // Samo 7a (horizontala), bez tablice po usponu: važi samo za 0 ‰.
                    return null;
                }
                decimal u = usponi.Min();
                red = sBrzinom.Where(x => x.TipTablice == "7b" && x.UsponPromil == u).ToList();
            }
            var kolone = red.OrderBy(x => x.BrzinaKmh.Value).ToList();
            if (kolone.Count == 0) return null;
            if (brzinaKmh <= kolone[0].BrzinaKmh.Value) return kolone[0].OpterecenjeT;
            for (int i = 1; i < kolone.Count; i++)
            {
                decimal v0 = kolone[i - 1].BrzinaKmh.Value, v1 = kolone[i].BrzinaKmh.Value;
                if (brzinaKmh > v1) continue;
                if (brzinaKmh == v1 || v1 == v0) return kolone[i].OpterecenjeT;
                decimal t0 = kolone[i - 1].OpterecenjeT, t1 = kolone[i].OpterecenjeT;
                return (int)Math.Floor(t0 + (t1 - t0) * (brzinaKmh - v0) / (v1 - v0));
            }
            return null;
        }

        // Provera na primerima iz zadatka (647: 10 ‰ / 40 km/h = 460 t; 11 ‰ uzima 12 ‰ → 390 t; 10 ‰ / 30 km/h = 640 t).
        [Conditional("DEBUG")]
        internal static void ProveriPrimere(IList<TackaTablice> tacke647)
        {
            if (tacke647 == null || tacke647.Count == 0) return;
            Debug.Assert(Izracunaj(tacke647, 10m, 40m) == 460, "647, 10 ‰, 40 km/h mora biti 460 t");
            Debug.Assert(Izracunaj(tacke647, 11m, 40m) == 390, "647, 11 ‰ (12 ‰), 40 km/h mora biti 390 t");
            Debug.Assert(Izracunaj(tacke647, 10m, 30m) == 640, "647, 10 ‰, 30 km/h mora biti 640 t");
        }
    }
}
