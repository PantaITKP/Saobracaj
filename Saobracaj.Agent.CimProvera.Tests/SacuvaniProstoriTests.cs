using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.1 (uklanjanje CimRadionice): radni prostori Kalibracija i Primeri su regresioni skup Jezgra. Mailovi su lični/poslovni podaci pa NISU u
    /// repou – test ih čita iz Desktop\Testiranje\_Sacuvano_iz_radionice\&lt;prostor&gt;\poruke (bez foldera: Inconclusive). Svaki mail se obrađuje
    /// kao kod agenta (offline, bez slanja, bez upisa); snimak (odluka, status, nalazi) je u istom sačuvanom folderu (_regresija\), van repoa.
    /// Namerna promena: CIMPROVERA_SNIMAK_AZURIRAJ=1. OCR keš: %LOCALAPPDATA%\Saobracaj\CimProvera\kes (prvo pokretanje traje duže).
    /// </summary>
    [TestClass]
    public class SacuvaniProstoriTests
    {
        private static string Kes => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");

        internal static List<string> SnimakMaila(StavkaProstora s, RezultatAlata r)
        {
            var o = r.Obrada;
            var red = new List<string> { "odluka: " + s.Odluka, "status: " + s.Status };
            if (o?.Provera != null)
            {
                red.Add("listova " + o.Provera.Listovi.Count + ", grešaka " + o.Provera.BrojGresaka + ", upozorenja " + o.Provera.BrojUpozorenja);
                red.AddRange(o.Provera.Listovi.SelectMany(l => l.Nalazi).Select(n => n.Tezina + "\t" + n.Pravilo + "\tr" + n.Rubrika + (n.SamoInterno ? "\tINTERNO" : ""))
                    .OrderBy(x => x, StringComparer.Ordinal));
            }
            return red;
        }

        private static void Proveri(string prostor)
        {
            var sacuvano = V31Tests.Sacuvano(prostor);
            var poruke = Path.Combine(sacuvano, "poruke");
            if (!Directory.Exists(poruke)) Assert.Inconclusive("Nema sačuvanog radnog prostora: " + poruke);
            var azuriraj = Environment.GetEnvironmentVariable("CIMPROVERA_SNIMAK_AZURIRAJ") == "1";
            // v3.3.4: kao agent pri pokretanju (Program, ProveraFoldera) – Syncfusion ključ za Word priloge; bez ovoga rezultat zavisi od redosleda testova
            // („fw test1“: CUV .docx pročitan samo kada je neki raniji test već učitao ključ)
            try { Prilozi.WordUPdf.UcitajKljuc(); } catch { }
            var snimci = Path.Combine(sacuvano, "_regresija");
            Directory.CreateDirectory(snimci);

            // privremeni koren: <t>\sifarnici (offline kopija šifarnika) i <t>\Radni\<prostor>
            var t = Path.Combine(Path.GetTempPath(), "cimprovera-sacuvano-" + Guid.NewGuid().ToString("N"));
            try
            {
                var sif = Path.Combine(V31Tests.Sacuvano("_sifarnici_kopija"));
                Directory.CreateDirectory(Path.Combine(t, "sifarnici"));
                if (Directory.Exists(sif))
                    foreach (var f in Directory.GetFiles(sif)) File.Copy(f, Path.Combine(t, "sifarnici", Path.GetFileName(f)));
                var rp = RadniProstor.Otvori(Path.Combine(t, "Radni", prostor));
                var greske = new List<string>();
                rp.Uvezi(Directory.GetFiles(poruke).Where(f => f.EndsWith(".eml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msg", StringComparison.OrdinalIgnoreCase)), greske);
                Assert.AreEqual(0, greske.Count, "svaki sačuvani mail se uvozi: " + string.Join("; ", greske));
                rp = RadniProstor.Otvori(rp.Koren);
                var stavke = rp.Hronoloski();
                Assert.AreEqual(Directory.GetFiles(poruke).Length, stavke.Count, "svaki fajl je jedna poruka");

                var razlike = new List<string>();
                var pa = new PodesavanjaAlata { Online = false, KesFolder = Kes, Izvor = Baza.UpisUBazu.IzvorProvera };
                using (var rad = new RadnikObrade(rp, pa))
                    foreach (var s in stavke)
                    {
                        var r = rad.Obradi(s);
                        Assert.IsFalse(string.IsNullOrEmpty(s.Odluka), "svaka poruka dobija ishod: " + s.Fajl);
                        Assert.IsNull(r.Obrada?.Greska, s.Fajl + ": " + r.Obrada?.Greska);
                        var sada = SnimakMaila(s, r);
                        var put = Path.Combine(snimci, Path.GetFileNameWithoutExtension(s.Fajl) + ".txt");
                        if (azuriraj || !File.Exists(put)) { File.WriteAllLines(put, sada, new UTF8Encoding(false)); continue; }
                        var bilo = File.ReadAllLines(put).ToList();
                        if (!bilo.SequenceEqual(sada))
                            razlike.Add(s.Fajl + ":\n  bilo: " + string.Join("\n        ", bilo.Except(sada)) + "\n  sada: " + string.Join("\n        ", sada.Except(bilo)));
                    }
                Assert.AreEqual(0, razlike.Count, prostor + ": rezultat se promenio (namerna izmena: CIMPROVERA_SNIMAK_AZURIRAJ=1):\n" + string.Join("\n", razlike));
            }
            finally
            {
                try { if (Directory.Exists(t)) Directory.Delete(t, true); } catch { }
            }
        }

        [TestMethod, TestCategory("Regresija"), TestCategory("Sacuvano")]
        public void Kalibracija_sacuvani_mailovi_isti_rezultat() => Proveri("Kalibracija");

        [TestMethod, TestCategory("Regresija"), TestCategory("Sacuvano")]
        public void Primeri_sacuvani_mailovi_isti_rezultat() => Proveri("Primeri");
    }
}
