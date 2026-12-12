using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11 V4, V9, V10, V12 (PROMPT_v3.3.11): čitanje spiskova kola.</summary>
    [TestClass]
    public class V3311VTests
    {
        /// <summary>V12 (UID 3080 „CIT 23 prazno - Copy - Copy.pdf“, Prilog 4 GLV-TC / 23 GTM-CIT, 19 praznih kola 31): spisak kola nije K501 (firma, kola,
        /// NHM 9922 i „tara“ su davali 4 boda – lažni domaći list koji je uvek KP, #142); „4 Podaci o pošiljci“ nije 4 kola serije „Podaci“.</summary>
        [TestMethod]
        public void V12_Cit23_GTM_nije_K501()
        {
            var tekst = "Pošiljalac - Absender\nPrimalac - Empfanger\nZemlja-Land Stanica - Bahnhof\n7 2\nMesto izdavanja - Ablieferungsort Preduzeće - Unternehmen Otpravljanje br. - Versand Nr.\n"
                      + "CINKOTURK LTD\nLuleburgaz\nVoz br. - Ganzzug Nr.\nGrupa kola br. - Wagengruppe Nr.\nMONICOM DOO / Cargochem\nPodaci o pošiljci - Sendungs-Identifikation\n"
                      + "Spisak kola\nCrveni Krst\nvia Dimitrovgrad gr.\nPrilog - Anlage 4 GLV - TC\n23 GTM - CIT\n"
                      + "Kola br. - Wagen Nr. Naznačenje vrste robe Pozicija NHM Masa Tara kola Bruto masa Napomene-Bemerkungen\n"
                      + "31755379225-8 9922 24,8\n31755379855-2 9922 24,7\n6 31755379321-5 9922 24,6\n1 31755379408-0 9922 25\n480,37\n";
            var bl = new List<K501Blok> { new K501Blok { Tekst = tekst, X = 0.1, Y = 0.1 } };
            Assert.IsNull(K501Citac.Znaci("CIT 23 prazno - Copy - Copy.pdf", bl));
            Assert.AreNotEqual("Podaci", K501Citac.BrojISerija(new List<K501Blok> { new K501Blok { Tekst = "4 Podaci o pošiljci - Sendungs-Identifikation" } }).serija);
            // pravi K501 (ime fajla, „14 Shimns“) i dalje prolazi
            Assert.AreEqual((14, "Shimns"), K501Citac.BrojISerija(new List<K501Blok> { new K501Blok { Tekst = "14 Shimns" } }));
        }

        /// <summary>V4 (UID 2889, posao 4052 – FS distinta, PDF sa tekstom): zaglavlje pre svakih kola, mase u t, neto „0“, dužina „15“ bez zareza, NHM u
        /// posebnom redu, red zbira u kg („565080.0“). Ranije nijedan parser nije čitao ovaj raspored (28 kola bez tare).</summary>
        [TestMethod]
        public void V4_FS_distinta_4052()
        {
            const string zag = "PROG. MARCATURA TIPO ASSI LUNGHEZZA CRR LIMITE TARA CRR PESO NETTO PESO TOTALE PESO TASSATO MAX PESO COLLO N.COLLI TARIFFA\n";
            const string merce = "  MERCE CONT.   ULT. MER.TRASP. COD.ONU CLASSE PERICOLO GRUP.IMBALL. N.PERICOLOSITA' ETICH.PERICOLO\n992200\n";
            var t = zag + "1 338707625152 P 4 14,4 0 20.320 0 20.320 0\n" + merce
                  + zag + "17 338793459094 P 4 15 0 20.490 0 20.490 0\n" + merce
                  + zag + "28 338793338223 P 4 14,3 0 19.800 0 19.800 0\n" + merce
                  + "TOTALE  DISTINTA\nCARRI PESO DICHIARATO PESO RICONOSCIUTO PESO RESIDUO TARA PESO LORDO\n3 0.0 0.0 0.0 60610.0 60610.0\n";
            var k = LokalniCitac.FsDistinta(t, out var ukT, out var ukB);
            Assert.AreEqual(3, k.Count, string.Join(", ", k.Select(x => x.Broj)));
            CollectionAssert.AreEqual(new double?[] { 20320, 20490, 19800 }, k.Select(x => x.TaraKg).ToArray());
            Assert.IsTrue(k.All(x => x.NetoKg == 0 && x.Prazna && x.Nhm == "992200"));
            Assert.AreEqual(17, k[1].Rb); Assert.AreEqual(4, k[0].Osovine); Assert.AreEqual(14.4, k[0].DuzinaM);
            Assert.AreEqual(60610.0, ukT); Assert.AreEqual(60610.0, ukB);
        }

        /// <summary>V10 (UID 3049 „Prahovo br.2.pdf“, posao 4545): mase u kg sa razmakom za hiljade („51 900   22 900   74 800“) i red „TOTAL WEIGHT“ –
        /// ranije nijedna masa po kolima, a 474 700 (zbir tare) upisan kao bruto.</summary>
        [TestMethod]
        public void V10_Cit23_kg_sa_razmakom_3049()
        {
            var t = "Kola br.   Masa pošiljke / Masse Lad.   Tara(vag)kg   Bruto(vag)kg\n"
                  + "1   31545962475-7   51 900   22 900   74 800\n"
                  + "2   31545964174-4   52 000   21 900   73 900\n"
                  + "TOTAL WEIGHT:   103 900   44 800   148 700\n";
            Assert.IsTrue(Baza.BrojKolaUic.KontrolnaIspravna("315459624757") && Baza.BrojKolaUic.KontrolnaIspravna("315459641744"), "brojevi kola iz dokumenta");
            var kola = LokalniCitac.Cit23Kola(t, out var uk, out _, out var nejednak);
            Assert.AreEqual(2, kola.Count);
            Assert.AreEqual(51900.0, kola[0].NetoKg); Assert.AreEqual(22900.0, kola[0].TaraKg); Assert.AreEqual(74800.0, kola[0].BrutoKg);
            Assert.AreEqual(21900.0, kola[1].TaraKg);
            Assert.AreEqual(103900.0, uk.neto); Assert.AreEqual(44800.0, uk.tara); Assert.AreEqual(148700.0, uk.bruto);
            Assert.IsNull(nejednak);
        }

        /// <summary>V10 (UID 3288 PRAHOVO08, posao 4545): isti list po šablonu CIT (r57 sa svim deonicama) i po K-505 (r57 samo prva deonica, broj
        /// otpravljanja bez kontrolne cifre „06903“) je jedan list – ranije sabran dva puta (neto 2.178,6 t = 2 × 1.089,3).</summary>
        [TestMethod]
        public void V10_K14_r57_i_broj_otpravljanja_kao_pocetak_3288()
        {
            CimList L(string sablon, string r57, string r62)
            {
                var c = new CimList { Sablon = sablon };
                c.R57 = new PrevozniciRubrika { Status = StatusRubrike.Popunjeno, Tekst = r57 };
                c.R62 = new Identifikacija { Status = StatusRubrike.Popunjeno, Tekst = r62 };
                c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "" };
                return c;
            }
            var cit = L("CIT", "3212 KP   Prahovo Pristanište - Kelebia\n2155 RCH   Kelebia - Bratislava Pálenisko - Rusovce", "72 14305 3212 069035");
            var k505 = L("K-505", "3212 KP   Prahovo Pristanište - Kelebia", "72 14305 3212 06903");
            Assert.IsTrue(LokalniCitac.IstiListDrugiObrazac(k505, cit));
            // druga r57 (drugi put) – i dalje drugi list
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("K-505", "3212 KP   Subotica - Kelebia", "72 14305 3212 06903"), cit));
            // R-L414 (ponovna obrada 3.3.11, UID 3288 „NL CIM -PRAHOVO08.pdf“ str. 1 i 5): stvarne vrednosti – OCR šum „[@2)“ ispred r62 K-505
            var cit2 = L("CIT", "ŽSR - LOKORAIL 3080\nHU Retrack Hungaria 5059\nIŽS: Kombinovani Prevoz 3212\nBratislava Pálenisko - Rusovce\nRajka - Kelebia\nSubotica - Prahovo", "56 120063\n3080 069035");
            var k5052 = L("K-505", "ŽSR - LOKORAIL 3080\nHU Retrack Hungaria 5059\nIŽS: Kombinovani Prevoz 3212", "[@2)\n56 120063\n3080 06903");
            Assert.IsTrue(LokalniCitac.IstiListDrugiObrazac(k5052, cit2), "šum ispred r62 nije deo identifikacije pošiljke");
            Assert.IsTrue(LokalniCitac.IstiListDrugiObrazac(cit2, k5052));
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("K-505", k5052.R57.Tekst, "[@2)\n56 120063\n3080 07111"), cit2), "drugi broj otpravljanja – drugi list");
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("K-505", k5052.R57.Tekst, "56 130013\n3080 06903"), cit2), "druga stanica – drugi list");
        }

        /// <summary>V12 (UID 3080, Kol65.pdf): KOL-65 „izvozna stanica / uvozna stanica“ – stanice spiska iz kolona redova kola.</summary>
        [TestMethod]
        public void V12_Kol65_izvozna_i_uvozna_stanica_3080()
        {
            var t = "KOL-65\nDana: Tranzitna lista Stanica: Dimitrovgrad gr.                   \nVoz broj: \nizvozna stanica uvozna stanica\nRB Broj Kola tov\npra zemlja stanica zemlja stanica\nDokument Težina\n"
                  + "1 31755379408-0 PRA SRB Crveni Krst                   TR Luleburgaz                179000 25.000\n"
                  + "2 31755380041-6 PRA SRB Crveni Krst                   TR Luleburgaz                179000 24.600\n"
                  + "15 31753546390-3 PRA SRB Crveni Krst TR Luleburgaz 170200 27.200\n";
            var (otp, up) = LokalniCitac.Kol65Stanice(t);
            Assert.AreEqual("Crveni Krst", otp);
            Assert.AreEqual("Luleburgaz", up);
            // bez zaglavlja KOL-65 / K-200 – ništa
            Assert.AreEqual(("", ""), LokalniCitac.Kol65Stanice("1 31755379408-0 PRA SRB Crveni Krst TR Luleburgaz 179000 25.000"));
            // jedan red – nedovoljno
            Assert.AreEqual(("", ""), LokalniCitac.Kol65Stanice("KOL-65\nizvozna stanica uvozna stanica\n1 31755379408-0 PRA SRB Crveni Krst TR Luleburgaz 179000 25.000"));
            // code-review 3.3.11: reč od tri slova u nazivu stanice („NOVI SAD“) nije šifra zemlje
            var t2 = "KOL-65\nizvozna stanica uvozna stanica\n"
                   + "1 31755379408-0 TOV RS NOVI SAD RS BEOGRAD RANZIRNA 1234567 22,500\n"
                   + "2 31755380041-6 TOV RS NOVI SAD RS BEOGRAD RANZIRNA 1234568 22,600\n";
            Assert.AreEqual(("NOVI SAD", "BEOGRAD RANZIRNA"), LokalniCitac.Kol65Stanice(t2));
        }

        /// <summary>#138: prazne neočišćene cisterne nose RID poslednjeg tereta – „LEER, letzte Ladung …“, „VUOTO, ultimo carico …“, „prazno, posljednji teret …“ (r23 nije označen).</summary>
        [TestMethod]
        public void R138_RID_prazne_neociscene_cisterne()
        {
            string Rid(string r21) { var c = new CimList(); c.R21.Tekst = r21; return Saobracaj.Agent.CimProvera.Baza.PosaoIzDokumenata.RidPodaci(c).rid; }
            Assert.AreEqual("33/1203", Rid("Kesselwagen LEER, letzte Ladung: 33/1203 Benzin"));        // bez reči RID/klasa – ranije samo „sumnjiv“
            Assert.AreEqual("30/1202", Rid("LEER, LETZTE LADUNG 30 1202 GASOEL"));                       // Kemler i UN razdvojeni razmakom
            Assert.AreEqual("UN 1202", Rid("LEER, ungereinigt, letztes Ladegut UN 1202 Dieselkraftstoff"));
            Assert.IsNull(Rid("LEER, letztes Ladegut 2710 Dieselkraftstoff"));                          // gol broj od 4 cifre može biti NHM (2710) – nije RID bez UN/Kemlera
            Assert.AreEqual("33/1203", Rid("CISTERNA VUOTO, ultimo carico 33-1203 BENZINA"));
            Assert.AreEqual("80/1830", Rid("prazno, posljednji teret 80/1830 sumporna kiselina"));
            Assert.AreEqual("UN 1830", Rid("EMPTY TANK, last product UN 1830"));
            // bez poslednjeg tereta: prazna kola 9922 i broj ponude nisu RID
            Assert.IsNull(Rid("LEER 9922 Prazna kola, ponuda KP 42/2026"));
            Assert.IsNull(Rid("LEER, letzte Ladung Zement 2523"));                                       // NHM, ne UN (2523 bez Kemlera i bez opisa RID) – ostaje
        }
    }
}
