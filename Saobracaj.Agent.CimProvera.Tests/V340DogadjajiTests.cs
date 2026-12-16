using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.4.0 – događaji: A6 (O10, odluka 16.12.: ETA/ETD iz odgovora KP u niti prevoznika), A10 N21 (pravna napomena potpisa nije događaj),
    /// A10 N22 (mail-pitanje: broj voza iz pitanja se ne upisuje, INTERNO navodi kandidata – povratak istog šatla). R-L510–R-L519.
    /// </summary>
    [TestClass]
    public class V340DogadjajiTests
    {
        private const string Skup = @"C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup\ulaz\";
        private const string Arhiva = @"S:\Agenti\CimProvera\arhiva\INBOX\";

        /// <summary>Stvarni mail: zlatni skup (UID_n.eml), inače arhiva servera (samo čitanje); bez fajla – Inconclusive.</summary>
        private static MimeMessage Mail(int uid)
        {
            var f = Skup + "UID_" + uid + ".eml";
            if (!File.Exists(f)) f = Arhiva + uid + ".eml";
            if (!File.Exists(f)) Assert.Inconclusive("Nema maila UID " + uid);
            using (var s = File.OpenRead(f)) return MimeMessage.Load(s);
        }

        private static List<string> Prethodni(MimeMessage m) =>
            m.References.Concat(string.IsNullOrEmpty(m.InReplyTo) ? new string[0] : new[] { m.InReplyTo }).Distinct().ToList();

        private static List<Dogadjaj> Dogadjaji(MimeMessage m, string domen) =>
            IzvlacenjeDogadjaja.Izvuci(m.Subject, ObradaPoruke.TeloMaila(m), m.Date, domen, null);

        // ------------------------------------------------------------------------------------------- A6 – O10

        [TestMethod, TestCategory("V340")]
        public void R_L510_A6_3525_ETA_iz_odgovora_KP_u_niti_prevoznika_se_upisuje()
        {
            var m = Mail(3525);
            var telo = ObradaPoruke.TeloMaila(m);
            var dog = Dogadjaji(m, "kprevoz.co.rs");
            var eta = dog.Single(d => d.Tip == "ETA");
            Assert.AreEqual("Vrsac", eta.MestoTekst);
            Assert.IsTrue(eta.Vreme.HasValue, "ETA sa satom");
            Assert.AreEqual(new DateTime(2026, 12, 15, 11, 0, 0), eta.Vreme.Value.DateTime);
            // nit: In-Reply-To ka mailu DB Cargo Romania (citirani pošiljalac nije @kprevoz.co.rs); mail prevoznika nema red u tmpDokument (bez priloga)
            Assert.AreEqual("Constantin-Cristian.Mihai@deutschebahn.com", UpisUBazu.PrviCitiraniPosiljalac(telo));
            var upis = UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", Prethodni(m), telo, new string[0], dog, out var razlog);
            Assert.IsNotNull(upis, razlog);
            CollectionAssert.AreEqual(new[] { eta }, upis, razlog);
        }

        [TestMethod, TestCategory("V340")]
        public void R_L511_A6_3858_ETA_bez_sata_iz_odgovora_KP_se_ne_upisuje()
        {
            var m = Mail(3858);
            var telo = ObradaPoruke.TeloMaila(m);
            var dog = Dogadjaji(m, "kprevoz.co.rs");
            // „New ETA Vršac: 17.12.2026. in the morning.“ – datum + deo dana, bez sata
            Assert.IsTrue(dog.Any(d => d.Tip == "ETA" && !d.Vreme.HasValue), string.Join(" | ", dog));
            Assert.AreEqual("Catalin-Alexandru.Ivascu@deutschebahn.com", UpisUBazu.PrviCitiraniPosiljalac(telo), "citat sa prelomljenim [mailto:…]");
            var upis = UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", Prethodni(m), telo, new string[0], dog, out var razlog);
            Assert.IsNotNull(upis);
            Assert.AreEqual(0, upis.Count, razlog);
            StringAssert.Contains(razlog, "bez sata");
        }

        [TestMethod, TestCategory("V340")]
        public void R_L512_A6_izuzetak_samo_ETA_ETD_sa_satom_i_samo_u_niti_prevoznika()
        {
            DateTimeOffset T(int d, int h) => new DateTimeOffset(2026, 12, d, h, 0, 0, TimeSpan.FromHours(1));
            var eta = new Dogadjaj { Tip = "ETA", MestoTekst = "Vrsac", Vreme = T(15, 11), VremeTekst = "15.12.2026 11:00" };
            var etd = new Dogadjaj { Tip = "ETD", MestoTekst = "Subotica", Vreme = T(15, 20), VremeTekst = "15.12.2026 20:00" };
            var poz = new Dogadjaj { Tip = "POZICIJA", Vrednost = "Pancevo", MestoTekst = "Pancevo" };
            var voz = new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "SAD-HER93" };
            var dog = new List<Dogadjaj> { eta, etd, poz, voz };
            var citatPrevoznika = "ETA Vrsac 15.12. 11:00\n\nFrom: Ivan <ivan@deutschebahn.com>\nSent: Monday\nSubject: RE: Aviso\n\nHello";
            var citatKp = "ETA Vrsac 15.12. 11:00\n\nFrom: Dispecer KP <disp@kprevoz.co.rs>\nSent: Monday\nSubject: RE: Aviso\n\nHello";

            // pošiljalac nije KP – nema filtriranja (null = svi događaji kao do sada)
            Assert.IsNull(UpisUBazu.DogadjajiKpOdgovora("ivan@deutschebahn.com", new[] { "<x1@db.com>" }, citatPrevoznika, new string[0], dog, out _));
            // KP u niti prevoznika: samo ETA i ETD sa satom
            CollectionAssert.AreEqual(new[] { eta, etd }, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new[] { "<x1@db.com>" }, citatPrevoznika, new string[0], dog, out _));
            // KP mail bez In-Reply-To/References (nije odgovor) – ništa (odluka 14.12. ostaje)
            Assert.AreEqual(0, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new string[0], citatPrevoznika, new string[0], dog, out var r1).Count, r1);
            // odgovor na mail KP-a (nit bez prevoznika) – ništa
            Assert.AreEqual(0, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new[] { "<x1@db.com>" }, citatKp, new string[0], dog, out var r2).Count, r2);
            // ... osim kada je mail prevoznika iz niti u bazi (tmpDokument.MessageID, pošiljalac van @kprevoz.co.rs)
            Assert.AreEqual(2, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new[] { "<x1@db.com>" }, citatKp, new[] { "priprema@kprevoz.co.rs", "Customer.ServiceDB@deutschebahn.com" }, dog, out _).Count);
            Assert.AreEqual(0, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new[] { "<x1@db.com>" }, citatKp, new[] { "priprema@kprevoz.co.rs" }, dog, out _).Count);
            // poddomen KP-a je takođe KP
            Assert.AreEqual(0, UpisUBazu.DogadjajiKpOdgovora("x@mail.kprevoz.co.rs", new[] { "<x1@db.com>" }, citatKp.Replace("disp@kprevoz.co.rs", "y@mail.kprevoz.co.rs"), new string[0], dog, out _).Count);
            // ETA bez sata (datum + deo dana) – ne
            var bezSata = new Dogadjaj { Tip = "ETA", MestoTekst = "Vrsac", VremeTekst = "17.12.2026 morning", Vrednost = "17.12.2026 jutro – " + IzvlacenjeDogadjaja.BezSata };
            Assert.AreEqual(0, UpisUBazu.DogadjajiKpOdgovora("disp@kprevoz.co.rs", new[] { "<x1@db.com>" }, citatPrevoznika, new string[0], new List<Dogadjaj> { bezSata }, out _).Count);
        }

        [TestMethod, TestCategory("V340")]
        public void R_L513_A6_prvi_citirani_posiljalac()
        {
            Assert.AreEqual("a.b@db.com", UpisUBazu.PrviCitiraniPosiljalac("Hi\n\nVon: A B <a.b@db.com>\nGesendet: Montag\n"));
            Assert.AreEqual("a.b@db.com", UpisUBazu.PrviCitiraniPosiljalac("Hi\n\nFrom: A B\n[mailto:a.b@db.com] \nSent: Monday\n"));
            Assert.AreEqual("x@kprevoz.co.rs", UpisUBazu.PrviCitiraniPosiljalac("Hi\n\nOd: X <x@kprevoz.co.rs>\nPoslato: ponedeljak\n\nFrom: A <a@db.com>\nSent: x"));
            // potpis sa adresom pre citata nije citirani pošiljalac; bez citata – prazno
            Assert.AreEqual("", UpisUBazu.PrviCitiraniPosiljalac("ETA Vrsac 11:00\nJovana\n<mailto:jovana@kprevoz.co.rs> jovana@kprevoz.co.rs\n"));
            // citat bez adrese (samo ime) – prazno (nepoznat pošiljalac, izuzetak ne važi)
            Assert.AreEqual("", UpisUBazu.PrviCitiraniPosiljalac("Hi\n\nFrom: A B\nSent: Monday\nTo: KP\n"));
        }

        // ------------------------------------------------------------------------------------------- A10 – N21

        [TestMethod, TestCategory("V340")]
        public void R_L514_N21_3855_pravna_napomena_potpisa_nije_dogadjaj()
        {
            var m = Mail(3855);
            var dog = Dogadjaji(m, "dpworld.com");
            Assert.IsFalse(dog.Any(d => d.Tip == "OSTALO_VAZNO"), string.Join(" | ", dog));
            Assert.IsFalse(dog.Any(d => (d.Recenica ?? "").IndexOf("liable", StringComparison.OrdinalIgnoreCase) >= 0), string.Join(" | ", dog));
        }

        [TestMethod, TestCategory("V340")]
        public void R_L515_N21_pravna_napomena_visejezicno_odsecena()
        {
            var pre = "ETA Subotica 16.12. 10:00\n\n";
            var napomene = new[]
            {
                "DISCLAIMER: This email and any files transmitted with it are confidential. The sender shall not be liable for any delay.",
                "This email and any files transmitted with it are confidential and intended solely for the addressee. Delay in receipt is not our fault.",
                "The information contained in this communication is confidential and may be legally privileged. Any delay or damage ...",
                "CONFIDENTIALITY NOTICE: the train may be delayed due to ...",
                "Diese E-Mail enthält vertrauliche Informationen. Wenn Sie nicht der richtige Adressat sind, Verspätung ...",
                "Ova poruka i prilozi su poverljivi i namenjeni isključivo primaocu. Kašnjenje ...",
                "Ez az e-mail bizalmas információt tartalmaz. Késés ...",
                "Acest mesaj este confidențial și este destinat exclusiv destinatarului. Întârziere ...",
            };
            foreach (var n in napomene)
            {
                var t = IzvlacenjeDogadjaja.BezPravneNapomene(pre + n);
                Assert.AreEqual(pre.Trim(), t.Trim(), n);
                var dog = IzvlacenjeDogadjaja.Izvuci("Voz", pre + n, new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.FromHours(1)), "db.com", null);
                Assert.IsFalse(dog.Any(d => d.Tip == "OSTALO_VAZNO" || d.Tip == "KASNJENJE"), n + " → " + string.Join(" | ", dog));
                Assert.IsTrue(dog.Any(d => d.Tip == "ETA"), n);
            }
            // poslovni tekst koji počinje sa „This message …“ / „Ova poruka …“ bez pravne napomene se ne seče
            foreach (var ok in new[] { "This message contains the CIM for train 284. The train is delayed 2 hours.", "Ova poruka sadrži CIM za voz 284. Voz kasni 2 sata.",
                                       "Buongiorno,\nAvvertenza: il treno 284F arriverà a Šid alle 15:00.", "Jó napot,\nNyilatkozat: a vonat 15:00-kor érkezik." })   // code-review 3.4.0
                Assert.AreEqual(ok, IzvlacenjeDogadjaja.BezPravneNapomene(ok), ok);
        }

        // ------------------------------------------------------------------------------------------- A10 – N22

        [TestMethod, TestCategory("V340")]
        public void R_L516_N22_3855_3856_broj_voza_iz_pitanja_se_ne_upisuje()
        {
            foreach (var uid in new[] { 3855, 3856 })
            {
                var dog = Dogadjaji(Mail(uid), "dpworld.com");
                var voz = dog.Where(d => d.Tip == "BROJ_VOZA").ToList();
                // oznaka ostaje za vezu i INTERNO, ali je označena kao pitanje (ne upisuje se kao događaj voza)
                Assert.IsTrue(voz.Count > 0 && voz.All(d => d.IzPitanja), uid + ": " + string.Join(" | ", dog));
            }
            // isti naslov, a telo je izjava (CIM u prilogu) – broj voza je događaj
            var izjava = IzvlacenjeDogadjaja.Izvuci("CIM za SAD-HER 93", "U prilogu CIM za danasnji voz.\n", new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.FromHours(1)), "dpworld.com", null);
            Assert.IsTrue(izjava.Any(d => d.Tip == "BROJ_VOZA" && !d.IzPitanja), string.Join(" | ", izjava));
            // odgovor prevoznika sa vešću (ETA) na pitanje KP-a – broj voza iz naslova ostaje događaj (veza sledećih mailova, K5e)
            var odgovor = IzvlacenjeDogadjaja.Izvuci("RE: CIM za SAD-HER 93", "ETA Subotica 16.12.2026 10:00.\n\nFrom: KP <priprema@kprevoz.co.rs>\nSent: Wednesday\nSubject: CIM za SAD-HER 93\n\nMoze li CIM za danasnji SAD-HER 93?\n",
                new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.FromHours(1)), "dpworld.com", null);
            Assert.IsTrue(odgovor.Any(d => d.Tip == "ETA"), string.Join(" | ", odgovor));
            Assert.IsTrue(odgovor.Any(d => d.Tip == "BROJ_VOZA" && !d.IzPitanja), string.Join(" | ", odgovor));
        }

        [TestMethod, TestCategory("V340")]
        public void R_L517_N22_INTERNO_navodi_kandidata_povratka_satla()
        {
            Assert.AreEqual("HERSAD93", UpisUBazu.OznakaPovratka("SAD-HER93"));
            Assert.AreEqual("SADHER92", UpisUBazu.OznakaPovratka("HER-SAD 92"));
            Assert.IsNull(UpisUBazu.OznakaPovratka("284F"));
            Assert.IsNull(UpisUBazu.OznakaPovratka("006BARNIS26"));
            var dog = new List<Dogadjaj> { new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "SAD-HER93", IzPitanja = true } };
            var n = UpisUBazu.NapomenaBezPosla(dog, new[] { UpisUBazu.OpisKandidataPovratka(5105, "HER-SAD93") });
            StringAssert.Contains(n, "nema posla za voz SAD-HER93");
            StringAssert.Contains(n, "kandidat: posao 5105 (HER-SAD93, grupa 2 još ne postoji)?");
            // bez kandidata – kao do sada
            Assert.AreEqual(UpisUBazu.NapomenaBezPosla(dog), UpisUBazu.NapomenaBezPosla(dog, new string[0]));
        }
    }
}
