using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.2: CIT 7 (B16), jedan voz – više listova (B12), stanja teretnica (B14) i ostale stavke CIM agenta.</summary>
    [TestClass]
    public class V382Tests
    {
        // tekst napomena CIT 7 iz maila UID 4952 („CIT7 SREMSKA M. - REVERE.docx“, posao 7951)
        private const string Cit7Revere = "Field 7.\nInsert:\nCarrier on HŽ: 7853 GP Rail\nPlačnik prevoznih stroškov za ADT je Grampet Rail d.o.o. + payer of FS is\nTrain expert.\nField 13.\n\n"
            + "Remove: INRAIL 3128, INRAIL 3128, INRAIL 3128\nInsert: GP RAIL 7853, ADT 3170, INRAIL 3128\n\nField 57.\n\nRemove: INRAIL 3128, INRAIL 3128, INRAIL 3128\nInsert: 7853 GP RAIL, 3170 ADT, 3128 INRAIL";

        [TestMethod]
        public void B16_field_remove_insert_daje_prevoznike()
        {
            var iz = Cit7Citac.Izmene(Cit7Revere);
            CollectionAssert.AreEqual(new[] { "7", "13", "57" }, iz.Select(x => x.Rubrika).ToArray());
            foreach (var r in new[] { "13", "57" })
            {
                var l = Cit7Prevoznici.Lanac(iz.Single(x => x.Rubrika == r).Vrednost);
                CollectionAssert.AreEqual(new[] { "7853", "3170", "3128" }, l.Select(x => x.Uic).ToArray(), r);
                Assert.AreEqual("GP RAIL", l[0].Naziv, r);
                Assert.AreEqual("7853", Cit7Prevoznici.SusedKp(l, true).Uic, "odlazak iz Srbije: prvi strani prevoznik preuzima od KP");
            }
        }

        [TestMethod]
        public void B16_box13_sa_podtackama_daje_prevoznika_pre_kp()
        {
            var iz = Cit7Citac.Izmene("BOX 13: 13.1 ŠID/TOVARNIK, 13.3 2178 HŽC, 3212 KP\nBOX 50: ŠID/TOVARNIK\nBOX 57: 2178 HŽC HRVATSKA\n3212 KP SRBIJA");
            CollectionAssert.AreEqual(new[] { "13", "50", "57" }, iz.Select(x => x.Rubrika).ToArray());
            var l = Cit7Prevoznici.Lanac(iz[2].Vrednost);
            CollectionAssert.AreEqual(new[] { "2178", "3212" }, l.Select(x => x.Uic).ToArray());
            Assert.AreEqual("2178", Cit7Prevoznici.SusedKp(l, false).Uic);
            Assert.IsNull(Cit7Prevoznici.SusedKp(l, true), "KP je poslednji");
            Assert.AreEqual("2178", Cit7Prevoznici.SusedKp(Cit7Prevoznici.Lanac(iz[0].Vrednost), false).Uic);
        }

        [TestMethod]
        public void B16_godina_i_broj_ugovora_nisu_prevoznik()
        {
            Assert.AreEqual(0, Cit7Prevoznici.Lanac("KP 2026, HŽ ZF 4305.01, SŽ ZF 4011.00").Count);
        }

        [TestMethod]
        public void B16_remove_bez_insert_se_ne_primenjuje_i_javlja()
        {
            var iz = Cit7Citac.Izmene("Field 10. Remove: SID\nField 4. Remove: STARI Insert: NOVI DOO, Novi Sad");
            Assert.AreEqual("10 (samo uklanjanje)", iz[0].Rubrika);
            Assert.AreEqual("NOVI DOO, Novi Sad", iz[1].Vrednost);
            StringAssert.Contains(UpisUBazu.NeprimenjenoCit7(new Cit7Zahtev { Izmene = iz }), "Box 10");
            StringAssert.Contains(UpisUBazu.NeprimenjenoCit7(new Cit7Zahtev { Izmene = Cit7Citac.Izmene(Cit7Revere) }), "GP Rail");
            Assert.IsNull(UpisUBazu.NeprimenjenoCit7(new Cit7Zahtev { Izmene = Cit7Citac.Izmene("Box 10: Sremska Mitrovica") }));
        }

        private static SpisakKola Spisak(int n, double? ukupnoTara, double tara = 20000)
        {
            var s = new SpisakKola { UkupnoTaraKg = ukupnoTara };
            for (int i = 0; i < n; i++) s.Kola.Add(new KolaNaSpisku { Broj = "k" + i, TaraKg = tara });
            return s;
        }

        [TestMethod]
        public void B16_kraci_spisak_istog_fajla_samo_kada_je_zatvoren_i_podskup()
        {
            string[] K(int n) => Enumerable.Range(0, n).Select(i => "k" + i).ToArray();
            Assert.IsTrue(UpisUBazu.SkracenaNovaVerzija(Spisak(24, 480000), K(24), K(28)), "281: 28 → 24 kola, zbir = Ukupno");
            Assert.IsFalse(UpisUBazu.SkracenaNovaVerzija(Spisak(24, 560000), K(24), K(28)), "zbir ne odgovara – strana nedostaje");
            Assert.IsFalse(UpisUBazu.SkracenaNovaVerzija(Spisak(24, null), K(24), K(28)), "nema reda Ukupno");
            Assert.IsFalse(UpisUBazu.SkracenaNovaVerzija(Spisak(10, 200000), K(10), K(28)), "manje od polovine");
            Assert.IsFalse(UpisUBazu.SkracenaNovaVerzija(Spisak(24, 480000), K(24), K(23).Concat(new[] { "x1", "x2", "x3" })), "nije podskup");
            var nep = Spisak(24, 480000); nep.Nepotpun = true;
            Assert.IsFalse(UpisUBazu.SkracenaNovaVerzija(nep, K(24), K(28)));
        }

        [TestMethod]
        public void B16_smer_spiska_po_drzavama()
        {
            Assert.AreEqual(2, UpisUBazu.SmerPoDrzavama(true, false), "Rimski Šančevi → Poggio Rusco = odlazak");
            Assert.AreEqual(1, UpisUBazu.SmerPoDrzavama(false, true));
            Assert.AreEqual(0, UpisUBazu.SmerPoDrzavama(false, false), "tranzit");
            Assert.AreEqual(0, UpisUBazu.SmerPoDrzavama(true, true), "domaći");
            Assert.AreEqual(0, UpisUBazu.SmerPoDrzavama(null, false));
        }

        // OCR tekst CIT-23 iz UID 5002 (Euro Gas, Subotica – Záhony): broj kola i mase u različitim redovima, mase u tonama na dve decimale
        private const string Cit23Cim5 = @"spisak_kola
SPISAK KOLA   CIT-23
Nachweisung/wagenliste
[Preuzimanje na prevoz,datum
fOtpravna stanica-Versnadbahnof   аа   ort, datum
SUBOTICA   ?   mjesec-dan-éas
jojujnastanıca-Besmmungsbahnof
Otpravijanie br-Versand Nr.
Zahony
[Prevozni put-Leitunasweae   |   |   LI   jj
via Subotica/Kelebija-Zahony
kupna   masa robe-Gesamt
[Carinjenje-Zollbehandiung
Posijalac-Absender
Euro Gas Subotica   Transfer-R, Zahony
[Masa robe   [Tara vagona   masa   jNapom
Naznacenje vrsto robe 7 br. Plombi   Ro   X   Bem.
[Br vagona   [Masse Lad   [Tare Wo.   eg
5 WAGEN   Bezeichnung des Gutes / Plomben Nr.   Brutto Wag,
jwajen nr.
Tee   (U |
jj   дег   ra 165,35   384,35
nah   219,00
23, UN 196   Smeëa gas   ugljovodonika prevedena u tečno
stanje n.d.n. (SMEŠA B), 2.1   43,50   32,70   76,20
3380 781 8411-0
Plombe:434761,434762,434763,434764, 434765,434766
23, UN 1965, Smeša gasovitih ugljovodonika prevedena u
3016-8   tečno stanje n.d.n. (SMEŠA B), 2.1   44,00   33,95   77,95
3780 781
Plombe : 434819,434820,434821,434822, 434823,434824
23, UN 1965, Smeëa gasovitih ugljovodonika prevedena u
3020-0   tečno stanje n.d.n. (SMEŠA B), 2.1   44,00   34,20   78,20
3780 781   434817,434818
Plombe : 434813,434814,434815,434816,
23, UN 1965, Smeëa gasovitih ugljovodonika prevedena u
tečno stanje n.d.n. (SMEŠA B), 2.1   44,00   32,20   76,20
3784 781 8491-4
Plombe : 434807,434808,434809,434810, 434811,434812
23, UN 1965, Smeša gasovitih ugljovodonika prevedena u
tečno stanje n.d.n. (SMEŠA B), 2.1   43,50   32,30   75,80
3784 781 8497-1
Plombe : 434771,434772,434773,434774, 434775,434776
Potpis-Unterschrift
Mesto i datum istavijanja
COsentena polja samo u kombinovanom prevozu
Ort und Datum der Ausstellung
Nur fuer den kombinirten Verkehr   Subotica 24.12.2026";
        private const string Cit23Cuv5 = @"spisak_kola
SPISAK KOLA
Nachweisung/wagenliste   CIT-23
[Otpravna stanica-Versnadbahnof   [Država-Land   'Stanica Bahnhof   Preuzimanje na prevoz,datum
SUBOTICA   |Ubemahme, ort, datum
|Upuina stanica Bestimmungsbahnof   j   mjesec-dan-êas
Zahony   Otpravijanje br-Versand Nr.
|Prevozni put-Leitunasweae
via Subotica/Kelebija-Zahony   ||   ||   ||   |   jj
[Posialac-Absender   jPjimatac-Empfänger   [Carinjenje-Zollbehandlung   IKupna neto masa robe-Cesamt nem
Euro Gas Subotica
Transfer-R, Zahony
Er   vagona   Naznatenje vrste robe jr. Plombi   x   [Masa robe   Tara vagona   masa   Napom
RID
7 WAGEN   Bezeichnung des Gutes / Plomben Nr.   [Masse Lad,   Tare wg.   |vag.   m.
No   jwagenn.
Brutto Wag.
j   Pratjjac   jjjj
j
0,00   218,75   0,00
3380 781 8119-9   33,05
3380 792 1217-5   30,00
3380 792 1236-5   29,95
3380 792 1274-5   31,75
3380 792 1385-0   31,35
3380 792 1408-0   31,25
3380 792 1456-9   31,40
Potpis-Unterschrift
jOsendena polja samo u kombinovanom prevozu   Mesto i datum istavijanja
jr fuer den kombinirten Verkehr   Ort und Datum der Ausstellung
Subotica 24.12.2026";

        [TestMethod]
        public void B14_spisak_u_tonama_pet_kola_zatvoren()
        {
            var t = TabelaKola.UTonama(Cit23Cim5);
            CollectionAssert.AreEqual(new[] { "338078184110", "378078130168", "378078130200", "378478184914", "378478184971" }, t.Kola.Select(k => k.Broj).ToArray());
            Assert.AreEqual(219000, t.Kola.Sum(k => k.NetoKg)); Assert.AreEqual(165350, t.Kola.Sum(k => k.TaraKg)); Assert.AreEqual(384350, t.Kola.Sum(k => k.BrutoKg));
            Assert.IsTrue(t.Zatvorena, t.Opis); Assert.AreEqual(5, t.OcekivanoKola);
            Assert.IsTrue(t.Kola.All(k => k.KemlerUn == "23/1965"));
            Assert.IsFalse(TabelaKola.UTonama(Cit23Cim5.Replace("5 WAGEN", "6 WAGEN")).Zatvorena, "na spisku piše 6 kola – jedna nedostaju");
        }

        [TestMethod]
        public void B14_spisak_praznih_u_tonama_sedam_kola()
        {
            var t = TabelaKola.UTonama(Cit23Cuv5);
            Assert.AreEqual(7, t.Kola.Count); Assert.AreEqual(218750, t.Kola.Sum(k => k.TaraKg)); Assert.IsTrue(t.Zatvorena, t.Opis);
            Assert.IsTrue(t.Kola.All(k => k.Prazna));
        }

        private static ListPosla List(string oznaka, int kola, bool prazna = false, string referenca = null, int otp = 463, int up = 1413, int? s1 = 1623, int? s3 = 365, int pos = 2655, int pri = 3584, string vrsta = "TRANZIT", int smer = 1, string kljuc = null, string voz = "")
        {
            var p = new PodaciPosla { Prazna = prazna, Obrazac = prazna ? "CUV" : "CIM", Smer = smer, VrstaLista = vrsta, KljucPosiljke = kljuc ?? "sadrzaj:" + oznaka, BrojVoza = voz };
            p.V["OtpravnaID"] = otp; p.V["UputnaID"] = up; p.V["Stanica1ID"] = s1; p.V["Stanica3ID"] = s3; p.V["PosiljalacID"] = pos; p.V["PrimalacID"] = pri; p.V["BrojKola1"] = kola; p.V["Referenca"] = referenca;
            return new ListPosla { P = p, Oznaka = oznaka, Fajl = oznaka + ".pdf" };
        }

        private static List<VozListova> Vozovi(params ListPosla[] l) { var v = UpisUBazu.Vozovi(l.ToList()); UpisUBazu.SpojiDeloveVoza(v); return v; }

        [TestMethod]
        public void B12_ugovor_razlika_jedne_cifre_je_jedan_voz()
        {
            Assert.IsTrue(UpisUBazu.UgovorKpJednaCifra("KP 052/26", "KP 042/26"));
            Assert.IsFalse(UpisUBazu.UgovorKpJednaCifra("KP 052/26", "KP 043/26"), "dve cifre");
            Assert.IsFalse(UpisUBazu.UgovorKpJednaCifra("268F", "269F"), "oznaka voza nije broj ugovora");
            Assert.IsFalse(UpisUBazu.UgovorKpJednaCifra("GG 058/26", "GG 059/26"));
            Assert.AreEqual(1, Vozovi(List("EXA 24499", 14, referenca: "KP 042/26"), List("EXA 24500", 15, referenca: "KP 052/26")).Count, "4975: 14 + 15 kola");
        }

        [TestMethod]
        public void B12_druga_relacija_partner_ili_duzina_ostaju_dva_voza()
        {
            var a = List("A", 14, referenca: "KP 042/26");
            Assert.AreEqual(2, Vozovi(a, List("B", 15, referenca: "KP 052/26", up: 999)).Count, "druga uputna");
            Assert.AreEqual(2, Vozovi(a, List("B", 15, referenca: "KP 052/26", pri: 77)).Count, "drugi primalac");
            Assert.AreEqual(2, Vozovi(a, List("B", 35, referenca: "KP 052/26")).Count, "49 kola su dva voza");
            Assert.AreEqual(2, Vozovi(List("A", 20, referenca: "268F", voz: "268F"), List("B", 20, referenca: "269F", voz: "269F")).Count, "šatlovi");
        }

        [TestMethod]
        public void B14_puna_i_prazna_kola_iste_relacije_su_jedan_voz()
        {
            ListPosla L(string o, int k, bool pr) => List(o, k, pr, otp: 328, up: 435, s1: null, s3: 329, pos: 1048, pri: 2499, vrsta: "ODLAZAK", smer: 2);
            foreach (var red in new[] { new[] { 0, 1, 2, 3 }, new[] { 3, 2, 1, 0 }, new[] { 2, 0, 3, 1 } })
            {
                var l = new[] { L("CIM 5", 5, false), L("CIM 9", 9, false), L("CUV 3", 3, true), L("CUV 5", 7, true) };
                var v = Vozovi(red.Select(i => l[i]).ToArray());
                Assert.AreEqual(1, v.Count, string.Join(",", red)); Assert.AreEqual(24, v[0].Listovi.Sum(x => x.BrojKola));
            }
            Assert.AreEqual(2, Vozovi(L("ex256", 20, true), L("263E", 20, true)).Count, "dva prazna sastava bez punih kola (pravilo 3.2 t. 10)");
        }

        [TestMethod]
        public void B14_dva_rida_i_rid_po_kolima()
        {
            Assert.AreEqual("23/1077, 23/1965", UpisUBazu.SpojiRid(new[] { "23/1077", "", "23/1965", "23/1077", "UN 1965" }));
            Assert.IsNull(UpisUBazu.SpojiRid(new[] { "", null }));
            var s1 = new SpisakKola(); s1.Kola.Add(new KolaNaSpisku { Broj = "338078184110" }); var s2 = new SpisakKola(); s2.Kola.Add(new KolaNaSpisku { Broj = "338078181199" });
            var r = UpisUBazu.RidKolaPoFajlu(new[] { ("a.pdf", "23/1965"), ("b.pdf", "23/1077") }, new[] { ("a.pdf", s1), ("b.pdf", s2) });
            Assert.AreEqual(2, r.Count); Assert.AreEqual("23/1965", r[0].rid); Assert.AreEqual("23/1077", r[1].rid);
        }

        [TestMethod]
        public void B14_broj_kola_sa_spiska_istog_fajla_uz_interno()
        {
            var l = List("CUV 5 vagona", 5, true); var s = TabelaKola.UTonama(Cit23Cuv5);
            var sp = new SpisakKola { UkupnoTaraKg = s.UkupnoTara }; sp.Kola.AddRange(s.Kola);
            var i = UpisUBazu.BrojKolaSaSpiskaFajla(new List<ListPosla> { l }, new[] { (l.Fajl, sp) });
            Assert.AreEqual(7, l.BrojKola); Assert.AreEqual(1, i.Count); StringAssert.Contains(i[0], "5");
        }

        [TestMethod]
        public void R_L664_broj_kola_lista_ostaje_kada_spisak_istog_fajla_nije_potvrdjen()
        {
            void Ostaje(int naListu, SpisakKola sp, string zasto)
            {
                var l = List("CIM CIT23 Voz 7", naListu, false);
                Assert.AreEqual(0, UpisUBazu.BrojKolaSaSpiskaFajla(new List<ListPosla> { l }, new[] { (l.Fajl, sp) }).Count, zasto);
                Assert.AreEqual(naListu, l.BrojKola, zasto);
            }
            Ostaje(25, Spisak(24, 480000), "2863: spisak je izgubio jedna kola (24 od 25), list je merodavan za broj");
            Ostaje(18, Spisak(28, null), "1703: 28 „kola“ sa skena bez potvrđenog zbira");
            Ostaje(18, Spisak(28, 360000), "zbir ne odgovara redu Ukupno");
            Ostaje(0, Spisak(28, 560000), "3803: list bez svog broja kola bi se u grupi sabrao sa kopijom istog lista (28 + 28)");
            var cim = List("CIM 9 vagona", 9, false); var cuv = List("CUV 3 vagona", 0, true);
            Assert.AreEqual(0, UpisUBazu.BrojKolaSaSpiskaFajla(new List<ListPosla> { cim, cuv }, new[] { (cuv.Fajl, Spisak(3, 60000)) }).Count);
            Assert.AreEqual(3, cuv.BrojKola, "5002: prazan list bez broja kola uz puna kola istog maila");
        }

        [TestMethod]
        public void B14_kemlerov_broj_iza_ladung_nije_neto()
        {
            var c = new CimList { R25 = new Masa { Tekst = "219.000,00", Ukupno = "219.000", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.9 }, R21 = new NaznacenjeRobe { Tekst = "5 NAPUNJENE CISTERNE, ROBA: 23, UN 1965\n5 BELADENE KESSELWAGEN , LADUNG: 23, UN 1965, 2.1", Status = StatusRubrike.Popunjeno } };
            Assert.AreEqual(219000, PosaoIzDokumenata.Mase(c).neto);
        }

        /// <summary>Čitanje jednog PDF-a bez API-ja i bez keša (Putanje: v382\\UID\\fajl).</summary>
        private static RezultatPriloga Citaj(string rel)
        {
            var put = Putanje.U(@"v382\" + rel);
            if (!System.IO.File.Exists(put)) Assert.Inconclusive("nema " + put);
            var st = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "v382_" + System.Guid.NewGuid().ToString("N"));
            var cfg = RegresijaTests.Cfg(st); cfg.KesFolder = System.IO.Path.Combine(st, "kes"); cfg.CitanjeApi = false; cfg.ApiKljuc = null; cfg.Konekcija = null; cfg.UpisUBazu = false;
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            try { using (var c = new LokalniCitac(cfg, null, pr.Kp)) return c.Procitaj(new Prilog { Naziv = System.IO.Path.GetFileName(put), Sadrzaj = System.IO.File.ReadAllBytes(put) }); }
            finally { try { if (System.IO.Directory.Exists(st)) System.IO.Directory.Delete(st, true); } catch (System.IO.IOException) { } }
        }

        [TestMethod]
        public void B1_M7_broji_samo_izvestaj_posiljaocu()
        {
            Merenje.Mail M(string vrsta, string klasa) => new Merenje.Mail { Dan = "2026-12-23", Kljuc = vrsta + klasa, O = new Newtonsoft.Json.Linq.JObject {
                ["odgovor"] = new Newtonsoft.Json.Linq.JArray(new Newtonsoft.Json.Linq.JObject { ["vrsta"] = vrsta }),
                ["klasifikacija"] = new Newtonsoft.Json.Linq.JObject { ["klase"] = new Newtonsoft.Json.Linq.JArray(new Newtonsoft.Json.Linq.JObject { ["klasa"] = klasa, ["sigurna"] = true }) } } };
            Assert.AreEqual(0, Merenje.NijeListM7(new[] { M("azurirano", "FAKTURA") }).Count, "INTERNO „Ažuriran posao“ ne ide pošiljaocu");
            Assert.AreEqual(1, Merenje.NijeListM7(new[] { M("izvestaj", "FAKTURA"), M("izvestaj", "CIM") }).Count);
        }

        [TestMethod]
        public void B11_strana_od_traka_slike_se_cita_cela()   // UID 4992: 38 slika širine 1654 px, bez teksta
        {
            var c = Citaj(@"4992\CIM EPAGRV729 S21 Eperjeske - Zmajevo.pdf").Dokumenti.SelectMany(d => d.Cim).Single();
            StringAssert.Contains(c.R1.Naziv, "UBM Grain"); StringAssert.Contains(c.R4.Naziv, "GRANARIA NET");
            Assert.AreEqual("72233049", c.R12.Tekst); Assert.AreEqual("1201", c.R24.Stavke.Single().Sifra);
            Assert.AreEqual("141911 5593 228120", c.R62.Stanica + " " + c.R62.Preduzece + " " + c.R62.Broj);
            Assert.AreEqual("2499950", c.R25.Ukupno); CollectionAssert.AreEqual(new[] { "1871540" }, c.R25.Pojedinacne);
        }

        [TestMethod]
        public void B13_nov_voz_u_staroj_niti()
        {
            Assert.IsTrue(UpisUBazu.NovVozUTekstu("Dear all,\n\nWe have new loaded train from Bosnia.\n\nETA Subotica: 27.12.2026. 02:00."));
            Assert.IsTrue(UpisUBazu.NovVozUTekstu("Imamo novi voz iz Lukavca, ETA sutra."));
            Assert.IsFalse(UpisUBazu.NovVozUTekstu("Any new info? ETA Subotica?"));
            Assert.IsFalse(UpisUBazu.NovVozUTekstu("The new ETA for the train is 14.12. 02:00."));
            // rečenica samo u citatu ranije poruke ne važi
            Assert.IsFalse(UpisUBazu.NovVozUTekstu("ok\n\nFrom: Plan\nSent: Monday, December 14, 2026 8:53 AM\nWe have new loaded train from Bosnia."));
            Assert.AreEqual(9431, UpisUBazu.IzaberiPosaoNovogVoza(new[] { 9431, 9431 }).id);
            Assert.IsNull(UpisUBazu.IzaberiPosaoNovogVoza(new int[0]).id);
            var vise = UpisUBazu.IzaberiPosaoNovogVoza(new[] { 9432, 9431 });
            Assert.IsNull(vise.id); StringAssert.Contains(vise.razlog, "9431, 9432");
        }

        private static ApiRubrika Ar(string v, double p) => new ApiRubrika { Vrednost = v, Citat = v, Pouzdanost = p };

        [TestMethod]
        public void B2_isti_broj_otpravljanja_iz_dva_citanja()   // UID 1726 „18663“
        {
            Assert.IsTrue(LokalniCitac.IstiBrojOtpravljanja(Ar("18663", 0.85), Ar("18663", 0.55)));
            Assert.IsFalse(LokalniCitac.IstiBrojOtpravljanja(Ar("18663", 0.60), Ar("18663", 0.55)), "nijedno nije sigurno");
            Assert.IsFalse(LokalniCitac.IstiBrojOtpravljanja(Ar("18663", 0.85), Ar("18668", 0.90)));
            var isto = Ar("18663", 0.85); Assert.IsFalse(LokalniCitac.IstiBrojOtpravljanja(isto, isto), "jedno čitanje nije potvrda samo sebi");
        }

        [TestMethod]
        public void B4_isti_tekst_iz_dva_citanja()   // UID 3617 r7
        {
            Assert.IsTrue(LokalniCitac.IstoCitanje(Ar("KP 3212 Kombinovani prevoz", 0.50), Ar("KP 3212 Kombinovani  prevoz", 0.45)));
            Assert.IsFalse(LokalniCitac.IstoCitanje(Ar("KP 3212 Kombinovani prevoz", 0.50), Ar("KP 3217 Kombinovani prevoz", 0.45)), "druga cifra");
            Assert.IsFalse(LokalniCitac.IstoCitanje(Ar("KP 3212 Kombinovani prevoz", 0.50), Ar("KP 3212 Kombinovani prevoz", 0.20)));
        }

        [TestMethod]
        public void B3_lazni_x_r23_samo_bez_rid_znaka_u_r21()   // UID 2638 str. 8, 1700
        {
            CimList C(string r21) { var c = new CimList(); c.R23.Tekst = "X"; c.R23.Status = StatusRubrike.Popunjeno; c.R21.Tekst = r21; return c; }
            var prazno = new ApiRubrika { Vrednost = "", Pouzdanost = 0.9 };
            Assert.IsTrue(LokalniCitac.LazniXr23(C("Mais lose 1005 90 00"), prazno));
            Assert.IsFalse(LokalniCitac.LazniXr23(C("RID UN 1965 HYDROCARBON GAS"), prazno));
            Assert.IsFalse(LokalniCitac.LazniXr23(C("23/1965 LPG"), prazno));
            Assert.IsFalse(LokalniCitac.LazniXr23(C("Mais lose"), new ApiRubrika { Vrednost = "", Pouzdanost = 0.6 }));
        }

        [TestMethod]
        public void B16_oznaka_voza_u_imenu_spiska_bira_posao()   // UID 4835: „wagon list 26G749.xlsx“ je otišao na posao voza 281E
        {
            var p = new[] { (1, "281E"), (2, "26G749"), (3, (string)null) };
            Assert.AreEqual(2, UpisUBazu.PosaoPoOznaciSpiska("wagon list 26G749.xlsx", p));
            Assert.IsNull(UpisUBazu.PosaoPoOznaciSpiska("wagon list ex26G749.xlsx", p));
            Assert.IsNull(UpisUBazu.PosaoPoOznaciSpiska("wagon list 26G749.xlsx", new[] { (1, "26G749"), (2, "26G749") }), "dva posla iste oznake");
            Assert.IsNull(UpisUBazu.PosaoPoOznaciSpiska("wagon list.xlsx", p));
        }

        [TestMethod]
        public void B14_red_ukupno_ne_vazi_za_deo_teretnice()
        {
            Assert.IsTrue(UpisUBazu.DeoTeretnice(12, 17)); Assert.IsFalse(UpisUBazu.DeoTeretnice(29, 0)); Assert.IsFalse(UpisUBazu.DeoTeretnice(29, 2));
        }

        [TestMethod]
        public void B6_mesto_predaje_nije_otpravna_i_broj_kola_iz_teksta()   // UID 3916, SURC017
        {
            const string telo = "Dear CER & KP,\r\n\r\nNext week we will have the next train to Surcin (SURC017):\r\n\r\nParameter: 36x 2axle HB wagons, max. 560 m\r\n\r\n"
                              + "ETA Sturovo\r\nFriday, 25.12.2026 at 18:00\r\nPKPC hand over to CER\r\nETA Subotica\r\nCER HU - ?\r\nCER hand over to KP\r\nETA Surcin\r\nKP - ?\r\n";
            CollectionAssert.AreEqual(new[] { "Sturovo", "Subotica" }, NajavaPosla.MestaPredaje(telo));
            Assert.AreEqual(36, NajavaPosla.KolaIzTeksta(telo));
            Assert.AreEqual(0, NajavaPosla.MestaPredaje("ETA Sturovo\r\n25.12.2026 18:00\r\nETA Subotica\r\n").Count);
            Assert.IsNull(NajavaPosla.KolaIzTeksta("dimensions 12 x 3 m, 2x locomotive"));
            Assert.IsNull(NajavaPosla.KolaIzTeksta("12x wagons and 24x wagons"), "dva broja – ne zna se koji");
        }

        [TestMethod]
        public void B16_najava_po_ispravljenom_listu()   // voz 306: posao ima Venezia (564), ispravljen list i najava Poggio Rusco (480)
        {
            var d = new System.DateTime(2026, 12, 26, 8, 0, 0);
            var o = new UpisUBazu.OdlukaNajave { Vrsta = "NEPOTPUN", Grupa = 2, Stanica2 = 296, Otpravna = 296, Uputna = 480 };
            var s = new StavkaNajave { BrojKola = 24, BrutoT = 2200m };
            UpisUBazu.KandidatGrupe K(int id, int kola, int dana) => new UpisUBazu.KandidatGrupe { Id = id, Grupa = 2, Stanica2 = 296, Uputna = 564, Kola = kola, Bruto = 2126.07m, Datum = d.AddDays(-dana) };
            int? Nadji(int ks, params UpisUBazu.KandidatGrupe[] k) => UpisUBazu.IzaberiPoIspravljenomListu(o, s, d, k, x => x, (j, g) => new List<int?> { ks });
            Assert.AreEqual(1, Nadji(480, K(1, 24, 2)));
            Assert.IsNull(Nadji(564, K(1, 24, 2)), "list ne nosi relaciju najave – drugi voz");
            Assert.IsNull(Nadji(480, K(1, 28, 2))); Assert.IsNull(Nadji(480, K(1, 24, 6)));
            Assert.IsNull(Nadji(480, K(1, 24, 2), K(2, 24, 1)), "dva kandidata");
        }

        [TestMethod]
        public void B5_klase_strana()
        {
            Assert.IsNotNull(LokalniCitac.PominjanjeNijeObrazac("DECLARATION AND CONFIRMATION\nWe acknowledge the accuracy of the data.\nOne copy each is attached to the consignment note"));
            Assert.IsNotNull(LokalniCitac.PominjanjeNijeObrazac("IZJAVA o ne tretiranju\nPoštovani,\nIzjavljujemo da merkantilna pšenica … Prilog: Specifikacija CIT23"));
            Assert.IsNotNull(LokalniCitac.PominjanjeNijeObrazac("1 Seul le destinataire est autorisé à donner de tels ordres – Nur der Empfänger ist ermächtigt"));
            Assert.IsNull(LokalniCitac.PominjanjeNijeObrazac("Ordre ultérieur – Nachträgliche Verfügung CIT 7\n1 Seul le destinataire est autorisé"), "sam CIT 7");
            Assert.IsNull(LokalniCitac.PominjanjeNijeObrazac("Spisak kola CIT 23"));
            string Kl(string t, string fajl = "a.pdf", string f = "sken") => Klasifikator.Oceni(new Klasifikator.Ulaz { Tekst = t, Zaglavlje = t.Length > 60 ? t.Substring(0, 60) : t, Fajl = fajl, Format = f }).Klasa;
            Assert.AreEqual("CARINSKI", Kl("_ A ЦАРИНАРНИЦА ИЗОЗАДРЕДИШТА ЈЕДИНТВЕНА APUHCKA ИСПРАВА ДЛАРАЦИЈА"));
            Assert.AreEqual("CARINSKI", Kl("СПЕЦИФИКАЦИЈА ААРИНАРНИЦА ИЗВОЗАОДРЕДИШТА || BOSUTA 1 ДЕКЛАРАЦИА"));
            Assert.AreEqual("SERTIFIKAT", Kl("nyilatkozat / Manufacturer’s Declaration … The country of origin … issuing the certificate of origin"));
            Assert.AreEqual("SLIKA", Kl("j jr ||", "35 80 4956 830-8.pdf")); Assert.AreEqual("OSTALO", Kl("j jr ||", "sken.pdf"));
            Assert.AreEqual("K200", Klasifikator.KlasaApiVrste("k200 form")); Assert.AreEqual("CIT23", Klasifikator.KlasaApiVrste("wagon list"));
            Assert.AreEqual("SPISAK_KOLA", UpisUBazu.TipZaBazu(new[] { new Dokument { Tip = TipDokumenta.Interni } }, "K200.pdf"));
            Assert.AreEqual("OSTALO", UpisUBazu.TipZaBazu(new[] { new Dokument { Tip = TipDokumenta.Interni } }, "obrazac.pdf"));
        }

        private const string NitS15 = "RE: Aviso next Surcin Train (SURC 016) + empty train S15";
        private const string Zaglavlje = "\nFrom: A B\nSent: Tuesday, December 22, 2026 8:04 PM\nTo: C\nSubject: RE: Aviso next Surcin Train (SURC 016) + empty train S15\n";

        [TestMethod]
        public void B7_poruka_u_niti_sa_dva_voza_ide_na_voz_o_kome_govori()
        {
            // UID 4759 / 4762: ETA bez oznake voza, odgovor na pitanje o praznom exSURC 015
            var pitanje = Zaglavlje + "Dear CER Team,\nDid you take over empty exSURC 015 set?\nWhat is updated ETA Sturovo?\n";
            Assert.AreEqual(('S', 15, true), CekajuciDogadjajiNiti.VozPoruke(NitS15, "Dear,\nPos Actual Soroksár\nETA Sturovo:23:30\n" + pitanje));
            Assert.AreEqual(('S', 15, true), CekajuciDogadjajiNiti.VozPoruke(NitS15, "Dear,\nETA Sturovo:23:00\n" + Zaglavlje + "Dear,\nETA Sturovo:23:30\n" + pitanje));
            Assert.AreEqual(('S', 16, false), CekajuciDogadjajiNiti.VozPoruke(NitS15, "Loaded SURC016 will arrive tomorrow.\n" + pitanje));
            Assert.IsNull(CekajuciDogadjajiNiti.VozPoruke(NitS15, "ETA Subotica: 21.12. (exchange S15 with loaded SURC016)\n" + pitanje), "oba voza u poruci");
            Assert.IsNull(CekajuciDogadjajiNiti.VozPoruke(NitS15, "ETA Subotica 12:00\n"), "nigde nije naveden voz");
            Assert.AreEqual(('S', 15, true), CekajuciDogadjajiNiti.VozPoruke("RE: S15 prazan", "ETA Subotica 12:00"));
            Assert.IsNull(CekajuciDogadjajiNiti.VozPoruke("RE: Aviso next Surcin Train (SURC016)", "ETA Subotica 12:00"));
            Assert.IsNull(CekajuciDogadjajiNiti.VozPoruke("Bor teretna - Subotica gr, prazan voz", "S15"));
            Assert.IsTrue(CekajuciDogadjajiNiti.IstaSerija("SURC015", ('S', 15, true)));
            Assert.IsFalse(CekajuciDogadjajiNiti.IstaSerija("SURC016", ('S', 15, true)));
            Assert.IsFalse(CekajuciDogadjajiNiti.IstaSerija("", ('S', 15, true)));
        }

        [TestMethod]
        public void Pregled_koda_nesiguran_dokaz_nije_dokaz()
        {
            var prazno = new ApiRubrika { Vrednost = "", Pouzdanost = 0.9 };
            var c = new CimList(); c.R23.Tekst = "X"; c.R23.Status = StatusRubrike.Popunjeno; c.R21.Tekst = ""; c.R21.Status = StatusRubrike.Popunjeno;
            Assert.IsFalse(LokalniCitac.LazniXr23(c, prazno), "nepročitana r21 – X za RID ostaje");
            // samo jedan broj po redu: dužina 14,04 bez zbira tare nije tara
            Assert.IsNull(TabelaKola.UTonama("Tara 23.5\n3380 7851 0011 14,04\n3380 7851 0029 14,04\nLänge gesamt 28,08"));
            Assert.IsTrue(UpisUBazu.RucniKljuc("rucno:20261224180000|ab12cd34")); Assert.IsFalse(UpisUBazu.RucniKljuc(null)); Assert.IsFalse(UpisUBazu.RucniKljuc("ref:284F|1|2"));
        }

        [TestMethod]
        public void N75_isti_K501_u_drugom_formatu_je_isti_posao_a_satl_nije()
        {
            IdentitetVoza Id(string fajl, int dan, int prvo = 0, int? uputna = 328)
            {
                var i = new IdentitetVoza { Otpravna = 285, Uputna = uputna, BrojKola = 14, Datum = new System.DateTime(2026, 11, 30).AddDays(dan) };
                for (var k = 0; k < 14; k++) i.Kola.Add((338047500000L + prvo + k).ToString());
                if (OceneIdentiteta.KljucFajla(fajl) is string kf) i.Fajlovi.Add(kf);
                return i;
            }
            var rtf = Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026..rtf", 0);
            Assert.IsTrue(OceneIdentiteta.Oceni(Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026..pdf", 23), rtf).Isti, "2407 / 9226");
            Assert.IsFalse(OceneIdentiteta.Oceni(Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-20.12.2026.pdf", 23), rtf).Isti, "drugi datum u imenu = drugi obrt šatla");
            Assert.IsFalse(OceneIdentiteta.Oceni(Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026.pdf", 23, 1), rtf).Isti, "nisu ista kola");
            Assert.IsFalse(OceneIdentiteta.Oceni(Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026.pdf", 23, 0, 329), rtf).Isti, "druga relacija");
            Assert.IsFalse(OceneIdentiteta.Oceni(Id("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026.pdf", 23), rtf, "ista kola su u međuvremenu u poslu 5000").Isti, "nov obrt između");
            Assert.IsNull(OceneIdentiteta.KljucFajla("CIM.pdf")); Assert.IsNull(OceneIdentiteta.KljucFajla("Specifikacija CIT23 kola.pdf"));
        }
    }
}
