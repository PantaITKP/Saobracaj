using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v6, odeljak 2: odakle je masa voza u planu iz teksta i šta se sa njom računa.
    [TestClass]
    public class MasaOperatikaTests
    {
        private const int A = 185681;

        private static Svet Mreza(int dozvoljeno = 2000)
        {
            var s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5);
            s.U.Izvor = IzvorPlana.Operatika;
            s.U.Parametri.Vrednosti["RACUN_MAX_S"] = 3;
            s.Lok(A, Svet.Serija(1, true, dozvoljeno), 1);
            return s;
        }

        private static NajavaTmp Naj(int id, int od, int doS, decimal? bruto, int kola = 20, bool tov = true, int status = 1)
        {
            return new NajavaTmp { ID = id, Status = status, StatusOpis = status == 7 ? "Predato" : "Najava", Otpravna = od, Uputna = doS, BrojKola = kola, Serija = "Ea", Bruto = bruto, Neto = tov ? bruto / 2 : 0, Tovareno = tov, Duzina = 280, ImaNhm = true, ImaPlatioca = true, Primanje = Svet.Sada.AddHours(-1), StvarnaPredaja = status == 7 ? Svet.Sada.AddDays(-20) : (DateTime?)null };
        }

        private static PregledOperatike P(Svet s, string tekst, IspravkaTeksta[] isp, params NajavaTmp[] najave)
        {
            var u = new SifarnikOperatike { Lokomotive = s.U.Lokomotive, Najave = najave.ToList(), Parametri = s.U.Parametri };
            foreach (KeyValuePair<int, string> x in s.U.Kontekst.NaziviStanica) { u.Stanice.Add(new StanicaTeksta { ID = x.Key, Naziv = x.Value, UMrezi = true }); u.StaniceNajava[x.Key] = new StanicaNajave { ID = x.Key, Naziv = x.Value, Drzava = "SRB", PlanID = x.Key, PlanDrzava = "SRB" }; }
            PregledOperatike r = TmpOperatika.Procitaj(tekst, Svet.Sada, u, isp ?? new IspravkaTeksta[0]);
            s.U.PostaviTekst(r);
            return r;
        }

        private static MasaVoza M(string tekst, params NajavaTmp[] najave) { return Masa(P(Mreza(), tekst, null, najave)); }
        private static MasaVoza Masa(PregledOperatike r) { return r.Zadaci.First(z => z.Vrsta == VrstaZadatka.Prevoz).Masa; }
        private static string Opis(MasaVoza m) { return (m.Izvor ?? "-") + " " + m.Kratko + ": " + m.Opis; }
        private static string Voz(string kola, string id = "ID 1001") { return "185.681 – Iz #1 prevlači " + kola + " (" + id + ") do #3."; }
        private static IspravkaTeksta[] Rucno(MasaVoza m, string t) { return new[] { new IspravkaTeksta { Vrsta = VrstaIspravke.Masa, Kljuc = m.Kljuc, Vrednost = t } }; }
        private static List<PorukaTeksta> Poruke(PregledOperatike r) { return r.Zadaci.SelectMany(z => z.Poruke).ToList(); }

        // 1. i 6. redosled izvora i opis
        [TestMethod]
        public void Tekst_pa_najava_pa_nije_poznata()
        {
            NajavaTmp n = Naj(261001, 1, 3, 1600);
            Assert.AreEqual("TEKST 1450 t: iz teksta", Opis(M(Voz("20 Ea tov. 1.450 t"), n)));
            Assert.AreEqual("NAJAVA 1600 t: najava 261001", Opis(M(Voz("20 Ea tov."), n)));
            Assert.AreEqual("- nije poznata: za ID 1001 nema najave", Opis(M(Voz("20 Ea tov."))));
            Assert.AreEqual("- nije poznata: u najavi 261001 nema mase", Opis(M(Voz("20 Ea tov."), Naj(261001, 1, 3, null))));
            Assert.AreEqual("- nije poznata: voz nema ID", Opis(M("185.681 – Iz #1 prevlači 20 Ea tov. do #3.")));
        }

        // 2. srazmerno broju kola
        [TestMethod]
        public void Drugi_broj_kola_daje_srazmernu_masu()
        {
            NajavaTmp n = Naj(261001, 1, 3, 1200, 24);
            Assert.AreEqual("NAJAVA 900 t: najava 261001, srazmerno, 18 od 24 kola", Opis(M(Voz("18 Ea tov."), n)));
            Assert.AreEqual("NAJAVA 1200 t: najava 261001", Opis(M(Voz("24 Ea tov."), n)));
            // Broj kola u najavi nije poznat: nema prema čemu da se deli.
            n.BrojKola = null;
            Assert.IsFalse(M(Voz("18 Ea tov."), n).Opis.Contains("srazmerno"));
            // Masa iz teksta se ne preračunava.
            Assert.AreEqual(1000, M(Voz("18 Ea tov. 1.000 t"), Naj(261001, 1, 3, 1200, 24)).T);
        }

        // 3. tovarena / prazna
        [TestMethod]
        public void Neslaganje_tov_i_praz_ne_uzima_masu_i_trazi_proveru()
        {
            Svet s = Mreza();
            PregledOperatike r = P(s, Voz("20 Ea praz."), null, Naj(261001, 1, 3, 1600));
            Assert.AreEqual("- nije poznata: najava 261001 je tovarena, a u tekstu piše praz.", Opis(Masa(r)));
            Assert.IsTrue(Poruke(r).Any(p => p.Tekst.Contains("tovaren")), string.Join(" | ", Poruke(r).Select(p => p.Tekst)));
            Assert.AreEqual("- nije poznata: najava 261001 je prazna, a u tekstu piše tov.", Opis(M(Voz("20 Ea tov."), Naj(261001, 1, 3, 440, tov: false))));
            Assert.AreEqual(440, M(Voz("20 Ea praz."), Naj(261001, 1, 3, 440, tov: false)).T);
            Assert.AreEqual(450, M(Voz("20 Ea praz. 450 t"), Naj(261001, 1, 3, 1600)).T, "masa iz teksta važi i tada");
        }

        // 4. više najava u istom vozu
        [TestMethod]
        public void Vise_ID_jeva_se_sabira_a_kad_jedna_fali_je_najmanje()
        {
            NajavaTmp a = Naj(261571, 1, 3, 700, 10), b = Naj(261591, 1, 3, 500, 10);
            MasaVoza m = M(Voz("20 Ea tov.", "ID 1571/1591"), a, b);
            Assert.AreEqual("NAJAVA 1200 t: najave 261571 + 261591", Opis(m));
            CollectionAssert.AreEquivalent(new decimal?[] { 700, 500 }, m.Po.Values.ToArray());
            Svet s = Mreza();
            PregledOperatike r = P(s, Voz("20 Ea tov.", "ID 1571/1591"), null, a);
            m = Masa(r);
            Assert.IsNull(m.T, "vučna moć se ne proverava na nepotpunoj masi");
            Assert.AreEqual("najmanje 700 t", m.Kratko);
            StringAssert.Contains(m.Opis, "1591");
            PlanTmp p = s.Planer().IzTeksta(r, null);
            Assert.IsNull(p.Zadaci.Single(z => z.Vrsta == VrstaZadatka.Prevoz).MasaT);
        }

        // 5. predata najava
        [TestMethod]
        public void Predata_najava_daje_masu_tek_posle_potvrde()
        {
            NajavaTmp n = Naj(261001, 1, 3, 1600, status: 7);
            PregledOperatike r = P(Mreza(), Voz("20 Ea tov."), null, n);
            StringAssert.Contains(Opis(Masa(r)), "najava 261001 je predata i nije potvrđeno da je to ta");
            Assert.IsNull(Masa(r).T);
            PorukaTeksta p = Poruke(r).First(x => x.Trazi && x.Izbori.Count > 0);
            Assert.AreEqual("NAJAVA 1600 t: najava 261001", Opis(Masa(P(Mreza(), Voz("20 Ea tov."), new[] { p.Izbori[0].Ispravka }, n))), p.Tekst);
        }

        // 6. ručni upis ima prednost i važi i kad se isti tekst ponovo nalepi
        [TestMethod]
        public void Rucni_upis_ima_prednost_i_pamti_se()
        {
            NajavaTmp n = Naj(261001, 1, 3, 1600);
            foreach (string kola in new[] { "20 Ea tov.", "20 Ea tov. 1.450 t" })
            {
                MasaVoza m = M(Voz(kola), n);
                Assert.AreEqual("RUCNO 1300 t: upisano ručno", Opis(Masa(P(Mreza(), Voz(kola), Rucno(m, "1.300"), n))));
                // Red ispred u tekstu ne menja ključ.
                PregledOperatike r = P(Mreza(), "185.681 – Iz #1 ide reži do #2. Iz #2 ide reži do #1. Iz #1 prevlači " + kola + " (ID 1001) do #3.", Rucno(m, "1300"), n);
                Assert.AreEqual(1300, Masa(r).T);
            }
            MasaVoza bez = M("185.681 – Iz #1 prevlači 20 Ea tov. do #3.");
            Assert.AreEqual(900, Masa(P(Mreza(), "185.681 – Iz #1 prevlači 20 Ea tov. do #3.", Rucno(bez, "900"))).T, "i voz bez ID-a prima ručnu masu");
        }

        // Masa napisana ili upisana na jednom delu puta važi za isti voz i na sledećem, a u zbiru je jedan voz.
        [TestMethod]
        public void Ista_masa_vazi_na_svim_delovima_puta()
        {
            const string t = "185.681 – Iz #1 prevlači 20 Ea tov. 1.450 t (ID 1001) do #2. Iz #2 prevlači 20 Ea tov. (ID 1001) do #4.";
            Svet s = Mreza();
            PregledOperatike r = P(s, t, null, Naj(261001, 1, 4, 1600));
            Assert.AreEqual("1450 1450", string.Join(" ", r.Zadaci.Select(z => z.Masa.T)));
            ZbirOperatike q = TmpRasporedTeksta.Zbir(s.Planer().IzTeksta(r, null));
            Assert.AreEqual("1 0 0 0", q.MasaTekst + " " + q.MasaNajava + " " + q.MasaRucno + " " + q.BezMase);
        }

        // 7. vučna moć, brzina i trajanje
        [TestMethod]
        public void Poznata_masa_ulazi_u_vucnu_moc_a_nepoznata_ostavlja_voz()
        {
            foreach (var x in new[] { Tuple.Create("1.450 t", false), Tuple.Create("2.600 t", true), Tuple.Create("", false) })
            {
                Svet s = Mreza();
                PlanTmp p = s.Planer().IzTeksta(P(s, Voz("20 Ea tov. " + x.Item1), null), null);
                ZadatakPlana z = p.Zadaci.Single(q => q.Vrsta == VrstaZadatka.Prevoz);
                Assert.AreEqual(3, z.DoID, "voz ostaje u planu: " + Svet.Opis(p));
                string poruke = string.Join(" | ", p.Problemi.Select(q => q.Razlog + ": " + q.Opis));
                if (x.Item1 == "") { Assert.IsNull(z.MasaT); StringAssert.Contains(z.MasaOpis, "Masa nije proverena"); }
                else Assert.AreEqual(x.Item1 == "1.450 t" ? 1450m : 2600m, z.MasaT);
                Assert.AreEqual(x.Item2, z.MasaT.HasValue && z.DozvoljenaT.HasValue && z.MasaT > z.DozvoljenaT, poruke);
                if (x.Item2) Assert.IsTrue(p.Problemi.Any(q => q.Opis.Contains("2600") || q.Opis.Contains("2.600")), "preko dozvoljene mase se vidi: " + poruke);
            }
        }

        [TestMethod]
        public void Teska_masa_usporava_voz()
        {
            Func<string, double> trajanje = t =>
            {
                Svet s = Mreza();
                SerijaLok l = s.U.Lokomotive[0].Serija;
                l.Tablica.Clear();
                foreach (var x in new[] { Tuple.Create(20, 2000), Tuple.Create(40, 1200), Tuple.Create(60, 600) }) l.Tablica.Add(new TackaTablice { TipTablice = "7b", UsponPromil = 30, BrzinaKmh = x.Item1, OpterecenjeT = x.Item2 });
                ZadatakPlana z = s.Planer().IzTeksta(P(s, Voz("20 Ea tov. " + t), null), null).Zadaci.Single(q => q.Vrsta == VrstaZadatka.Prevoz);
                return (z.Dolazak - z.Polazak).TotalMinutes;
            };
            double lak = trajanje("500 t"), tezak = trajanje("1.900 t");
            Assert.IsTrue(tezak > lak * 1.2, "500 t " + lak + " min, 1.900 t " + tezak + " min");
        }

        // 8. zbir plana
        [TestMethod]
        public void Zbir_broji_vozove_po_izvoru_mase()
        {
            const string t = "185.681 – Iz #1 prevlači 20 Ea tov. 1.450 t (ID 1001) do #2. Iz #2 prevlači 20 Ea tov. (ID 1002) do #3. Iz #3 prevlači 20 Ea tov. (ID 1003) do #4. Iz #4 prevlači 20 Ea tov. (ID 1004) do #5.";
            NajavaTmp n = Naj(261002, 2, 3, 800);
            string kljuc = P(Mreza(), t, null, n).Zadaci[2].Masa.Kljuc;
            Svet s = Mreza();
            PlanTmp p = s.Planer().IzTeksta(P(s, t, new[] { new IspravkaTeksta { Vrsta = VrstaIspravke.Masa, Kljuc = kljuc, Vrednost = "700" } }, n), null);
            StringAssert.Contains(TmpRasporedTeksta.Zbir(p).Opis(), "iz teksta 1, iz najave 1, ručno 1, nije poznata 1");
        }
    }
}
