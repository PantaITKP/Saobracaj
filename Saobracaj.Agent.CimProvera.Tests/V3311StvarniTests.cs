using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.11: stvarni mailovi iz zlatnog skupa (<c>_ZlatniSkup\ulaz</c>) kroz čitanje priloga kao u agentu – lokalni OCR, API samo iz keša korisnika
    /// (bez mreže), bez baze. Bez maila ili zapisa u kešu – Inconclusive.
    /// </summary>
    [TestClass]
    public class V3311StvarniTests
    {
        private const string Skup = @"C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup\ulaz\";

        private static Ishod Procitaj(int uid, Func<string, bool> uzmi, bool kes = true)
        {
            var f = Skup + "UID_" + uid + ".eml";
            if (!File.Exists(f)) Assert.Inconclusive("Nema maila: " + f);
            var m = MimeMessage.Load(f);
            var stanje = Path.Combine(Path.GetTempPath(), "CimProveraTest", "v3311-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stanje);
            var cfg = RegresijaTests.Cfg(stanje);
            cfg.Konekcija = null; cfg.UpisUBazu = false;
            cfg.CitanjeApi = true; cfg.ApiSamoKes = true; cfg.ApiKljuc = null;
            var lok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera");
            cfg.ApiKesFolder = Path.Combine(lok, "api_kes");
            if (kes && Directory.Exists(Path.Combine(lok, "kes"))) cfg.KesFolder = Path.Combine(lok, "kes");
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            var prilozi = Raspakivanje.PriloziMaila(m).Where(p => uzmi(p.ime)).ToList();
            using (var c = new LokalniCitac(cfg, null, pr.Kp))
                return new Obrada(pr, c, null, cfg.PragPouzdanosti) { NaslovMaila = m.Subject }.Proveri(prilozi, "dispo@fortrack.hu", false, m.Date.DateTime, false);
        }

        /// <summary>
        /// R-L414 (ponovna obrada 3.3.11, UID 3288 „NL CIM -PRAHOVO08.pdf“): isti list pročitan po šablonu CIT (str. 1, r62 „…069035“) i K-505
        /// (str. 5, r62 „[@2) 56 120063 3080 06903“) je jedan tovarni list – inače se neto 1.089,3 t sabira dvaput (posao 4545: 2.178,6 t).
        /// </summary>
        [TestMethod, TestCategory("V3311")]
        public void R_L414_PRAHOVO08_isti_list_u_dva_obrasca_jedan_list_UID_3288()
        {
            var i = Procitaj(3288, x => x.IndexOf("NL CIM", StringComparison.OrdinalIgnoreCase) >= 0);
            var listovi = i.Provera.Dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip) && d.Cim.Count > 0).ToList();
            var opis = string.Join(" || ", listovi.Select(d => d.Opis + " | šablon " + d.Cim[0].Sablon + " | r57 „" + d.Cim[0].R57?.Tekst + "“ | r62 „" + d.Cim[0].R62?.Tekst + "“ | r25 „" + d.Cim[0].R25?.Tekst + "“ | r18 „" + d.Cim[0].R18?.Tekst + "“"));
            if (listovi.Count == 2)
                opis += " || IstiListDrugiObrazac = " + LokalniCitac.IstiListDrugiObrazac(listovi[0].Cim[0], listovi[1].Cim[0]);
            Assert.AreEqual(1, listovi.Count, opis);
        }

        /// <summary>
        /// V10 (UID 3049 „Prahovo br.2.pdf“ str. 2, CIT 23 sken): 21 kola sa masama u kg i razmakom za hiljade („51 900  22 900  74 800“) i red
        /// „TOTAL WEIGHT: 1 089 300  474 700  1 564 000“ – tara po kolima (zbir 474,7 t), nikad redni broj ni neto kao tara (posao 4545, teretnica 4518).
        /// </summary>
        [TestMethod, TestCategory("V3311")]
        public void V10_Prahovo_CIT23_sken_mase_po_kolima_UID_3049()
        {
            var i = Procitaj(3049, x => x.IndexOf("Prahovo", StringComparison.OrdinalIgnoreCase) >= 0, kes: false);
            var sp = i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0).Select(d => d.Spisak[0]).ToList();
            Assert.IsTrue(sp.Count > 0, "spisak nije pročitan");
            var kola = sp.SelectMany(x => x.Kola).ToList();
            var opis = string.Join("; ", kola.Select(k => k.Broj + " " + k.NetoKg + "/" + k.TaraKg + "/" + k.BrutoKg));
            Assert.AreEqual(21, kola.Select(k => k.Broj).Distinct().Count(), opis);
            var sumT = kola.Sum(k => k.TaraKg ?? 0);
            Assert.IsTrue(sumT == 0 || Math.Abs(sumT - 474700) < 1, "tara po kolima je 474,7 t ili nije upisana (nikad pogrešna): " + opis);
            Assert.AreEqual(474700, sumT, 1, "tara po kolima sa skena (V10): " + opis);
        }
    }
}
