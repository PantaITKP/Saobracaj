using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11 X3 (#153), X4, X6: događaji iz mailova 12.12. (UID 3322, 3313, 3315/3317).</summary>
    [TestClass]
    public class V3311DogadjajiTests
    {
        private static int? Stanica(string n) => n.StartsWith("Vrsac", StringComparison.OrdinalIgnoreCase) ? 94 : (int?)null;

        /// <summary>X3 / #153 (UID 3322, posao 3472): „14.12.2026/evening“ nije 19:00 (pouzdanost 95); „ETD Vrsac : 13.12.2026“ – datum bez sata naše stanice ostaje događaj.</summary>
        [TestMethod]
        public void X3_3322_deo_dana_bez_sata_i_datum_bez_sata_nase_stanice()
        {
            var telo = "Dear colleagues,\r\nETD Vrsac : 13.12.2026 ;\r\nETD Stamora M : 14.12.2026/evening ,  after issuing telegram and measurements.\r\nETA Ghergani : 17.12.2026/evening .\r\n";
            var d = IzvlacenjeDogadjaja.Izvuci("RE: ROT_026_26 - NHM 7302 - 26° train of rails 108 mt", telo, new DateTimeOffset(2026, 12, 12, 7, 35, 0, TimeSpan.FromHours(1)), "", Stanica);
            var opis = string.Join(" | ", d.Select(x => x.Tip + " " + x.Vrednost + " " + x.Vreme + " " + x.Pouzdanost + " " + x.MestoTekst));
            Assert.IsFalse(d.Any(x => x.Vreme.HasValue && x.Vreme.Value.Hour == 19), opis);
            var stamora = d.Single(x => x.Tip == "ETD" && x.Recenica.Contains("Stamora"));
            Assert.IsNull(stamora.Vreme, opis); StringAssert.Contains(stamora.Vrednost, "14.12.2026 veče"); Assert.IsTrue(stamora.Pouzdanost <= 50, opis);
            var gh = d.Single(x => x.Tip == "ETA" && x.Recenica.Contains("Ghergani"));
            Assert.IsNull(gh.Vreme, opis); StringAssert.Contains(gh.Vrednost, "17.12.2026 veče");
            var vr = d.Single(x => x.Tip == "ETD" && x.Recenica.Contains("Vrsac"));
            Assert.IsNull(vr.Vreme, opis); Assert.AreEqual("13.12.2026 – " + IzvlacenjeDogadjaja.BezSata, vr.Vrednost, opis); Assert.IsTrue(vr.Pouzdanost <= 50, opis);
        }

        /// <summary>#153: deo dana na više jezika je „bez sata“, nikad izmišljeni sat; pravi sat ostaje.</summary>
        [TestMethod]
        public void X3_deo_dana_visejezicno_bez_sata()
        {
            foreach (var w in new[] { "abends", "seara", "este", "sera", "вечером", "wieczorem", "akşam", "uveče", "evening", "morgens", "dimineața", "reggel", "mattina", "сутринта" })
            {
                var d = IzvlacenjeDogadjaja.Izvuci("ETA", "ETA Subotica: 14.12.2026 " + w + "\r\n", new DateTimeOffset(2026, 12, 12, 7, 0, 0, TimeSpan.FromHours(1)), "", Stanica);
                var opis = w + ": " + string.Join(" | ", d.Select(x => x.Tip + " " + x.Vrednost + " " + x.Vreme));
                Assert.IsFalse(d.Any(x => (x.Tip == "ETA" || x.Tip == "ETD") && x.Vreme.HasValue), opis);
            }
            var s = IzvlacenjeDogadjaja.Izvuci("ETA", "ETA Subotica: 14.12.2026 17:00\r\n", new DateTimeOffset(2026, 12, 12, 7, 0, 0, TimeSpan.FromHours(1)), "", Stanica);
            Assert.IsTrue(s.Any(x => x.Tip == "ETA" && x.Vreme.HasValue && x.Vreme.Value.Hour == 17), string.Join(" | ", s.Select(x => x.Tip + " " + x.Vreme)));
        }

        /// <summary>code-review 3.3.11: rumunsko „este“ (= je), poljsko „jutro“ (= sutra), „rano“ u rečenici nisu deo dana – samo odmah iza datuma ili „/“.</summary>
        [TestMethod]
        public void X3_dvoznacne_reci_nisu_deo_dana_u_recenici()
        {
            var dm = new DateTimeOffset(2026, 12, 12, 7, 0, 0, TimeSpan.FromHours(1));
            Assert.IsNull(IzvlacenjeDogadjaja.DatumIDeoDana("ETA Stamora Moravita: trenul este estimat 14.12.2026", dm));
            Assert.IsNull(IzvlacenjeDogadjaja.DatumIDeoDana("Pociag bedzie jutro, ETA 14.12.2026", dm));
            Assert.IsNull(IzvlacenjeDogadjaja.DatumIDeoDana("ETA rano 14.12.2026 uključujući proveru", dm));
            StringAssert.Contains(IzvlacenjeDogadjaja.DatumIDeoDana("ETD Stamora M : 14.12.2026/este", dm), "veče");
            StringAssert.Contains(IzvlacenjeDogadjaja.DatumIDeoDana("ETA Subotica: 14.12.2026 jutro", dm), "jutro");
        }

        /// <summary>X4 (UID 3313, posao 3710): „informed late“ i „detached … previous HERSAD mid November“ nisu događaji voza 91 (najviše OSTALO_VAZNO).</summary>
        [TestMethod]
        public void X4_3313_informed_late_i_detached_previous_HERSAD_nisu_dogadjaji()
        {
            var telo = "We were informed late that the T1 for it was going to be cancelled since this one was detached along the route of a previous HERSAD mid November.\r\n";
            var d = IzvlacenjeDogadjaja.Izvuci("RE: Folder HER-SAD 91", telo, new DateTimeOffset(2026, 12, 12, 0, 46, 0, TimeSpan.FromHours(1)));
            var opis = string.Join(" | ", d.Select(x => x.Tip));
            Assert.IsFalse(d.Any(x => x.Tip == "KASNJENJE" || x.Tip == "OTKACENA_KOLA" || x.Tip == "KOLA_ISKLJUCENA"), opis);
            // kontrole: pravo kašnjenje i prava otkačena kola ostaju
            Assert.IsTrue(IzvlacenjeDogadjaja.Izvuci("HER-SAD 92", "HER-SAD 92 is late 3 hours.\r\n", new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.FromHours(1))).Any(x => x.Tip == "KASNJENJE"));
            Assert.IsTrue(IzvlacenjeDogadjaja.Izvuci("x", "2 wagons were detached in Subotica today.\r\n", new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.FromHours(1))).Any(x => x.Tip == "OTKACENA_KOLA"));
        }

        /// <summary>X6 (UID 3315 / 3317 DB aviso): „56535 010 empty train“ je broj voza 56535010.</summary>
        [TestMethod]
        public void X6_broj_voza_56535_010_iz_avize()
        {
            var b = IzvlacenjeDogadjaja.BrojeviVoza("  *   56535 010 empty train Slatina-Stamora Moravita is in Remetea Mare");
            Assert.IsTrue(b.Any(x => x.v == "56535010"), string.Join(", ", b.Select(x => x.v)));
            Assert.IsFalse(IzvlacenjeDogadjaja.BrojeviVoza("total 12345 678 kg").Any(x => x.v == "12345678"));
        }

        /// <summary>T3 (#157): r25 iz API-ja od 0,60 uz tačnu invarijantu (±1 kg) i mase po kolima u granicama – UID 1375 (2157) i 1556 (2290, tara 0 → #53 posle).</summary>
        [TestMethod]
        public void T3_mase_api_po_invarijanti()
        {
            Assert.IsTrue(Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770350, 24, 0.60).ok, Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770350, 24, 0.60).razlog);
            Assert.IsTrue(Obrada.MaseApiPoInvarijanti(0, 310370, 310370, 4, 0.70).ok);
            Assert.IsFalse(Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770350, 24, 0.59).ok, "ispod 0,60");
            Assert.IsFalse(Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770352, 24, 0.70).ok, "razlika 2 kg");
            Assert.IsFalse(Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770350, 0, 0.70).ok, "bez broja kola");
            Assert.IsFalse(Obrada.MaseApiPoInvarijanti(539200, 1231150, 1770350, 10, 0.70).ok, "neto 123 t po kolima");
            Assert.IsFalse(Obrada.MaseApiPoInvarijanti(1200000, 600000, 1800000, 24, 0.70).ok, "tara 50 t po kolima");
        }

        /// <summary>X6: događaji bez posla i bez kandidata – INTERNO „nema posla za voz 56535010“ (ranije tiho).</summary>
        [TestMethod]
        public void X6_dogadjaji_bez_posla_daju_interno()
        {
            var d = new[] { new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "56535010" }, new Dogadjaj { Tip = "POZICIJA", MestoTekst = "Remetea Mare" } };
            var n = Baza.UpisUBazu.NapomenaBezPosla(d);
            StringAssert.StartsWith(n, "nema posla za voz 56535010 (Remetea Mare)");
            Assert.IsNull(Baza.UpisUBazu.NapomenaBezPosla(new[] { new Dogadjaj { Tip = "OSTALO_VAZNO" } }));
        }
    }
}
