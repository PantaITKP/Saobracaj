using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>Ispis pročitanog spiska i masa lista iz fajla (CIMPROVERA_ISPIS=fajl;fajl) – pomoć pri radu, bez provere; u punom skupu se preskače.</summary>
    [TestClass, TestCategory("Alat384")]
    public class V384AlatTests
    {
        [TestMethod]
        public void Ispis()
        {
            var f0 = Environment.GetEnvironmentVariable("CIMPROVERA_ISPIS");
            if (string.IsNullOrEmpty(f0)) Assert.Inconclusive("nije zadat fajl");
            string Kf(string k) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", k);
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "ispis384")); var api = Environment.GetEnvironmentVariable("CIMPROVERA_ISPIS_API") == "1";
            if (api) { cfg.CitanjeApi = true; cfg.ApiSamoKes = true; cfg.ApiKesFolder = Kf("api_kes"); }
            var pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            using (var citac = new LokalniCitac(cfg, null, pravila.Kp))
                foreach (var f in f0.Split(';'))
                {
                    var i = new Obrada(pravila, citac, null, 0.6).Proveri(new[] { (Path.GetFileName(f), File.ReadAllBytes(f)) }, "p@gmail.com", false, new DateTime(2026, 12, 20), false);
                    Console.WriteLine("##### " + Path.GetFileName(f));
                    foreach (var d in i.Provera.Dokumenti)
                    {
                        Console.WriteLine("== " + d.Tip + " | str. " + string.Join(",", d.Strane) + " | " + d.Izvor + " | " + d.Opis);
                        foreach (var s in d.Spisak) { Console.WriteLine("  spisak " + s.Kola.Count + " uk n/t/b " + s.UkupnoNetoKg + "/" + s.UkupnoTaraKg + "/" + s.UkupnoBrutoKg + " robe " + s.NetoRobeKg); foreach (var k in s.Kola) Console.WriteLine("   " + k.Rb + " " + k.Broj + " n=" + k.NetoKg + " t=" + k.TaraKg + " b=" + k.BrutoKg + " nhm=" + k.Nhm + " un=" + k.KemlerUn); }
                        foreach (var l in d.Cim) { var m = PosaoIzDokumenata.Mase(l); Console.WriteLine("  CIM r62 " + l.R62?.Broj + " r18 „" + l.R18?.Tekst + "“ r21 „" + l.R21?.Tekst + "“ r24 " + l.R24?.Tekst + " r25 „" + l.R25?.Tekst + "“ → n/t/b " + m.neto + "/" + m.tara + "/" + m.bruto + " " + m.opis); }
                    }
                }
        }
    }
}
