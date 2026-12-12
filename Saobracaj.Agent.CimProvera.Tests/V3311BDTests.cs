using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11 – B3 (jedna INTERNO poruka o masama), D1 (DokumentID stavke po listu), D2 (referenca ugovora nije oznaka voza), D3 (mase posle dopune teretnice).</summary>
    [TestClass]
    public class V3311BDTests
    {
        [TestMethod, TestCategory("V3311")]
        public void B3_UID_3285_zbir_stavki_i_Ukupno_jedna_poruka_sa_brojevima()
        {
            var k = V337Tests.Kola("3380497", 16);
            var s = new SpisakKola();
            foreach (var b in k) s.Kola.Add(new KolaNaSpisku { Broj = b, Nhm = "730210", BrutoKg = 8000 });   // 16 kola bez tare, zbir 128 t
            s.UkupnoBrutoKg = 106755;
            var p = PosaoIzDokumenata.IzSpiska(s, new Poklapanje(UpisUBazuTests.Sif()), "730210", "CIM Fiorentina.pdf");
            Assert.IsTrue(p.SpisakNepotpun);
            StringAssert.Contains(p.OpisNepotpunog, "zbir stavki 128,000 t ≠ red „Ukupno“ 106,755 t");
            Assert.IsTrue(p.Napomene.Any(UpisUBazu.ProtivrecnaPorukaMasa), "„upisan Ukupno“ postoji pre upisa r25 – grana r25 je briše");
            Assert.IsTrue(UpisUBazu.ProtivrecnaPorukaMasa("Spisak kola bez neto mase (24 kola, tara 829,850 t) – verovatno poslat pre utovara; neto i bruto nisu upisani (NULL), tara sa spiska."));
            Assert.IsFalse(UpisUBazu.ProtivrecnaPorukaMasa("Spisak kola nije potpun (x) – upisane mase iz r25 (neto 1.170,482 + tara 537,600 = bruto 1.708,082 t)"));

            // uklanjanje: samo poruke istog posla koje protivreče r25
            var pp = new PodaciPosla();
            pp.Napomene.Add("Spisak kola: bruto: zbir stavki 128,000 t ≠ red „Ukupno“ 106,755 t – upisan „Ukupno“, stavke za ručnu proveru");
            pp.Napomene.Add("druga napomena");
            var ishod = new IshodUpisa();
            ishod.Interno.Add("Posao 3472 – Spisak kola bez neto mase (16 kola, tara 1 t) – verovatno poslat pre utovara; neto i bruto nisu upisani (NULL), tara sa spiska.");
            ishod.Interno.Add("Posao 3999 – Spisak kola bez neto mase (2 kola) – neto i bruto nisu upisani (NULL), tara sa spiska.");
            UpisUBazu.UkloniProtivrecnePoruke(pp, ishod, 3472);
            CollectionAssert.AreEqual(new[] { "druga napomena" }, pp.Napomene.ToArray());
            Assert.AreEqual(1, ishod.Interno.Count);
            StringAssert.StartsWith(ishod.Interno[0], "Posao 3999");

            // (d) PRA bez NHM-a u poslu natovarene robe – VRNP 9922, neto 0, tara
            var pr = new SpisakKola(); pr.Kola.Add(new KolaNaSpisku { Broj = k[0], Prazna = true, TaraKg = 23300 });
            var st = UpisUBazu.Stavke(pr, "2606");
            Assert.AreEqual("9922", st[0].Vrnp); Assert.AreEqual(0m, st[0].Neto); Assert.AreEqual(23.3m, st[0].Tara);
        }

        /// <summary>D5 / K5c (3.3.7, 3701): r25 „tara 0, bruto = neto“ – tara nije upisana (null), bruto nije poznat; prazna kola (neto 0) i prave tri mase se ne diraju.</summary>
        [TestMethod, TestCategory("V3311")]
        public void D5_K5c_r25_tara_0_znaci_tara_nije_upisana()
        {
            (double? t, double? n, double? b) M(string tekst)
            {
                var c = new CimList(); c.R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = tekst };
                var (t, n, b, _) = PosaoIzDokumenata.Mase(c); return (t, n, b);
            }
            var x = M("Netto: 850.020 kg\nTara: 0 kg\nBrutto: 850.020 kg");
            Assert.AreEqual(850020d, x.n); Assert.IsNull(x.t); Assert.IsNull(x.b);
            var y = M("Netto: 850.020 kg\nTara: 345.700 kg\nBrutto: 1.195.720 kg");
            Assert.AreEqual(345700d, y.t); Assert.AreEqual(1195720d, y.b);
            var z = M("Netto: 0 kg\nTara: 345.700 kg\nBrutto: 345.700 kg");   // prazna kola
            Assert.AreEqual(0d, z.n); Assert.AreEqual(345700d, z.t);
        }

        [TestMethod, TestCategory("V3311")]
        public void D1_4048_stavka_pocetne_teretnice_nosi_DokumentID_svog_lista()
        {
            var k = V337Tests.Kola("3780786", 4);
            var zap = k.Select((b, i) => new ZapisTl { Kola = { b }, BrojKola = 1, Tara = 21000, Neto = 52000, Bruto = 73000, Smer = 1, DokId = 101 + i }).ToList();
            zap.Add(new ZapisTl { Kola = { k[0] }, BrojKola = 1, Tara = 21000, Neto = 52000, Bruto = 73000, Smer = 1, DokId = 200 });   // primerak – ostaje prvi list
            var st = UpisUBazu.Stavke(UpisUBazu.KolaIzListova(zap), "");
            CollectionAssert.AreEqual(new int?[] { 101, 102, 103, 104 }, st.Select(x => x.DokumentId).ToArray());
            var s = new SpisakKola(); s.Kola.Add(new KolaNaSpisku { Broj = k[0], TaraKg = 21000 });
            Assert.IsNull(UpisUBazu.Stavke(s, "")[0].DokumentId, "običan spisak – važi dokument spiska");
            Assert.IsFalse(zap[0].Json().Contains("DokId"), "DokId nije u JSON-u zapisa TL");
        }

        [TestMethod, TestCategory("V3311")]
        public void D2_UID_2676_spisak_7xls_referenca_ugovora_KP_42_26_nije_veza()
        {
            Assert.IsTrue(UpisUBazu.ReferencaUgovora("KP 42/26"));
            Assert.IsTrue(UpisUBazu.ReferencaUgovora("KP4226"));
            Assert.IsTrue(UpisUBazu.ReferencaUgovora("RC 10/2026"));
            foreach (var v in new[] { "284F", "26G742", "HER-SAD 86", "007NISBAR26", "voz 280", "" }) Assert.IsFalse(UpisUBazu.ReferencaUgovora(v), v);
            Assert.IsTrue(UpisUBazu.IstiVozOznake("Najava voza 07 – KP 42/26", "KP 42/26"), "sama oznaka i dalje vidi „KP 42/26“");
            Assert.IsNull(UpisUBazu.RazlogVezePoOznaci("Najava voza 07 – KP 42/26", "", "KP 42/26"));
            Assert.AreEqual("broj voza 26G742", UpisUBazu.RazlogVezePoOznaci("Odjava voz br. 26G742", "", "26G742"));
            Assert.AreEqual("broj voza 280", UpisUBazu.RazlogVezePoOznaci("CIT23 voz 280F", "280", ""));
        }

        [TestMethod, TestCategory("V3311")]
        public void D3_dopunjena_teretnica_bez_neta_dela_kola_nije_potpuna()
        {
            SpisakKola S()
            {
                var s = new SpisakKola(); var k = V337Tests.Kola("3780781", 21);
                for (int i = 0; i < 21; i++) s.Kola.Add(new KolaNaSpisku { Broj = k[i], Nhm = "260111", TaraKg = 23000, NetoKg = i < 11 ? 45000 : 0 });   // 11 + 10 dopunjenih (neto 0 u stavci)
                return s;
            }
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            var s2 = S();
            Assert.AreEqual(10, UpisUBazu.NetoNulaNijePoznat(s2.Kola, false));
            var p = PosaoIzDokumenata.IzSpiska(s2, pk, "2601", "");
            Assert.IsTrue(p.SpisakNepotpun, "delimičan neto nije ceo voz");
            Assert.AreEqual(0, UpisUBazu.NetoNulaNijePoznat(S().Kola, true), "masa robe 0 upisana (E5b) – ne dira");
            var s4 = S(); foreach (var x in s4.Kola.Skip(11)) x.Prazna = true;
            Assert.AreEqual(0, UpisUBazu.NetoNulaNijePoznat(s4.Kola, false), "prazna kola neto 0 – ne dira");
            var s5 = S(); foreach (var x in s5.Kola) x.NetoKg = 0;
            Assert.AreEqual(0, UpisUBazu.NetoNulaNijePoznat(s5.Kola, false), "nijedno kolo sa netom – ostaje postojeće pravilo");
        }

        /// <summary>D5 / K5b (3.3.7, 3701): izmena masa koja krši bruto = neto + tara se ne upisuje; kada ni ranije mase grupe ne zadovoljavaju
        /// invarijantu, one se ne zadržavaju („ostaju ranije vrednosti“) nego se brišu (prazno + INTERNO). Dosledne ranije mase ostaju.</summary>
        [TestMethod, TestCategory("V3311")]
        public void D5_K5b_mase_koje_krse_invarijantu_ne_ostaju()
        {
            var zastita = new List<(string, string)> { ("Tara1", "grupa 1: mase se ne slažu") };
            var losi = new Dictionary<string, object> { { "Neto1", 1000.0m }, { "Tara1", 400.0m }, { "Bruto1", 1600.0m }, { "Neto2", 10m }, { "Tara2", 5m }, { "Bruto2", 99m } };
            CollectionAssert.AreEquivalent(new[] { "Neto1", "Tara1", "Bruto1" }, UpisUBazu.MaseZaPraznjenje(losi, zastita).ToList(), "samo grupa sa odbijenom izmenom");
            var dobri = new Dictionary<string, object> { { "Neto1", 1000.0m }, { "Tara1", 400.0m }, { "Bruto1", 1400.0m } };
            Assert.AreEqual(0, UpisUBazu.MaseZaPraznjenje(dobri, zastita).Count, "dosledne ranije mase ostaju");
            var nepotpuni = new Dictionary<string, object> { { "Neto1", 1000.0m }, { "Tara1", null }, { "Bruto1", 1600.0m } };
            Assert.AreEqual(0, UpisUBazu.MaseZaPraznjenje(nepotpuni, zastita).Count, "bez sve tri mase nema provere");
            var kola = new List<(string, string)> { ("BrojKola1", "isti list sabran dvaput") };
            Assert.AreEqual(0, UpisUBazu.MaseZaPraznjenje(losi, kola).Count, "zaštita samo broja kola ne briše mase");
        }

        /// <summary>D5 / K6 (3.3.7, posao 3700 „Šid (Kukujevci)“): jedna srpska stanica koja nije granična iz naslova maila; dve srpske stanice ili samo granična → ništa.</summary>
        [TestMethod]
        public void D5_K6_srpska_stanica_iz_naslova()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 320, Opis = "Šid", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 340, Opis = "Kukujevci", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 230, Opis = "Novi Sad", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 1560, Opis = "Casarsa", Drzava = "IT" });
            var pk = new Poklapanje(s.Pripremi());
            Assert.AreEqual(340, PosaoIzDokumenata.SrpskaStanicaIzNaslova(pk, "RE: Najava voza Šid (Kukujevci) - Casarsa")?.Id);
            Assert.IsNull(PosaoIzDokumenata.SrpskaStanicaIzNaslova(pk, "Novi Sad - Kukujevci"), "dve srpske stanice – ništa");
            Assert.IsNull(PosaoIzDokumenata.SrpskaStanicaIzNaslova(pk, "Najava voza Šid - Casarsa"), "samo granična – ništa");
        }
    }
}
