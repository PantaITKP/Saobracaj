using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10: E1–E6 i B6 – događaji iz mailova 10.–11.12. (tekst iz arhive, samo čitanje).</summary>
    public partial class V3310Tests
    {
        private static List<Dogadjaj> Dog(string naslov, string telo, DateTimeOffset datum, string domen) => IzvlacenjeDogadjaja.Izvuci(naslov, telo, datum, domen);

        private const string Db3114 = "Hello,\n * 56535 010 empty train Slatina-Stamora Moravita is in Piatra Olt\nETA Vrsac: 12.12.2026 night\nAlexandru Ionita\nTraffic Dispatcher\n";
        private const string Db3116 = "Hello,\n * 56535 010 empty train Slatina-Stamora Moravita is in Craiova\nETA Vrsac: 12.12.2026 night\nAlexandru Ionita\nTraffic Dispatcher\n";
        private const string Db2941 = "Hello,\n * 56535010 empty train Slatina-Stamora Moravita will depart on 10.12.2026 at 17:00\nETA Vrsac: 12.12.2026 night\nKind regards,\nVladescu Cosmin-Alexandru\n";

        [TestMethod]
        public void B6_E3_DB_aviso_3114_3116_pozicija_strana_stanica_i_ETA_samo_datum_noc()
        {
            foreach (var (telo, mesto, dat) in new[] { (Db3114, "Piatra Olt", new DateTimeOffset(2026, 12, 10, 23, 27, 19, TimeSpan.Zero)), (Db3116, "Craiova", new DateTimeOffset(2026, 12, 11, 3, 12, 49, TimeSpan.Zero)) })
            {
                var d = Dog("Aviso DBCRo - KP 11.12.2026", telo, dat, "deutschebahn.com");
                var poz = d.Where(x => x.Tip == "POZICIJA").ToList();
                Assert.AreEqual(1, poz.Count, mesto + ": " + string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost)));
                StringAssert.Contains(poz[0].Vrednost, mesto);
                // pozicija na stranoj stanici nije ETA ni DOLAZAK (#145)
                Assert.IsFalse(d.Any(x => (x.Tip == "ETA" || x.Tip == "DOLAZAK" || x.Tip == "POLAZAK") && (x.Recenica ?? "").Contains(mesto)), mesto);
                // „ETA Vrsac: 12.12.2026 night“ – datum + napomena „noć“, bez izmišljenog sata; ne menja polje ETA posla (pouzdanost < 60)
                var eta = d.Single(x => x.Tip == "ETA");
                Assert.IsNull(eta.Vreme, "bez sata nema vremena");
                StringAssert.Contains(eta.Vrednost, "12.12.2026");
                StringAssert.Contains(eta.Vrednost, "noć");
                Assert.IsTrue(eta.Pouzdanost < 60);
            }
        }

        [TestMethod]
        public void B6_2941_will_depart_sa_satom_je_polazak_10_12_u_17()
        {
            var d = Dog("Aviso DBCRo - KP 10.12.2026", Db2941, new DateTimeOffset(2026, 12, 10, 3, 39, 57, TimeSpan.Zero), "deutschebahn.com");
            var p = d.FirstOrDefault(x => (x.Tip == "ETD" || x.Tip == "POLAZAK") && x.Vreme.HasValue);
            Assert.IsNotNull(p, string.Join(" | ", d.Select(x => x.Tip + "=" + x.VremeTekst)));
            Assert.AreEqual(17, p.Vreme.Value.Hour);
            Assert.AreEqual(10, p.Vreme.Value.Day);
            Assert.IsTrue(d.Any(x => x.Tip == "ETA" && x.Vreme == null && x.Vrednost.Contains("noć")));
        }

        [TestMethod]
        public void E1_3118_Dobova_handover_i_ETA_bez_mesta_ne_menjaju_ETA_posla()
        {
            Func<int, string> drz = id => id == 1 ? "SRB" : id == 2 ? "SI" : null;
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(null, drz, 90), "bez prepoznatog mesta");
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(2, drz, 90), "Dobova (SI)");
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(3, drz, 90), "nepoznata država");
            Assert.IsTrue(UpisUBazu.EtaMenjaPosao(1, drz, 90), "Šid / Subotica (SRB)");
            // E5: predložena predaja (pouzdanost ≤ 50, traži potvrdu) ni na srpskoj stanici ne menja polje ETA posla
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(1, drz, 50));
            var d = Dog("R: KP  Carpinis - Busca 18.00.xlsx BIO2", "Dear All, \nPlease inform us on: \nATA Sid ? \nETD/ATD Sid ? \nNOTE: Dobova handover is today at 12:00. \nThank you in advance. \n",
                new DateTimeOffset(2026, 12, 11, 5, 52, 30, TimeSpan.Zero), "ferestrail.com");
            // pitanja „ATA Sid ?“ i „ETD/ATD Sid ?“ nisu događaji
            Assert.IsFalse(d.Any(x => (x.Recenica ?? "").Contains("?") && (x.Tip == "ETA" || x.Tip == "ETD" || x.Tip == "DOLAZAK")));
        }

        [TestMethod]
        public void E4_3117_tudji_voz_nije_dogadjaj_i_3115_spreman_za_polazak_je_ostalo_vazno()
        {
            var d17 = Dog("Odg: Puni vlak tračnica Fiorentina-Ghergani", "Poštovani, \nimate li novije informacije o toma kada će nas Šid moći primiti ? \nVlak drugog operatera koji je stigao u Tovarnik iza nas je prije prešao u Šid.. \nLijep pozdrav / Best regards \n",
                new DateTimeOffset(2026, 12, 11, 3, 37, 55, TimeSpan.Zero), "inrail.it");
            Assert.AreEqual(0, d17.Count, string.Join(" | ", d17.Select(x => x.Tip + "=" + x.Recenica)));
            Assert.AreEqual(0, Dog("", "The train of another operator arrived in Tovarnik at 10:00.", new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero), "inrail.it").Count);

            var d15 = Dog("Odg: Puni vlak tračnica Fiorentina-Ghergani", "Poštovani, \nimate li informaciju kada će Šid moći primiti naš vlak ? \nVlak je spreman za polazak od 20:40h iz Tovarnika. \nLijep pozdrav / Best regards \n",
                new DateTimeOffset(2026, 12, 10, 23, 32, 9, TimeSpan.Zero), "inrail.it");
            Assert.IsFalse(d15.Any(x => x.Tip == "POLAZAK"));
            var o = d15.SingleOrDefault(x => x.Tip == "OSTALO_VAZNO");
            Assert.IsNotNull(o, string.Join(" | ", d15.Select(x => x.Tip + "=" + x.Vrednost)));
            StringAssert.Contains(o.Vrednost, "spreman za polazak");
            StringAssert.Contains(o.Vrednost, "20:40");
        }

        [TestMethod]
        public void E5_3123_confirm_take_over_je_predlozena_predaja_trazi_potvrdu()
        {
            var d = Dog("AW: Aviso next Surcin Train (SURC016) + empty train S15", "Dear KP-Team,\ncan you please confirm take over in Subotica, 13.12 at 02:00 AM and send us ETA Surcin?\nPlease announce the empty set S15 ex Surcin also to CER HU.\nThank you!\n",
                new DateTimeOffset(2026, 12, 11, 7, 18, 19, TimeSpan.Zero), "railsea.at");
            var eta = d.Where(x => x.Tip == "ETA").ToList();
            Assert.AreEqual(1, eta.Count, string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost + "@" + x.VremeTekst)));
            Assert.IsTrue(eta[0].Vreme.HasValue);
            Assert.AreEqual(13, eta[0].Vreme.Value.Day);
            Assert.AreEqual(2, eta[0].Vreme.Value.Hour);
            Assert.IsTrue(eta[0].Pouzdanost <= 50);
            StringAssert.Contains(eta[0].Vrednost, "traži potvrdu");
            StringAssert.Contains(eta[0].MestoTekst, "Subotica");
        }

        [TestMethod]
        public void E6_3124_istorijski_red_tabele_nije_broj_voza()
        {
            var telo = "OM\nRelacija\nBroj vagona\nTov/Praz\nTrenutna pozicija\nPredat/ završena vožnja\nNapomena\n4393/26\nPreševo gr. - Subotica gr. \n30\nP\n29 vg završilo vožnju 27.11. u 12:20 kao voz 45660\nvg 33877929332-7 ostao u Subotici\n";
            var d = Dog("RE: Pozicije kola sa RID materijom 11.12.2026.", telo, new DateTimeOffset(2026, 12, 11, 8, 18, 46, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost.Contains("45660")), string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost)));
            // svež red (datum maila) i dalje daje broj voza
            var d2 = Dog("", "Voz 45660 je krenuo 11.12. u 07:20 iz Preševa.", new DateTimeOffset(2026, 12, 11, 8, 18, 46, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsTrue(d2.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost.Contains("45660")), string.Join(" | ", d2.Select(x => x.Tip + "=" + x.Vrednost)));
        }

        [TestMethod]
        public void E2_3120_radionica_daje_KOLA_ISKLJUCENA_i_prilozeni_mail_se_cita()
        {
            var d = Dog("RE: Inquiry regarding the procedure for the 3 LKW wagons", "Good day.\nAttached is an email from GATX.\nPlease send wagon number 35804956988-4 to TVB for repairs.\nThank you in advance.\n",
                new DateTimeOffset(2026, 12, 11, 7, 19, 46, TimeSpan.FromHours(1)), "crw.sk");
            var k = d.Where(x => x.Tip == "KOLA_ISKLJUCENA").ToList();
            Assert.AreEqual(1, k.Count, string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost)));
            Assert.AreEqual("35804956988-4", k[0].Vrednost);
            // molba za podatak bez radionice i dalje nije isključenje kola
            Assert.IsFalse(Dog("", "Please send wagon number 35804956988-4 data.", DateTimeOffset.Now, "crw.sk").Any(x => x.Tip == "KOLA_ISKLJUCENA"));

            // priloženi mail (message/rfc822): telo i naslov se čitaju kao mail
            var unutra = new MimeMessage { Subject = "AW: [External] damage to wagons _358049569884" };
            unutra.Body = new TextPart("plain") { Text = "Dear Sir,\nplease send the wagon 35 80 4956 988-4 to the workshop as soon as possible.\n" };
            var m = new MimeMessage { Subject = "RE: Inquiry regarding the procedure for the 3 LKW wagons" };
            var b = new BodyBuilder { TextBody = "Good day.\nAttached is an email from GATX.\n" };
            b.Attachments.Add(new MessagePart { Message = unutra, ContentDisposition = new ContentDisposition(ContentDisposition.Attachment) { FileName = "gatx.eml" } });
            m.Body = b.ToMessageBody();
            var pr = ObradaPoruke.PrilozeniMailovi(m).ToList();
            Assert.AreEqual(1, pr.Count);
            StringAssert.Contains(pr[0].naslov, "damage to wagons");
            StringAssert.Contains(pr[0].telo, "workshop");
            var du = Dog(pr[0].naslov, pr[0].telo, new DateTimeOffset(2026, 12, 11, 7, 19, 46, TimeSpan.FromHours(1)), "gatx.eu");
            Assert.IsTrue(du.Any(x => x.Tip == "KOLA_ISKLJUCENA" && x.Vrednost == "35804956988-4"), string.Join(" | ", du.Select(x => x.Tip + "=" + x.Vrednost)));
        }
    }
}
