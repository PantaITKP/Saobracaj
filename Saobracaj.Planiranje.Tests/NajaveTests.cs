using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v5, odeljak 2: „Plan iz najave“.
    [TestClass]
    public class NajaveTests
    {
        private static readonly DateTime Sada = Svet.Sada;

        // 1, 2 = Srbija; 3 = duplikat stanice 2; 50 = strana, van mreže; 60 = granica; 99 = „Nema“; 70 = Srbija, nije u planiranju.
        internal static Dictionary<int, StanicaNajave> Stanice()
        {
            return new[]
            {
                new StanicaNajave { ID = 1, Naziv = "Šid", PlanID = 1, PlanDrzava = "SRB" }, new StanicaNajave { ID = 2, Naziv = "Bor teretna", PlanID = 2, PlanDrzava = "SRB" }, new StanicaNajave { ID = 3, Naziv = "Bor", PlanID = 2, PlanDrzava = "SRB" },
                new StanicaNajave { ID = 50, Naziv = "Villa Opicina", Drzava = "ITA" }, new StanicaNajave { ID = 60, Naziv = "Šid gr.", PlanID = 6, PlanDrzava = "SRB" }, new StanicaNajave { ID = 99, Naziv = "Nema ", PlanID = 9 }, new StanicaNajave { ID = 70, Naziv = "Kolosek", Drzava = "RS" }
            }.ToDictionary(s => s.ID);
        }

        internal static NajavaTmp Najava(int id = 261001, int status = 1)
        {
            return new NajavaTmp { ID = id, Status = status, StatusOpis = "Status " + status, Otpravna = 1, Uputna = 2, Bruto = 1500, Neto = 1000, Duzina = 400, BrojKola = 20, Serija = "Ea ", Tovareno = true, ImaNhm = true, ImaPlatioca = true, Primanje = Sada.AddHours(3), Uneto = Sada.AddDays(-1) };
        }

        private static List<PrevozPosla> Prevozi(out List<PrevozPosla> van, out ZbirNajava z, params NajavaTmp[] n) { return TmpNajave.Prevozi(n, Stanice(), Sada, Sada.AddDays(-15), Sada.AddHours(24), new TmpParametri(), out van, out z); }
        private static PrevozPosla Jedan(NajavaTmp n) { return TmpNajave.Jedan(n, Stanice(), Sada, new TmpParametri()); }

        [TestMethod]
        public void Status_odlucuje_da_li_najava_ulazi_u_plan()
        {
            List<PrevozPosla> van;
            ZbirNajava z;
            NajavaTmp predata = Najava(261020);
            predata.StvarnaPredaja = Sada.AddHours(-1);
            List<PrevozPosla> l = Prevozi(out van, out z, Enumerable.Range(1, 9).Select(s => Najava(261000 + s, s)).Concat(new[] { predata }).ToArray());
            CollectionAssert.AreEqual(new[] { 261001, 261002, 261003, 261004 }, l.Select(x => x.JobID).OrderBy(x => x).ToArray());
            CollectionAssert.AreEqual(new[] { 261005, 261006, 261009 }, van.Select(x => x.JobID).OrderBy(x => x).ToArray());
            Assert.IsTrue(van.All(x => x.VanPlana == "status „" + x.Stanje + "“"));
            Assert.AreEqual(7, z.Ukupno);
            Assert.AreEqual(4, z.Ulazi);
            Assert.AreEqual(3, z.Status);
        }

        [TestMethod]
        public void Strana_stanica_se_zamenjuje_granicom_samo_kad_je_granica_upisana()
        {
            NajavaTmp n = Najava();
            n.Otpravna = 50;
            n.OtpravnaGr = 60;
            Assert.AreEqual(6, Jedan(n).OdID);
            foreach (int? g in new int?[] { null, 0, 99 })
            {
                n.OtpravnaGr = g;
                PrevozPosla x = Jedan(n);
                Assert.IsNull(x.OdID);
                CollectionAssert.AreEqual(new[] { "otpravna nije u planiranju" }, x.Nedostaje);
                Assert.IsTrue(x.Napomene.Any(s => s.Contains("Villa Opicina")));
            }
            // Domaća stanica ostaje i kad je granica upisana, i kad nije u planiranju.
            n.Otpravna = 1;
            n.OtpravnaGr = 60;
            Assert.AreEqual(1, Jedan(n).OdID);
            n.Otpravna = 70;
            CollectionAssert.AreEqual(new[] { "otpravna nije u planiranju" }, Jedan(n).Nedostaje);
        }

        [TestMethod]
        public void Duplikat_stanice_ide_na_glavnu_a_iste_stanice_ne_ulaze_u_plan()
        {
            NajavaTmp n = Najava();
            n.Uputna = 3;
            Assert.AreEqual(2, Jedan(n).DoID);
            n.Otpravna = 2;
            StringAssert.StartsWith(Jedan(n).Nedostaje.Single(), "različite stanice");
            foreach (int? prazna in new int?[] { null, 0, 99 })
            {
                n.Uputna = prazna;
                CollectionAssert.AreEqual(new[] { "uputna stanica" }, Jedan(n).Nedostaje);
            }
        }

        [TestMethod]
        public void Najava_bez_vremena_ulazi_po_datumu_unosa_kao_posao_bez_vremena()
        {
            List<PrevozPosla> van;
            ZbirNajava z;
            NajavaTmp a = Najava(261001), b = Najava(261002), c = Najava(261003);
            a.Primanje = b.Primanje = c.Primanje = null;
            b.Uneto = Sada.AddDays(-16);
            c.Uneto = null;
            List<PrevozPosla> l = Prevozi(out van, out z, a, b, c);
            Assert.AreEqual(261001, l.Single().JobID);
            Assert.IsNull(l[0].Merodavno);
            Assert.IsNull(l[0].RaspolozivOd);
        }

        [TestMethod]
        public void Primanje_van_perioda_ne_ulazi_osim_kad_kola_stoje_u_Srbiji()
        {
            Func<int, double, bool> uPeriodu = (status, h) => { NajavaTmp n = Najava(261001, status); n.Primanje = Sada.AddHours(h); return TmpNajave.UPeriodu(n, Sada.AddDays(-15), Sada.AddHours(24)); };
            Assert.IsTrue(uPeriodu(1, 23));
            Assert.IsFalse(uPeriodu(1, 25));
            Assert.IsFalse(uPeriodu(1, -24 * 16));
            Assert.IsTrue(uPeriodu(4, -24 * 60));
            Assert.IsFalse(uPeriodu(4, 25));
        }

        [TestMethod]
        public void Kola_su_spremna_od_primanja_a_nepokrenuta_odmah()
        {
            Assert.AreEqual(Sada.AddHours(3), Jedan(Najava()).RaspolozivOd);
            Assert.IsNull(Jedan(Najava(261001, 4)).RaspolozivOd);
            NajavaTmp n = Najava();
            n.Primanje = Sada.AddHours(-1);
            Assert.IsNull(Jedan(n).RaspolozivOd);
            Assert.AreEqual(Sada.AddHours(-1), Jedan(n).Merodavno);
        }

        [TestMethod]
        public void Masa_koja_nije_verovatna_ne_ulazi_i_pokazuje_oba_broja()
        {
            NajavaTmp n = Najava(261528);
            n.Bruto = 7.2m;
            n.BrojKola = 30;
            PrevozPosla x = Jedan(n);
            Assert.IsFalse(x.Spreman);
            Assert.AreEqual(0, x.Nedostaje.Count);
            StringAssert.Contains(x.Provera, 7.2m.ToString("0.##") + " t za 30 kola");
            Assert.AreEqual(7.2m, x.BrutoT, "masa se ne ispravlja");
            // Zglobna kola: 1198,66 t u 10 kola je stvarna najava.
            n.Bruto = 1198.66m;
            n.BrojKola = 10;
            Assert.IsTrue(Jedan(n).Spreman);
            n.BrojKola = 3;
            Assert.IsFalse(Jedan(n).Spreman);
        }

        [TestMethod]
        public void Bez_mase_i_broja_kola_ne_ulazi_a_bez_robe_i_platioca_ulazi_uz_napomenu()
        {
            List<PrevozPosla> van;
            ZbirNajava z;
            NajavaTmp a = Najava(261001), b = Najava(261002);
            a.Bruto = 0;
            a.BrojKola = null;
            b.ImaNhm = b.ImaPlatioca = false;
            List<PrevozPosla> l = Prevozi(out van, out z, a, b);
            CollectionAssert.AreEqual(new[] { "masa", "broj kola" }, l.Single(x => x.JobID == 261001).Nedostaje);
            PrevozPosla y = l.Single(x => x.JobID == 261002);
            Assert.IsTrue(y.Spreman);
            Assert.AreEqual(2, y.Napomene.Count);
            Assert.AreEqual(1, z.BezPodataka);
            Assert.AreEqual(1, z.Fali["masa"]);
            StringAssert.Contains(z.Opis(), "u računu 1");
        }

        [TestMethod]
        public void Tovareno_se_cita_iz_neta_a_polje_samo_kad_neta_nema()
        {
            Func<decimal?, bool?, bool?> t = (neto, polje) => { NajavaTmp n = Najava(); n.Bruto = 400; n.Neto = neto; n.Tovareno = polje; return Jedan(n).Tovareno; };
            Assert.AreEqual(true, t(1000, false));
            Assert.AreEqual(false, t(0.01m, true));
            Assert.AreEqual(true, t(0, true));
            Assert.AreEqual(false, t(null, false));
            NajavaTmp teska = Najava(261855);
            teska.Neto = 0;
            teska.Tovareno = false;
            teska.Bruto = 2500;
            teska.BrojKola = 31;
            Assert.AreEqual(true, Jedan(teska).Tovareno, "80 t po kolima nisu prazna kola");
            teska.Serija = "Lok";
            Assert.AreEqual(false, Jedan(teska).Tovareno);
        }

        [TestMethod]
        public void Broj_u_tekstu_su_cetiri_cifre_a_ceo_broj_kad_se_ponavljaju()
        {
            List<PrevozPosla> van;
            ZbirNajava z;
            List<PrevozPosla> l = Prevozi(out van, out z, Najava(261001), Najava(251001), Najava(260045));
            Assert.AreEqual("0045,251001,261001", string.Join(",", l.Select(x => x.Oznaka).OrderBy(x => x, StringComparer.Ordinal)));
            Assert.IsTrue(l.All(x => x.Prikaz == x.JobID.ToString()));
        }

        [TestMethod]
        public void Kasnija_predaja_je_upozorenje_a_vreme_ostaje()
        {
            Svet s = new Svet().Pruga(1, true, 60, 1, 2);
            s.U.Izvor = IzvorPlana.Najava;
            s.Lok(1, Svet.Serija(185, true, 2000), 1);
            s.Masinovodja(1, 1);
            s.U.StaniceNajava = Stanice();
            NajavaTmp n = Najava();
            n.Primanje = Sada.AddHours(-2);
            n.Predaja = Sada.AddMinutes(10);
            s.U.Najave.Add(n);
            s.U.PostaviPeriod(24);
            PlanTmp p = s.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 261001).Single();
            Assert.IsTrue(z.Upozorenja.Any(x => x.StartsWith("Predviđena predaja je")), string.Join("; ", z.Upozorenja));
            Assert.AreEqual(1, p.Mere.Isplanirano);
            Assert.AreEqual("", Svet.Krsenja(p));
            StringAssert.Contains(new TmpTekst(p, x => "S" + x, x => "S" + x).Sve(), "20 Ea tov. (ID 1001)");
            // Predaja pre primanja nije rok nego pogrešan podatak.
            n.Predaja = Sada.AddHours(-3);
            Assert.IsNull(Jedan(n).Rok);
        }

        [TestMethod]
        public void Najava_bez_podataka_je_u_problemima_sa_razlogom()
        {
            Svet s = new Svet().Pruga(1, true, 60, 1, 2);
            s.U.Izvor = IzvorPlana.Najava;
            s.Lok(1, Svet.Serija(185, true, 2000), 1);
            s.U.StaniceNajava = Stanice();
            NajavaTmp a = Najava(261001), b = Najava(261002);
            a.Bruto = null;
            b.Bruto = 7;
            s.U.Najave.AddRange(new[] { a, b });
            s.U.PostaviPeriod(24);
            PlanTmp p = s.Plan();
            Assert.AreEqual(RazlogNeisplaniranog.Podaci, p.Problemi.Single(x => x.JobID == 261001).Razlog);
            Assert.AreEqual(RazlogNeisplaniranog.ProveritiMasu, p.Problemi.Single(x => x.JobID == 261002).Razlog);
            Assert.IsTrue(p.Problemi.Where(x => x.JobID.HasValue).All(x => x.Izvor == IzvorPlana.Najava));
        }

        [TestMethod]
        public void Izmenjena_najava_menja_otisak()
        {
            NajavaTmp n = Najava();
            string o = Jedan(n).Otisak();
            n.Bruto = 1600;
            Assert.AreNotEqual(o, Jedan(n).Otisak());
        }
    }
}
