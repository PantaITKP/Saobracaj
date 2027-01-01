using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// „Prebaci u JOBS“ (zahtev 005, 31.12.2026): pravila sastavljanja JOBS-a iz CIM posla (Saobracaj.Common.JobsIzTmp) bez baze – jedan CIM posao = jedan JOBS,
    /// pravac = deo puta KP grupe, stanice iz izbora dbo.Stanice, dopuna drugim pravcem popunjava samo prazna polja; i uslovi kartica Pripreme (zahtev 006).
    /// </summary>
    [TestClass]
    public class JobsIzTmpTests
    {
        private static IzborStanice Slot(string slot, int id, string opis, string koristi = "") => new IzborStanice { Slot = slot, ID = id, Opis = opis, Koristi = koristi };

        private static SifarnikNajave Sifarnik()
        {
            var s = new SifarnikNajave();
            foreach (int p in new[] { 1580, 1722, 3325, 3366 }) s.Partneri[p] = "Partner " + p;
            return s;
        }

        // uvoz pa izvoz: Subotica gr. (S1) → Novi Sad ranžirna (S2) → Šid gr. (S3)
        private static TmpPosaoZaNajavu Posao(string stanje1 = "STIGLA", string stanje2 = "STIGLA")
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 9001, Referenca = "HER-SAD86", VrstaPosla = "NEPOTPUN", StanjeGrupe1 = stanje1, StanjeGrupe2 = stanje2, Izvor = "Agent",
                PlatilacID = 1580, PreuzimaOdID = 1722, PredajeOperateruID = 3325, PredajePartneruID = 3366,
                OtpravnaID = 1442, UputnaID = 900, Stanica1ID = 329, Stanica2ID = 231, Stanica3ID = 382,
            };
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 1, Tip = "ETD", Vreme = new DateTime(2027, 1, 2, 8, 0, 0), Grupa = 2 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 2, Tip = "ETD", Vreme = new DateTime(2027, 1, 3, 9, 30, 0), Grupa = 2 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 3, Tip = "ETD", Vreme = new DateTime(2027, 1, 1, 1, 0, 0), Grupa = 1 });
            return p;
        }

        private static StaniceGrupe Grupa1() => new StaniceGrupe
        {
            Grupa = 1,
            Slotovi = { Slot(NajavaIzTmpStanice.Otpravna, 1451, "Wanne-Eickel"), Slot(NajavaIzTmpStanice.Stanica1, 328, "Subotica gr."), Slot(NajavaIzTmpStanice.Stanica2, 230, "Novi Sad Ranžirna") },
        };

        private static StaniceGrupe Grupa2() => new StaniceGrupe
        {
            Grupa = 2,
            Slotovi = { Slot(NajavaIzTmpStanice.Stanica2, 230, "Novi Sad Ranžirna"), Slot(NajavaIzTmpStanice.Stanica3, 381, "Šid gr."), Slot(NajavaIzTmpStanice.Uputna, 993, "Arifiye") },
        };

        private static PredlogNajave Najava(int nhm, decimal bruto, int kola, DateTime? primanje = null) => new PredlogNajave
        {
            RobaNHM = nhm, Tezina = bruto, NetoTezinaM = bruto - 300m, Duzina = 400m, BrojKola = kola, SerijaVagona = "Sg", OnBroj = "33/1202", RidBroj = "OM-1",
            TipPrevoza = NajavaIzTmp.TipUvozTranzitTovareno, PredvidjenoPrimanje = primanje ?? NajavaIzTmp.PrazanDatum,
        };

        [TestMethod]
        public void Pravac_stanice_su_deo_puta_KP_a_roba_iz_predloga_najave()
        {
            var p = Posao();
            var g1 = JobsIzTmp.Pravac(p, 1, Grupa1(), Najava(77, 1691.13m, 19, new DateTime(2027, 1, 1, 21, 0, 0)));
            Assert.AreEqual(328, g1.Od, "grupa 1 = Stanica 1 → Stanica 2");
            Assert.AreEqual(230, g1.Do);
            Assert.AreEqual(77, g1.Roba.NHM);
            Assert.AreEqual(1691.13m, g1.Roba.Bruto);
            Assert.AreEqual(19, g1.Roba.BrojKola);
            Assert.AreEqual("Sg", g1.Roba.SerijaKola);
            Assert.AreEqual("33/1202", g1.Roba.RIDBroj, "RID broj = Najava.OnBroj (kao prenos najave u JOBS)");
            Assert.AreEqual("OM-1", g1.Roba.OMBroj, "OM broj = Najava.RIDBroj");
            Assert.AreEqual(new DateTime(2027, 1, 1, 21, 0, 0), g1.Vreme, "grupa 1: predviđeno primanje");

            var g2 = JobsIzTmp.Pravac(p, 2, Grupa2(), Najava(0, 0m, 0));
            Assert.AreEqual(230, g2.Od, "grupa 2 = Stanica 2 → Stanica 3");
            Assert.AreEqual(381, g2.Do);
            Assert.IsNull(g2.Roba.NHM, "NHM 0 (nije pronađen) je prazno polje JOBS-a, ne 0");
            Assert.IsNull(g2.Roba.Bruto);
            Assert.AreEqual(new DateTime(2027, 1, 3, 9, 30, 0), g2.Vreme, "grupa 2: poslednji ETD grupe 2");
        }

        [TestMethod]
        public void Novi_JOBS_sa_dva_pravca()
        {
            var p = Posao();
            var s1 = Grupa1(); var s2 = Grupa2();
            var pravci = new List<PravacIzTmp> { JobsIzTmp.Pravac(p, 2, s2, Najava(88, 700m, 30)), JobsIzTmp.Pravac(p, 1, s1, Najava(77, 1691.13m, 19, new DateTime(2027, 1, 1, 21, 0, 0))) };
            var r = JobsIzTmp.Novi(p, Sifarnik(), pravci, new[] { s1, s2 });
            Assert.AreEqual(0, r.Greske.Count, string.Join("; ", r.Greske));
            Assert.AreEqual(328, r.Polja.Stanica1ID);
            Assert.AreEqual(230, r.Polja.Stanica2ID);
            Assert.AreEqual(381, r.Polja.Stanica3ID);
            Assert.AreEqual(77, r.Polja.Roba1.NHM, "pravac 1 = grupa 1 i kada je predata druga");
            Assert.AreEqual(88, r.Polja.Roba2.NHM);
            Assert.AreEqual(1, r.GrupaPravca[1]); Assert.AreEqual(2, r.GrupaPravca[2]);
            Assert.AreEqual(1580, r.Polja.PlatilacID);
            Assert.AreEqual(1722, r.Polja.PreuzimaOdID, "O4: preuzima od na prijemu pravca 1");
            Assert.AreEqual(3325, r.Polja.PredajeOperateruID, "O4: predaje operateru na predaji poslednjeg pravca");
            Assert.AreEqual(1451, r.Polja.OtpravnaID);
            Assert.AreEqual(993, r.Polja.UputnaID);
            Assert.AreEqual(new DateTime(2027, 1, 1, 21, 0, 0), r.Polja.ETD);
            Assert.AreEqual(NajavaIzTmp.TipUvozTranzitTovareno, r.Polja.TipPrevozaID);
            StringAssert.Contains(r.Polja.Napomena, "CIM posla 9001");
        }

        [TestMethod]
        public void Novi_JOBS_samo_dolazak_predaje_partneru_i_bez_stanice_2()
        {
            var p = Posao("STIGLA", "CEKA");
            var s1 = Grupa1();
            var r = JobsIzTmp.Novi(p, Sifarnik(), new[] { JobsIzTmp.Pravac(p, 1, s1, Najava(77, 100m, 5)) }, new[] { s1 });
            Assert.AreEqual(0, r.Greske.Count, string.Join("; ", r.Greske));
            Assert.AreEqual(328, r.Polja.Stanica1ID);
            Assert.IsNull(r.Polja.Stanica2ID, "jedan pravac: bez stanice 2");
            Assert.AreEqual(230, r.Polja.Stanica3ID);
            Assert.IsNull(r.Polja.Roba2);
            Assert.AreEqual(3366, r.Polja.PredajeOperateruID, "dolazak: KP predaje partneru (PredajePartneruID)");
        }

        [TestMethod]
        public void Bez_stanice_predaje_nema_JOBS_a()
        {
            var p = Posao("STIGLA", "CEKA");
            var s1 = Grupa1();
            s1.Slot(NajavaIzTmpStanice.Stanica2).ID = null;
            var r = JobsIzTmp.Novi(p, Sifarnik(), new[] { JobsIzTmp.Pravac(p, 1, s1, Najava(77, 100m, 5)) }, new[] { s1 });
            Assert.IsTrue(r.Greske.Any(x => x.Contains("stanica predaje (3)")), string.Join("; ", r.Greske));
        }

        [TestMethod]
        public void Partner_koji_ne_postoji_se_ne_upisuje()
        {
            var p = Posao();
            p.PlatilacID = 424242;
            var s1 = Grupa1();
            var r = JobsIzTmp.Novi(p, Sifarnik(), new[] { JobsIzTmp.Pravac(p, 1, s1, Najava(77, 100m, 5)) }, new[] { s1 });
            Assert.IsNull(r.Polja.PlatilacID);
            Assert.IsTrue(r.Napomene.Any(x => x.Contains("424242")));
        }

        [TestMethod]
        public void Dopuna_007_povratni_posao_na_pravac_2_JOBS_a_sa_jednim_pravcem()
        {
            var p = Posao("CEKA", "STIGLA");
            var postojeci = new JobsIzTmpPolja
            {
                PlatilacID = 1722, Stanica1ID = 328, Stanica3ID = 230, ETD = new DateTime(2027, 1, 1, 21, 0, 0), Napomena = "ručno",
                Roba1 = new RobaIzTmp { NHM = 77, Bruto = 1000m, BrojKola = 19 },
            };
            var s2 = Grupa2();
            var naPravac = new Dictionary<int, PravacIzTmp> { [2] = JobsIzTmp.Pravac(p, 2, s2, Najava(88, 700m, 30)) };
            var r = JobsIzTmp.NaPravce(p, Sifarnik(), postojeci, naPravac, new[] { s2 });
            Assert.AreEqual(0, r.Greske.Count, string.Join("; ", r.Greske));
            Assert.IsTrue(r.DodajePravac2, "JOBS dobija pravac 2");
            Assert.AreEqual(328, r.Polja.Stanica1ID);
            Assert.AreEqual(230, r.Polja.Stanica2ID, "stara stanica predaje postaje stanica 2");
            Assert.AreEqual(381, r.Polja.Stanica3ID);
            Assert.AreEqual(77, r.Polja.Roba1.NHM, "pravac 1 ostaje isti");
            Assert.AreEqual(1000m, r.Polja.Roba1.Bruto);
            Assert.AreEqual(88, r.Polja.Roba2.NHM);
            Assert.AreEqual(1722, r.Polja.PlatilacID, "popunjeno zaglavlje se ne menja");
            Assert.AreEqual("ručno", r.Polja.Napomena);
            Assert.AreEqual(3325, r.Polja.PredajeOperateruID, "prazno zaglavlje se popunjava");
            Assert.AreEqual(2, r.GrupaPravca[2]);
            Assert.IsTrue(r.Razlike.Any(x => x.Polje == "Stanica 2" && x.Staro == "" && x.Novo == "230"), string.Join(" | ", r.Razlike));
            Assert.IsFalse(r.Razlike.Any(x => x.Pravac == 1), "pravac 1 bez razlika");
        }

        [TestMethod]
        public void Dopuna_007_grupa_1_na_pravac_2_zamenjuje_samo_neprazno()
        {
            var p = Posao();
            var postojeci = new JobsIzTmpPolja
            {
                Stanica1ID = 381, Stanica2ID = 230, Stanica3ID = 328,
                Roba1 = new RobaIzTmp { NHM = 5, Bruto = 500m }, Roba2 = new RobaIzTmp { NHM = 88, Bruto = 700m, BrojKola = 30, SerijaKola = "Ea", OMBroj = "OM-staro" },
            };
            var s1 = Grupa1();
            var novi = JobsIzTmp.Pravac(p, 1, s1, Najava(77, 1691.13m, 19));
            novi.Roba.OMBroj = null;   // prazno iz CIM-a ne briše
            var r = JobsIzTmp.NaPravce(p, Sifarnik(), postojeci, new Dictionary<int, PravacIzTmp> { [2] = novi }, new[] { s1 });
            Assert.AreEqual(0, r.Greske.Count, string.Join("; ", r.Greske));
            Assert.IsFalse(r.DodajePravac2);
            Assert.AreEqual(1, r.GrupaPravca[2], "grupa 1 je na pravcu 2");
            Assert.AreEqual(230, r.Polja.Stanica2ID, "stanice se ne menjaju");
            Assert.AreEqual(328, r.Polja.Stanica3ID);
            Assert.AreEqual(500m, r.Polja.Roba1.Bruto, "pravac 1 se ne menja");
            Assert.AreEqual(77, r.Polja.Roba2.NHM);
            Assert.AreEqual(1691.13m, r.Polja.Roba2.Bruto);
            Assert.AreEqual(19, r.Polja.Roba2.BrojKola);
            Assert.AreEqual("Sg", r.Polja.Roba2.SerijaKola);
            Assert.AreEqual("OM-staro", r.Polja.Roba2.OMBroj, "prazna vrednost iz CIM-a ne briše postojeću");
            Assert.IsTrue(r.Razlike.Any(x => x.Pravac == 2 && x.Polje == "Bruto" && x.Staro == "700" && x.Novo == "1691.13"), string.Join(" | ", r.Razlike));
            Assert.IsTrue(r.Napomene.Any(x => x.Contains("druge stanice")), "CIM dolazak na pravac sa drugim stanicama – napomena");
        }

        [TestMethod]
        public void Dopuna_007_pravac_1_menja_bruto_i_kola_a_razlike_imaju_stare_vrednosti()
        {
            var p = Posao("STIGLA", "CEKA");
            var postojeci = new JobsIzTmpPolja { Stanica1ID = 328, Stanica3ID = 230, Roba1 = new RobaIzTmp { NHM = 77, Bruto = 1000m, BrojKola = 15 } };
            var s1 = Grupa1();
            var r = JobsIzTmp.NaPravce(p, Sifarnik(), postojeci, new Dictionary<int, PravacIzTmp> { [1] = JobsIzTmp.Pravac(p, 1, s1, Najava(77, 1691.13m, 19)) }, new[] { s1 });
            Assert.AreEqual(0, r.Greske.Count, string.Join("; ", r.Greske));
            Assert.AreEqual(1691.13m, r.Polja.Roba1.Bruto);
            Assert.AreEqual(19, r.Polja.Roba1.BrojKola);
            Assert.IsNull(r.Polja.Stanica2ID, "jedan pravac ostaje jedan");
            var bruto = r.Razlike.Single(x => x.Pravac == 1 && x.Polje == "Bruto");
            Assert.AreEqual("1000", bruto.Staro);
            Assert.AreEqual("Pravac 1 · Bruto: 1000 → 1691.13", bruto.ToString());
            Assert.IsTrue(r.Razlike.Any(x => x.Pravac == 1 && x.Polje == "Broj kola" && x.Staro == "15" && x.Novo == "19"));
            Assert.IsFalse(r.Razlike.Any(x => x.Polje == "NHM"), "ista vrednost nije razlika");
        }

        [TestMethod]
        public void Kandidati_007_po_jacini()
        {
            var cim = new CimZaKandidate { PlatilacID = 1580, ETD = new DateTime(2027, 1, 5) };
            cim.BrojeviKola.Add("338548502107"); cim.Reference.Add("HER-SAD86"); cim.Relacije.Add(Tuple.Create(230, 381));
            var kola = new KandidatJobs { ID = 1 }; kola.BrojeviKola.Add("338548502107");
            var refer = new KandidatJobs { ID = 2 }; refer.Reference.Add("her-sad86");
            var povratak = new KandidatJobs { ID = 3, Stanica1ID = 381, Stanica3ID = 230 };
            var platilac = new KandidatJobs { ID = 4, PlatilacID = 1580, ETD = new DateTime(2027, 1, 10) };
            var daleko = new KandidatJobs { ID = 5, PlatilacID = 1580, ETD = new DateTime(2027, 2, 10) };
            var sve = new KandidatJobs { ID = 6, PlatilacID = 1580, ETD = new DateTime(2027, 1, 4), Stanica1ID = 328, Stanica2ID = 230, Stanica3ID = 381 };
            sve.BrojeviKola.Add("338548502107"); sve.Reference.Add("HER-SAD86");
            var l = KandidatiJobs.Oceni(new[] { platilac, povratak, refer, kola, daleko, sve }, cim);
            CollectionAssert.AreEqual(new[] { 6, 2, 1, 3, 4 }, l.Select(x => x.ID).ToArray(), "najjači prvi; bez znaka se ne predlaže");
            StringAssert.Contains(string.Join("; ", povratak.Zasto), "obrnut smer");
            StringAssert.Contains(string.Join("; ", sve.Zasto), "iste stanice");
            Assert.AreEqual(KandidatiJobs.Jak * 2 + KandidatiJobs.Srednji + KandidatiJobs.Slab, sve.Bodovi);
        }

        [TestMethod]
        public void Pripremi_stanice_obavezne_su_stanice_JOBS_a_i_teretnice()
        {
            var p = Posao();
            p.VrstaPosla = "TRANZIT";
            var st = new StaniceGrupe
            {
                Grupa = 1,
                Slotovi =
                {
                    Slot(NajavaIzTmpStanice.Otpravna, 1451, "Wanne-Eickel", "najava Otpravna"), Slot(NajavaIzTmpStanice.Stanica1, 328, "Subotica gr.", "najava Otpravna granična"),
                    Slot(NajavaIzTmpStanice.Stanica3, 381, "Šid gr.", "najava Uputna granična"), Slot(NajavaIzTmpStanice.Uputna, 993, "Arifiye", "najava Uputna, teretnica Uvozna"),
                },
            };
            JobsIzTmp.PripremiStanice(p, 1, Sifarnik(), st, true, true);
            Assert.IsTrue(st.Slot(NajavaIzTmpStanice.Stanica1).Obavezna, "stanica preuzimanja");
            Assert.IsTrue(st.Slot(NajavaIzTmpStanice.Stanica3).Obavezna, "stanica predaje");
            Assert.IsFalse(st.Slot(NajavaIzTmpStanice.Otpravna).Obavezna, "otpravna lista – samo najava");
            Assert.IsTrue(st.Slot(NajavaIzTmpStanice.Uputna).Obavezna, "uputna lista – i teretnica");
            StringAssert.Contains(st.Slot(NajavaIzTmpStanice.Stanica1).Koristi, JobsIzTmp.NatpisS1);
            StringAssert.Contains(st.Slot(NajavaIzTmpStanice.Stanica3).Koristi, JobsIzTmp.NatpisS3);
        }

        [TestMethod]
        public void Kartice_Pripreme_uslovi()
        {
            Assert.AreEqual("j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL AND j.OpJobsID IS NULL AND j.PripojenPoslu IS NULL", TmpJobsUpiti.UslovZaPrebacivanje(true, true, true));
            Assert.AreEqual("j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL", TmpJobsUpiti.UslovZaPrebacivanje(true, false, false), "bez OP_931 i OP_090");
            Assert.AreEqual("t.TeretnicaID IS NULL AND ISNULL(t.Zamenjena, 0) = 0", TmpJobsUpiti.UslovTeretniceZaPrebacivanje(true));
            string sql = TmpJobsUpiti.ListaJobs(true, true, true, true, true, true, TmpJobsUpiti.UslovSaGreskom);
            StringAssert.Contains(sql, "AND (j.ImaGreske = 1) ORDER BY j.ID DESC");
            Assert.IsFalse(TmpJobsUpiti.ListaJobs(true, true, true, true, true, true).Contains("ImaGreske = 1"), "bez uslova lista je ista kao ranije");
            StringAssert.StartsWith(Saobracaj.Common.NT.TmpNtUpiti.BrojRedova, "SELECT COUNT(*) AS n\nFROM planiranje.tmpNTPosiljka p");
            Assert.IsFalse(Saobracaj.Common.NT.TmpNtUpiti.BrojRedova.Contains("ORDER BY"));
        }
    }
}
