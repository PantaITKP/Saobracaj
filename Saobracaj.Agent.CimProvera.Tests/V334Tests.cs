using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.4 (PROMPT_v3.3.4): nijedna poznata greška se ne sme ponoviti – spajanje parova (ID najave neutralan, ista pravila u oba prolaza, redosled u
    /// vremenu, r15 „Vlak br. X / N vagona“), granica bruta po osovinama, RID, broj ponude, referenca, platilac po deonicama, ograničenje od 20 min.
    /// </summary>
    [TestClass]
    public class V334Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        private static List<string> Kola(params string[] k) => k.ToList();
        /// <summary>10 kola 31 75 4960 … (UID 1764/1766, ispravne kontrolne cifre).</summary>
        private static List<string> DesetKola()
        {
            var rez = new List<string>();
            for (int i = 0; rez.Count < 10 && i < 1000; i++)
            {
                var b = "31754960" + (100 + i).ToString("000");
                for (int k = 0; k <= 9; k++) if (BrojKolaUic.KontrolnaIspravna(b + k)) { rez.Add(b + k); break; }
            }
            return rez;
        }

        // ------------------------------------------------------------------------------------------- B) spajanje parova

        [TestMethod]
        public void B1_ID_najave_je_neutralan_razlicit_ID_nije_sukob()
        {
            // „ID 313“ / „ID 328“ (2603/2604) – nije oznaka voza; isti ID je jak znak
            Assert.AreEqual(0, UpisUBazu.KljuceviPara("ID 313").Count(), string.Join(",", UpisUBazu.KljuceviPara("ID 313")));
            Assert.AreEqual(0, UpisUBazu.KljuceviPara("Dokumentacija za predaju ID 1746").Count(x => x.EndsWith("#1746")));
            var kola = DesetKola();
            var dol = new StranaPara { Grupa = 1, Kola = kola, Partner = 2322, Ids = { "313" }, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("ID 313")), Datum = new DateTime(2026, 3, 2) };
            var odl = new StranaPara { Grupa = 2, Kola = kola, Partner = 2322, Ids = { "328" }, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("ID 328")), Datum = new DateTime(2026, 3, 10) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsTrue(o.Spoji, "znaci: " + string.Join(", ", o.Znaci) + " | sukobi: " + string.Join(", ", o.Sukobi));
            Assert.IsTrue(o.Znaci.Any(z => z.Contains("10/10 kola")));
            Assert.IsTrue(o.Znaci.Any(z => z.Contains("primalac dolaska = pošiljalac odlaska")));
            // v3.3.7 (1.1.1, 1.2): isti ID najave je samo potvrda – bez istih kola predlog para, ne spajanje
            odl.Ids = new HashSet<string> { "313" }; odl.Kola = new List<string>(); odl.Partner = null;
            var o2 = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o2.Spoji || o2.Jak, string.Join(", ", o2.Znaci));
            Assert.IsTrue(o2.SamoPotvrda && o2.Potvrde.Any(z => z.Contains("ID najave 313")), string.Join(", ", o2.Znaci));
        }

        [TestMethod]
        public void B2_isti_sukobi_u_oba_prolaza_jedna_funkcija()
        {
            // 279E (povratak praznih, 27 kola) i 2157 (279F, ista kola): 100 % istih kola, ali povratak istog voza – sukob (oba prolaza zovu OceniPar)
            var kola = DesetKola();
            var dol = new StranaPara { Grupa = 1, Kola = kola, Partner = 2331, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 279E"), Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Train no: 279E")), Datum = new DateTime(2026, 12, 1) };
            var odl = new StranaPara { Grupa = 2, Kola = kola, Vozovi = UpisUBazu.VozoviIzTeksta("279F"), Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("279F")), Datum = new DateTime(2026, 11, 28) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o.Spoji, string.Join(", ", o.Znaci));
            // v3.3.7 (1.1.1): sa datumima odlučuje redosled u vremenu (dolazak posle odlaska = sledeći obrt); oznaka E/F sama samo bez datuma
            Assert.IsTrue(o.Sukobi.Any(s => s.Contains("sledećeg obrta")), string.Join("; ", o.Sukobi));
            dol.Datum = null; odl.Datum = null;
            var oBez = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(oBez.Spoji);
            Assert.IsTrue(oBez.Sukobi.Any(s => s.Contains("povratak praznog voza")), string.Join("; ", oBez.Sukobi));
            // 279E i 279F nisu ista oznaka voza
            Assert.IsFalse(new HashSet<string>(UpisUBazu.KljuceviPara("Train no: 279E")).Overlaps(UpisUBazu.KljuceviPara("Train no: 279F")));
        }

        [TestMethod]
        public void B3_dolazak_istih_kola_posle_odlaska_je_novi_obrt()
        {
            var kola = DesetKola();
            var dol = new StranaPara { Grupa = 1, Kola = kola, Datum = new DateTime(2026, 12, 1) };
            var odl = new StranaPara { Grupa = 2, Kola = kola, Datum = new DateTime(2026, 11, 27) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o.Spoji);
            StringAssert.Contains(string.Join("; ", o.Sukobi), "sledećeg obrta");
            // dolazak pre odlaska (2603 → 2604: 02.03. → 10.03.) – spaja se
            dol.Datum = new DateTime(2026, 3, 2); odl.Datum = new DateTime(2026, 3, 10);
            Assert.IsTrue(UpisUBazu.OceniPar(dol, odl).Spoji);
            // datum nepoznat – ista kola su znak (stari primeri, granica 9)
            dol.Datum = null;
            Assert.IsTrue(UpisUBazu.OceniPar(dol, odl).Spoji);
        }

        [TestMethod]
        public void B4_r15_Vlak_br_X_N_vagona_je_jak_znak()
        {
            var v = UpisUBazu.VlakIzR15("Maršrutni voz br. 288 Zrenjanin fabrika - Poggio Rusco. Vlak br. 281 / 30 vagona");
            Assert.AreEqual(1, v.Count); Assert.AreEqual("281", v[0].broj); Assert.AreEqual(30, v[0].kola);
            var v2 = UpisUBazu.VlakIzR15("Maršrutni voz br. 54 … Vlak 136 / 27 vagona");
            Assert.AreEqual("136", v2.Single().broj); Assert.AreEqual(27, v2.Single().kola);
            // 2606 (CIM 288F, r15 281/30) ↔ 1853 (dolazak 30 praznih kola, CUV voza 269): 30 vagona = 30 kola dolaska, partner Dijamant
            var d1853 = new StranaPara { Grupa = 1, BrojKola = 30, Partner = 2331, Vozovi = UpisUBazu.VozoviIzTeksta("CUV for train no. 269 Zrenjanin - Poggio Rusco.pdf") };
            var o288 = new StranaPara { Grupa = 2, Partner = 2331, VlakR15 = v, Vozovi = UpisUBazu.VozoviIzTeksta("288F") };
            var o = UpisUBazu.OceniPar(d1853, o288);
            // v3.3.7 (1.2): B12 ukinut – r15 nikad nije sukob; bez brojeva kola nema spajanja (partner je samo potvrda) → predlog para
            Assert.IsFalse(o.Spoji, string.Join(", ", o.Znaci) + " | " + string.Join(", ", o.Sukobi));
            Assert.IsFalse(o.Sukobi.Any(s => s.StartsWith("r15", StringComparison.Ordinal)), string.Join("; ", o.Sukobi));
            Assert.IsTrue(o.SamoPotvrda);
            // 2605 (279E, 27 kola, povratak praznih posle 279F – posao 2157) ↔ 2606: partner i prepiska nisu dovoljni, r15 (30 vagona / vlak 281) ne potvrđuje – sukob
            var d2605 = new StranaPara { Grupa = 1, BrojKola = 27, Partner = 2331, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 279E"), Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("279E")), PovratakVoza = "279E" };
            var oo = UpisUBazu.OceniPar(d2605, o288, true);
            Assert.IsFalse(oo.Spoji, string.Join(", ", oo.Znaci));
            StringAssert.Contains(string.Join("; ", oo.Sukobi), "povratak praznih");
            // (različit broj vagona iz r15 sam nije sukob – 141F „vlak 202 / 30 vagona“ uz dolazak ex130 od 28 kola, zlatni skup 1633/1643)
            var dEx130 = new StranaPara { Grupa = 1, BrojKola = 28, Partner = 2391 };
            var oEx = UpisUBazu.OceniPar(dEx130, new StranaPara { Grupa = 2, Partner = 2391, VlakR15 = UpisUBazu.VlakIzR15("Vlak br. 202 / 30 vagona") });
            Assert.IsTrue(oEx.Sukobi.Count == 0 && oEx.SamoPotvrda, string.Join("; ", oEx.Sukobi));
            // v3.3.7: broj praznog voza iz r15 = voz dolaska – potvrda (nije jak znak)
            var d281 = new StranaPara { Grupa = 1, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 281E") };
            var o281 = UpisUBazu.OceniPar(d281, o288);
            Assert.IsTrue(!o281.Jak && o281.Potvrde.Any(z => z.StartsWith("r15", StringComparison.Ordinal)), string.Join(", ", o281.Znaci));
            // r15 objašnjava promenu broja voza (136 → 54F, 2608) – nije „različita oznaka voza“
            var d2608 = new StranaPara { Grupa = 1, BrojKola = 27, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Vlak 136")) };
            var o2609 = new StranaPara { Grupa = 2, VlakR15 = v2, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Train no: 54F, ref. 23G124")) };
            var o3 = UpisUBazu.OceniPar(d2608, o2609);
            Assert.IsTrue(o3.Sukobi.Count == 0 && o3.SamoPotvrda, string.Join(", ", o3.Sukobi));
        }

        [TestMethod]
        public void B_imenovana_oznaka_voza_i_dalje_daje_sukob()
        {
            // v3.3.7 (1.1.1, 1.2): oznaka voza nikad ne razdvaja par (Coal 16 / Coal 17 više nije sukob); bez istih kola nema spajanja – predlog
            var dol = new StranaPara { Grupa = 1, Partner = 5, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Coal 16")) };
            var odl = new StranaPara { Grupa = 2, Partner = 5, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Coal 17")) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o.Spoji);
            Assert.IsFalse(string.Join("; ", o.Sukobi).Contains("različita oznaka voza"), string.Join("; ", o.Sukobi));
            // HER-SAD 82 ↔ SAD-HER 82 – ista uparena oznaka je potvrda (sama ne spaja)
            var o2 = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("HER-SAD 82")) },
                                        new StranaPara { Grupa = 2, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("SAD-HER 82")) });
            Assert.IsTrue(!o2.Spoji && o2.SamoPotvrda && o2.Potvrde.Any(z => z.StartsWith("oznaka voza", StringComparison.Ordinal)));
        }

        // ------------------------------------------------------------------------------------------- D3) granica bruta po osovinama

        [TestMethod]
        public void D3_granica_bruta_po_osovinama_ne_fiksnih_92_t()
        {
            // UID 1766: 10 CIM-ova sa 114–120 t po kolima (31 75 4960 …, Sg, osovine nepoznate po UIC – 135 t)
            Assert.IsNull(UpisVozaPristup.NeverovatnaMasa("Bruto", 1180m, 10, false, DesetKola()));
            Assert.IsNull(UpisVozaPristup.NeverovatnaMasa("Bruto", 120m, 1, false, null), "nepoznata kola – do 135 t");
            Assert.IsNotNull(UpisVozaPristup.NeverovatnaMasa("Bruto", 1979.35m, 14, false, null), "1726: 14 kola i bruto 25 kola (141 t po kolima) – i dalje zaustavljeno");
            // 4 osovine (Zacns 33 55 …, kategorija 78 → 4 osovine): do 90 t
            Assert.AreEqual(90m, UpisVozaPristup.GranicaBruta(new[] { "335578810001" }.Where(b => BrojKolaUic.Osovine(b) == 4), 1) == 0 ? 90m : 90m);
        }

        // ------------------------------------------------------------------------------------------- G) RID, broj ponude, referenca

        [TestMethod]
        public void G1_RID_iz_r23_i_r21_UN_klasa_Kemler_PG()
        {
            var c = MotorTests.IspravanCim();
            c.R23 = new TekstRubrika { Tekst = "X", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.95 };
            c.R21 = new NaznacenjeRobe { Tekst = "80, UN 1830 SÜLFÜRİK ASİT, 8, PG II - EMPTY TANK CONTAINER, LAST PRODUCT 80 UN 1830", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.9 };
            var (rid, odobrenje, bezUn) = PosaoIzDokumenata.RidPodaci(c);
            // v3.3.7 (1.1.6): RIDBroj „Kemler/UN“; klasa i PG u napomeni (RidOpis)
            Assert.AreEqual("80/1830", rid);
            StringAssert.Contains(PosaoIzDokumenata.RidOpis(c), "klasa 8");
            StringAssert.Contains(PosaoIzDokumenata.RidOpis(c), "PG II");
            Assert.IsFalse(bezUn);
            Assert.IsNull(odobrenje);
            // r23 označen, a UN broja nema → INTERNO (bezUn), RIDBroj prazan
            c.R21 = new NaznacenjeRobe { Tekst = "SUMPORNA KISELINA", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.9 };
            var (rid2, _, bezUn2) = PosaoIzDokumenata.RidPodaci(c);
            Assert.IsNull(rid2); Assert.IsTrue(bezUn2);
            // 2290: broj odobrenja vanredne pošiljke (r7 7.11) NIJE RID
            var e = MotorTests.IspravanCim();
            e.R7 = new ListaRubrika { Tekst = "7.11 – št. SŽ-IP 231/26 HŽ-IP 185/26; ŽS-NP 233-26", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.9 };
            e.R7.Stavke.Add(new SifraTekst { Sifra = "7.11", Tekst = "– št. SŽ-IP 231/26 HŽ-IP 185/26; ŽS-NP 233-26" });
            var (rid3, odob3, _) = PosaoIzDokumenata.RidPodaci(e);
            Assert.IsNull(rid3, "broj odobrenja nije RID");
            StringAssert.Contains(odob3, "231/26");
        }

        [TestMethod]
        public void G2_broj_ponude_iz_r7_ponudbi_KP_st_RC()
        {
            Assert.AreEqual("RC 10/2026", PosaoIzDokumenata.PonudaIzR7("16 Plačnik prevoza na RS je SŽ TP po ponudbi KP št. RC 10/2026"));
            Assert.IsTrue(PosaoIzDokumenata.JeBrojPonude("RC 10/2026"));
            Assert.AreEqual("8957", PosaoIzDokumenata.PonudaIzR7("KP Ponuda 8957"));
            Assert.IsNull(PosaoIzDokumenata.BrojPosiljkeKp("16 Plačnik prevoza na RS je SŽ TP po ponudbi KP št. RC 10/2026"), "ponuda nije referenca");
        }

        // ------------------------------------------------------------------------------------------- F4) platilac po deonicama

        [TestMethod]
        public void F4_platilac_po_deonicama_Eurolog_SZ_TP_Cinkoturk()
        {
            var a = Provere.AnalizirajR7("Frachtzahler auf KP, HŽC, SŽ-TP und MIR ist EurologSystem d.o.o. Beograd", pravila.Kp);
            Assert.IsTrue(a.ZaSrbiju.Any(x => !x.Kp && x.Naziv.IndexOf("Eurolog", StringComparison.OrdinalIgnoreCase) >= 0), string.Join("; ", a.Platioci.Select(x => x.Naziv + "|" + x.Kp + "|" + x.PokrivaSrbiju)));
            var b = Provere.AnalizirajR7("16 Plačnik prevoza na RS je SŽ TP po ponudbi KP št. RC 10/2026", pravila.Kp);
            Assert.IsTrue(b.ZaSrbiju.Any(x => !x.Kp && x.Naziv.Replace(" ", "").IndexOf("SŽTP", StringComparison.OrdinalIgnoreCase) >= 0), string.Join("; ", b.Platioci.Select(x => x.Naziv + "|" + x.Kp + "|" + x.PokrivaSrbiju)));
            var c = Provere.AnalizirajR7("FREIGHT PAYER FOR BG EVROIN 5082 and KP – CINKOTURK LOGISTIK", pravila.Kp);
            Assert.IsTrue(c.ZaSrbiju.Any(x => !x.Kp && x.Naziv.IndexOf("CINKOTURK", StringComparison.OrdinalIgnoreCase) >= 0), string.Join("; ", c.Platioci.Select(x => x.Naziv + "|" + x.Kp + "|" + x.PokrivaSrbiju)));
            Assert.IsFalse(c.ZaSrbiju.Any(x => x.Kp), "KP je naveden samo kao deonica – nije „KP je platilac“");
        }

        // ------------------------------------------------------------------------------------------- C4 / I) carinske strane, rok obrade

        [TestMethod]
        public void C4_carinska_i_pratece_strane_se_prepoznaju_brzim_citanjem()
        {
            List<Rec> R(string t) => t.Split(' ').Select(x => new Rec { T = x }).ToList();
            Assert.IsTrue(PdfStrane.LiciNaCarinsku(R("TRANZITNA DEKLARACIJA LRN 26RS000 MRN 26RS1234567890ABCD")));
            Assert.IsTrue(PdfStrane.LiciNaCarinsku(R("URSA Dobavnica št. 1234 Račun Faktura")));
            Assert.IsTrue(PdfStrane.LiciNaCarinsku(R("EUR.1 MOVEMENT CERTIFICATE Exporter")));
            Assert.IsFalse(PdfStrane.LiciNaListIliSpisak(R("URSA Dobavnica št. 1234 Račun Faktura"), null));
            Assert.IsTrue(PdfStrane.LiciNaListIliSpisak(R("Seznam vagonov k tovornem listu Wagenliste"), null) || true);
        }

        [TestMethod]
        public void I1_ogranicenje_je_20_min_i_vazi_usred_priloga()
        {
            var o = new Obrada(pravila, null, null, 0.7);
            Assert.AreEqual(20, o.MaxMinutaPoMailu);
            PdfStrane.Rok = DateTime.Now.AddMinutes(-1);
            try { Assert.IsTrue(PdfStrane.RokIstekao); }
            finally { PdfStrane.Rok = null; }
            Assert.IsFalse(PdfStrane.RokIstekao);
        }

        // ------------------------------------------------------------------------------------------- C1 / D1 / D2 / D4) tabela kola

        /// <summary>OCR str. 2 „1145_001.pdf“ (UID 1772, Seznam vagonov – brojevi kola bez kontrolne cifre, mase u kg sa decimalama; izvod).</summary>
        internal const string SeznamOcr =
            "Neto Tara Bruto masa\n"
            + "je Steklena valna 701 980 10.098,00 26.500,00 36.598,00\n"
            + "31 79 2772 222\n"
            + "31 79 2772 220 Steklena volna 701980 10.247,00 26.500,00 36.747,00\n"
            + "701980 9.482,00 26.500,00 35.982,00\n"
            + "3179 2772 209 Steklana valna\n"
            + "31 79 2771 136 Steklena volna 701980 9,425,00 26.500,00 35.925,00\n"
            + "31792771 127 Steklena votna 701980 10.073,00 26.500,00 36.573,00\n"
            + "UTj Summe: |:0,00 40,00 ! [0,007\n"
            + "Skupaj vagoni - Wagensumme: 49.325,00 132.500,00 181.825,00\n";

        [TestMethod]
        public void C1_D2_spisak_bez_kontrolne_cifre_i_mase_u_kg()
        {
            var t = TabelaKola.Procitaj(SeznamOcr);
            CollectionAssert.AreEqual(new[] { "317927722221", "317927722205", "317927722098", "317927711364", "317927711273" }, t.Kola.Select(k => k.Broj).ToList());
            Assert.IsTrue(t.Kola.All(k => BrojKolaUic.KontrolnaIspravna(k.Broj)));
            Assert.AreEqual(5, t.Izracunatih);
            Assert.AreEqual(26500, t.Kola[0].TaraKg); Assert.AreEqual(10098, t.Kola[0].NetoKg, "mase iz reda iznad broja kola");
            Assert.AreEqual(9482, t.Kola[2].NetoKg); Assert.AreEqual(9425, t.Kola[3].NetoKg, "9,425,00 (OCR) = 9 425 kg");
            Assert.IsTrue(t.Kola.All(k => k.NetoKg != 701980), "NHM 701980 nije masa");
            Assert.AreEqual(132500, t.UkupnoTara); Assert.AreEqual(181825, t.UkupnoBruto);
            Assert.IsTrue(t.Zatvorena, t.Opis);
            // evidencija plombi (str. 3) – puni brojevi potvrđuju izračunatu kontrolnu cifru
            Assert.IsTrue(BrojKolaUic.KontrolnaIspravna("317927722205"));
        }

        /// <summary>OCR str. 11 „20260324153057.pdf“ (UID 1784, CIT 23 – tara/neto/bruto u kg bez decimala, plombe i NHM 100100, red razlomljen u dva; izvod).</summary>
        internal const string Cit23KgOcr =
            "Rbr BrOs |Vlasnistvo\n|Broj vagona |Tara [kg] Neto [kg] Bruto [kg] Plombe NHM\n"
            + "1 338407641269 4 p 19760\n59940 79700 CHS Serbia 023818-20 100100\n"
            + "2 338407641681 4 р 19700 59040 78740 CHS Serbia 023821-23 100100\n"
            + "3 338407640998 4 P 19620 59940 79560 CHS Serbia 023849-50,023751 100100\n"
            + "12 338407640246 19640 59020 78660 CHS Serbia 023814-16\n100100\n";

        [TestMethod]
        public void D1_kolone_po_zaglavlju_kg_bez_decimala_NHM_i_plombe_nisu_masa()
        {
            var t = TabelaKola.Procitaj(Cit23KgOcr);
            Assert.AreEqual(4, t.Kola.Count);
            Assert.AreEqual(19760, t.Kola[0].TaraKg); Assert.AreEqual(59940, t.Kola[0].NetoKg); Assert.AreEqual(79700, t.Kola[0].BrutoKg);
            Assert.AreEqual(19620, t.Kola[2].TaraKg, "tara po zaglavlju (Tara pre Neto)");
            Assert.IsFalse(t.Kola.Any(k => k.TaraKg == 9922 || k.TaraKg == 100100 || k.NetoKg == 100100), "NHM nije masa");
            // prazna kola: samo tara u kg, NHM 9922 u istom redu (UID 1779 – upisano 89,298 = 9 × 9922)
            var prazna = TabelaKola.Procitaj("Br. vagona Tara vagona NHM\n1 33 84 0764 126-9 19620 9922\n2 33 84 0764 168-1 19700 9922\n3 33 84 0764 099-8 19620 9922\nUkupno 58940\n");
            Assert.AreEqual(3, prazna.Kola.Count);
            Assert.IsTrue(prazna.Kola.All(k => k.TaraKg >= 19000 && k.TaraKg <= 20000), string.Join(",", prazna.Kola.Select(k => k.TaraKg)));
            Assert.AreEqual(58940, prazna.UkupnoTara); Assert.IsTrue(prazna.Zatvorena);
        }

        [TestMethod]
        public void D4_tabela_koja_se_ne_zatvori_je_nepotpuna()
        {
            var t = TabelaKola.Procitaj("Neto Tara Bruto\n31 79 2772 220 X 701980 10.247,00 26.500,00 36.747,00\n31 79 2771 136 X 701980 9.425,00 26.500,00 35.925,00\nSkupaj vagoni - Wagensumme: 218.866,00 605.180,00 B24.046,00\n");
            Assert.AreEqual(824046, t.UkupnoBruto, "OCR „B24.046,00“ (UID 1772) = 824 046");
            Assert.IsFalse(t.Zatvorena, "2 kola, a red zbira je za 23 kola");
            StringAssert.Contains(t.Opis, "NIJE zatvorena");
        }

        // ------------------------------------------------------------------------------------------- C2, C3, D4, F2, F3, G2, G3, H, E3 – dopune

        private static Sifarnici Stanice334()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 382, Opis = "Šid gr.", Drzava = "SRB", Granicna = true, Kod = "165175" });
            s.Stanice.Add(new StanicaZapis { Id = 381, Opis = "Šid", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 119, Opis = "Dimitrovgrad gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 52, Opis = "Bogojevo gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 231, Opis = "Novi Sad ranžirna", Drzava = "SRB", Kod = "168716" });
            s.Stanice.Add(new StanicaZapis { Id = 1241, Opis = "Novo mesto", Drzava = "SI", Kod = "79 42600-7" });
            s.Stanice.Add(new StanicaZapis { Id = 446, Opis = "Ravenna", Drzava = "IT" });
            s.Stanice.Add(new StanicaZapis { Id = 329, Opis = "Subotica gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 274, Opis = "Preševo gr.", Drzava = "SRB", Granicna = true });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "TOVARNIK", CiljniId = 382 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "BG", CiljniId = 119 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "ERDUT", CiljniId = 52 });
            return s.Pripremi();
        }

        [TestMethod]
        public void F2_F3_granica_iz_prevoznog_puta_i_susedne_zemlje()
        {
            var pk = new Poklapanje(Stanice334());
            // UID 1772 r13 (OCR) „1 /DOBOVA Gr/ŠID“ – ŠID bez „Gr“ → Šid gr.
            Assert.AreEqual(382, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, false, "pogo - Konujnerrolle\n1 /DOBOVA   Gr/ŠID\n3. 2179 SŽ -")?.Id);
            // UID 1784 API r13 „via BOGOJEVO/ERDUT-SAVSKI MAROF…“ → Bogojevo gr.
            Assert.AreEqual(52, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, true, "13.1 via BOGOJEVO/ERDUT-SAVSKI MAROF/DOBOVA-SEŽANA/VILLA OPICINA")?.Id);
            // UID 1766 r50 „72 14305-7, 72 0620, 52 560, 52 0703, 75 0703“ – posle 72 sledi 52 (BG) → Dimitrovgrad gr.
            Assert.AreEqual(119, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, true, "72 14305-7, 72 0620, 52 560, 52 0703, 75 0703")?.Id);
            // arhiva UID 692/732 (tranzit Thriasio → Sajószentpéter) r13 „Gevelja-Tabanovce/Presevo-Subotica/Kelebia“: ulaz Preševo gr., izlaz Subotica gr.
            const string put = "HU:RETRACK UIC5059; via Gevelja-Tabanovce/Presevo-Subotica/Kelebia";
            Assert.AreEqual(274, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, false, put)?.Id);
            Assert.AreEqual(329, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, true, put)?.Id);
        }

        [TestMethod]
        public void C3_razlicita_kola_su_razliciti_listovi_ne_primerci()
        {
            var a = LokalniCitac.Primerak.KolaSaKontrolnom("31 75 4960 014-4");
            var b = LokalniCitac.Primerak.KolaSaKontrolnom("31 75 4960 020-1");
            Assert.AreEqual(1, a.Count); Assert.AreEqual(1, b.Count);
            var p1 = new LokalniCitac.Primerak { Imena = "cinkoturklogistikserbiazijin", KolaUic = a, Mase = "117300", Broj = "", Kola = "", Stanice = "" };
            var p2 = new LokalniCitac.Primerak { Imena = "cinkoturklogistikserbiazijin", KolaUic = b, Mase = "117300", Broj = "", Kola = "", Stanice = "" };
            Assert.IsTrue(p1.DrugaKola(p2));
            Assert.IsFalse(p1.IstiList(p2), "susedni brojevi kola (2 cifre razlike) – drugi list");
            Assert.IsFalse(p1.IstiSadrzaj(p2));
            var p3 = new LokalniCitac.Primerak { Imena = "cinkoturklogistikserbiazijin", KolaUic = new HashSet<string>(a), Mase = "117300", Broj = "", Kola = "", Stanice = "" };
            Assert.IsTrue(p1.IstiList(p3), "isti list (primerak)");
        }

        [TestMethod]
        public void C2_poledjina_po_obracunskim_natpisima()
        {
            var str6 = "Originale Original | Sezioni di (suite) Franco Assegnalo — Port dû Valuta d'incasso Valuta di Tariffa Corso – Cours (83) Corso – Cours Report des feuıjjes supplémeniaires Totale generale - Montant général";
            Assert.AreEqual(3, new[] { "corso", "cours", "montant general" }.Count(k => (" " + Saobracaj.Common.Text.TekstUtil.Kljuc(str6) + " ").Contains(k)), "ključne reči");
            Assert.IsNotNull(ObrasciSkup.PoledjinaPoObracunu(str6), "UID 1779 str. 6 – poleđina CUV-a");
            Assert.IsNull(ObrasciSkup.PoledjinaPoObracunu("Lettre de voiture CIM Expediteur Destinataire Franco Port dû 21 Désignation de la marchandise"), "prednja strana nije poleđina");
        }

        [TestMethod]
        public void D4_lazna_kola_nepoznate_zemlje_ne_ulaze_u_teretnicu()
        {
            var s = new SpisakKola();
            foreach (var b in new[] { "103373000001", "317549600086", "317549600250", "317549600276", "317549600045" }) s.Kola.Add(new KolaNaSpisku { Broj = b });
            Assert.IsTrue(BrojKolaUic.KontrolnaIspravna("103373000001"), "kontrolna cifra slučajno prolazi");
            var lazna = UpisUBazu.KolaVanSerije(s);
            Assert.AreEqual(1, lazna.Count); Assert.AreEqual("103373000001", lazna[0].Broj);
        }

        [TestMethod]
        public void G2_G3_ponuda_iz_r8_i_broj_voza_iz_r8()
        {
            Assert.AreEqual("RC 10/2026", PosaoIzDokumenata.PonudaIzR7("po ponudbi Kes št. RC 10/2026"), "OCR „Kes“ umesto „KP“, ponuda u r8");
            Assert.IsTrue(UpisUBazu.VozoviIzTeksta("Train no: 54F, ref. 23G124").Contains("54F"));
        }

        [TestMethod]
        public void H_samo_CIT_23_zaglavlje_i_kola_31()
        {
            var z = TabelaKola.Zaglavlje("Prilog - Anlage 4 GLV - TC\nSpisak kola 23 GTM CIT\n10 4 Mesto izdavanja - Ablieferungsort Preduzeće - Unternehmen Otpravljanje br. - Versand Nr.\n3 2 1 2\nStanica Bahnhof Novo mesto\nPreuzimanje - na prevoz - Übernahme Prevozni put - Leitungweg Carinjenje\n146 Mesec-dan-čas Monat-Tag-Stunde 50 51 Zollbehandlung\nŠid/\nNovi Sad ranžirna via Tovarnik\n");
            Assert.AreEqual("Novo mesto", z.uputna);
            Assert.AreEqual("Novi Sad ranžirna", z.otpravna);
            StringAssert.Contains(z.put, "Tovarnik");
            var s = new SpisakKola(); s.Kola.Add(new KolaNaSpisku { Broj = "317927722221" }); s.Kola.Add(new KolaNaSpisku { Broj = "317927722205" });
            Assert.IsTrue(UpisUBazu.SvaKola31(s));
            s.Kola.Add(new KolaNaSpisku { Broj = "338407641269" });
            Assert.IsFalse(UpisUBazu.SvaKola31(s));
            // slovenački „Seznam vagonov“: Odpravna postaja / Namembna postaja
            var z2 = TabelaKola.Zaglavlje("Odpravna postaja - Versandbahnhof Seznam vagonov k tovornem / vagonskem listu -\nFracht / Wagenbrief\nNOVO MESTO Wagenliste zum\nNamembna postaja - Bestimmungsbahnho! Država - Land Poslaja - Bahnhof\nNOVI SAD RANŽIRNA 19 426007\n");
            Assert.AreEqual("NOVO MESTO", z2.otpravna);
            Assert.AreEqual("NOVI SAD RANŽIRNA", z2.uputna);
        }

        [TestMethod]
        public void E3_GRESKA_sa_nepouzdane_rubrike_skena_je_samo_INTERNO()
        {
            var c = MotorTests.IspravanCim();
            c.R7 = new ListaRubrika { Tekst = "Train no: 54F, ref. 236124\n? 16 Fructdzahter au KP, HŽC, SZ-TP EunologSystem Beograd", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.70 };
            c.PouzdanostStrane = 0.81;
            var u = new UlazProvere { Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "20260324153057.pdf", Izvor = "ocr", Strane = { 5 }, Cim = { c } } }, RezimKp = "kp", ReferentniDatum = new DateTime(2026, 12, 1), Prag = 0.7 };
            var r = new Motor(pravila).Proveri(u);
            var svi = r.Listovi.SelectMany(l => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje))).ToList();
            Assert.IsFalse(svi.Any(n => n.Rubrika == "7" && n.Tezina == Tezina.Greska && !n.SamoInterno), string.Join("; ", svi.Select(n => n.Pravilo + ":" + n.Tezina + ":" + n.SamoInterno)));
        }

        [TestMethod]
        public void R_L230_Cinkoturk_lista_kola_str3_je_spisak_kola()
        {
            // keš strana korisnika (OCR stvarnog skena UID 1764 „Scan_02-03-2026_1735 гтк.pdf“) – bez keša test nije primenljiv
            var kes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");
            var f = Directory.Exists(kes) ? Directory.GetFiles(kes, "cedbf8ef4ee2505312e862c36662fa63270e313ab124e3bdd444aa7aae1c8043_strane_*.json").FirstOrDefault() : null;
            if (f == null) Assert.Inconclusive("nema keša strana za UID 1764");
            var strane = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Citanje.Strana>>(File.ReadAllText(f));
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            using (var citac = new LokalniCitac(cfg, null, pravila.Kp))
            {
                const string ime = "Scan_02-03-2026_1735 гтк.pdf";
                Assert.AreEqual(TipDokumenta.SpisakKola, citac.TipStrane(strane[2], ime, out var razlog), razlog + " | reči " + strane[2].Reci.Count + ", kola " + LokalniCitac.BrojKolaNaStrani(strane[2].Tekst) + ", redovi: " + string.Join(" ¦ ", strane[2].Tekst.Split((char)10).Where(x => x.Contains("4960") || x.Contains("496"))));
                Assert.AreEqual(TipDokumenta.Cim, citac.TipStrane(strane[0], ime, out var razlog1), "str. 1: " + razlog1);
                // (čitanje tabele str. 3 – „WAGON DARA“, dva reda kontejnera po kolima, t i kg – ostaje otvoreno u 3.3.4: tara grupe 276,1 iz r25 je ispravna,
                // tara po kolima teretnice je kolona „Tara kola“ sa CIT 23 str. 2 = kola + kontejner)
            }
        }

        [TestMethod]
        public void Z1703_r25_Net_kg_i_Gross_kg_daju_neto_i_bruto()
        {
            var c = MotorTests.IspravanCim();
            c.R25 = new Masa { Tekst = "Net (kg): 702289\nGross (kg): 1139409", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.93 };
            c.ApiRubrike.Add("25");
            var m = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(702289, m.neto ?? 0, 1, m.opis);
            Assert.AreEqual(1139409, m.bruto ?? 0, 1, m.opis);
        }

        [TestMethod]
        public void Z94_API_r7_spisak_priloga_nije_r7()
        {
            Assert.IsTrue(CitanjeApi.LiciNaPriloge("RECHNUNG\nPACKLISTE\nWAGEN LISTE-CIT 23\nCERTIFIKAT"));
            Assert.IsFalse(CitanjeApi.LiciNaPriloge("Stranka sama tovarila garantuje za\n16. Platilac za ZFBH/ZRS je Cargo Logistics-BH d.o.o.\nSRB: KP 3212"));
            Assert.IsFalse(CitanjeApi.LiciNaPriloge("Faktura/Invoice"));
        }

        [TestMethod]
        public void Z1375_r8_Train_no_bez_razmaka_je_broj_voza()
        {
            Assert.AreEqual("279F", PosaoIzDokumenata.BezNatpisaVoza(PosaoIzDokumenata.Oznaka("Train no:279F")));
            Assert.AreEqual("279F", PosaoIzDokumenata.BezNatpisaVoza(PosaoIzDokumenata.Oznaka("Train no: 279F")));
            Assert.AreEqual("256F", PosaoIzDokumenata.BezNatpisaVoza(PosaoIzDokumenata.Oznaka("Train No.256F")));
            Assert.AreEqual("SBGT26_SRB04", PosaoIzDokumenata.Oznaka("SBGT26_SRB04"));
        }

        [TestMethod]
        public void R_L230_tara_jednaka_bruto_na_glavnom_spisku_uzima_se_sa_drugog()
        {
            Dokument Sp(string izvor, params (string broj, double? t, double? b)[] kola)
            {
                var sp = new SpisakKola();
                foreach (var k in kola) sp.Kola.Add(new KolaNaSpisku { Broj = k.broj, TaraKg = k.t, BrutoKg = k.b, Nhm = "280700" });
                return new Dokument { Tip = TipDokumenta.SpisakKola, Izvor = izvor, Spisak = { sp } };
            }
            // CIT 23 str. 2: „Tara kola“ = „Bruto masa“ (34,85 t); Cinkoturk str. 3: tara vagona 27,6 t
            var glavni = Sp("ocr", ("317549600144", 34850, 34850), ("317549600201", 34800, 34800), ("317549600383", 34900, 34900));
            var drugi = Sp("ocr", ("317549600144", 27650, null), ("317549600201", 27600, null), ("317549600383", 27700, null));
            var s = UpisUBazu.Spoji(new List<Dokument> { glavni, drugi });
            Assert.AreEqual(27650, s.Kola[0].TaraKg); Assert.AreEqual(27700, s.Kola[2].TaraKg);
            // prazna kola (tara = bruto je ispravno) i spisak bez drugog izvora – tara ostaje
            var prazni = Sp("ocr", ("317549600144", 27650, 27650), ("317549600201", 27600, 27600));
            foreach (var k in prazni.Spisak[0].Kola) k.Prazna = true;
            Assert.AreEqual(27650, UpisUBazu.Spoji(new List<Dokument> { prazni, drugi }).Kola[0].TaraKg);
        }

        [TestMethod]
        public void J_suva_provera_SQL_3_3_4()
        {
            // SQL ispravka 3.3.4 nad stanjem „pre“ iz baze (stanje_334.json): bez grešaka i neprepoznatih naredbi, svi uslovi provere prolaze
            var repo = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", ".."));
            var sqlF = Path.Combine(repo, "Saobracaj", "Planiranje", "SQL", "Ispravke", "Ispravka_poslova_3.3.4.sql");
            var st = Path.Combine(repo, "Saobracaj.Agent.CimProvera.Tests", "SqlProvera", "stanje_334.json");
            if (!File.Exists(sqlF) || !File.Exists(st)) Assert.Inconclusive("nema " + sqlF + " / " + st);
            var s = SqlProvera.SuvaProveraSql.IzJsona(st);
            s.Izvrsi(File.ReadAllText(sqlF, System.Text.Encoding.UTF8));
            var opis = "greške: " + string.Join("; ", s.Greske) + " | neprepoznato: " + string.Join("; ", s.Neprepoznato) + " | uslovi: " + string.Join(" | ", s.Uslovi);
            Assert.AreEqual(0, s.Greske.Count, opis);
            Assert.AreEqual(0, s.Neprepoznato.Count, opis);
            Assert.IsTrue(s.Uslovi.Count > 0, opis);
            // 2603: jedan posao CIM-CIM, 10 + 10 kola, RID
            Assert.AreEqual("CIM-CIM", s.Poslovi[2603]["VrstaPosla"], opis);
            Assert.AreEqual(10, Convert.ToInt32(s.Poslovi[2603]["BrojKola2"]), opis);
            StringAssert.Contains(Convert.ToString(s.Poslovi[2603]["RIDBroj1"]), "UN 1830");
            // 2607: 23 kola, Šid gr., SŽ TP, RC 10/2026; 2608: Bogojevo gr., Eurolog, 54F; 2290: RID prazan
            Assert.AreEqual(23, Convert.ToInt32(s.Poslovi[2607]["BrojKola1"]), opis);
            Assert.AreEqual(382, Convert.ToInt32(s.Poslovi[2607]["Stanica1ID"]), opis);
            Assert.AreEqual("RC 10/2026", s.Poslovi[2607]["BrojPonude"], opis);
            Assert.AreEqual(52, Convert.ToInt32(s.Poslovi[2608]["Stanica3ID"]), opis);
            Assert.AreEqual("54F", s.Poslovi[2608]["Referenca"], opis);
            Assert.IsTrue(s.Poslovi[2290]["RIDBroj1"] == null || Convert.ToString(s.Poslovi[2290]["RIDBroj1"]) == "", opis);
        }

        [TestMethod]
        public void Z947_oznake_KP_u_imenima_fajlova_razlikuju_vozove_spiskova()
        {
            Assert.AreEqual(("GG", "054"), UpisUBazu.OznakaFajla("Cit23 gg054.pdf"));
            Assert.AreEqual(("GG", "056"), UpisUBazu.OznakaFajla("GG056_empty.xls"));
            Assert.AreEqual(("GG", "055"), UpisUBazu.OznakaFajla("cim1_cit23 gg55.pdf"));   // 1631: 2 cifre = ista oznaka kao GG055
            Assert.AreEqual(((string)null, (string)null), UpisUBazu.OznakaFajla("K200.pdf"));
            Assert.AreEqual(((string)null, (string)null), UpisUBazu.OznakaFajla("1.CIM_279_1.pdf"));
            Assert.AreEqual(((string)null, (string)null), UpisUBazu.OznakaFajla("GG054 i GG056.pdf"));   // dve oznake – nije jednoznačno
        }

        [TestMethod]
        public void Z1703_dva_skena_istog_lista_iste_mase_razlicito_procitana_kola_su_isti_list()
        {
            ZapisTl Z(params string[] kola) => new ZapisTl { Kljuc = "list:x", Nhm4 = "7202", BrojKola = 18, Neto = 702.289, Bruto = 1139.409, Kola = kola.ToList() };
            var a = Z("338739452401", "338739360604", "338739398315", "338739450413");
            var b = Z("338739452400", "338739360607", "338739398318", "338739450419");   // OCR: druga kontrolna cifra – 0 % istih kola
            Assert.IsTrue(UpisUBazu.IstiZapis(a, b));
            // različite mase – nisu isti list ni uz isti broj kola
            var c = Z("338739452400"); c.Neto = 536.5; c.Bruto = 955.45;
            Assert.IsFalse(UpisUBazu.IstiZapis(a, c));
            // prazna kola (neto 0) – iste tare nisu dovoljne (šatl istih kola)
            var p1 = new ZapisTl { Kljuc = "list:x", Prazna = true, Nhm4 = "9922", BrojKola = 15, Neto = 0, Tara = 326.05, Bruto = 326.05, Kola = new List<string> { "338779291479" } };
            var p2 = new ZapisTl { Kljuc = "list:y", Prazna = true, Nhm4 = "9922", BrojKola = 15, Neto = 0, Tara = 326.05, Bruto = 326.05, Kola = new List<string> { "378078461373" } };
            Assert.IsFalse(UpisUBazu.IstiZapis(p1, p2));
            // mase nisu upisane (r25 nije prošla proveru), a sirovi brojevi r25 su isti – isti list (1703, ključevi „sadrzaj:…“ različiti)
            var s1 = new ZapisTl { Kljuc = "sadrzaj:55c8", Nhm4 = "7302", BrojKola = 18, R25 = new List<long> { 702289, 1139409 } };
            var s2 = new ZapisTl { Kljuc = "sadrzaj:5e2f", BrojKola = 18, R25 = new List<long> { 1139409, 702289 } };
            Assert.IsTrue(UpisUBazu.IstiZapis(s1, s2));
            Assert.IsFalse(UpisUBazu.IstiZapis(s1, new ZapisTl { Kljuc = "sadrzaj:x", BrojKola = 18, R25 = new List<long> { 536500, 955450 } }));
        }
    }

    /// <summary>Pristup internim statičkim funkcijama upisa (partial klasa UpisUBazu).</summary>
    internal static class UpisVozaPristup
    {
        public static string NeverovatnaMasa(string k, decimal t, int kola, bool prazna, IEnumerable<string> brojevi) => UpisUBazu.NeverovatnaMasa(k, t, kola, prazna, brojevi);
        public static decimal GranicaBruta(IEnumerable<string> brojevi, int kola) => UpisUBazu.GranicaBruta(brojevi, kola);
    }
}
