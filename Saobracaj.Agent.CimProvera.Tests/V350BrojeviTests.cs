using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.5.0 – D3.5 brojevi i mase (R-L557): separatori po položaju, kg/t po jedinici i redu veličine, red „Ukupno“, UIC kod prevoznika nije ponuda (#89).</summary>
    [TestClass]
    public class V350BrojeviTests
    {
        private static Saobracaj.Agent.CimProvera.Pravila.PravilaSkup pravila;
        private static Saobracaj.Agent.CimProvera.Pravila.PravilaSkup Pravila() { if (pravila == null) { var put = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json"); pravila = Saobracaj.Agent.CimProvera.Pravila.PravilaSkup.IzTeksta(System.IO.File.ReadAllText(put), put); } return pravila; }

        // ------------------------------------------------------------------ separatori i jedinice (#50, #51)

        [DataTestMethod, TestCategory("V350")]
        [DataRow("21.500", 21500d)]          // hiljade tačkom (de/sr)
        [DataRow("21,500", 21500d)]          // hiljade zarezom (en)
        [DataRow("21 500", 21500d)]          // hiljade razmakom
        [DataRow("1.234.567", 1234567d)]
        [DataRow("1 234 567", 1234567d)]
        [DataRow("2.090,52", 2090.52d)]      // oba razdvajača: poslednji je decimalni
        [DataRow("2,090.52", 2090.52d)]
        [DataRow("19620", 19620d)]
        [DataRow("19620 kg", 19620d)]
        [DataRow("23,45 t", 23450d)]         // tone po jedinici
        [DataRow("21.500 t", 21500d)]        // tone sa tri decimale, ne hiljade
        [DataRow("22,5", 22500d)]            // red veličine: < 200 sa decimalama = tone
        [DataRow("2.234533", 2234533d)]      // OCR izgubio razdvajanje hiljada (više od 3 decimale)
        public void D35_Kg_separatori_i_jedinica(string zapis, double ocekivano)
        {
            var v = PosaoIzDokumenata.Kg(zapis);
            Assert.IsNotNull(v, zapis);
            Assert.AreEqual(ocekivano, v.Value, 0.001, zapis);
        }

        [DataTestMethod, TestCategory("V350")]
        [DataRow("")]
        [DataRow("0")]
        [DataRow("x.xxx")]
        public void D35_Kg_nije_masa(string zapis) => Assert.IsNull(PosaoIzDokumenata.Kg(zapis), zapis);

        [DataTestMethod, TestCategory("V350")]
        [DataRow("10.247,00", 10247d)]
        [DataRow("19620", 19620d)]
        [DataRow("21,800", 21800d)]
        [DataRow("53.000", 53000d)]
        [DataRow("9,425,00", 9425d)]
        public void D35_spisak_MasaKg(string zapis, double ocekivano) => Assert.AreEqual(ocekivano, TabelaKola.MasaKg(zapis).Value, 0.001, zapis);

        [TestMethod, TestCategory("V350")]
        public void D35_spisak_MasaKg_nejasan_zapis_nije_masa() => Assert.IsNull(TabelaKola.MasaKg("21,80"));

        // ------------------------------------------------------------------ red „Ukupno“

        [TestMethod, TestCategory("V350")]
        public void D35_Ukupno_zamenjene_kolone_tara_neto()
        {
            // 2638 / 3701: „Ukupno“ neto 345 700 i tara 850 020, a zbir stavki neto 850 020 i tara 345 700
            Assert.IsTrue(PosaoIzDokumenata.UkupnoZamenjeno(345700, 850020, 850020, 345700));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoZamenjeno(850020, 345700, 850020, 345700));
        }

        [TestMethod, TestCategory("V350")]
        public void D35_Ukupno_tara_van_opsega_po_kolima_je_zamena()
        {
            // 3805 (R-L468): tara 975 225 kg za 15 kola = 65 t po kolima – nemoguće (8–45 t)
            // a zbir stavki (uz OCR razliku do 2 %) je neto 970 100 i tara 305 400 – zamenjene kolone
            Assert.IsTrue(PosaoIzDokumenata.UkupnoZamenjeno(302680, 975225, 970100, 305400, 15));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoZamenjeno(302680, 975225, null, null, 15), "bez zbira stavki nema zamene");
        }

        [TestMethod, TestCategory("V350")]
        public void D35_Ukupno_bruto_nije_neto_plus_tara()
        {
            Assert.IsTrue(PosaoIzDokumenata.UkupnoNedosledno(850020, 345700, 183045));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoNedosledno(850020, 345700, 1195720));
        }

        [TestMethod, TestCategory("V350")]
        public void D35_red_velicine_mase_po_broju_kola()
        {
            // 3704 (posao 6309): tara 526,75 t pročitana kao 0,526 t (526,75 kg) za 24 kola – sumnjivo; 526 750 kg je u redu
            Assert.IsNotNull(PosaoIzDokumenata.RedVelicineMasa(526.75, 1903000, 2430750, 24));
            Assert.IsNull(PosaoIzDokumenata.RedVelicineMasa(526750, 1904000, 2430750, 24));
            // bruto > 140 t po kolima
            Assert.IsNotNull(PosaoIzDokumenata.RedVelicineMasa(300000, null, 24307500, 12));
        }

        // ------------------------------------------------------------------ D3.2 Excel: plombe, NHM, „Dokument“ i RB nisu masa ni broj kola

        [TestMethod, TestCategory("V350")]
        public void D32_Excel_plombe_dokument_rb_nhm_nisu_masa_ni_kola()
        {
            var redovi = new System.Collections.Generic.List<string[]>
            {
                new[] { "CIT 23 – Spisak kola / Wagenliste" },
                new[] { "RB", "Broj kola", "Dokument", "NHM", "Plombe", "Tara", "Neto", "Bruto" },
                new[] { "1", "31 80 4720 064-3", "250110", "260112", "162783-162785", "23500", "56500", "80000" },
                new[] { "2", "33 80 3938 011-5", "250111", "260112", "209012 209014", "24000", "56000", "80000" },
                new[] { "Ukupno", "", "", "", "", "47500", "112500", "160000" },
            };
            var docs = Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.AnalizaRedova(redovi, Pravila().Kp, "CIT23.xlsx", "excel", "Excel");
            var sp = System.Linq.Enumerable.Single(System.Linq.Enumerable.SelectMany(docs, d => d.Spisak));
            Assert.AreEqual(2, sp.Kola.Count, string.Join(", ", System.Linq.Enumerable.Select(sp.Kola, k => k.Broj)));
            Assert.AreEqual(23500d, sp.Kola[0].TaraKg.Value, 0.5);
            Assert.AreEqual(56500d, sp.Kola[0].NetoKg.Value, 0.5);
            Assert.AreEqual(80000d, sp.Kola[1].BrutoKg.Value, 0.5);
        }

        [TestMethod, TestCategory("V350")]
        public void D32_video_se_ne_cita_uz_razlog()
        {
            var preskoceno = new System.Collections.Generic.List<string>();
            var p = Saobracaj.Agent.CimProvera.Prilozi.Raspakivanje.Raspakuj("VID_20261216.mp4", new byte[] { 0, 0, 0, 24, 102, 116, 121, 112, 109, 112, 52, 50 }, preskoceno);
            Assert.AreEqual(0, p.Count);
            StringAssert.Contains(string.Join(" | ", preskoceno), "video – ne čita se");
        }

        // ------------------------------------------------------------------ brojevi kola – UIC je sudija

        [DataTestMethod, TestCategory("V350")]
        [DataRow("31 80 4720 064-3")]
        [DataRow("318047200643")]
        public void D35_UIC_kontrolna_cifra_prolazi(string broj)
        {
            var (_, prolazi, _) = CitanjeApi.Invarijanta("18", broj, null, null);
            Assert.IsTrue(prolazi, broj);
        }

        [TestMethod, TestCategory("V350")]
        public void D35_UIC_pogresna_cifra_ne_prolazi()
        {
            var (primenjiva, prolazi, _) = CitanjeApi.Invarijanta("18", "31 80 4720 064-1", null, null);
            Assert.IsTrue(primenjiva);
            Assert.IsFalse(prolazi);
        }

        // ------------------------------------------------------------------ #89: UIC kod prevoznika nije ponuda

        [DataTestMethod, TestCategory("V350")]
        [DataRow("13.3 3212 KP - 2178 HŽC")]
        [DataRow("3212 KP/2178 HZ Cargo")]
        [DataRow("KP-2172 ŽS Cargo")]
        public void D35_UIC_prevoznika_u_r13_nije_ponuda(string r13)
        {
            Assert.IsNull(Provere.BrojPonude(r13, false).oznaka, r13);
            Assert.IsNull(Provere.BrojPonude(r13, true).oznaka, r13 + " (i sa KP-crticom)");
        }

        [TestMethod, TestCategory("V350")]
        public void D35_ponuda_KP_u_r7_ostaje()
        {
            Assert.AreEqual("9343", Provere.BrojPonude("Payer for Serbian stretch is Lokomotiva d.o.o. KP_9343", true).oznaka);
            Assert.AreEqual("8957", Provere.BrojPonude("SRB: KP Ponuda 8957", true).oznaka);
        }
    }
}
