using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.13 – ispravke posle /code-review (lokalno, 15.12.).</summary>
    public partial class V3313Tests
    {
        private static bool InterniKp(string a) => (a ?? "").EndsWith("@kprevoz.co.rs", StringComparison.OrdinalIgnoreCase);

        private static MimeMessage Mail(string ime, string adresa, string naslov, string prilog, bool skriveniPrimaoci)
        {
            var m = new MimeMessage();
            m.From.Add(new MailboxAddress(ime, adresa));
            if (skriveniPrimaoci) m.To.Add(new GroupAddress("undisclosed-recipients"));
            else m.To.Add(new MailboxAddress("Priprema", "priprema@kprevoz.co.rs"));
            m.Subject = naslov;
            var b = new BodyBuilder { TextBody = "Postovani, u prilogu dokumenti za voz 287F. Pozdrav" };
            b.Attachments.Add(prilog, new byte[] { 0x25, 0x50, 0x44, 0x46, 1, 2, 3 });
            m.Body = b.ToMessageBody();
            return m;
        }

        [TestMethod]
        public void CR_bcc_lista_odeljenja_sa_CIM_nije_phishing()
        {
            // ime odeljenja bez reči iz adrese + samo skriveni primaoci (grupa bez članova) – bez zahteva za ponudu nije SUMNJIV
            var m = Mail("Dispečing Lukavac", "operations@partner.ba", "CIM voz 287F", "CIM 287F.pdf", true);
            Assert.IsNull(ObradaPoruke.SumnjivaPoruka(m, InterniKp, out _, out _));
        }

        [TestMethod]
        public void CR_RFQ_sa_xls_i_undisclosed_recipients_je_phishing()
        {
            // UID 3518: grupa „undisclosed-recipients:;“ ima 0 stvarnih primalaca (To.Count je 1)
            var m = Mail("Barbara Brkić", "varga.zoltan1@faferi.hu", "RFQ81746963 ZAHTJEV ZA PONUDU", "RFQ-94746214122026.xls", true);
            Assert.IsNotNull(ObradaPoruke.SumnjivaPoruka(m, InterniKp, out _, out _));
        }

        [TestMethod]
        public void CR_kandidat_agenta_iz_napomene_sa_velikim_slovom()
        {
            // agent piše „Verovatno posao X …“ (UpisUBazu.VerovatanPosaoSpiska), predlog je na početku napomene
            Assert.AreEqual(3489, Saobracaj.Common.TmpTeretnicaRucno.KandidatAgenta("Verovatno posao 3489 (voz 287, referenca „287F“) – nedostaje: kola/r62; nije vezano automatski (C12)"));
        }

        [TestMethod]
        public void ZS_sken_lista_sa_jednim_kolom_ne_smanjuje_broj_kola_spiska()
        {
            // zlatni skup 15.12. (UID 3617, voz 300): sken lista – pročitano samo kolo iz r18, bruto 2.474,605 t; CIT 23 grupe ima 31 kola
            var stari = new Dictionary<string, object> { ["BrojKola2"] = 31, ["Neto2"] = 1848.84m, ["Tara2"] = 625.765m, ["Bruto2"] = 2474.605m };
            var novi = new Dictionary<string, object> { ["BrojKola2"] = 1 };
            var z = Baza.UpisUBazu.ZastitaKolaIMasa(stari, novi, new List<string> { "BrojKola2" }, g => g == 2 ? 31 : (int?)null);
            Assert.IsTrue(z.Any(x => x.kolona == "BrojKola2"), string.Join("; ", z.Select(x => x.zasto)));
            // B1 (2231): tovarni list 33 kola, spisak 64 (dva lista sabrana) – broj kola lista je verovatan, ne zaustavlja se ovim pravilom
            var stari2 = new Dictionary<string, object> { ["BrojKola2"] = 64, ["Bruto2"] = 698.16m };
            var z2 = Baza.UpisUBazu.ZastitaKolaIMasa(stari2, new Dictionary<string, object> { ["BrojKola2"] = 33 }, new List<string> { "BrojKola2" }, g => g == 2 ? 64 : (int?)null);
            Assert.IsFalse(z2.Any(x => x.kolona == "BrojKola2"), string.Join("; ", z2.Select(x => x.zasto)));
        }

        [TestMethod]
        public void CR_odbijen_par_je_simetrican()
        {
            Assert.IsTrue(Pravila.PragoviSigurnosti.OdbijenPar(2451, 2450));
            Assert.IsTrue(Pravila.PragoviSigurnosti.OdbijenPar(2450, 2451));
            Assert.IsFalse(Pravila.PragoviSigurnosti.OdbijenPar(2450, 2452));
        }
    }
}
