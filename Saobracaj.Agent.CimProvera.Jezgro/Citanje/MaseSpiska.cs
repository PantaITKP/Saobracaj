using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.8.4 (K16, K18 – poslovi 4812, 3703, 4589): mase po kolima sa skeniranog spiska prema invarijanti bruto = neto + tara i prema zbiru tovarnog lista iz istog
    /// fajla. Kolona sa ~79 t je bruto (bugarski CIT 23 ima redosled Бруто, Нето, Тара), a kola bez jedne mase je dobijaju računom. Čiste funkcije.
    /// </summary>
    internal static class MaseSpiska
    {
        /// <summary>Najveći neto kola sa do 4 osovine (kg) – iznad toga je vrednost bruto (22,5–25 t po osovini, tara ≥ 18 t).</summary>
        internal const double NajveciNeto4Osovine = 72000;

        internal struct Zbir
        {
            public double Neto, Tara, Bruto;
            public bool Poznat => Neto > 0 && Tara > 0 && Bruto > 0 && Math.Abs(Bruto - Neto - Tara) <= 0.001 * Bruto;
        }

        internal static Zbir ZbirLista(CimList c)
        {
            if (c == null) return default(Zbir);
            var (t, n, b, _) = PosaoIzDokumenata.Mase(c);
            if (b == null && n > 0 && t > 0) b = n + t;
            return new Zbir { Neto = n ?? 0, Tara = t ?? 0, Bruto = b ?? 0 };
        }

        private static List<KolaNaSpisku> Kola(SpisakKola sp) => sp.Kola.Where(k => BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(k.Broj))).ToList();
        private static bool Cela(KolaNaSpisku k) => k.NetoKg > 0 && k.TaraKg > 0 && k.BrutoKg > 0 && Math.Abs(k.BrutoKg.Value - k.NetoKg.Value - k.TaraKg.Value) <= 0.005 * k.BrutoKg.Value;

        /// <summary>Sva kola imaju sve tri mase, a zbirovi su jednaki zbiru lista (±0,1 %).</summary>
        internal static bool Zatvoren(SpisakKola sp, Zbir z)
        {
            var kola = Kola(sp);
            bool Isto(double a, double b) => Math.Abs(a - b) <= 0.001 * b;
            return z.Poznat && kola.Count > 0 && kola.All(Cela) && Isto(kola.Sum(k => k.NetoKg.Value), z.Neto) && Isto(kola.Sum(k => k.TaraKg.Value), z.Tara) && Isto(kola.Sum(k => k.BrutoKg.Value), z.Bruto);
        }

        /// <summary>
        /// Ispravlja mase natovarenih kola: neto jednak bruto (ili iznad mogućeg neta) je bruto, treća masa se računa iz dve, a jedina kola bez mase dobijaju razliku do
        /// zbira lista. Vraća broj kola kojima je masa promenjena. Prazna kola i kola sa ispravnim masama se ne diraju.
        /// </summary>
        internal static int Uskladi(SpisakKola sp, Zbir z)
        {
            var kola = Kola(sp).Where(k => !k.Prazna && !(k.Nhm ?? "").StartsWith("992")).ToList();
            var promenjena = new HashSet<KolaNaSpisku>();
            foreach (var k in kola)
            {
                if (Cela(k)) continue;
                var pre = (k.NetoKg, k.TaraKg, k.BrutoKg);
                // pregled koda 3.8.4: broj osovina iz spiska, pa iz broja kola (UIC); nepoznat – samo uz poznat zbir lista
                var os = k.Osovine > 0 ? k.Osovine.Value : Baza.BrojKolaUic.Osovine(k.Broj);
                var cetiri = os > 0 ? os <= 4 : z.Poznat;
                // ista vrednost u koloni neto i bruto uz poznatu taru, ili „neto“ koji kola ne mogu da ponesu
                if (k.NetoKg > 0 && k.BrutoKg > 0 && Math.Abs(k.NetoKg.Value - k.BrutoKg.Value) <= 0.002 * k.BrutoKg.Value && (k.TaraKg > 0 || cetiri && k.NetoKg > NajveciNeto4Osovine)) k.NetoKg = null;
                else if (cetiri && k.NetoKg > NajveciNeto4Osovine && !(k.BrutoKg > 0)) { k.BrutoKg = k.NetoKg; k.NetoKg = null; }
                Dopuni(k);
                if (pre != (k.NetoKg, k.TaraKg, k.BrutoKg)) promenjena.Add(k);
            }
            // jedina kola bez mase u koloni – razlika do zbira lista
            if (z.Poznat)
            {
                Kolona(kola, z.Tara, k => k.TaraKg, (k, v) => k.TaraKg = v, 8000, 45000, promenjena);
                Kolona(kola, z.Bruto, k => k.BrutoKg, (k, v) => k.BrutoKg = v, 20000, 140000, promenjena);
                Kolona(kola, z.Neto, k => k.NetoKg, (k, v) => k.NetoKg = v, 1000, 110000, promenjena);
            }
            return promenjena.Count;
        }

        private static void Dopuni(KolaNaSpisku k)
        {
            if (k.BrutoKg > 0 && k.TaraKg > 0 && !(k.NetoKg > 0) && k.BrutoKg > k.TaraKg) k.NetoKg = Math.Round(k.BrutoKg.Value - k.TaraKg.Value, 1);
            else if (k.BrutoKg > 0 && k.NetoKg > 0 && !(k.TaraKg > 0) && k.BrutoKg - k.NetoKg is double t && t >= 8000 && t <= 45000) k.TaraKg = Math.Round(t, 1);
            else if (k.NetoKg > 0 && k.TaraKg > 0 && !(k.BrutoKg > 0)) k.BrutoKg = k.NetoKg + k.TaraKg;
        }

        private static void Kolona(List<KolaNaSpisku> kola, double zbir, Func<KolaNaSpisku, double?> uzmi, Action<KolaNaSpisku, double> stavi, double od, double doV, HashSet<KolaNaSpisku> promenjena)
        {
            var bez = kola.Where(k => !(uzmi(k) > 0)).ToList();
            if (bez.Count != 1 || kola.Count < 2) return;
            var v = Math.Round(zbir - kola.Where(k => uzmi(k) > 0).Sum(k => uzmi(k).Value), 1);
            if (v < od || v > doV) return;
            stavi(bez[0], v); Dopuni(bez[0]); promenjena.Add(bez[0]);
        }

        /// <summary>
        /// Drugo čitanje (API) istih kola zamenjuje mase kola kojima invarijanta ne važi, ili svih kola – samo kada posle toga zbirovi odgovaraju listu. Vraća da li je primenjeno.
        /// </summary>
        internal static bool ZameniDrugimCitanjem(SpisakKola sp, IDictionary<string, (double? neto, double? tara, double? bruto)> drugo, Zbir z)
        {
            if (!z.Poznat || drugo.Count == 0 || Zatvoren(sp, z)) return false;
            foreach (var svih in new[] { false, true })
            {
                var stare = sp.Kola.Select(k => (k, k.NetoKg, k.TaraKg, k.BrutoKg)).ToList();
                foreach (var k in Kola(sp))
                    if ((svih || !Cela(k)) && drugo.TryGetValue(BrojKolaUic.Cifre(k.Broj), out var d)) { k.NetoKg = d.neto; k.TaraKg = d.tara; k.BrutoKg = d.bruto; }
                Uskladi(sp, z);
                if (Zatvoren(sp, z)) return true;
                foreach (var (k, n, t, b) in stare) { k.NetoKg = n; k.TaraKg = t; k.BrutoKg = b; }
            }
            return false;
        }
    }
}
