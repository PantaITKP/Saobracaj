using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 S6: OpenDocument tekst (.odt) se čita (content.xml → Word → PDF).</summary>
    public partial class V3310Tests
    {
        internal static byte[] NapraviOdt(string contentXml)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    using (var w = new StreamWriter(z.CreateEntry("mimetype").Open(), new UTF8Encoding(false))) w.Write("application/vnd.oasis.opendocument.text");
                    using (var w = new StreamWriter(z.CreateEntry("content.xml").Open(), new UTF8Encoding(false))) w.Write(contentXml);
                }
                return ms.ToArray();
            }
        }

        private const string OdtSadrzaj = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<office:document-content xmlns:office=""urn:oasis:names:tc:opendocument:xmlns:office:1.0"" xmlns:text=""urn:oasis:names:tc:opendocument:xmlns:text:1.0"" xmlns:table=""urn:oasis:names:tc:opendocument:xmlns:table:1.0"">
<office:body><office:text>
<text:p>Obavještenje o saobraćaju vozova<text:s text:c=""2""/>Prilog 7a</text:p>
<table:table><table:table-row><table:table-cell><text:p>Broj voza</text:p></table:table-cell><table:table-cell><text:p>42403</text:p></table:table-cell></table:table-row>
<table:table-row><table:table-cell><text:p>Otpravna stanica</text:p></table:table-cell><table:table-cell><text:p>ZVORNIK</text:p></table:table-cell></table:table-row></table:table>
<text:list><text:list-item><text:p>Voz će biti preuzet: Da</text:p></text:list-item></text:list>
</office:text></office:body></office:document-content>";

        [TestMethod]
        public void S6_odt_blokovi_pasusi_i_tabele()
        {
            var b = WordUPdf.OdtBlokovi(NapraviOdt(OdtSadrzaj));
            Assert.AreEqual(3, b.Count);
            Assert.AreEqual("Obavještenje o saobraćaju vozova  Prilog 7a", b[0].tekst);
            Assert.IsNotNull(b[1].tabela);
            CollectionAssert.AreEqual(new[] { "Broj voza", "42403" }, b[1].tabela[0]);
            CollectionAssert.AreEqual(new[] { "Otpravna stanica", "ZVORNIK" }, b[1].tabela[1]);
            Assert.AreEqual("Voz će biti preuzet: Da", b[2].tekst);
            // oštećen fajl → izuzetak (Pretvori ga pretvara u razlog za ručnu proveru sa imenom fajla)
            Assert.ThrowsException<InvalidDataException>(() => WordUPdf.OdtBlokovi(new byte[] { 1, 2, 3 }));
            var p = new Prilog { Naziv = "pokvaren.odt", Sadrzaj = new byte[] { 1, 2, 3 }, Vrsta = VrstaPriloga.Word };
            Assert.IsNull(WordUPdf.Pretvori(p, out var razlog, out _));
            StringAssert.Contains(razlog, "ručna provera");
        }

        [TestMethod]
        public void S6_UID_3252_najava_odt_se_pretvara_u_PDF_sa_tekstom()
        {
            var eml = @"\\192.168.1.6\Cloude\Agenti\CimProvera\arhiva\INBOX\3252.eml";
            if (!File.Exists(eml)) Assert.Inconclusive("arhiva nije dostupna: " + eml);
            var m = MimeMessage.Load(eml);
            var deo = m.Attachments.OfType<MimePart>().Single(a => (a.FileName ?? "").EndsWith(".odt", StringComparison.OrdinalIgnoreCase));
            byte[] odt;
            using (var ms = new MemoryStream()) { deo.Content.DecodeTo(ms); odt = ms.ToArray(); }
            var b = WordUPdf.OdtBlokovi(odt);
            var sve = string.Join(" ", b.Select(x => x.tekst ?? string.Join(" ", x.tabela.SelectMany(r => r))));
            StringAssert.Contains(sve, "42403");
            StringAssert.Contains(sve, "ZVORNIK");
            StringAssert.Contains(sve, "1980");
            if (!WordUPdf.UcitajKljuc()) Assert.Inconclusive("Syncfusion ključ nije učitan – pretvaranje u PDF nije provereno");
            var pdf = WordUPdf.Pretvori(new Prilog { Naziv = deo.FileName, Sadrzaj = odt, Vrsta = VrstaPriloga.Word }, out var razlog, out _);
            Assert.IsNotNull(pdf, razlog);
            Assert.AreEqual("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
            using (var d = UglyToad.PdfPig.PdfDocument.Open(pdf))
            {
                var tekst = string.Join(" ", d.GetPages().Select(s => s.Text));
                StringAssert.Contains(tekst, "42403");
            }
        }
    }
}
