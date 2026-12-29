using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Tests
{
    // Forma DispMain: dve najave, ručna trasa, raspušteni vozovi, mail, filteri i pogled tabele.
    [TestClass]
    public class DispMainTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 29, 10, 0, 0);

        // Kolone kao u dbo.OperativniPlanVozovi; bez = baza u kojoj OP_960 još nije pokrenut.
        private static DataTable Tabela(bool bez = false)
        {
            var t = new DataTable();
            Action<Type, string> k = (tip, imena) => { foreach (string i in imena.Split(',')) t.Columns.Add(i, tip); };
            k(typeof(long), "ID"); k(typeof(string), "Train,OriginalTrain"); k(typeof(long), "RouteID"); k(typeof(string), "From,To");
            k(typeof(decimal), "Weight,MaxWeight,Price"); k(typeof(string), "LocomotiveNumber,Note,AnnouncementNumber,AnnouncementFullId,AnnouncementPayer,AnnouncementWagons");
            k(typeof(bool), "IsAdHoc,Rezi,Started"); k(typeof(DateTime), "StartedAtUtc,StartedAtLocal"); k(typeof(bool), "Stopped"); k(typeof(string), "StopStation");
            k(typeof(bool), "Completed"); k(typeof(DateTime), "CompletedAtLocal"); k(typeof(bool), "CompletionRecorded"); k(typeof(byte[]), "VerzijaReda");
            k(typeof(long), "RootTrainID,ParentTrainID"); k(typeof(int), "SegmentNo"); k(typeof(bool), "Dissolved"); k(typeof(string), "DissolveStation"); k(typeof(DateTime), "DissolvedAtLocal");
            if (!bez) { k(typeof(string), "AnnouncementFullId2,AnnouncementNumber2,AnnouncementPayer2,AnnouncementWagons2"); k(typeof(bool), "IsIZS"); k(typeof(DateTime), "DissolvedMailUtc"); }
            k(typeof(string), "Deonica");
            return t;
        }

        private static DataRow Voz(DataTable t, long id, string broj = null, bool krenuo = false, long? glavni = null, int deo = 0, bool raspusten = false, string najava = "261552", string kola = "22 Za")
        {
            DataRow r = t.NewRow();
            foreach (DataColumn c in t.Columns) if (c.DataType == typeof(bool)) r[c] = false;
            r["ID"] = id; r["Train"] = r["OriginalTrain"] = broj ?? "4" + id; r["From"] = "Šid"; r["To"] = "Ruma"; r["Weight"] = 1000m; r["SegmentNo"] = deo; r["VerzijaReda"] = BitConverter.GetBytes(id).Reverse().ToArray();
            if (najava != null) { r["AnnouncementFullId"] = najava; r["AnnouncementNumber"] = najava.Substring(2); r["AnnouncementPayer"] = "Alfa"; r["AnnouncementWagons"] = kola; r["Note"] = kola; }
            if (krenuo) { r["Started"] = true; r["StartedAtLocal"] = T0.AddHours(deo * 3); r["StartedAtUtc"] = T0.AddHours(deo * 3 - 1); }
            if (glavni.HasValue) { r["RootTrainID"] = glavni; r["ParentTrainID"] = deo == 1 ? glavni : id - 1; }
            if (raspusten) { r["Dissolved"] = true; r["DissolveStation"] = "Šabac"; if (krenuo) r["DissolvedAtLocal"] = T0.AddHours(deo * 3 + 2); }
            t.Rows.Add(r);
            return r;
        }

        private static DataRow Druga(DataRow r, string najava = "261589", string kola = "10 Ea", string platilac = "Beta")
        {
            r["AnnouncementFullId2"] = najava; r["AnnouncementNumber2"] = najava.Substring(2); r["AnnouncementPayer2"] = platilac; r["AnnouncementWagons2"] = kola;
            return r;
        }

        private static NajavaVoza N(string id, string kola, string platilac = "Alfa") { return NajavaVoza.Nova(id, platilac, kola); }

        private static void Pada(string deo, Action a)
        {
            try { a(); }
            catch (InvalidOperationException ex) { StringAssert.Contains(ex.Message, deo); return; }
            Assert.Fail("Očekivana je greška: " + deo);
        }

        // ---------------------------------------------------------------- C1: dve najave

        [TestMethod]
        public void Dve_najave_prikaz_i_brojevi()
        {
            var t = Tabela();
            DataRow jedna = Voz(t, 1), dve = Druga(Voz(t, 2)), nijedna = Voz(t, 3, najava: null);
            OperationsRepository.PripremiVozove(t);
            Assert.AreEqual("1552|1552/1589|", jedna["NajavaBroj"] + "|" + dve["NajavaBroj"] + "|" + nijedna["NajavaBroj"]);
            Assert.AreEqual("Alfa|Alfa / Beta", jedna["NajavaPlatilac"] + "|" + dve["NajavaPlatilac"]);
            CollectionAssert.AreEqual(new[] { 261552 }, DveNajave.Brojevi(jedna));
            CollectionAssert.AreEqual(new[] { 261552, 261589 }, DveNajave.Brojevi(dve));
            Assert.IsNull(DveNajave.Brojevi(nijedna));
            dve["AnnouncementPayer2"] = "alfa";
            Assert.AreEqual("Alfa", DveNajave.PrikazPlatioca(DveNajave.Procitaj(dve)));
            dve["AnnouncementFullId2"] = "26x";
            Assert.IsNull(DveNajave.Brojevi(dve), "neispravna druga najava ne sme da prođe");
        }

        [TestMethod]
        public void Dodavanje_zamena_i_uklanjanje_najave()
        {
            NajavaVoza a = N("261552", "22 Za"), b = N("261589", "10 Ea"), c = N("270001", "5 Ta");
            Assert.AreEqual("0001", c.Broj);
            var dve = DveNajave.Dodaj(DveNajave.Dodaj(new List<NajavaVoza>(), a), b);
            Assert.AreEqual("1552/1589", DveNajave.PrikazBroja(dve));
            Assert.AreEqual("1552/1589", DveNajave.PrikazBroja(DveNajave.Dodaj(dve, N("261589", "11 Ea"))), "ista najava ne ulazi dva puta");
            Pada("najviše dve", () => DveNajave.Dodaj(dve, c));
            Assert.AreEqual("0001/1589", DveNajave.PrikazBroja(DveNajave.Zameni(dve, 0, c)));
            Pada("dva puta", () => DveNajave.Zameni(dve, 0, b));
            Assert.AreEqual("1589", DveNajave.PrikazBroja(DveNajave.Ukloni(dve, 0)), "druga prelazi na prvo mesto");
            Assert.AreEqual("1552", DveNajave.PrikazBroja(DveNajave.Ukloni(dve, 1)));
        }

        [TestMethod]
        public void Napomena_sa_kolima_dve_najave()
        {
            NajavaVoza a = N("261552", "22 Za"), b = N("261589", "10 Ea"), c = N("261600", "5 Ta");
            var nista = new NajavaVoza[0]; var A = new[] { a }; var B = new[] { b }; var AB = new[] { a, b };
            Assert.AreEqual("22 Za hitno", DveNajave.Napomena("hitno", nista, A, false));
            Assert.AreEqual("22 Za + 10 Ea hitno", DveNajave.Napomena("22 Za hitno", A, AB, false));
            Assert.AreEqual("10 Ea hitno", DveNajave.Napomena("22 Za + 10 Ea hitno", AB, B, false));
            Assert.AreEqual("22 Za hitno", DveNajave.Napomena("22 Za + 10 Ea hitno", AB, A, false));
            Assert.AreEqual("22 Za + 5 Ta hitno", DveNajave.Napomena("22 Za + 10 Ea hitno", AB, new[] { a, c }, false));
            Assert.AreEqual("hitno", DveNajave.Napomena("hitno", A, AB, true), "reži voz nema kola u napomeni");
            Assert.AreEqual("22 Za + 10 Ea", DveNajave.Napomena("22 Za", A, AB, false));
            // Ručno menjan početak: menja se samo ono što je dodato ili uklonjeno.
            Assert.AreEqual("hitno 22 Za, pažnja", DveNajave.Napomena("hitno 22 Za + 10 Ea, pažnja", AB, A, false));
            Assert.AreEqual("hitno 10 Ea, pažnja", DveNajave.Napomena("hitno 22 Za + 10 Ea, pažnja", AB, B, false));
            Assert.AreEqual("10 Ea 21 Za hitno", DveNajave.Napomena("21 Za hitno", A, AB, false));
        }

        [TestMethod]
        public void Napomena_sa_jednom_najavom_je_ista_kao_pre()
        {
            foreach (string n in new[] { "", "hitno", "22 Za", "22 Za hitno", "22 Zas hitno", "prvo 22 Za", " 22 za  x\nred 2" })
                foreach (var par in new[] { Tuple.Create((string)null, "22 Za"), Tuple.Create("22 Za", (string)null), Tuple.Create("22 Za", "10 Ea"), Tuple.Create("22 Za", "22 Za"), Tuple.Create("", "10 Ea") })
                    foreach (bool rezi in new[] { false, true })
                        Assert.AreEqual(TrainText.WithWagons(n, par.Item1, rezi ? null : par.Item2),
                            DveNajave.Napomena(n, par.Item1 == null ? new NajavaVoza[0] : new[] { N("261552", par.Item1) }, par.Item2 == null ? new NajavaVoza[0] : new[] { N("261589", par.Item2) }, rezi), n + "|" + par + "|" + rezi);
        }

        [TestMethod]
        public void Raspodela_trazi_obe_najave()
        {
            Func<int, int, int, int, RNRaspodela> s = (naj, rn, rb, kola) => new RNRaspodela { IDNajave = naj, RadniNalog = rn, RB = rb, BrojKola = kola };
            RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22) }, false, 261552);
            RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22), s(261589, 7, 0, 10) }, false, 261552, 261589);
            RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22), s(261589, 8, 0, 10) }, false, 261552, 261589);
            RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 0), s(261589, 8, 0, 0) }, true, 261552, 261589);
            Pada("obe najave", () => RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22) }, false, 261552, 261589));
            Pada("najavu povezanu", () => RadniNalogPravila.ProveriRaspodelu(new[] { s(261589, 7, 0, 22) }, false, 261552));
            Pada("isti RB", () => RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22), s(261589, 7, 3, 10) }, false, 261552, 261589));
            Pada("broj kola", () => RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22), s(261589, 7, 0, 10) }, true, 261552, 261589));
            Pada("najavu", () => RadniNalogPravila.ProveriRaspodelu(new[] { s(261552, 7, 0, 22) }, false, null));
        }

        [TestMethod]
        public void Zavrsetak_i_lanac_proveravaju_obe_najave_i_navode_voz()
        {
            var t = Tabela();
            DataRow g = Druga(Voz(t, 1, "44001", krenuo: true, raspusten: true)), p = Voz(t, 2, "44001", krenuo: true, glavni: 1, deo: 1);
            g["Completed"] = true; g["CompletedAtLocal"] = T0.AddHours(8);
            RaspustanjeVoza.ProveriLanac(new[] { g, p });
            RadniNalogDopuna.ProveriNajavuZaZavrsetak(g);
            Assert.AreEqual(2, RaspustanjeVoza.Pripremi(t).Rows.Count);
            g["AnnouncementFullId2"] = "x";
            Pada("Voz 44001: ", () => RaspustanjeVoza.ProveriLanac(new[] { g, p }));
            Pada("povezite voz sa najavom", () => RadniNalogDopuna.ProveriNajavuZaZavrsetak(g));
            g["AnnouncementFullId2"] = DBNull.Value; p["Started"] = false;
            Pada("Voz 44001: Najpre pokrenite", () => RaspustanjeVoza.ProveriLanac(new[] { g, p }));
        }

        // ---------------------------------------------------------------- mail

        private static string Mail(DataTable t) { return DispatchEmail.Generate(OperationsRepository.Plans(t.Rows.Cast<DataRow>().Where(RaspusteniVozovi.ZaMail))).Text; }

        [TestMethod]
        public void Broj_najave_u_mailu()
        {
            Func<string, string> jedna = n => DveNajave.NapomenaZaMail(n, "1552", "261552", "", "");
            Func<string, string> dve = n => DveNajave.NapomenaZaMail(n, "1552", "261552", "1589", "261589");
            foreach (string n in new[] { "", "22 Za", "22 Za (ID 1552)", "22 Za\ndrugi red", "ID 15521" }) Assert.AreEqual(TrainText.MailNote(n, "1552"), jedna(n), "kao pre: " + n);
            Assert.AreEqual("22 Za ID 1552/1589", dve("22 Za"));
            Assert.AreEqual("22 Za (ID 1552/1589)", dve("22 Za (ID 1552/1589)"));
            Assert.AreEqual("22 Za (ID 1552) ID 1589\nx", dve("22 Za (ID 1552)\nx"));
            Assert.AreEqual("22 Za ID 1552/1589 hitno", dve("22 Za ID 1552/1589 hitno"));
            // Prelaz godine: „ID 001“ je isto što i 0001.
            Assert.AreEqual("22 Za ID 001", DveNajave.NapomenaZaMail("22 Za ID 001", "0001", "270001", "", ""));
            Assert.AreEqual("22 Za ID 270001", DveNajave.NapomenaZaMail("22 Za ID 270001", "0001", "270001", "", ""));
            Assert.AreEqual("22 Za ID 260001 ID 0001", DveNajave.NapomenaZaMail("22 Za ID 260001", "0001", "270001", "", ""));
        }

        [TestMethod]
        public void Rezi_u_mailu_nema_kola_ni_brojeva()
        {
            foreach (string n in new[] { "", "22 Za", "22 Za (ID 1552) hitno", "ID: 1552 x", "22 Za ID 261552" })
                Assert.AreEqual(TrainText.ReziNapomena(n, "22 Za", "1552", "261552"), DveNajave.NapomenaZaRezi(n, "22 Za", "1552", "261552", "", ""), "kao pre: " + n);
            Assert.AreEqual("hitno", DveNajave.NapomenaZaRezi("22 Za + 10 Ea ID 1552/1589 hitno", "22 Za + 10 Ea", "1552", "261552", "1589", "261589"));
            Assert.AreEqual("hitno", DveNajave.NapomenaZaRezi("(ID 1552/1589) hitno", "", "1552", "261552", "1589", "261589"));
            Assert.AreEqual("ID 1700 hitno", DveNajave.NapomenaZaRezi("ID 1552/1700/1589 hitno", "", "1552", "261552", "1589", "261589"));
            Assert.AreEqual("hitno", DveNajave.NapomenaZaRezi("ID 001 hitno", "", "0001", "270001", "", ""));
        }

        [TestMethod]
        public void Oznake_adhoc_i_izs_u_mailu()
        {
            var t = Tabela();
            Voz(t, 1, "111")["IsAdHoc"] = true; Voz(t, 2, "222")["IsIZS"] = true; Voz(t, 3, "333");
            string[] m = Mail(t).Replace("\r", "").Split('\n');
            Assert.AreEqual(1, m.Count(x => x == "AD HOC"));
            Assert.AreEqual(1, m.Count(x => x == "IŽS"));
        }

        [TestMethod]
        public void Raspusten_voz_ulazi_u_mail_samo_prvi_put()
        {
            var t = Tabela();
            DataRow g = Voz(t, 1, "44001", krenuo: true, raspusten: true), p = Voz(t, 2, "44001", glavni: 1, deo: 1);
            p["From"] = "Šabac";
            string prvi = Mail(t);
            StringAssert.Contains(prvi, "44001 Šid – Šabac (raspusten)");
            Assert.IsFalse(prvi.Contains("44001 Šabac – Ruma"), "podred koji čeka ne ide u mail");
            var voz = OperationsRepository.Plans(new[] { g })[0];
            Assert.IsTrue(RaspusteniVozovi.Kopiran(voz, prvi.Replace("\r\n", "\n")));
            Assert.IsFalse(RaspusteniVozovi.Kopiran(voz, "44002 Šid – Ruma\nlok. 1"), "kopiran je deo bez tog voza");
            Assert.IsFalse(RaspusteniVozovi.Kopiran(voz, null));

            g["DissolvedMailUtc"] = T0;
            Assert.IsFalse(Mail(t).Contains("44001"), "već javljen");
            p["Started"] = true; p["StartedAtLocal"] = T0.AddHours(5);
            StringAssert.Contains(Mail(t), "44001 Šabac – Ruma (u putu)");
            Assert.IsFalse(Mail(t).Contains("(raspusten)"));

            // Podred ponovo raspušten: opet jednom.
            p["Dissolved"] = true; p["DissolveStation"] = "Bor"; p["DissolvedAtLocal"] = T0.AddHours(7);
            Voz(t, 3, "44001", glavni: 1, deo: 2);
            StringAssert.Contains(Mail(t), "44001 Šabac – Bor (raspusten)");
            p["DissolvedMailUtc"] = T0;
            Assert.IsFalse(Mail(t).Contains("44001"));
        }

        [TestMethod]
        public void Najavljeno_raspustanje_ostaje_u_mailu_do_polaska()
        {
            var t = Tabela();
            DataRow g = Voz(t, 1, "44001", raspusten: true); Voz(t, 2, "44001", glavni: 1, deo: 1);
            Assert.IsTrue(RaspusteniVozovi.ZaMail(g));
            Assert.IsFalse(RaspusteniVozovi.JavljaSe(g), "kopiranje pre polaska ne troši prvo javljanje");
            StringAssert.Contains(Mail(t), "(raspusten)");
        }

        // ---------------------------------------------------------------- C3: ručna trasa

        [TestMethod]
        public void Rucna_trasa_je_adhoc_ili_izs()
        {
            var t = Tabela();
            DataRow a = Voz(t, 1), i = Voz(t, 2), r = Voz(t, 3);
            a["IsAdHoc"] = true; i["IsIZS"] = true;
            Assert.IsTrue(RucnaTrasa.Je(a) && RucnaTrasa.Je(i) && !RucnaTrasa.Je(r));
            Assert.AreEqual("AdHoc|IŽS|", RucnaTrasa.Oznaka(a) + "|" + RucnaTrasa.Oznaka(i) + "|" + RucnaTrasa.Oznaka(r));
            Assert.IsFalse(RucnaTrasa.Je(Voz(Tabela(true), 1)), "baza bez OP_960");
            Pada("samo cifre", () => OperationsRepository.AddTrain(null, "Šid", "Ruma", "12a", 100, true, true));
        }

        [TestMethod]
        public void Opis_relacije_rucne_trase()
        {
            var trasa = new RouteInfo { From = "Šid", To = "Ruma", Train = "44001" };
            Func<string, string, object> opis = (stari, rucna) =>
            {
                var t = new DataTable();
                foreach (string k in CenovnikPravila.SifarnikKolone) t.Columns.Add(k, typeof(object));
                DataRow r = t.NewRow(); r["OpisRelacije"] = stari; r["Relacija"] = "Šid - Ruma";
                return CenovnikPravila.Vrednosti(r, trasa, "44001", 2027, 1, 2, rucna)["OpisRelacije"];
            };
            Assert.AreEqual("AdHoc", opis("x", RucnaTrasa.AdHoc));
            Assert.AreEqual("IŽS", opis("AdHoc", RucnaTrasa.Izs));
            foreach (string s in new[] { "AdHoc", "ad hoc", "IŽS", "IZS " }) Assert.AreEqual("", opis(s, null), "trasa je postala redovna");
            Assert.AreEqual("preko Šapca", opis("preko Šapca", null));
        }

        [TestMethod]
        public void Iskoriscenje_razdvaja_izs_i_dozvoljava_rucnu_cenu()
        {
            var d = new DataTable();
            d.Columns.Add("ID", typeof(long)); d.Columns.Add("BrojTrase"); d.Columns.Add("adHoc", typeof(bool)); d.Columns.Add("IsIZS", typeof(bool)); d.Columns.Add("Cena", typeof(decimal));
            d.Rows.Add(1, "44001", false, false, 10m); d.Rows.Add(2, "44001", false, true, 10m); d.Rows.Add(3, "44001", false, true, 10m); d.Rows.Add(4, "44001", true, false, DBNull.Value);
            var z = IskoriscenjeTrasaObracun.Grupisi(d).Tabela.Rows.Cast<DataRow>().ToList();
            Assert.AreEqual("1False,2True,1True", string.Join(",", z.Select(r => r["Ponavljanje"] + "" + RucnaTrasa.RucnaCena(r))));
        }

        // ---------------------------------------------------------------- C5: vidljivost lanca

        private static string Vidi(DataTable t)
        {
            RaspusteniVozovi.Oznaci(t);
            return string.Join(",", t.Rows.Cast<DataRow>().Where(r => !(bool)r[RaspusteniVozovi.Kolona]).Select(r => r["ID"])) + "|" + RaspusteniVozovi.Cekaju(t).Count;
        }

        [TestMethod]
        public void Vidljivost_lanca_raspustenog_voza()
        {
            var t = Tabela();
            Voz(t, 9);
            DataRow g = Voz(t, 1, krenuo: true, raspusten: true), p = Voz(t, 2, glavni: 1, deo: 1);
            Assert.AreEqual("9|1", Vidi(t), "čeka: krije se ceo lanac");
            p["Started"] = true;
            Assert.AreEqual("9,1,2|0", Vidi(t), "podred pokrenut: vide se oba");
            p["Dissolved"] = true;
            DataRow p2 = Voz(t, 3, glavni: 1, deo: 2);
            Assert.AreEqual("9|1", Vidi(t), "ponovo raspušten: odlučuje poslednji podred, broji se jednom");
            p2["Started"] = true;
            Assert.AreEqual("9,1,2,3|0", Vidi(t));
            g["Completed"] = true;
            Assert.AreEqual("9,1,2,3|0", Vidi(t), "završen ostaje vidljiv do evidentiranja");
            p2["Started"] = false;
            Assert.AreEqual("9|1", Vidi(t), "poništeno pokretanje");
        }

        [TestMethod]
        public void Najavljeno_raspustanje_krije_samo_podred()
        {
            var t = Tabela();
            DataRow g = Voz(t, 1, raspusten: true); Voz(t, 2, glavni: 1, deo: 1);
            Assert.AreEqual("1|0", Vidi(t));
            g["Started"] = true;
            Assert.AreEqual("|1", Vidi(t));
        }

        // ---------------------------------------------------------------- tabela: filteri i pogled

        private sealed class Ekran : IDisposable
        {
            internal readonly Form F = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), Size = new Size(700, 260), ShowInTaskbar = false };
            internal readonly DataGridView G = new DataGridView { Dock = DockStyle.Fill };
            internal readonly GridColumnFilters Filter;
            internal readonly DatabaseGrid Baza;
            internal Ekran(string tabela)
            {
                F.Controls.Add(G);
                F.Show();
                G.DataBindingComplete += (s, e) => { GridTitles.Apply(G); Filter.Bound(s, e); };
                Filter = new GridColumnFilters(G);
                Baza = new DatabaseGrid(G, tabela);
            }
            internal void Filtriraj(string kolona, string tekst)
            {
                var polje = typeof(GridColumnFilters).GetField("filters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                ((Dictionary<string, string>)polje.GetValue(Filter))[kolona] = tekst;
                typeof(GridColumnFilters).GetMethod("Apply", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(Filter, null);
            }
            internal string Redovi() { return string.Join(",", G.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(TabelaPogled.Kljuc)); }
            internal string Pogled() { return TabelaPogled.Kljuc(G.CurrentRow) + "/" + G.CurrentCell.OwningColumn.DataPropertyName + " x" + G.HorizontalScrollingOffset + " y" + TabelaPogled.Kljuc(G.Rows[G.FirstDisplayedScrollingRowIndex]); }
            public void Dispose() { Baza.Dispose(); Filter.Dispose(); F.Dispose(); }
        }

        private static DataTable Vozovi(int n, Action<DataTable> jos = null, params int[] bez)
        {
            var t = Tabela();
            for (int i = 1; i <= n; i++) if (!bez.Contains(i)) Voz(t, i);
            if (jos != null) jos(t);
            OperationsRepository.PripremiVozove(t);
            return t;
        }

        [TestMethod]
        public void Pogled_ostaje_na_koloni_stanica_raspustanja()
        {
            using (var e = new Ekran("OperativniPlanVozovi"))
            {
                e.Baza.Bind(Vozovi(40));
                e.G.Columns["Note"].Width = 333;
                e.G.CurrentCell = e.G.Rows[24].Cells["DissolveStation"];
                e.G.FirstDisplayedScrollingRowIndex = 20;
                e.G.HorizontalScrollingOffset += 37;
                string pre = e.Pogled();
                Assert.IsTrue(e.G.HorizontalScrollingOffset > 500, pre);
                e.Baza.Bind(Vozovi(40));
                Assert.AreEqual(pre, e.Pogled());
                Assert.AreEqual(333, e.G.Columns["Note"].Width);
                e.Baza.Bind(Vozovi(40, null, 3, 7));
                Assert.AreEqual(pre, e.Pogled(), "red se pamti po ID-u, ne po mestu");
                e.Baza.Bind(Vozovi(40));
                e.Baza.Bind(Vozovi(40, null, 25));
                Assert.AreEqual(pre.Replace("25/", "26/"), e.Pogled(), "obrisan red: najbliži, isti pomeraj");
                e.Baza.Bind(Vozovi(40), 40L);
                Assert.AreEqual(40L, TabelaPogled.Kljuc(e.G.CurrentRow));
                Assert.IsTrue(e.G.CurrentRow.Displayed);
            }
        }

        [TestMethod]
        public void Sklonjen_red_ostavlja_isti_vodoravni_pomeraj()
        {
            using (var e = new Ekran("OperativniPlanVozovi"))
            {
                e.Filter.Osnovni(RaspusteniVozovi.Kolona, RaspusteniVozovi.Uslov);
                e.Baza.Bind(Vozovi(30));
                e.G.CurrentCell = e.G.Rows[4].Cells["Dissolved"];
                int x = e.G.HorizontalScrollingOffset;
                Assert.IsTrue(x > 0);
                DataTable t = Vozovi(30);
                t.Rows[4]["Started"] = t.Rows[4]["Dissolved"] = true;
                Voz(t, 99, glavni: 5, deo: 1);
                foreach (string k in new[] { "NajavaBroj", "NajavaPlatilac", RaspusteniVozovi.Kolona }) t.Columns.Remove(k);
                OperationsRepository.PripremiVozove(t);
                e.Baza.Bind(t);
                Assert.AreEqual(x, e.G.HorizontalScrollingOffset);
                Assert.AreEqual("6/Dissolved", TabelaPogled.Kljuc(e.G.CurrentRow) + "/" + e.G.CurrentCell.OwningColumn.DataPropertyName);
            }
        }

        [TestMethod]
        public void Osnovni_uslov_i_filter_korisnika()
        {
            Action<DataTable> lanac = t => { Voz(t, 10, "777", krenuo: true, raspusten: true); Voz(t, 11, "777", glavni: 10, deo: 1); };
            using (var e = new Ekran("OperativniPlanVozovi"))
            {
                e.Filter.Osnovni(RaspusteniVozovi.Kolona, RaspusteniVozovi.Uslov);
                e.Baza.Bind(Vozovi(3, lanac));
                Assert.AreEqual("1,2,3", e.Redovi());
                e.Filtriraj("Train", "42");
                Assert.AreEqual("2", e.Redovi());
                e.Baza.Bind(Vozovi(3, lanac));
                Assert.AreEqual("2", e.Redovi(), "filter ostaje posle vezivanja");
                StringAssert.Contains(e.G.Columns["Train"].HeaderText, "Filter: 42");
                e.Filter.Clear();
                Assert.AreEqual("1,2,3", e.Redovi(), "„Vrati sve“ ne otkriva raspuštene");
                e.Filtriraj("Train", "777");
                Assert.AreEqual("", e.Redovi());
                Assert.AreEqual("10,11", string.Join(",", e.Baza.Data.Select(e.Filter.UslovKorisnika).Select(r => r["ID"])), "mail gleda samo filter korisnika");
                e.Filter.Osnovni(RaspusteniVozovi.Kolona, null);
                Assert.AreEqual("10,11", e.Redovi());
                e.Filter.Clear();
                Assert.AreEqual("1,2,3,10,11", e.Redovi());
                Assert.IsTrue(e.G.Rows[4].Cells["Completed"].ReadOnly, "podred ostaje zaključan posle promene filtera");
                Assert.AreEqual(Color.FromArgb(240, 247, 255), e.G.Rows[4].DefaultCellStyle.BackColor);
            }
        }

        [TestMethod]
        public void Kolone_vozova_nove_vidljive_pomocne_skrivene()
        {
            using (var e = new Ekran("OperativniPlanVozovi"))
            {
                for (int i = 0; i < 2; i++)
                {
                    e.Baza.Bind(Vozovi(3));
                    var vidljive = e.G.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => c.DataPropertyName).ToList();
                    foreach (string k in new[] { "AnnouncementNumber", "AnnouncementFullId2", "AnnouncementNumber2", "AnnouncementPayer2", "AnnouncementWagons2", "DissolvedMailUtc", "LanacSkriven", "Deonica" }) Assert.IsFalse(vidljive.Contains(k), k);
                    Assert.AreEqual("Note,NajavaBroj,NajavaPlatilac,IsAdHoc,IsIZS,Rezi", string.Join(",", vidljive.SkipWhile(x => x != "Note").Take(6)));
                    Assert.AreEqual("IŽS", e.G.Columns["IsIZS"].HeaderText);
                    Assert.IsTrue(e.G.Columns["IsIZS"].ReadOnly && e.G.Columns["NajavaBroj"].ReadOnly);
                }
            }
        }

        [TestMethod]
        public void Baza_bez_skripte_radi_kao_pre()
        {
            var t = Tabela(true);
            Voz(t, 1, krenuo: true, raspusten: true); Voz(t, 2, glavni: 1, deo: 1);
            OperationsRepository.PripremiVozove(t);
            Assert.IsTrue(OperationsRepository.SkriptaNedostaje);
            Assert.AreEqual("1552", t.Rows[0]["NajavaBroj"]);
            Assert.AreEqual(false, t.Rows[0]["IsIZS"]);
            Assert.IsNull(t.GetChanges());
            using (var e = new Ekran("OperativniPlanVozovi")) e.Baza.Bind(t);
            OperationsRepository.PripremiVozove(Tabela());
            Assert.IsFalse(OperationsRepository.SkriptaNedostaje);
        }

        [TestMethod]
        public void Dodat_red_u_tabeli_mreze_ostaje_izabran_posle_cuvanja()
        {
            Func<int, DataTable> mreza = n =>
            {
                var t = new DataTable(); t.Columns.Add("ID", typeof(long));
                foreach (string k in OperationsRepository.EditableTables["OperativniPlanMreza"]) t.Columns.Add(k);
                for (int i = 1; i <= n; i++) t.Rows.Add(i, "Stanica " + i);
                t.AcceptChanges();
                return t;
            };
            using (var e = new Ekran("OperativniPlanMreza"))
            {
                e.Baza.Bind(mreza(5));
                e.Baza.Data.Rows.Add(DBNull.Value, "Nova");
                e.G.CurrentCell = e.G.Rows[5].Cells["Kolosek"];
                var pogled = new TabelaPogled(e.G);
                e.Baza.Data.AcceptChanges();
                e.Baza.Bind(mreza(6));
                pogled.Vrati(e.G);
                Assert.AreEqual("6/Kolosek", TabelaPogled.Kljuc(e.G.CurrentRow) + "/" + e.G.CurrentCell.OwningColumn.DataPropertyName);
            }
        }

        [TestMethod]
        public void Potpis_vozova_se_menja_sa_verzijom_i_brojem_redova()
        {
            DataTable t = Vozovi(3);
            Assert.AreEqual("3|3", OperationsRepository.PotpisVozova(t));
            t.Rows[0]["VerzijaReda"] = new byte[] { 0, 0, 0, 0, 0, 1, 0, 0 };
            Assert.AreEqual("3|65536", OperationsRepository.PotpisVozova(t));
            Assert.AreEqual("0|0", OperationsRepository.PotpisVozova(Tabela()));
        }

        // ---------------------------------------------------------------- pitanje i podsetnik

        [TestMethod]
        public void Podsetnik_ima_broj_vozova_i_najvise_15_redova()
        {
            Func<int, string> tekst = n =>
            {
                var t = new DataTable();
                foreach (string k in new[] { "Train", "From", "To" }) t.Columns.Add(k);
                t.Columns.Add("CompletedAtLocal", typeof(DateTime));
                for (int i = 1; i <= n; i++) t.Rows.Add("44" + i.ToString("000"), "Šid", "Ruma", i == 1 ? (object)DBNull.Value : T0);
                return PodsetnikEvidentiranja.Tekst(t);
            };
            Assert.AreEqual(2, tekst(2).Split('\n').Count(x => x.Contains("Ruma")));
            StringAssert.Contains(tekst(2), "44002");
            StringAssert.Contains(tekst(2), "Evidentiraj završene");
            Assert.AreEqual(PodsetnikEvidentiranja.NajviseRedova, tekst(20).Split('\n').Count(x => x.Contains("Ruma")));
            StringAssert.Contains(tekst(20), "20");
        }

        [TestMethod]
        public void Pitanje_prikazuje_sva_dugmad()
        {
            using (Form f = Pitanje.Napravi("Voz 44001 je već povezan sa najavom 1552.", "Povezivanje najave", "Učitaj ponovo (moja izmena se odbacuje)", "Zameni postojeću", "Odustani"))
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000);
                f.Show();
                var dugmad = f.Controls[0].Controls[1].Controls.Cast<Button>().ToList();
                Assert.AreEqual(3, dugmad.Count);
                foreach (Button b in dugmad) Assert.IsTrue(f.RectangleToScreen(f.ClientRectangle).Contains(b.RectangleToScreen(b.ClientRectangle)), b.Text);
                dugmad[1].PerformClick();
                Assert.AreEqual(1, f.Tag);
            }
        }
    }
}
