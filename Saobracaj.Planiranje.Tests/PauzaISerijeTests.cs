using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v3, odeljci 4 i 5: pauza od 3 h, kola bez ETD-a, serija bez tablice i dizel pod kontaktnom mrežom.
    [TestClass]
    public class PauzaISerijeTests
    {
        private static Svet SaPauzom(Svet s) { s.U.Parametri.Vrednosti.Remove("PAUZA_MIN"); return s; }

        [TestMethod]
        public void Pauza_je_3_h_u_krajnjoj_stanici_a_posle_rezi_je_nema()
        {
            Svet s = SaPauzom(new Svet().Pruga(1, true, 30, 1, 2, 3, 4));
            s.Lok(100, Svet.Serija(1, true, 2000), 1);
            s.Posao(1, 2, 3);
            s.Posao(2, 3, 4);
            PlanTmp p = s.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            ZadatakPlana rezi = Svet.Voznje(p, 100)[0], prvi = Svet.Vozovi(p, 1).Single(), drugi = Svet.Vozovi(p, 2).Single();
            Assert.AreEqual(VrstaZadatka.Rezi, rezi.Vrsta);
            Assert.AreEqual(rezi.Dolazak, prvi.Polazak, "posle reži nema pauze");
            Assert.AreEqual(180, prvi.PauzaMin);
            Assert.AreEqual(prvi.Dolazak.AddHours(3), drugi.Polazak);
            prvi.PauzaMin = 30;
            drugi.Polazak = prvi.Dolazak.AddMinutes(30);
            Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == "pauza"));
        }

        [TestMethod]
        public void Odlazak_bez_ETDa_ceka_tacno_3_h_ukupno_i_javlja_manevru_koja_ne_staje()
        {
            Svet s = SaPauzom(new Svet().Pruga(1, true, 30, 1, 2, 3));
            s.Lok(100, Svet.Serija(1, true, 2000), 1);
            s.Posao(1, 1, 2);
            PrevozPosla o = s.Posao(1, 2, 3, grupa: 2);
            o.CekaGrupu1 = o.Utovar = true; o.Merodavno = null;
            PlanTmp p = s.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            ZadatakPlana dolazak = p.Zadaci.Single(z => z.Poslovi.Any(j => j.Kljuc == "1/1")), odlazak = p.Zadaci.Single(z => z.Poslovi.Any(j => j.Kljuc == "1/2"));
            Assert.AreEqual(dolazak.Dolazak.AddHours(3), odlazak.Polazak, "pauza lokomotive i stajanje kola teku zajedno");
            Assert.IsTrue(odlazak.Upozorenja.Any(x => x.StartsWith("Postavka i izvlačenje (2 × 120 min) ne staju")));
            odlazak.Polazak = odlazak.Polazak.AddMinutes(-30);
            Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == "stajanje kola"));
        }

        private static SerijaLok BezTablice(int id)
        {
            SerijaLok s = Svet.Serija(id, true, 1);
            s.Oznaka = "193"; s.Tablica.Clear(); s.StatusTablice = null;
            return s;
        }

        [TestMethod]
        public void Serija_bez_tablice_vuce_ravnopravno_uz_napomenu()
        {
            // 193 je u stanici sa kolima, a 185 je na 60 km: bez reži vožnje.
            Svet s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            SerijaLok s185 = Svet.Serija(1, true, 1000);
            s185.Oznaka = "185.6";
            s.Lok(100, s185, 1);
            s.Lok(200, BezTablice(2), 3);
            s.Posao(1, 3, 4);
            PlanTmp p = s.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            Assert.AreEqual(200, z.Vucna, Svet.Opis(p));
            Assert.IsTrue(z.Upozorenja.Any(x => x.StartsWith("Masa nije proverena")));
            Assert.IsFalse(z.Upozorenja.Any(x => x.StartsWith("PAŽNJA, masa")));
        }

        [TestMethod]
        public void Voz_tezi_od_najvece_mase_za_185_nosi_jace_upozorenje()
        {
            Svet s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            SerijaLok s185 = Svet.Serija(1, true, 1000);
            s185.Oznaka = "185.6";
            s.Lok(100, s185, 1);
            s.Lok(200, BezTablice(2), 3);
            s.Posao(1, 3, 4, 1500);
            ZadatakPlana z = Svet.Vozovi(s.Plan(), 1).Single();
            Assert.AreEqual(200, z.Vucna);
            Assert.IsTrue(z.Upozorenja.Any(x => x.StartsWith("PAŽNJA, masa: voz ima 1500 t, a serija 185.6 na ovom putu sme najviše 1000 t")), string.Join("|", z.Upozorenja));
        }

        [TestMethod]
        public void Pod_mrezom_prednost_ima_elektricna_a_dizel_nije_zabranjen()
        {
            // Dizel je u stanici sa kolima, električna 10 km dalje: 90 km pod mrežom košta više od reži vožnje od 10 km.
            Svet s = new Svet().Pruga(1, true, 10, 1, 2).Pruga(2, true, 45, 2, 3, 4);
            s.Lok(100, Svet.Serija(1, true, 2000), 1);
            s.Lok(200, Svet.Serija(2, false, 2000), 2);
            s.Posao(1, 2, 4);
            Assert.AreEqual(100, Svet.Vozovi(s.Plan(), 1).Single().Vucna);
            s = new Svet().Pruga(1, true, 10, 1, 2).Pruga(2, true, 45, 2, 3, 4);
            s.Lok(200, Svet.Serija(2, false, 2000), 2);
            s.Posao(1, 2, 4);
            Assert.AreEqual(200, Svet.Vozovi(s.Plan(), 1).Single().Vucna);
        }
    }
}
