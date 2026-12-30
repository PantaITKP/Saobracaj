using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v5, odeljak 3.2: čitanje nalepljenog plana.
    [TestClass]
    public class OperatikaTekstTests
    {
        // Ceo primer iz odeljka 7 prvog zahteva.
        internal const string Primer = @"185.681 – prevlači 18 Ea tov. (ID 1584) do Valjeva. Iz Valjeva, nakon završetka carinskih formalnosti prevlači 18 Ea tov. (ID 1584) do Niš ranžirne. Iz Niš ranžirne ide reži do Mladenovca. Iz Mladenovca prevlači 37 Ea tov. (ID 1581) do Crvenog Krsta.

185.691 – prevlači 28 Ua praz. (ID 1601) do Novog Sada ranžirne. Iz Novog Sada ranžirne ide reži do Pančevo Glavne. Iz Pančevo Glavne prevlači 30 Ua tov. (ID 1578) + lok. 647-103 do Rume. Iz Rume ide reži do Subotice. Iz Subotice prevlači 32 Ea tov. (ID 1583) do Beograd ranžirne. Iz Beograd ranžirne prevlači 32 Ea tov. (ID 1583) + lok. 647-001 do Pančevo Glavne. Iz Pančevo Glavne ide reži do Beograd ranžirne. Iz Beograd ranžirne prevlači 28 Ua praz. (ID 1608) + lok. 647-102 do Pančevo Glavne. Iz Pančevo Glavne prevlači 30 Ua tov. (ID 1590) do Šida.

441.513 – ide reži do Beograd ranžirne. Iz Beograd ranžirne zajedno sa lok. 647-001 prevlači 25 Za praz. (ID 1621) do Ralje/Mladenovca. Iz Ralje/Mladenovca prevlači 25 Za praz. (ID 1621) do Crvenog Krsta. Iz Crvenog Krsta ide reži do Tabanovaca. Iz Tabanovaca prevlači 30 Za praz. (ID 1547) do Subotice.

646.001/647.005 – u st. Kragujevac po potrebi radi postavke/izvlačenje x La tov/praz. na IK „FIAT“.

647.001 – prevlači 24 Za praz. (ID 1621) do Beograd ranžirne. Iz Beograd ranžirne zajedno sa lok. 441-513 prevlači 25 Za praz. (ID 1621) do Ralje/Mladenovca. Iz Ralje/Mladenovca ide reži do Beograd ranžirne. Iz Beograd ranžirne je lok. 185-691 zajedno sa 32 Ea tov. (ID 1583) prevlači do Pančevo Glavne.

647.101 – raspremljena u st. Niš ranžirna do večeras na poziv. Iz Niš ranžirne zajedno sa lok. 648-201 prevlači 12 Za tov. (ID 1544) do Svrljiga. Iz Svrljiga prevlači 12 Za tov. (ID 1544) do Prahova. Iz Prahova prevlači 23 Za praz. (ID 1600) + lok. 648-200 do Zaječara. Iz Zaječara zajedno sa lok. 648-200 prevlači 23 Za praz. (ID 1600) do Crvenog Krsta.

647.102 – prevlači 28 Ua praz. (ID 1618) do Sremske Mitrovice. Iz Sremske Mitrovice ide reži do Šapca gde će da radi izmenu Ea tov/praz. (ID 1552/1589) na 1. kolosek. Iz Šapca ide reži do Šida. Iz Šida prevlači 28 Ua praz. (ID 1608) do Beograd ranžirne. Iz Beograd ranžirne je lok. 185-691 zajedno sa 28 Ua praz. (ID 1608) prevlači do Pančevo Glavne.

647.104 – prevlači 27 Ua praz. (ID 1601) do Rimskih Šančeva. Iz Rimskih Šančeva ide reži do Novog Sada ranžirne gde se rasprema do sutra u 06h. Iz Novog Sada ranžirne ide reži do Erduta. Iz Erduta prevlači 27 Ua praz. (ID 1588) do Novog Sada ranžirne.

648.110 – u st. Surčin radi utovar x Ua praz. (ID 1571/1591) na IK „Bivši NIS“ i postavku x Ha tov. na IK „Milšped“ i nakon toga se rasprema do sutra u 07h.

667.002 – raspremljena u st. Subotica do 20h. Iz Subotice prevlači 32 Ua praz. (ID 1586) do Futoga (Via Bogojevo). Iz Futoga prevlači 21 Ua praz. (ID 1586) do Novog Sada ranžirne gde se rasprema do sutra veče na poziv kada će da radi izvlačenje x La tov. (ID 1617) sa IK „Luka Novi Sad“.
";

        private const string Ocekivano = @"185.681: PREVOZ -Valjevo [18 Ea tov 1584]
185.681: PREVOZ Valjevo-Niš ranžirna [18 Ea tov 1584] carina
185.681: REZI Niš ranžirna-Mladenovac
185.681: PREVOZ Mladenovac-Crveni Krst [37 Ea tov 1581]
185.691: PREVOZ -Novi Sad ranžirna [28 Ua praz 1601]
185.691: REZI Novi Sad ranžirna-Pančevo glavna
185.691: PREVOZ Pančevo glavna-Ruma [30 Ua tov 1578] 647103/PREVOZI_SE
185.691: REZI Ruma-Subotica
185.691: PREVOZ Subotica-Beograd ranžirna A [32 Ea tov 1583]
185.691: PREVOZ Beograd ranžirna A-Pančevo glavna [32 Ea tov 1583] 647001/PREVOZI_SE
185.691: REZI Pančevo glavna-Beograd ranžirna A
185.691: PREVOZ Beograd ranžirna A-Pančevo glavna [28 Ua praz 1608] 647102/PREVOZI_SE
185.691: PREVOZ Pančevo glavna-Šid [30 Ua tov 1590]
441.513: REZI -Beograd ranžirna A
441.513: PREVOZ Beograd ranžirna A-Ralja? [25 Za praz 1621] 647001/DRUGA
441.513: PREVOZ Ralja?-Crveni Krst [25 Za praz 1621]
441.513: REZI Crveni Krst-Tabanovci
441.513: PREVOZ Tabanovci-Subotica [30 Za praz 1547]
646.001/647.005: MANEVRA Kragujevac- [x La tov/praz ] po potrebi „postavke/izvlačenje x La tov/praz. na IK „FIAT““
647.001: PREVOZ -Beograd ranžirna A [24 Za praz 1621]
647.001: PREVOZ Beograd ranžirna A-Ralja? [25 Za praz 1621] 441513/DRUGA
647.001: REZI Ralja?-Beograd ranžirna A
647.001: PREVOZ Beograd ranžirna A-Pančevo glavna [32 Ea tov 1583] 185691/VUCNA prevozi se
647.101: RASPREMA Niš ranžirna- kraj 21.12. 19:00 na poziv
647.101: PREVOZ Niš ranžirna-Svrljig [12 Za tov 1544] 648201/DRUGA
647.101: PREVOZ Svrljig-Prahovo [12 Za tov 1544]
647.101: PREVOZ Prahovo-Zaječar [23 Za praz 1600] 648200/PREVOZI_SE
647.101: PREVOZ Zaječar-Crveni Krst [23 Za praz 1600] 648200/DRUGA
647.102: PREVOZ -Sremska Mitrovica [28 Ua praz 1618]
647.102: REZI Sremska Mitrovica-Šabac
647.102: MANEVRA - [x Ea tov/praz 1552,1589] „izmenu Ea tov/praz. (ID 1552/1589) na 1. kolosek“
647.102: REZI Šabac-Šid
647.102: PREVOZ Šid-Beograd ranžirna A [28 Ua praz 1608]
647.102: PREVOZ Beograd ranžirna A-Pančevo glavna [28 Ua praz 1608] 185691/VUCNA prevozi se
647.104: PREVOZ -Rimski Šančevi [27 Ua praz 1601]
647.104: REZI Rimski Šančevi-Novi Sad ranžirna
647.104: RASPREMA - kraj 22.12. 06:00
647.104: REZI Novi Sad ranžirna-Erdut
647.104: PREVOZ Erdut-Novi Sad ranžirna [27 Ua praz 1588]
648.110: MANEVRA Surčin- [x Ua praz 1571,1591] „utovar x Ua praz. (ID 1571/1591) na IK „Bivši NIS““
648.110: MANEVRA - [x Ha tov ] „postavku x Ha tov. na IK „Milšped““
648.110: RASPREMA - kraj 22.12. 07:00
667.002: RASPREMA Subotica- kraj 21.12. 20:00
667.002: PREVOZ Subotica-Futog [32 Ua praz 1586] via Bogojevo
667.002: PREVOZ Futog-Novi Sad ranžirna [21 Ua praz 1586]
667.002: RASPREMA - kraj 22.12. 19:00 na poziv
667.002: MANEVRA - [x La tov 1617] „izvlačenje x La tov. (ID 1617) sa IK „Luka Novi Sad““";

        internal static readonly string[] Nazivi =
        {
            "Valjevo", "Niš ranžirna", "Mladenovac", "Crveni Krst", "Novi Sad ranžirna", "Pančevo glavna", "Ruma", "Subotica", "Beograd ranžirna A", "Beograd ranžirna B", "Šid", "Ralja", "Tabanovci", "Kragujevac", "Svrljig", "Prahovo",
            "Zaječar", "Sremska Mitrovica", "Šabac", "Rimski Šančevi", "Erdut", "Surčin", "Futog", "Bogojevo", "Šid gr.", "Subotica gr.", "Beograd Centar", "Novi Sad", "Pančevo", "Niš", "Bor", "Bor teretna", "Aleksandrovo predgrađe", "Pančevo Vojlovica", "Lazarevac", "Dragačevo"
        };

        // ID stanice je njen redni broj u spisku; „Beograd ranžirna A“ se u najavama koristi stalno, a B skoro nikad.
        internal static List<StanicaTeksta> Spisak() { return Nazivi.Select((n, i) => new StanicaTeksta { ID = i + 1, Naziv = n, UMrezi = true, Upotreba = n.EndsWith(" A") ? 900 : 3 }).ToList(); }
        internal static int St(string naziv) { return Array.IndexOf(Nazivi, naziv) + 1; }
        internal static TmpOperatikaStanice Stanice(params KeyValuePair<string, int>[] zapamceno) { return new TmpOperatikaStanice(Spisak(), zapamceno); }

        private static string Opis(MestoTeksta m) { return m == null ? "" : m.ID.HasValue ? Nazivi[m.ID.Value - 1] + (m.Nalaz.Sigurno ? "" : "?") : "<" + m.Tekst + ">"; }

        internal static string Opis(PasusTeksta p, StavkaTeksta x)
        {
            var b = new StringBuilder((p.Loks.Count == 0 ? "-" : p.Naslov) + ": ");
            if (x.Vrsta == null) return b.Append(x.Stanje + " " + x.Tekst).ToString();
            b.Append(x.Vrsta + " " + Opis(x.Iz) + "-" + Opis(x.Do));
            foreach (KolaTeksta k in x.Kola) b.Append(" [" + (k.Broj.HasValue ? k.Broj.ToString() : "x") + " " + k.Serija + " " + (k.TovPraz ? "tov/praz" : k.Tovareno == null ? "?" : k.Tovareno.Value ? "tov" : "praz") + " " + string.Join(",", k.Brojevi) + "]");
            foreach (LokTeksta l in x.Loks) b.Append(" " + l.Cifre + "/" + l.Uloga);
            if (x.PreveziSe) b.Append(" prevozi se");
            if (x.Via != null) b.Append(" via " + Opis(x.Via));
            if (x.Carina) b.Append(" carina");
            if (x.PoPotrebi) b.Append(" po potrebi");
            if (x.CarinaMesto != null) b.Append(" CA " + x.CarinaMesto);
            if (x.Provera != null) b.Append(" ?" + x.Provera.Substring(0, x.Provera.IndexOf(' ')));
            if (x.Manevra != null) b.Append(" „" + x.Manevra + "“");
            if (x.Polazak != null) b.Append(" polazak " + x.Polazak.Kada(Svet.Sada, new TmpParametri()).ToString("dd.MM. HH:mm"));
            if (x.Kraj != null) b.Append(" kraj " + x.Kraj.Kada(Svet.Sada, new TmpParametri()).ToString("dd.MM. HH:mm"));
            if (x.NaPoziv) b.Append(" na poziv");
            if (x.Stanje != StanjeStavke.Prepoznato) b.Append(" !" + x.Stanje + " " + x.Fali);
            return b.ToString();
        }

        internal static string Citaj(string tekst) { return string.Join("\n", new TmpOperatikaTekst(tekst, Stanice()).Procitaj().SelectMany(p => p.Stavke.Select(x => Opis(p, x)))); }

        private static void Isto(string ocekivano, string tekst)
        {
            string[] a = ocekivano.Replace("\r", "").Split('\n'), b = Citaj(tekst).Split('\n');
            var r = new StringBuilder();
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++) { string x = i < a.Length ? a[i] : "(nema)", y = i < b.Length ? b[i] : "(nema)"; if (x != y) r.Append("\ntreba: " + x + "\n  ima: " + y); }
            Assert.AreEqual("", r.ToString());
        }

        [TestMethod]
        public void Ceo_primer_iz_zahteva_je_procitan_recenicu_po_recenicu() { Isto(Ocekivano, Primer); }

        [TestMethod]
        public void Primer_bez_kvacica_sa_drugim_navodnicima_i_crticama_daje_iste_zadatke()
        {
            string bez = Primer.Replace("č", "c").Replace("ć", "c").Replace("š", "s").Replace("ž", "z").Replace("Š", "S").Replace("Ž", "Z").Replace("Č", "C").Replace("„", "\"").Replace("“", "\"").Replace(" – ", " - ");
            Func<string, string> samo = s => string.Join("\n", s.Replace("\r", "").Split('\n').Select(x => x.Contains("„") ? x.Substring(0, x.IndexOf('„')) : x));
            Assert.AreEqual(samo(Ocekivano), samo(Zameni(Citaj(bez))));
            Assert.AreEqual(samo(Ocekivano), samo(Citaj(Primer.Replace("–", "—").Replace("„", "«").Replace("“", "»").Replace(" ", "\u00A0"))));
            Assert.AreEqual(samo(Ocekivano), samo(Citaj(Primer.Replace(" – ", ": "))));
            // Kvačice kao posebni znakovi (tekst kopiran sa telefona ili Mac-a).
            Assert.AreEqual(samo(Ocekivano), samo(Zameni(Citaj(Primer.Normalize(NormalizationForm.FormD)))));
        }

        // Opis manevre je prepis teksta, pa se navodnici u njemu razlikuju.
        private static string Zameni(string s) { return System.Text.RegularExpressions.Regex.Replace(s, " „[^\\n]*“", m => " „"); }

        [TestMethod]
        public void Cirilica_velika_slova_i_prelomi_reda_ne_menjaju_procitano()
        {
            Isto("185.681: PREVOZ -Valjevo [18 Ea tov 1584]\n185.681: REZI Valjevo-Niš ranžirna", "185.681 – превлачи 18 Еа тов. (ИД 1584) до Ваљева. Из Ваљева иде режи до Ниш ранжирне.");
            Isto("185.681: PREVOZ -Valjevo [18 Ea tov 1584]\n185.681: REZI Valjevo-Niš ranžirna", "185.681 – PREVLAČI 18 EA TOV. (ID 1584) DO VALJEVA. IZ VALJEVA IDE REŽI DO NIŠ RANŽIRNE.");
            Isto("185.681: PREVOZ -Niš ranžirna [18 Ea tov 1584] 441513/DRUGA\n185.681: REZI Niš ranžirna-Valjevo", "  • 185-681 -\n  zajedno sa lok.\n  441-513 prevlači 18 Ea\n  tov. (ID 1584) do Niš\n  ranžirne\n  Iz Niš ranžirne ide reži\n  do Valjeva");
            Isto("185.681: REZI -Valjevo\n185.691: REZI -Ruma", "1. 185.681: ide reži do Valjeva\n2. lok. 185-691: ide reži do Rume");
        }

        [TestMethod]
        public void Vremena_iz_teksta()
        {
            DateTime sada = Svet.Sada;
            var p = new TmpParametri();
            Func<string, string> kraj = v => new TmpOperatikaTekst("185.681 – raspremljena u st. Ruma " + v + ".", Stanice()).Procitaj()[0].Stavke.Select(x => x.Kraj == null ? "-" : x.Kraj.Kada(sada, p).ToString("dd.MM. HH:mm") + (x.NaPoziv ? " P" : "")).First();
            Assert.AreEqual("21.12. 20:00", kraj("do 20h"));
            Assert.AreEqual("21.12. 20:30", kraj("do 20:30"));
            Assert.AreEqual("22.12. 06:00", kraj("do 06h"), "sat koji je već prošao je sutra");
            Assert.AreEqual("21.12. 19:00", kraj("do večeras"));
            Assert.AreEqual("22.12. 07:00", kraj("do sutra"));
            Assert.AreEqual("22.12. 06:00", kraj("do sutra u 06h"));
            Assert.AreEqual("22.12. 19:18", kraj("do sutra u 19:18"));
            Assert.AreEqual("22.12. 19:00", kraj("do sutra veče"));
            Assert.AreEqual("22.12. 19:00 P", kraj("do sutra veče na poziv"));
            Assert.AreEqual("23.12. 07:00", kraj("do 23.12. u 07h"));
            Assert.AreEqual("-", kraj("na poziv"));
        }

        [TestMethod]
        public void Nepoznata_stanica_i_nepoznat_tekst_ostaju_vidljivi()
        {
            Isto("185.681: REZI -<Nigdine> !Neprepoznato Stanica „Nigdine“ nije prepoznata.", "185.681 – ide reži do Nigdine.");
            Isto("185.681: REZI -Valjevo?", "185.681 – ide reži do Valjva.");
            Isto("-: Neprepoznato Dobro jutro, šaljem plan.\n185.681: REZI -Valjevo\n185.681: Neprepoznato Zovi Miku kad stigneš.", "Dobro jutro, šaljem plan.\n\n185.681 – ide reži do Valjeva. Zovi Miku kad stigneš.");
            Isto("185.681: PREVOZ -Valjevo [18 Ea tov 1584]\n185.681: Neprepoznato brzinom od najviše", "185.681 – prevlači 18 Ea tov. (ID 1584) brzinom od najviše do Valjeva.");
            Isto("185.681: REZI -Valjevo\n185.681: Neprepoznato Mašinovođa Petar Petrović.", "185.681 – ide reži do Valjeva. Mašinovođa Petar Petrović.");
        }

        [TestMethod]
        public void Nijedan_deo_teksta_ne_nestaje()
        {
            foreach (string tekst in new[] { Primer, "Poz.\n185.681 – ide reži do Nigdine, pa šta bude! (hitno) Iz Rume 5 min pauze.\nHvala, M." })
            {
                var pokriveno = new bool[tekst.Length];
                foreach (PasusTeksta p in new TmpOperatikaTekst(tekst, Stanice()).Procitaj())
                {
                    int prvi = p.Stavke.Count == 0 ? p.Od + p.Duzina : p.Stavke.Min(x => x.Od);
                    if (p.Loks.Count > 0) for (int i = p.Od; i < prvi; i++) pokriveno[i] = true;
                    foreach (StavkaTeksta x in p.Stavke) { Assert.AreEqual(x.Tekst, tekst.Substring(x.Od, x.Duzina)); for (int i = x.Od; i < x.Od + x.Duzina; i++) pokriveno[i] = true; }
                }
                Assert.AreEqual("", new string(tekst.Where((c, i) => !pokriveno[i] && char.IsLetterOrDigit(c)).ToArray()));
            }
        }

        [TestMethod]
        public void Recenice_o_osoblju_koje_pise_program_se_preskacu()
        {
            Isto("185.691: Program Na lok. dolazi MATIĆ SLAVIŠA (OJ Beograd Centar, na poziv) u st. Ruma svojim autom (predlog) sutra u 01:29.\n185.691: PREVOZ Ruma-Šid gr. [31 Ta tov 1855]\n185.691: PREVOZ Šid gr.-Beograd ranžirna A [6 Ri tov 1827]\n185.691: RASPREMA - kraj 22.12. 19:18\n185.691: Program U st. Beograd ranžirna A sutra u 10:53 silazi MATIĆ SLAVIŠA, vraća se autom BG-1927-TC do Rume.\n185.691: Program U st. Beograd ranžirna A sutra u 19:18 preuzima mašinovođa MILIVOJEVIĆ ĐORĐE (OJ Beograd Centar, 19–07h), dolazi autom BG-1927-TC.\n185.691: REZI Beograd ranžirna A-Šid gr.\n185.691: Program Ostalo osoblje: st. Šid gr. – vozovođa ŠKRBIĆ LAZO od sutra 02:05, NEDOSTAJE manevrista; st. Ruma – NEDOSTAJE pregledač kola (predaja).\n-: Program Prevoz osoblja, BG-1927-TC – 10:00 Ruma – 11:00 Šid: vozi PERA P. Ostaje u st. Šid.",
                "185.691 – Na lok. dolazi MATIĆ SLAVIŠA (OJ Beograd Centar, na poziv) u st. Ruma svojim autom (predlog) sutra u 01:29. Iz Rume prevlači 31 Ta tov. (ID 1855) do Šida gr. (1 h 46 min, sutra 02:05–03:51). Iz Šida gr. prevlači 6 Ri tov. (ID 1827) do Beograd ranžirne A (4 h 02 min, sutra 06:51–10:53), obilazak zbog zatvora Ruma – Šid (telegram 267, do 14:00) gde se rasprema do sutra u 19:18. U st. Beograd ranžirna A sutra u 10:53 silazi MATIĆ SLAVIŠA, vraća se autom BG-1927-TC do Rume. U st. Beograd ranžirna A sutra u 19:18 preuzima mašinovođa MILIVOJEVIĆ ĐORĐE (OJ Beograd Centar, 19–07h), dolazi autom BG-1927-TC. Iz Beograd ranžirne A ide reži do Šida gr. (4 h 11 min), bez položenog: Ruma – Šid, 6 km.\nOstalo osoblje: st. Šid gr. – vozovođa ŠKRBIĆ LAZO od sutra 02:05, NEDOSTAJE manevrista; st. Ruma – NEDOSTAJE pregledač kola (predaja).\n\nPrevoz osoblja, BG-1927-TC – 10:00 Ruma – 11:00 Šid: vozi PERA P. Ostaje u st. Šid.");
        }

        // Dorada v7: put sa presedanjem je i dalje rečenica programa, pa se nalepljen plan čita isto.
        [TestMethod]
        public void Recenica_sa_presedanjem_se_preskace()
        {
            string a = "Na lok. dolazi MATIĆ SLAVIŠA (OJ Beograd Centar, na poziv) u st. Ruma autom BG-1927-TC do Novog Sada, dalje autom BG-1744-AB sutra u 01:29.", b = "U st. Šid gr. sutra u 03:51 silazi MATIĆ SLAVIŠA, vraća se autom BG-1927-TC do Rume, dalje našim vozom (lok. 647-102) do Beograd Centra.";
            Isto("185.691: Program " + a + "\n185.691: PREVOZ Ruma-Šid gr. [31 Ta tov 1855]\n185.691: Program " + b, "185.691 – " + a + " Iz Rume prevlači 31 Ta tov. (ID 1855) do Šida gr. " + b);
        }

        [TestMethod]
        public void Stanice_u_oba_padeza_sa_skracenicama_i_zapamcenim_pojmom()
        {
            TmpOperatikaStanice s = Stanice(new KeyValuePair<string, int>("Makiš", St("Beograd ranžirna A")));
            Func<string, string> n = x => { NalazStanice q = s.Nadji(x); return q.ID.HasValue ? Nazivi[q.ID.Value - 1] + (q.Sigurno ? "" : "?") : "-"; };
            Assert.AreEqual("Sremska Mitrovica", n("Sr. Mitrovice"));
            Assert.AreEqual("Crveni Krst", n("CRVENOG KRSTA"));
            Assert.AreEqual("Beograd ranžirna A", n("makiš"));
            Assert.AreEqual("Beograd ranžirna A", n("Beograd ranž."));
            Assert.AreEqual("Beograd ranžirna B", n("Beograd ranžirna B"));
            Assert.AreEqual("Bor", n("Bora"));
            Assert.AreEqual("Ralja?", n("Ralje/Mladenovca"));
            Assert.AreEqual("Šid gr.", n("Šida gr."));
            Assert.AreEqual("-", n("Budimpešte"));
        }

        [TestMethod]
        public void Kljuc_stavke_ostaje_isti_kad_se_tekst_dopuni()
        {
            Func<string, List<string>> k = x => new TmpOperatikaTekst(x, Stanice()).Procitaj().SelectMany(p => p.Stavke).Select(q => q.Kljuc).ToList();
            List<string> pre = k(Primer), posle = k("185.673 – ide reži do Rume.\n\n" + Primer.Replace("do Šida.\r\n", "do Šida.\n"));
            Assert.AreEqual(pre.Count, pre.Distinct().Count());
            Assert.AreEqual("", string.Join("\n", pre.Except(posle)));
        }

        // ---------- pravi planovi iz Planera (dorada v7, odeljak 2) ----------

        [TestMethod]
        public void Naslov_plana_nije_zadatak_a_ostali_uvod_se_i_dalje_pita()
        {
            Isto("-: Napomena PLAN AKTIVNOSTI LOKOMOTIVA:\n185.681: REZI -Valjevo", "PLAN AKTIVNOSTI LOKOMOTIVA: \n\n\n185.681 – ide reži do Valjeva.");
            Isto("-: Napomena Plan aktivnosti lokomotiva za 29.12.2026.\n185.681: REZI -Valjevo", "Plan aktivnosti lokomotiva za 29.12.2026.\n\n185.681 – ide reži do Valjeva.");
            Isto("-: Neprepoznato PLAN AKTIVNOSTI LOKOMOTIVA: 185-681 ide kasnije\n185.691: REZI -Valjevo", "PLAN AKTIVNOSTI LOKOMOTIVA: 185-681 ide kasnije\n\n185.691 – ide reži do Valjeva.");
        }

        [TestMethod]
        public void Raspustanje_u_zagradi_je_manevra_u_krajnjoj_stanici_koju_treba_proveriti()
        {
            Isto("185.691: PREVOZ -Beograd ranžirna A [20 Ea tov 1806] [4 Za tov 1772]\n185.691: MANEVRA - [20 Ea tov 1806] ?Raspuštanje „raspuštanje 20 Ea tov. (ID 1806) na 3. kolosek, park A“\n185.691: PREVOZ Beograd ranžirna A-Lazarevac [4 Za tov 1772]",
                "185.691 – prevlači 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) do Beograd ranžirne (20 Ea tov. ID 1806, raspustiti na 3. kolosek, park A). Iz Beograd ranžirne prevlači 4 Za tov. (ID 1772) do Lazarevca.");
        }

        [TestMethod]
        public void Raspustanje_iz_teksta_programa_se_cita_nazad()
        {
            Isto("185.691: MANEVRA Beograd ranžirna A- [20 Ea tov 1806] „raspuštanje 20 Ea tov. (ID 1806) na 3. kolosek, park A“\n185.691: RASPREMA -", "185.691 – U st. Beograd ranžirna A radi raspuštanje 20 Ea tov. (ID 1806) na 3. kolosek, park A (2 h, sutra 00:21–02:21) i nakon toga se rasprema.");
        }

        [TestMethod]
        public void Carinarnica_u_zagradi_ostaje_uz_voz()
        {
            Isto("185.691: PREVOZ Lazarevac-Dragačevo [4 Za tov 1772] CA Požega\n185.691: REZI Dragačevo-Valjevo", "185.691 – Iz Lazarevca prevlači 4 Za tov. (ID 1772) do Dragačeva (CA Požega). Iz Dragačeva ide reži do Valjeva.");
        }

        [TestMethod]
        public void Elektrificirani_i_neelektrificirani_kolosek_su_deo_manevre()
        {
            Isto("646.001: MANEVRA Subotica- [32 Ea tov 1869] „postavku 32 Ea tov. (ID 1869) na neelektrificirani kolosek“", "646.001 – u st. Subotica radi postavku 32 Ea tov. (ID 1869) na neelektrificirani kolosek.");
            Isto("648.110: MANEVRA Novi Sad ranžirna- [20 Ea tov 1806] [4 Za tov 1772] „postavku 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) na elektrificirani kolosek“\n648.110: MANEVRA - [x Ha tov/praz 1856,1884] „izmenu Ha tov/praz. (ID 1856/1884) na IK”Lokostanica”“\n648.110: RASPREMA -",
                "648.110 – u st. Novi Sad ranžirna radi postavku 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) na elektrificirani kolosek, izmenu Ha tov/praz. (ID 1856/1884) na IK”Lokostanica” i nakon toga se rasprema.");
        }

        [TestMethod]
        public void Voz_uz_drugu_lokomotivu_bez_reci_prevlaci_je_prevoz_za_proveru()
        {
            Isto("648.200: PREVOZ Prahovo-Zaječar [23 Za praz 1600] 647103/VUCNA prevozi se ?U", "648.200 – Iz Prahova je lok. 647-103 zajedno sa 23 Za praz. (ID 1600) do Zaječara.");
        }

        [TestMethod]
        public void Isti_ID_ponovljen_iza_industrijskog_koloseka_nisu_nova_kola()
        {
            Isto("648.110: MANEVRA Surčin- [x Ua praz 1571,1591] „utovar x Ua praz. (ID 1571/1591) na IK”Bivši NIS” (ID 1571/1591)“", "648.110 – u st. Surčin radi utovar x Ua praz. (ID 1571/1591) na IK”Bivši NIS” (ID 1571/1591).");
        }

        [TestMethod]
        public void Naziv_u_kome_je_samo_jedna_rec_u_genitivu()
        {
            Isto("646.001: REZI -Aleksandrovo predgrađe\n646.001: REZI Aleksandrovo predgrađe-Subotica", "646.001 – ide reži do Aleksandrovo Predgrađa. Iz Aleksandrovog predgrađa ide reži do Subotice.");
            Isto("646.001: REZI -Crveni Krst\n646.001: REZI Niš ranžirna-Valjevo?", "646.001 – ide reži do Crveni Krsta. Iz Niša ranžirne ide reži do Valjva.");
        }
    }
}
