using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.4.0 – grupa „Stanice“: A14 (samo „u.m. Y“ = stanica), A16 (testovi utovarnog mesta 3.3.14.1), A12 (granični prelazi), A11 (predlog platioca).</summary>
    [TestClass]
    public class V340StaniceTests
    {
        internal static Poklapanje Pk()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 381, Opis = "Šid", Drzava = "SRB", Kod = "16513" });
            s.Stanice.Add(new StanicaZapis { Id = 1572, Opis = "Kukujevci", Drzava = "SRB", Kod = "16512" });
            s.Stanice.Add(new StanicaZapis { Id = 301, Opis = "Ruma", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 324, Opis = "Stara Pazova", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 311, Opis = "Sombor", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 67, Opis = "Bukovački salaši", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 231, Opis = "Novi Sad ranžirna", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 2, Opis = "Beograd ranžirna", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 1859, Opis = "Ostružnica", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 91, Opis = "Vreoci", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 194, Opis = "Lazarevac", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 150, Opis = "Kraljevo", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 151, Opis = "Valjevo", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 50, Opis = "Dimitrovgrad gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 270, Opis = "Prigrevica", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 230, Opis = "Novi Sad", Drzava = "SRB", Kod = "16808" });
            s.Stanice.Add(new StanicaZapis { Id = 296, Opis = "Rimski Šančevi", Drzava = "SRB", Kod = "23001" });
            return new Poklapanje(s.Pripremi());
        }

        [TestMethod, TestCategory("V340")]
        public void RL540_3212_utovarni_kolosek_drugi_X_nije_stanica_posla()
        {
            // posao 3212: r16 „Novi Sad (utovarni kol. Rimski Sancevi)“, šifra r16 = 72 23001 (Rimski Šančevi = 296 = otpravna i Stanica2). X (Novi Sad 230) nije stanica posla →
            // utovarno mesto se ne upisuje (zaštita cbe8ee6); bez provere X parser daje Novi Sad + u.m. Rimski Šančevi.
            Assert.IsNull(PosaoIzDokumenata.UtovarnoMestoPravca(Pk(), new List<int?> { 296, 1151 }, ("r16", "Novi Sad (utovarni kol. Rimski Sancevi), Srbija")));
            var n = PosaoIzDokumenata.UtovarnoMestoPravca(Pk(), ("r16", "Novi Sad (utovarni kol. Rimski Sancevi), Srbija"));
            Assert.AreEqual(230, n?.XId); Assert.AreEqual(296, n?.Mesto?.Id);
        }

        // ------------------------------------------------------------------ A16 (R-L540): parser „X (u.m. Y)“ – 16 primera iz 3.3.14.1

        [TestMethod, TestCategory("V340")]
        public void RL540_A16_parovi_utovarnog_mesta_oblici()
        {
            (string x, string y, bool um) Jedan(string t, bool strogo = false)
            {
                var l = PosaoIzDokumenata.ParoviUtovarnogMesta(t, strogo);
                Assert.IsTrue(l.Count >= 1, "nema para: " + t);
                return l[0];
            }
            var a = Jedan("SID (U.M. KUKUJEVCI)");                              // 1 X (u.m. Y)
            Assert.AreEqual("SID", a.x); Assert.AreEqual("KUKUJEVCI", a.y); Assert.IsTrue(a.um);
            var b = Jedan("RUMA (U M STARA PAZOVA)");                           // 2 X (U M Y)
            Assert.AreEqual("RUMA", b.x); Assert.AreEqual("STARA PAZOVA", b.y); Assert.IsTrue(b.um);
            var c = Jedan("Ruma u.m. Stara Pazova");                            // 3 X u.m. Y
            Assert.AreEqual("Ruma", c.x); Assert.AreEqual("Stara Pazova", c.y);
            var d = Jedan("Sombor um Bukovački Salaši");                        // 4 X um Y (rubrika lista)
            Assert.AreEqual("Sombor", d.x); Assert.AreEqual("Bukovački Salaši", d.y);
            var e = Jedan("Sid (utovarno mesto Kukujevci)");                    // 5 X (utovarno mesto Y)
            Assert.AreEqual("Sid", e.x); Assert.AreEqual("Kukujevci", e.y); Assert.IsTrue(e.um);
            var f = Jedan("Beograd Ranžirna (Ostružnica)");                     // 6 X (Y) – bez „u.m.“
            Assert.AreEqual("Ostružnica", f.y); Assert.IsFalse(f.um);
            var g = Jedan("Шид (у.м. Кукујевци)");                              // 7 ćirilica
            Assert.AreEqual("Кукујевци", g.y); Assert.IsTrue(g.um);
            var h = Jedan("NOVI SAD RANZIRNA (U.M. LUKA)");                     // 8 Y van šifarnika
            Assert.AreEqual("LUKA", h.y);
            var i = Jedan("u.m. Kukujevci");                                     // 9 samo „u.m. Y“
            Assert.AreEqual("", i.x); Assert.AreEqual("Kukujevci", i.y);
            Assert.AreEqual(0, PosaoIzDokumenata.ParoviUtovarnogMesta("Kukujevci", false).Count);   // 10 samo „Kukujevci“
            // 11 „um 10 Uhr“ u tekstu maila (nemačko „um“) nije u.m.
            Assert.AreEqual(0, PosaoIzDokumenata.ParoviUtovarnogMesta("Der Zug kommt um 10 Uhr in Sid an", true).Count(z => z.um));
            Assert.AreEqual(0, PosaoIzDokumenata.ParoviUtovarnogMesta("Der Zug kommt um Kukujevci", true).Count, "„um“ bez tačke u tekstu maila se ne prihvata");
        }

        [TestMethod, TestCategory("V340")]
        public void RL540_A16_utovarno_mesto_pravca_16_primera()
        {
            var pk = Pk();
            PosaoIzDokumenata.UtovarnoMestoNalaz U(string t, ICollection<int?> sx = null, string rub = "r16") => PosaoIzDokumenata.UtovarnoMestoPravca(pk, sx, (rub, t));

            var n1 = U("SID (U.M. KUKUJEVCI)");                                  // 1729 / 1852
            Assert.AreEqual(1572, n1.Mesto?.Id); Assert.AreEqual(381, n1.XId); Assert.IsFalse(n1.BezStanice);
            var n2 = U("RUMA (U M STARA PAZOVA)");                               // 1730 / 3211
            Assert.AreEqual(324, n2.Mesto?.Id); Assert.AreEqual(301, n2.XId);
            var n3 = U("Ruma u.m. Stara Pazova");
            Assert.AreEqual(324, n3.Mesto?.Id); Assert.AreEqual(301, n3.XId);
            var n4 = U("Sombor um Bukovački Salaši");                            // 264F
            Assert.AreEqual(67, n4.Mesto?.Id); Assert.AreEqual(311, n4.XId);
            var n5 = U("Sid (utovarno mesto Kukujevci)");
            Assert.AreEqual(1572, n5.Mesto?.Id); Assert.AreEqual(381, n5.XId);
            var n6 = U("Beograd Ranžirna (Ostružnica)");                         // X (Y) – stanica u Srbiji
            Assert.AreEqual(1859, n6.Mesto?.Id); Assert.IsFalse(n6.SaUm);
            var n7 = U("NOVI SAD RANZIRNA (U.M. LUKA)");                         // 2295 – tekst
            Assert.IsNull(n7.Mesto); Assert.AreEqual("LUKA", n7.Y); Assert.AreEqual(231, n7.XId);
            Assert.IsNull(U("Kukujevci"), "samo stanica – nema utovarnog mesta");
            Assert.IsNull(U("Kraljevo-Valjevo (Dimitrovgrad gr.)"), "granični prelaz u zagradi nije utovarno mesto (4050)");
            Assert.IsNull(U("Der Zug kommt um 10 Uhr", null, "tekst maila"), "„um 10 Uhr“ nije u.m.");
            Assert.IsNull(U("Sombor (prazna kola)"), "X (Y) – Y mora biti stanica u Srbiji");
            // X mora biti stanica posla (cbe8ee6: spisak voza 271 „Rovigo-Sid (um Kukujevci)“ vezan za posao Prigrevice)
            Assert.IsNull(U("Rovigo-Sid (um Kukujevci)", new List<int?> { 270 }));
            Assert.AreEqual(1572, U("Rovigo-Sid (um Kukujevci)", new List<int?> { 381 })?.Mesto?.Id);
            // ime fajla spiska (UID 1077)
            Assert.AreEqual(1572, U("1.64-276F-2026_SID (u.m. KUKUJEVCI) 287", null, "ime fajla")?.Mesto?.Id);
            // 6309 „npe803 - Vreoci (utovarne Lazerevac)“
            var n15 = U("npe803 - Vreoci (utovarne Lazerevac)");
            Assert.AreEqual(91, n15.XId); Assert.AreEqual(194, n15.Mesto?.Id);
            // samo „u.m. Y“ – nalaz bez stanice ispred (A14 odlučuje šta se upisuje)
            var n16 = U("u.m. Kukujevci");
            Assert.IsTrue(n16.BezStanice); Assert.AreEqual(1572, n16.Mesto?.Id);
        }

        // ------------------------------------------------------------------ A14 (R-L541): samo „u.m. Y“ → Y je stanica pravca, utovarno mesto prazno (odluka 16.12. t. 9)

        [TestMethod, TestCategory("V340")]
        public void RL541_A14_samo_um_Y_je_stanica_pravca_bez_utovarnog_mesta()
        {
            var pk = Pk();
            var um = PosaoIzDokumenata.UtovarnoMestoPravca(pk, ("naslov maila", "JCI i CIM za voz 264, u.m. Bukovački Salaši - San Martin"));
            Assert.IsTrue(um.BezStanice);
            var p = new PodaciPosla();
            var st2 = PosaoIzDokumenata.PostaviUtovarnoMesto(p, um, "a.pdf");
            Assert.AreEqual(67, st2?.Id, "Y je stanica pravca");
            Assert.IsFalse(p.V.ContainsKey("UtovarnoMestoID") && p.V["UtovarnoMestoID"] != null, "utovarno mesto ostaje prazno");
            Assert.IsFalse(p.V.ContainsKey("UtovarnoMestoTekst") && p.V["UtovarnoMestoTekst"] != null);
            Assert.AreEqual(67, p.V["Stanica2ID"]);
            // odlazak (r16 Sombor): Stanica2 = Y, otpravna ostaje sa lista
            var otp = pk.Stanica("Sombor", null, null, false, new[] { "SRB" });
            PosaoIzDokumenata.PrimeniSmer(p, true, false, otp, null, st2, "a.pdf");
            Assert.AreEqual(67, p.V["Stanica2ID"]);
            // dolazak (r10 Sombor): Stanica2 = Y (ne uputna)
            var p2 = new PodaciPosla();
            var st2b = PosaoIzDokumenata.PostaviUtovarnoMesto(p2, um, "a.pdf");
            PosaoIzDokumenata.PrimeniSmer(p2, false, true, null, otp, st2b, "a.pdf");
            Assert.AreEqual(67, p2.V["Stanica2ID"], "dolazak: Stanica2 = Y");
            Assert.IsTrue(p2.Napomene.Concat(p2.Interno).Any(x => x.Contains("u.m. Bukovački Salaši")), "napomena o odluci");
        }

        [TestMethod, TestCategory("V340")]
        public void RL541_A14_samo_um_Y_van_sifarnika_nista_i_INTERNO()
        {
            var pk = Pk();
            var um = PosaoIzDokumenata.UtovarnoMestoPravca(pk, ("r16", "u.m. Luka"));
            Assert.IsTrue(um.BezStanice); Assert.IsNull(um.Mesto);
            var p = new PodaciPosla();
            Assert.IsNull(PosaoIzDokumenata.PostaviUtovarnoMesto(p, um, "a.pdf"));
            Assert.IsFalse(p.V.ContainsKey("UtovarnoMestoTekst") && p.V["UtovarnoMestoTekst"] != null);
            Assert.IsFalse(p.V.ContainsKey("Stanica2ID") && p.V["Stanica2ID"] != null);
            Assert.IsTrue(p.Interno.Any(x => x.Contains("Luka")));
        }

        // ------------------------------------------------------------------ R-L542 (P3 iz 3.3.14.1, posao 3211, UID 1856): OCR „RUMA (U M STARA PAZOVA}“ – otpravna = X (Ruma)

        [TestMethod, TestCategory("V340")]
        public void RL542_3211_otpravna_je_X_i_kada_OCR_zatvara_zagradu_viticastom()
        {
            var su = PosaoIzDokumenata.StanicaSaUm("j RUMA (U M STARA PAZOVA} Srbija Pr\nj 1");
            Assert.IsTrue(su.HasValue, "„}“ umesto „)“ (OCR)");
            Assert.AreEqual("STARA PAZOVA", su.Value.um);
            var pk = Pk();
            var staraPazova = pk.Stanica("Stara Pazova", null, null, false, new[] { "SRB" });
            Assert.AreEqual(324, staraPazova.Id);
            var p = new PodaciPosla();
            var g = PosaoIzDokumenata.GlavnaStanicaPreUm(pk, staraPazova, "j RUMA (U M STARA PAZOVA} Srbija Pr\nj 1", "SRB", p, "Otpravna");
            Assert.AreEqual(301, g.Id, "otpravna = Ruma (X), kao 1730 (P3 → A)");
        }

        // ------------------------------------------------------------------ A12 (R-L543): granica iz relacije po tabeli graničnih prelaza (odluka 16.12. t. 7)

        private static Poklapanje PkGranice()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 329, Opis = "Subotica gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 365, Opis = "Horgos gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 52, Opis = "Bogojevo gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 382, Opis = "Sid gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 802, Opis = "Vrbnica gr.", Drzava = "SRB", Granicna = true });
            s.Stanice.Add(new StanicaZapis { Id = 900, Opis = "Budapest Ferencvaros", Drzava = "HU" });
            s.Stanice.Add(new StanicaZapis { Id = 901, Opis = "Vukovar", Drzava = "HR" });
            s.Stanice.Add(new StanicaZapis { Id = 902, Opis = "Verona", Drzava = "IT" });
            s.Stanice.Add(new StanicaZapis { Id = 903, Opis = "Bar", Drzava = "MNE" });
            s.Stanice.Add(new StanicaZapis { Id = 225, Opis = "Nis", Drzava = "SRB" });
            return new Poklapanje(s.Pripremi());
        }

        private static PodaciPosla Granica(Poklapanje pk, string vrsta, int? otp, int? up)
        {
            var p = new PodaciPosla { VrstaLista = vrsta };
            p.Postavi("OtpravnaID", otp, "r16", "r16"); p.Postavi("UputnaID", up, "r10", "r10");
            PosaoIzDokumenata.ProveriGranice(p, pk, new Model.CimList(), "a.pdf");
            return p;
        }

        [TestMethod, TestCategory("V340")]
        public void RL543_A12_granica_iz_relacije_samo_jedan_kandidat()
        {
            var pk = PkGranice();
            try
            {
                Pravila.GranicniPrelazi.Osvezi(new List<Pravila.GranicniPrelazi.Prelaz>
                {
                    new Pravila.GranicniPrelazi.Prelaz { StanicaId = 329, Naziv = "Subotica gr.", Zemlja = "HU", Poslova = 11 },
                    new Pravila.GranicniPrelazi.Prelaz { StanicaId = 365, Naziv = "Horgos gr.", Zemlja = "HU", Poslova = 0 },
                    new Pravila.GranicniPrelazi.Prelaz { StanicaId = 52, Naziv = "Bogojevo gr.", Zemlja = "HR", Poslova = 3 },
                    new Pravila.GranicniPrelazi.Prelaz { StanicaId = 382, Naziv = "Sid gr.", Zemlja = "HR", Poslova = 2 },
                    new Pravila.GranicniPrelazi.Prelaz { StanicaId = 802, Naziv = "Vrbnica gr.", Zemlja = "MNE", Poslova = 5 },
                });
                // dolazak iz HU bez r13/r57 → Subotica gr. (jedini sa poslovima) + INTERNO
                var d = Granica(pk, "DOLAZAK", 900, 225);
                Assert.AreEqual(329, d.V["Stanica1ID"]);
                Assert.IsTrue(d.Interno.Any(x => x.Contains("granica izvedena iz relacije")));
                // odlazak u MNE → Vrbnica (jedini prelaz)
                Assert.AreEqual(802, Granica(pk, "ODLAZAK", 225, 903).V["Stanica3ID"]);
                // HR – dva prelaza sa poslovima → ništa + INTERNO sa kandidatima
                var h = Granica(pk, "DOLAZAK", 901, 225);
                Assert.IsNull(h.V["Stanica1ID"]);
                Assert.IsTrue(h.Interno.Any(x => x.Contains("više kandidata") && x.Contains("Bogojevo")));
                // IT nije susedna zemlja → ništa (kao do sada)
                Assert.IsNull(Granica(pk, "DOLAZAK", 902, 225).V["Stanica1ID"]);
                // tranzit HU → MNE: obe granice
                var t = Granica(pk, "TRANZIT", 900, 903);
                Assert.AreEqual(329, t.V["Stanica1ID"]); Assert.AreEqual(802, t.V["Stanica3ID"]);
            }
            finally { Pravila.GranicniPrelazi.Osvezi(); }
        }

        [TestMethod, TestCategory("V340")]
        public void RL543_A12_fajl_granicnih_prelaza_iz_izlaza()
        {
            Pravila.GranicniPrelazi.Osvezi();
            Assert.IsTrue(System.IO.File.Exists(Pravila.GranicniPrelazi.FajlPrelaza), "pravila\\granicni_prelazi.csv se kopira u izlaz");
            Assert.AreEqual(329, Pravila.GranicniPrelazi.ZaZemlju("HU").prelaz?.StanicaId);
            Assert.AreEqual(94, Pravila.GranicniPrelazi.ZaZemlju("RO").prelaz?.StanicaId);
            Assert.AreEqual(119, Pravila.GranicniPrelazi.ZaZemlju("BG").prelaz?.StanicaId);
            Assert.AreEqual(274, Pravila.GranicniPrelazi.ZaZemlju("MK").prelaz?.StanicaId);
            Assert.AreEqual(802, Pravila.GranicniPrelazi.ZaZemlju("ME").prelaz?.StanicaId);
            Assert.AreEqual(1623, Pravila.GranicniPrelazi.ZaZemlju("BiH").prelaz?.StanicaId);
            Assert.IsNull(Pravila.GranicniPrelazi.ZaZemlju("IT").prelaz);
            Assert.IsNull(Pravila.GranicniPrelazi.ZaZemlju("SRB").prelaz);
        }

        // ------------------------------------------------------------------ A11 (R-L544): platilac – samo predlog (PRAZNO_KANDIDAT), bez upisa PlatilacID

        [TestMethod, TestCategory("V340")]
        public void RL544_A11_predlog_platioca_redosled_i_oblik()
        {
            // 3702 (SBGT26_SRB05, Kaliningrad → …): najave istog pošiljaoca i primaoca – 2251 (11×); korisnik upisao 2251
            var t = UpisUBazu.PredlogPlatioca(new[]
            {
                (3, "najave pošiljalac+primalac", 2251, "PANSPED CG", 11),
                (6, "najave pošiljalac", 2251, "PANSPED CG", 11),
                (6, "najave pošiljalac", 1857, "EUROLOGSYSTEM DOO", 3),
                (6, "najave pošiljalac", 1, "KOMBINOVANI PREVOZ d.o.o.", 40),
            });
            StringAssert.StartsWith(t, "2251 PANSPED CG (predlog: najave pošiljalac+primalac 11×) 0.70");
            Assert.IsFalse(t.Contains("KOMBINOVANI"), "KP (PaSifra 1) nije kandidat za platioca");
            Assert.AreEqual(2, t.Split(';').Length, "isti platilac samo jednom");
            // jači izvor ima prednost i kada je ređi (2452: raniji posao istog pošiljaoca 1584 ispred najava)
            var t2 = UpisUBazu.PredlogPlatioca(new[] { (6, "najave pošiljalac", 2251, "PANSPED CG", 30), (2, "posao pošiljalac+primalac", 1584, "FEREST RAIL SpA", 1) });
            StringAssert.StartsWith(t2, "1584 FEREST RAIL SpA");
            Assert.IsNull(UpisUBazu.PredlogPlatioca(new (int, string, int, string, int)[0]));
            // oblik se poklapa sa PRAZNO_KANDIDAT (C6, 3.3.13): red istorije sa kandidatima
            var po = new PoljePorekla { Kolona = "PlatilacID", Vrednost = null, Rubrika = "r7", Kandidati = t + "; platilac za deonicu KP nije pronađen u r7" };
            StringAssert.StartsWith(UpisUBazu.PraznoKandidat(po), "PRAZNO_KANDIDAT: PlatilacID prazno – kandidati: 2251 PANSPED CG");
        }

        [TestMethod, TestCategory("V340")]
        public void RL544_A11_serija_reference_i_KP_greska()
        {
            Assert.AreEqual("Budamar Coal", UpisUBazu.SerijaReference("Budamar Coal 15"));
            Assert.AreEqual("Budamar Coal", UpisUBazu.SerijaReference("Budamar Coal 19"));
            Assert.IsNull(UpisUBazu.SerijaReference("54F"), "broj voza nije serija");
            Assert.IsNull(UpisUBazu.SerijaReference("KP 42/26"), "prekratko / ugovor – samo tačna referenca");
            Assert.IsNull(UpisUBazu.SerijaReference(""));
            // KP-greška (KP7-NIJE-PLATILAC) ne dobija predlog (odluka 1.12. – platilac se bira ručno)
            Assert.IsFalse(UpisUBazu.PlatilacZaPredlog(new PoljePorekla { Kolona = "PlatilacID", Kandidati = "KP (UIC 3212) naveden kao platilac za deonicu kroz Srbiju – greška dokumenta (KP7-NIJE-PLATILAC); platilac se bira ručno" }));
            Assert.IsTrue(UpisUBazu.PlatilacZaPredlog(new PoljePorekla { Kolona = "PlatilacID", Kandidati = "platilac za deonicu KP nije pronađen u r7" }));
            Assert.IsFalse(UpisUBazu.PlatilacZaPredlog(new PoljePorekla { Kolona = "PlatilacID", Vrednost = 2251 }), "upisan platilac");
            Assert.IsFalse(UpisUBazu.PlatilacZaPredlog(new PoljePorekla { Kolona = "PrimalacID", Kandidati = "x" }));
        }

        [TestMethod, TestCategory("V340")]
        public void RL541_A14_X_um_Y_i_dalje_utovarno_mesto()
        {
            var pk = Pk();
            var um = PosaoIzDokumenata.UtovarnoMestoPravca(pk, ("r16", "RUMA (U M STARA PAZOVA)"));
            var p = new PodaciPosla();
            Assert.IsNull(PosaoIzDokumenata.PostaviUtovarnoMesto(p, um, "a.pdf"), "X (u.m. Y) – stanica je X (određuje je r16), ne Y");
            Assert.AreEqual(324, p.V["UtovarnoMestoID"]);
            Assert.IsFalse(p.V.ContainsKey("Stanica2ID"));
        }
    }
}
