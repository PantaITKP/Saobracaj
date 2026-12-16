using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Mail;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 7 – priprema za server): provera sandučeta (--proveri-sanduce), promena UIDVALIDITY (folder se ne obrađuje,
    /// INTERNO, ponovo Ukljuci-TestRezim.ps1), komanda.zahtev pod servisnim nalogom i arhiviranje praznog sandučeta (postojeća arhiva netaknuta).
    /// </summary>
    [TestClass]
    public class V32ServerTests
    {
        private const string Nalog = "agenti@kprevoz.co.rs";
        private const long UvInbox = 1794489150, UvSent = 1794489155;

        private static string Folder() { var d = Path.Combine(Path.GetTempPath(), "CimProveraTest", "v32-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(d); return d; }

        private static MimeMessage Mail(string mid, string naslov)
        {
            var m = new MimeMessage { MessageId = mid, Subject = naslov, Date = new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.FromHours(1)) };
            m.From.Add(MailboxAddress.Parse("x@firma.rs"));
            m.Body = new TextPart("plain") { Text = "telo" };
            return m;
        }

        /// <summary>Stanje servera posle Ukljuci-TestRezim.ps1 (nulta tačka INBOX 899, Sent 6) i arhiva INBOX 1–899, Sent 1–6.</summary>
        private static (Stanje stanje, List<ZapisArhive> indeks) Server()
        {
            var s = new Stanje();
            var i = s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX")); i.UidValidity = UvInbox; i.PoslednjiUid = 899;
            var o = s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX.Sent")); o.UidValidity = UvSent; o.PoslednjiUid = 6;
            s.NultaTackaUid = 899; s.NultaTackaUidValidity = UvInbox; s.NultaTackaNalog = Nalog;
            var indeks = Enumerable.Range(1, 899).Select(u => new ZapisArhive { Folder = "INBOX", Uid = u, UidValidity = UvInbox })
                .Concat(Enumerable.Range(1, 6).Select(u => new ZapisArhive { Folder = "INBOX.Sent", Uid = u, UidValidity = UvSent })).ToList();
            return (s, indeks);
        }

        private static List<ProveraSanduceta.Folder> Folderi(Stanje s, List<ZapisArhive> indeks, long uvInbox = UvInbox, long? uidNext = 900, int poruka = 0, long uvSent = UvSent)
        {
            var inbox = new ProveraSanduceta.Folder { Ime = "INBOX", Dolazni = true, Poruka = poruka, UidValidity = uvInbox, UidNext = uidNext, Uidovi = Enumerable.Range(1, poruka).Select(x => (long)x).ToList() };
            var sent = new ProveraSanduceta.Folder { Ime = "INBOX.Sent", Poruka = 6, UidValidity = uvSent, UidNext = 7, Uidovi = Enumerable.Range(1, 6).Select(x => (long)x).ToList() };
            ProveraSanduceta.Zapisano(inbox, s, Nalog, indeks, null);
            ProveraSanduceta.Zapisano(sent, s, Nalog, indeks, null);
            return new List<ProveraSanduceta.Folder> { inbox, sent };
        }

        // ------------------------------------------------------------------------------------------- --proveri-sanduce

        [TestMethod]
        public void Proveri_sanduce_ispraznjeno_sanduce_je_spremno()
        {
            var (s, indeks) = Server();
            var f = Folderi(s, indeks);
            Assert.AreEqual(900, ProveraSanduceta.Prag(f[0]), "nulta tačka 899 → prvi novi UID ≥ 900");
            var redovi = ProveraSanduceta.Oceni(Nalog, f, null, DateTimeOffset.Now, out var spreman);
            Assert.IsTrue(spreman, string.Join("\n", redovi));
            Assert.AreEqual("SPREMNO ZA UKLJUČIVANJE: DA", redovi[0]);
            Assert.IsFalse(redovi.Any(r => r.StartsWith("Razlozi")));
            var inbox = redovi.Single(r => r.StartsWith("INBOX: "));
            StringAssert.Contains(inbox, "poruka 0; UIDVALIDITY 1794489150 – u stanju agenta 1794489150 (isto), u arhivi 1794489150 (isto); UIDNEXT 900");
            StringAssert.Contains(inbox, "treba ≥ 900");
            StringAssert.Contains(inbox, "): da");
            StringAssert.Contains(redovi.Single(r => r.StartsWith("INBOX.Sent: ")), "UIDVALIDITY 1794489155 – u stanju agenta 1794489155 (isto)");
            // sanduče još nije ispražnjeno (899 poruka, sve u arhivi) – i dalje spremno, uz informaciju
            var pun = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, poruka: 899), null, DateTimeOffset.Now, out var spreman2);
            Assert.IsTrue(spreman2);
            Assert.IsTrue(pun.Any(r => r.Contains("899 poruka sa UID ≤ 899 (već u arhivi")), string.Join("\n", pun));
            Assert.IsFalse(redovi.Any(r => r.Contains("PAŽNJA")));
            // UID 900–904 su stigli posle poslednjeg arhiviranja i obrisani: spremno, ali uz PAŽNJA (nisu sačuvani)
            var obrisani = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, uidNext: 905), null, DateTimeOffset.Now, out var spreman3);
            Assert.IsTrue(spreman3);
            Assert.IsTrue(obrisani.Any(r => r.Contains("PAŽNJA: 5 UID-ova između 900 i 904 nema ni na serveru ni u arhivi")), string.Join("\n", obrisani));
        }

        [TestMethod]
        public void Proveri_sanduce_NE_uz_razloge()
        {
            var (s, indeks) = Server();
            // UIDVALIDITY promenjen (folder obrisan i napravljen ponovo)
            var r1 = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, uvInbox: 1800000000, uidNext: 1), null, DateTimeOffset.Now, out var sp1);
            Assert.IsFalse(sp1);
            Assert.AreEqual("SPREMNO ZA UKLJUČIVANJE: NE", r1[0]);
            Assert.AreEqual("Razlozi:", r1[1]);
            Assert.IsTrue(r1.Any(r => r.StartsWith("  - INBOX: UIDVALIDITY se promenio – u stanju agenta 1794489150, na serveru 1800000000")), string.Join("\n", r1));
            Assert.IsTrue(r1.Any(r => r.StartsWith("  - INBOX: UIDVALIDITY se promenio – u arhivi 1794489150")), string.Join("\n", r1));
            // UIDNEXT ispod praga (novi mail bi dobio UID koji je već arhiviran)
            var r2 = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, uidNext: 850), null, DateTimeOffset.Now, out var sp2);
            Assert.IsFalse(sp2); Assert.IsTrue(r2.Any(r => r.Contains("UIDNEXT 850 je manji od 900")), string.Join("\n", r2));
            // UIDNEXT nepoznat
            var r3 = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, uidNext: null), null, DateTimeOffset.Now, out var sp3);
            Assert.IsFalse(sp3); Assert.IsTrue(r3.Any(r => r.Contains("server nije dao UIDNEXT")));
            // nema zapisanog UIDVALIDITY (ni stanje ni arhiva)
            var r4 = ProveraSanduceta.Oceni(Nalog, Folderi(new Stanje(), new List<ZapisArhive>()), null, DateTimeOffset.Now, out var sp4);
            Assert.IsFalse(sp4); Assert.IsTrue(r4.Any(r => r.Contains("nije zapisan ni u stanju agenta")));
            Assert.IsTrue(r4.Any(r => r.Contains("prag za UIDNEXT ne može da se odredi")));
            // folder poslatih promenjen
            var r5 = ProveraSanduceta.Oceni(Nalog, Folderi(s, indeks, uvSent: 42), null, DateTimeOffset.Now, out var sp5);
            Assert.IsFalse(sp5); Assert.IsTrue(r5.Any(r => r.StartsWith("  - INBOX.Sent: UIDVALIDITY se promenio")));
            // sanduče nije pročitano / folder nije otvoren
            var r6 = ProveraSanduceta.Oceni(Nalog, new List<ProveraSanduceta.Folder>(), "AuthenticationException: 535", DateTimeOffset.Now, out var sp6);
            Assert.IsFalse(sp6); Assert.AreEqual("SPREMNO ZA UKLJUČIVANJE: NE", r6[0]); StringAssert.Contains(r6[2], "nije pročitano: AuthenticationException");
            var r7 = ProveraSanduceta.Oceni(Nalog, new List<ProveraSanduceta.Folder> { Folderi(s, indeks)[0], new ProveraSanduceta.Folder { Ime = "INBOX.Sent", Greska = "nema foldera" } }, null, DateTimeOffset.Now, out var sp7);
            Assert.IsFalse(sp7); Assert.IsTrue(r7.Any(r => r.Contains("INBOX.Sent: folder nije otvoren – nema foldera")));
        }

        [TestMethod]
        public void Proveri_sanduce_bez_SMTP_i_samo_dozvoljene_komande_pod_servisnim_nalogom()
        {
            Assert.IsTrue(Program.BezSlanja(new[] { "--proveri-sanduce" }));
            // v3.2.3 (B7): i popunjavanje priloga iz arhive pošte (piše samo u folder priloga i tmpDokument.PutanjaFajla, ne šalje)
            // v3.3.11 (D7, #135): i premeštanje priloga spojenih poslova u pravac1/pravac2 (samo folder priloga i tmpDokument.PutanjaFajla, ne šalje)
            CollectionAssert.AreEquivalent(new[] { "--proveri-sanduce", "--test-veze", "--proba-api", "--popuni-priloge", "--popuni-priloge-suvo", "--pravci-priloga", "--pravci-priloga-suvo", "--merenje" }, Program.KomandeKaoServis.Keys.ToList());
            // v3.4.0 (F0.1): merenje tačnosti (samo čitanje) – nikad ne šalje mail
            Assert.IsTrue(Program.BezSlanja(new[] { "--merenje" }), "merenje ne šalje mail");
            Assert.IsTrue(Program.BezSlanja(new[] { "--pravci-priloga" }), "premeštanje priloga po pravcu ne šalje mail");
            Assert.IsTrue(Program.BezSlanja(new[] { "--proba-api" }), "probni poziv API-ja ne šalje mail");
            Assert.IsTrue(Program.BezSlanja(new[] { "--popuni-priloge" }), "popunjavanje priloga ne šalje mail");
            foreach (var k in new[] { "", "--once", "arhiviraj", "ponovna-obrada", "--petlja", "reset-potpun" }) Assert.IsFalse(Program.KomandeKaoServis.ContainsKey(k), k);
            Assert.AreEqual("--test-veze", KomandaKaoServis.Procitaj("# zahtev 24.11.\r\n\r\n  --test-veze  \r\n"));
            Assert.IsNull(KomandaKaoServis.Procitaj("# samo komentar\n"));
        }

        [TestMethod]
        public void Komanda_zahtev_izvrsava_samo_dozvoljeno_i_preimenuje_zahtev()
        {
            var d = Folder();
            var log = new Log(Path.Combine(d, "logs")) { Tiho = true };
            var pozvano = new List<string>();
            var dozvoljene = new Dictionary<string, Func<AgentConfig, Log, int>>(StringComparer.OrdinalIgnoreCase)
            {
                ["--proveri-sanduce"] = (c, l) => { pozvano.Add("provera"); Console.WriteLine("SPREMNO ZA UKLJUČIVANJE: DA"); return 0; },
            };
            var zahtev = Path.Combine(d, KomandaKaoServis.ImeZahteva);
            File.WriteAllText(zahtev, "--proveri-sanduce\r\n");
            Assert.AreEqual(0, KomandaKaoServis.Izvrsi(null, log, zahtev, dozvoljene));
            CollectionAssert.AreEqual(new[] { "provera" }, pozvano);
            Assert.IsFalse(File.Exists(zahtev));
            Assert.IsTrue(File.Exists(Path.Combine(d, "komanda.gotovo")));
            var izlaz = File.ReadAllLines(Path.Combine(d, KomandaKaoServis.ImeIzlaza));
            Assert.AreEqual("SPREMNO ZA UKLJUČIVANJE: DA", izlaz[0]);
            StringAssert.Contains(izlaz.Last(), "kod 0");
            // komanda koja nije na spisku (npr. obrada pošte) se ne izvršava
            File.WriteAllText(zahtev, "--once");
            Assert.AreEqual(1, KomandaKaoServis.Izvrsi(null, log, zahtev, dozvoljene));
            Assert.AreEqual(1, pozvano.Count);
            StringAssert.Contains(File.ReadAllText(Path.Combine(d, KomandaKaoServis.ImeIzlaza)), "nije dozvoljena");
            Assert.IsFalse(File.Exists(zahtev));
        }

        // ------------------------------------------------------------------------------------------- promena UIDVALIDITY

        [TestMethod]
        public void UidValidity_promena_zaustavlja_folder_bez_obrade_ispocetka()
        {
            Assert.AreEqual(PromenaUidValidity.Odluka.Prvi, PromenaUidValidity.Odluci(0, UvInbox), "novo sanduče / posle reseta: zapisuje se");
            Assert.AreEqual(PromenaUidValidity.Odluka.Isti, PromenaUidValidity.Odluci(UvInbox, UvInbox));
            Assert.AreEqual(PromenaUidValidity.Odluka.Promenjen, PromenaUidValidity.Odluci(UvInbox, 1800000000));
            Assert.AreEqual(PromenaUidValidity.Odluka.Promenjen, PromenaUidValidity.Odluci(UvInbox, 0), "server bez UIDVALIDITY – ne pogađa se");
            var t = PromenaUidValidity.Poruka(Nalog, "INBOX", UvInbox, 1800000000, 912);
            StringAssert.Contains(t, "zapisano 1794489150, na serveru 1800000000");
            StringAssert.Contains(t, "NE obrađuje – ni ispočetka ni preskakanjem");
            StringAssert.Contains(t, "Ukljuci-TestRezim.ps1");
            StringAssert.Contains(t, "Iskljuci-Hitno.ps1");
            // posle Ukljuci-TestRezim.ps1 (nulta tačka iz arhive za novi UIDVALIDITY) folder se ponovo obrađuje: isti UIDVALIDITY
            var s = new Stanje();
            var izv = "Arhiva D:\\Cloude\\Agenti\\CimProvera\\arhiva – 2026-11-25 10:00 +01:00\r\nSanduče (samo čitanje, bez slanja):\r\n  "
                      + Program.OpisFoldera("INBOX", 1800000000, new List<(uint, long, long)>(), u => true, u => true) + "\r\n";
            var r = NultaTackaArhive.Izracunaj(izv, new List<ZapisArhive>(), new DateTimeOffset(2026, 11, 25, 10, 5, 0, TimeSpan.FromHours(1)), TimeSpan.FromMinutes(30));
            Assert.IsTrue(r.Ispravan, string.Join("; ", r.Greske));
            var fs = s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX")); fs.UidValidity = UvInbox; fs.PoslednjiUid = 912;
            NultaTackaArhive.Primeni(s, Nalog, r);
            Assert.AreEqual(PromenaUidValidity.Odluka.Isti, PromenaUidValidity.Odluci(fs.UidValidity, 1800000000));
            Assert.AreEqual(0, fs.PoslednjiUid, "novi UIDVALIDITY – pozicija stara 912 ne važi");
        }

        // ------------------------------------------------------------------------------------------- arhiviranje praznog sandučeta

        private static Dictionary<string, byte[]> Otisak(string koren) =>
            Directory.GetFiles(koren, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("izvestaj.txt")).ToDictionary(f => f, f =>
            {
                using (var sha = SHA256.Create()) return sha.ComputeHash(File.ReadAllBytes(f));
            });

        [TestMethod]
        public void Arhiviranje_praznog_sanduceta_ne_dira_postojecu_arhivu()
        {
            var ar = new Arhiva(Folder());
            Assert.IsTrue(ar.Sacuvaj("INBOX", UvInbox, 898, Mail("a@x", "Prvi")));
            Assert.IsTrue(ar.Sacuvaj("INBOX", UvInbox, 899, Mail("b@x", "Drugi")));
            Assert.IsTrue(ar.Sacuvaj("INBOX.Sent", UvSent, 6, Mail("c@x", "Poslat")));
            var pre = Otisak(ar.Koren);
            var vremena = Directory.GetFiles(ar.Koren, "*.eml", SearchOption.AllDirectories).ToDictionary(f => f, File.GetLastWriteTimeUtc);
            var izvestajPre = ar.Izvestaj();
            int preuzeto = 0;
            MimeMessage Preuzmi(uint u) { preuzeto++; return Mail("novi" + u + "@x", "nov"); }
            // ispražnjeno sanduče: nema UID-ova – ništa se ne preuzima i ne upisuje
            Assert.AreEqual((0, 0), Program.ArhivirajPoruke(ar, "INBOX", UvInbox, new uint[0], Preuzmi, null));
            Assert.AreEqual((0, 0), Program.ArhivirajPoruke(ar, "INBOX.Sent", UvSent, new uint[0], Preuzmi, null));
            // poruka koja je već u arhivi se ne preuzima i ne prepisuje
            Assert.AreEqual((0, 1), Program.ArhivirajPoruke(ar, "INBOX", UvInbox, new uint[] { 899 }, Preuzmi, null));
            Assert.AreEqual(0, preuzeto);
            var posle = Otisak(ar.Koren);
            CollectionAssert.AreEquivalent(pre.Keys.ToList(), posle.Keys.ToList(), "nijedan fajl arhive nije dodat ni obrisan");
            foreach (var kv in pre) CollectionAssert.AreEqual(kv.Value, posle[kv.Key], kv.Key);
            foreach (var kv in vremena) Assert.AreEqual(kv.Value, File.GetLastWriteTimeUtc(kv.Key), kv.Key);
            Assert.AreEqual(3, ar.Procitaj().Count, "indeks.csv: isti redovi");
            Assert.AreEqual(izvestajPre, ar.Izvestaj());
            // posle praznog sandučeta nova poruka (UID 900) se dopisuje, stari redovi ostaju
            Assert.AreEqual((1, 0), Program.ArhivirajPoruke(ar, "INBOX", UvInbox, new uint[] { 900 }, Preuzmi, null));
            Assert.AreEqual(4, ar.Procitaj().Count);
            CollectionAssert.AreEqual(pre[ar.Putanja("INBOX", UvInbox, 899)], Otisak(ar.Koren)[ar.Putanja("INBOX", UvInbox, 899)]);
        }

        [TestMethod]
        public void Izvestaj_praznog_sanduceta_daje_nultu_tacku_899_i_6()
        {
            var prazan = new List<(uint, long, long)>();
            var inbox = Program.OpisFoldera("INBOX", UvInbox, prazan, u => u >= 191, u => true);
            var sent = Program.OpisFoldera("INBOX.Sent", UvSent, prazan, u => true, u => true);
            Assert.AreEqual("INBOX (UIDVALIDITY 1794489150): na serveru 0 poruka, 0.0 MB; prilozi PRIMER: 0.0 MB u 0 poruka; za arhivu (od početne tačke): 0, poslednji UID –; rupe (nema u arhivi): nema", inbox);
            // isti oblik kao ranije za folder sa porukama (nulta-tacka-arhiva ga čita)
            var jedan = Program.OpisFoldera("INBOX", UvInbox, new List<(uint, long, long)> { (899, 1048576, 0), (900, 1048576, 524288) }, u => u >= 191, u => u != 900);
            Assert.AreEqual("INBOX (UIDVALIDITY 1794489150): na serveru 2 poruka, 2.0 MB, UID 899–900; prilozi PRIMER: 0.5 MB u 1 poruka; za arhivu (od početne tačke): 2, poslednji UID 900; rupe (nema u arhivi): 1 – UID 900", jedan);
            var izv = "Arhiva D:\\Cloude\\Agenti\\CimProvera\\arhiva – 2026-11-25 07:10 +01:00\r\nNovih: 0, već u arhivi: 0\r\nINBOX: 899 poruka, 1043.8 MB (UID 1–899); sopstveni odgovori agenta: 109, 80.7 MB\r\n"
                      + "Sanduče (samo čitanje, bez slanja):\r\n  " + inbox + "\r\n  " + sent + "\r\n";
            var indeks = Enumerable.Range(1, 899).Select(u => new ZapisArhive { Folder = "INBOX", Uid = u, UidValidity = UvInbox }).ToList();
            var sada = new DateTimeOffset(2026, 11, 25, 7, 20, 0, TimeSpan.FromHours(1));
            var r = NultaTackaArhive.Izracunaj(izv, indeks, sada, TimeSpan.FromMinutes(30), "INBOX", 899);
            Assert.IsTrue(r.Ispravan, string.Join("; ", r.Greske));
            Assert.AreEqual(899, r.Uid["INBOX"]);
            Assert.AreEqual(0, r.Uid["INBOX.Sent"]);
            var (s, _) = Server();
            s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX")).PoslednjiUid = 846;   // stanje servera 18.11.
            NultaTackaArhive.Primeni(s, Nalog, r);
            Assert.AreEqual(899, s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX")).PoslednjiUid);
            Assert.AreEqual(6, s.Folder(Stanje.KljucSanduceta(Nalog, "INBOX.Sent")).PoslednjiUid, "pozicija se ne vraća unazad");
        }
    }
}
