using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Važeća porudžbina platioca (dbo.Narocilo + planiranje.OP_VazecaPorudzbina), za prikaz i za proveru da se u međuvremenu nije promenila.
    internal sealed class NarudzbinaLargo
    {
        internal int Broj, OznakaModula;
        internal DateTime Datum;
        internal string Modul, Status, AliasStatus, Valuta;
        internal decimal Iznos;

        internal string Opis
        {
            get
            {
                return Broj + (Modul.Length > 0 ? " (" + Modul + (OznakaModula != 0 ? " " + OznakaModula : "") + ")" : "")
                    + " od " + Datum.ToString("dd.MM.yyyy") + ", status " + (Status.Length > 0 ? Status : "–")
                    + (AliasStatus.Length > 0 && AliasStatus != Status ? " / " + AliasStatus : "")
                    + ", iznos " + Iznos.ToString("N2") + " " + Valuta;
            }
        }
    }

    internal sealed class PrenosRezultat
    {
        internal bool Probni;
        internal readonly List<int> NoviKljucevi = new List<int>();
        internal readonly List<string> Redovi = new List<string>();
        internal string Tekst
        {
            get { return string.Join(Environment.NewLine, Redovi); }
        }
    }

    // Prenos stavki Largo ponude u važeću porudžbinu platioca (do 07.12.2026: zadnju; docs/ZADATAK_PONUDA_U_NARUDZBINU.md, odluke korisnika 07.12.2026).
    // Pravila:
    //  - Piše se samo u dbo.NarociloPostav (nove stavke), dbo.Narocilo (samo NaZnes), dbo.Povezave (veza PON → NAR) i dbo.PonudbaPostav
    //    (samo polja veze); ništa se ne briše.
    //  - Nova stavka nosi vezu na izvornu stavku ponude kao kad Largo uvozi ponudu (NaPVrstDokRef = 'PON', NaPStDokRef, NaPDokZap).
    //  - Iznosi se prepisuju iz ponude, srazmerno količini i preračunati u EUR ručno unetim kursom; PDV i popust se ne računaju iznova
    //    (Largo ih daje posle Alati / Preračun).
    //  - Svaki prenos ide prvo kao PROBNI (transakcija se poništava). Stvarni upis važi kad je NARUDZBINA_IZ_PONUDE_UPIS = 1 (OP_056).
    internal static class PonudaUNarudzbinuRepo
    {
        internal const string KljucUpis = "NARUDZBINA_IZ_PONUDE_UPIS";
        internal const string Evro = "EUR";

        // Ponude od 1.1. prethodne godine (ova i prethodna godina).
        internal static DateTime OdDatuma
        {
            get { return new DateTime(DateTime.Today.Year - 1, 1, 1); }
        }

        internal static bool UpisOmogucen()
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT TOP 1 Vrednost FROM planiranje.OP_Parametri WHERE Kljuc = @k AND VaziOd <= SYSDATETIME() ORDER BY VaziOd DESC", "@k", KljucUpis);
                return t.Rows.Count > 0 && !t.Rows[0].IsNull(0) && Convert.ToDecimal(t.Rows[0][0]) == 1m;
            }
        }

        // ---------- Čitanje ----------

        internal static DataTable Platioci()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT pa.PaSifra AS ID, RTRIM(pa.PaNaziv) + ' (' + CAST(pa.PaSifra AS varchar(10)) + ')' AS Naziv " +
                    "FROM dbo.Partnerji pa WHERE pa.PaSifra IN (SELECT PonPart FROM dbo.Ponudba WHERE PonDatPon >= @od) " +
                    "ORDER BY pa.PaNaziv, pa.PaSifra", "@od", OdDatuma);
        }

        internal static NarudzbinaLargo VazecaNarudzbina(int platilac)
        {
            using (var c = Db.Open())
                return VazecaNarudzbina(c, null, platilac);
        }

        // Važeća porudžbina platioca (Prodaja / Važeće porudžbine, OP_059; odluka korisnika 07.12.2026): prenos ide samo u nju.
        // Platilac bez važeće porudžbine nema u šta da prenese stavke.
        private static NarudzbinaLargo VazecaNarudzbina(SqlConnection c, SqlTransaction tx, int platilac)
        {
            if (Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_VazecaPorudzbina') AS O").Rows[0].IsNull(0))
                throw new InvalidOperationException("Na bazi nema tabele važećih porudžbina: pustite skriptu OP_059_VazecaPorudzbina.sql.");
            DataTable t = Db.Table(c, tx,
                "SELECT TOP 1 n.NaStNar, n.NaStNarModul, n.NaDatNar, RTRIM(n.NaModul) AS NaModul, RTRIM(n.NaStatus) AS NaStatus, RTRIM(n.NaAliasStatus) AS NaAliasStatus, " +
                "RTRIM(n.NaValutaCene) AS NaValutaCene, n.NaZnes FROM planiranje.OP_VazecaPorudzbina v JOIN dbo.Narocilo n ON n.NaStNar = v.NaStNar " +
                "WHERE v.PlatilacID = @p AND n.NaPartPlac = @p", "@p", platilac);
            if (t.Rows.Count == 0) return null;
            DataRow r = t.Rows[0];
            return new NarudzbinaLargo
            {
                Broj = Convert.ToInt32(r["NaStNar"]),
                OznakaModula = r.IsNull("NaStNarModul") ? 0 : Convert.ToInt32(r["NaStNarModul"]),
                Datum = Convert.ToDateTime(r["NaDatNar"]),
                Modul = Db.Text(r, "NaModul"),
                Status = Db.Text(r, "NaStatus"),
                AliasStatus = Db.Text(r, "NaAliasStatus"),
                Valuta = Db.Text(r, "NaValutaCene"),
                Iznos = r.IsNull("NaZnes") ? 0m : Convert.ToDecimal(r["NaZnes"])
            };
        }

        internal static DataTable Ponude(int platilac)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT p.PonStPon AS Ponuda, p.PonOznPon AS Oznaka, RTRIM(p.PonModul) AS Modul, p.PonDatPon AS Datum, p.PonDatVelja AS [Važi do], " +
                    "RTRIM(p.PonAliasStatus) AS Status, RTRIM(p.PonValutaCene) AS Valuta, p.PonZnes AS Iznos, ISNULL(s.Stavki, 0) AS Stavki " +
                    "FROM dbo.Ponudba p " +
                    "LEFT JOIN (SELECT PonPStPon, COUNT(*) AS Stavki FROM dbo.PonudbaPostav GROUP BY PonPStPon) s ON s.PonPStPon = p.PonStPon " +
                    "WHERE p.PonPart = @p AND p.PonDatPon >= @od ORDER BY p.PonDatPon DESC, p.PonStPon DESC", "@p", platilac, "@od", OdDatuma);
        }

        // Stavke ponude za izbor: „Izaberi“ i „Kol. za prenos“ menja korisnik; „Već preneto“ je zbir količina u stavkama porudžbina
        // koje pokazuju na stavku ponude (bez storniranih).
        internal static DataTable Stavke(int ponuda)
        {
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null,
                    "SELECT CAST(0 AS bit) AS Izaberi, s.PonPPonZap AS Zap, s.PonPIntParent AS Roditelj, s.PonPStPos AS RB, RTRIM(s.PonPOznaka) AS Oznaka, " +
                    "s.PonPSifra AS Artikal, RTRIM(s.PonPNaziv) AS Naziv, RTRIM(s.PonPEM) AS JM, s.PonPKol AS [Kol. ponuda], s.PonPKol AS [Kol. za prenos], " +
                    "s.PonPCenaEM AS Cena, s.PonPProcPopusta AS [Rabat %], ISNULL(n.Kolicina, 0) AS [Već preneto], n.Narudzbina AS [Zadnja porudžbina] " +
                    "FROM dbo.PonudbaPostav s " +
                    "LEFT JOIN (SELECT NaPDokZap, SUM(NaPKolNar) AS Kolicina, MAX(NaPStNar) AS Narudzbina FROM dbo.NarociloPostav " +
                    "           WHERE RTRIM(NaPVrstDokRef) = 'PON' AND NaPStDokRef = @n AND RTRIM(ISNULL(NaPStatus, '')) <> 'ST' GROUP BY NaPDokZap) n ON n.NaPDokZap = s.PonPPonZap " +
                    "WHERE s.PonPStPon = @n ORDER BY s.PonPStPos, s.PonPPonZap", "@n", ponuda);
            foreach (DataColumn k in t.Columns) k.ReadOnly = k.ColumnName != "Izaberi" && k.ColumnName != "Kol. za prenos";
            return t;
        }

        // Glavna stavka je sama sebi roditelj (IntParent = svoj ključ, ili 0 u starim podacima); podstavka pokazuje na ključ glavne.
        // Podstavka čija glavna nije u istoj ponudi računa se kao glavna.
        internal static int Glavna(int zap, int roditelj, ICollection<int> kljuceviPonude)
        {
            return roditelj == 0 || roditelj == zap || !kljuceviPonude.Contains(roditelj) ? zap : roditelj;
        }

        // ---------- Prenos ----------

        private sealed class StavkaPlana
        {
            internal DataRow Izvor;
            internal int Zap;
            internal decimal Kolicina;
            internal int? GlavnaZap;        // ključ glavne stavke ponude (za podstavku koja ide sa glavnom)
            internal int NoviZap;
        }

        // Ponuda → porudžbina: kolona ponude i kolona porudžbine (prepisuje se samo kad postoji u obe tabele).
        private static readonly string[,] Prepisi =
        {
            { "PonPOznaka", "NaPOznaka" }, { "PonPSifra", "NaPSifra" }, { "PonPSifMpPopa", "NaPSifMpPopa" }, { "PonPNaziv", "NaPNaziv" },
            { "PonPEM", "NaPEM" }, { "PonPEM2", "NaPEM2" }, { "PonPTipCen", "NaPTipCen" }, { "PonPProcPopusta", "NaPProcPopusta" },
            { "PonPZDavkom", "NaPZDavkom" }, { "PonPDavZapSt", "NaPDavZapSt" }, { "PonPStIzjave", "NaPStIzjave" },
            { "PonPMeraA", "NaPMeraA" }, { "PonPMeraB", "NaPMeraB" }, { "PonPMeraC", "NaPMeraC" }, { "PonPOpombaPlan", "NaPOpombaPlan" },
            { "PonPOpomba", "NaPOpomba" }, { "PonPOpomba2", "NaPOpomba2" }, { "PonPOpomba3", "NaPOpomba3" }, { "PonPNote", "NaPNote" },
            { "PonPIsCenaEM1", "NaPIsCenaEM1" }, { "PonPStatPlan1", "NaPStatPlan1" }, { "PonPKoda", "NaPKoda" }, { "PonPSifSkl", "NaPSifSkl" },
            { "PonPLokac", "NaPLokac" }, { "PonPSmSifra", "NaPSmSifra" }, { "PonPProjekt", "NaPProjekt" }, { "PonPStRisbe", "NaPStRisbe" },
            { "PonPStStandarda", "NaPStand" }, { "PonPMaterial", "NaPMaterial" }, { "PonPBarCode", "NaPBarCode" },
            { "PonPNetoKgEM", "NaPNetoKgEM" }, { "PonPBrutoKgEM", "NaPBrutoKgEM" }
        };
        private static readonly string[] Iznosi = { "ZnesPost", "ZnesSk", "ZnesPopusta", "ZnesDavka" };
        private static readonly string[] Cene = { "CenaEM", "Cena2EM", "Cena3EM" };

        // izabrane: ključ stavke ponude (PonPPonZap) → količina za prenos. kurs: koliko jedinica valute ponude vredi 1 EUR (za EUR 1).
        // probni = true: sve se izvrši (i okidači Larga), pa se transakcija poništi.
        internal static PrenosRezultat Prenesi(int platilac, int narudzbina, int ponuda, IDictionary<int, decimal> izabrane, decimal kurs, bool probni)
        {
            if (izabrane == null || izabrane.Count == 0) throw new FormatException("Izaberite bar jednu stavku ponude.");
            if (izabrane.Values.Any(k => k <= 0)) throw new FormatException("Količina za prenos mora biti veća od nule.");
            if (kurs <= 0) throw new FormatException("Kurs mora biti veći od nule.");
            if (!probni && !UpisOmogucen()) throw new InvalidOperationException("Stvarni upis u porudžbinu nije uključen (parametar " + KljucUpis + " = 0).");
            var rez = new PrenosRezultat { Probni = probni };

            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "LARGO_NAR_" + narudzbina);
                    NarudzbinaLargo nar = VazecaNarudzbina(c, tx, platilac);
                    if (nar == null) throw new InvalidOperationException("Platilac " + platilac + " nema važeću porudžbinu (Prodaja / Važeće porudžbine).");
                    if (nar.Broj != narudzbina)
                        throw new InvalidOperationException("Važeća porudžbina platioca više nije " + narudzbina + ", nego " + nar.Broj + " (u međuvremenu je obeležena druga). Osvežite prikaz.");

                    DataTable zag = Db.Table(c, tx, "SELECT PonStPon, PonPart, RTRIM(PonValutaCene) AS Valuta FROM dbo.Ponudba WHERE PonStPon = @n", "@n", ponuda);
                    if (zag.Rows.Count == 0) throw new InvalidOperationException("Ponuda " + ponuda + " ne postoji u Largu.");
                    if (zag.Rows[0].IsNull("PonPart") || Convert.ToInt32(zag.Rows[0]["PonPart"]) != platilac)
                        throw new InvalidOperationException("Ponuda " + ponuda + " nije ponuda platioca " + platilac + ".");
                    string valutaPonude = Db.Text(zag.Rows[0], "Valuta").Trim();
                    bool uEvrima = valutaPonude.Equals(Evro, StringComparison.OrdinalIgnoreCase);
                    if (uEvrima) kurs = 1m;

                    DataTable stavke = Db.Table(c, tx, "SELECT * FROM dbo.PonudbaPostav WHERE PonPStPon = @n ORDER BY PonPStPos, PonPPonZap", "@n", ponuda);
                    List<StavkaPlana> plan = Plan(stavke, izabrane, rez.Redovi);
                    if (plan.Count == 0) throw new InvalidOperationException("Nijedna izabrana stavka nije u ponudi " + ponuda + " (ili sve imaju količinu 0). Osvežite prikaz.");

                    // Šablon: zadnja stavka iste porudžbine, a ako je nema, zadnja stavka bilo koje porudžbine.
                    DataRow sablon = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.NarociloPostav WHERE NaPStNar = @n ORDER BY NaPStPos DESC, NaPNarZap DESC", "@n", narudzbina)
                        .Rows.Cast<DataRow>().FirstOrDefault()
                        ?? Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.NarociloPostav ORDER BY NaPNarZap DESC").Rows.Cast<DataRow>().FirstOrDefault();
                    if (sablon == null) throw new InvalidOperationException("U Largu nema nijedne stavke porudžbine koja može da posluži kao šablon (dbo.NarociloPostav je prazna).");

                    bool identitet = Identitet(c, tx, "dbo.NarociloPostav", "NaPNarZap");
                    int sledeciZap = 0;
                    if (!identitet)
                    {
                        Db.Lock(c, tx, "LARGO_BROJACI_NAR");
                        sledeciZap = Najveci(c, tx, "Narocilo", "NaPNarZap") + 1;
                    }
                    object maxPos = Db.Table(c, tx, "SELECT MAX(NaPStPos) FROM dbo.NarociloPostav WITH (UPDLOCK, HOLDLOCK) WHERE NaPStNar = @n", "@n", narudzbina).Rows[0][0];
                    int pos = maxPos == DBNull.Value ? 0 : Convert.ToInt32(maxPos);
                    int prviPos = pos + 1;

                    bool imaPovezave = Db.Table(c, tx, "SELECT CASE WHEN OBJECT_ID(N'dbo.Povezave') IS NOT NULL THEN 1 ELSE 0 END").Rows[0][0].Equals(1);
                    bool povIdentitet = imaPovezave && Identitet(c, tx, "dbo.Povezave", "PovStZapisa");
                    int sledecaPov = 0;
                    if (imaPovezave && !povIdentitet)
                    {
                        Db.Lock(c, tx, "LARGO_POVEZAVE");
                        sledecaPov = Najveci(c, tx, "Povezave", "PovStZapisa") + 1;
                    }

                    HashSet<string> koloneNar = Kolone(c, tx, "dbo.NarociloPostav");
                    string korisnik = Skrati(PlaniranjeDb.Korisnik, 16);
                    DateTime sada = DateTime.Now;
                    var nedostaju = new List<string>();
                    var bezKolicine = new List<int>();
                    decimal zbir = 0m;
                    int povezaveUpisano = 0, vezaNaPonudi = 0, vezaPreskocena = 0;
                    var cuvaneVeze = new List<string>();

                    foreach (StavkaPlana s in plan)
                    {
                        DataRow p = s.Izvor;
                        decimal kolPonude = Broj(p, "PonPKol");
                        bool bezKol = kolPonude == 0m;
                        decimal faktor = bezKol ? 1m : s.Kolicina / kolPonude;
                        // Bez preračuna (EUR, cela količina) vrednosti se prepisuju tačno; inače se zaokružuju na 2 decimale.
                        bool tacno = kurs == 1m && faktor == 1m;
                        int roditelj = s.GlavnaZap.HasValue ? plan.First(x => x.Zap == s.GlavnaZap.Value).NoviZap : 0;

                        var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < Prepisi.GetLength(0); i++)
                            if (p.Table.Columns.Contains(Prepisi[i, 0]) && koloneNar.Contains(Prepisi[i, 1]))
                                red[Prepisi[i, 1]] = Vrednost(p[Prepisi[i, 0]]);
                        // Veza na radni nalog prelazi kao u Largu; veza na raniju porudžbinu (NAR, iz ranijeg prenosa) ne prelazi.
                        string vezPonude = Tekst(p, "PonPVrstDokVez");
                        bool prenesiVez = vezPonude.Length > 0 && !vezPonude.Equals("NAR", StringComparison.OrdinalIgnoreCase);
                        red["NaPVrstDokVez"] = prenesiVez ? vezPonude : "";
                        red["NaPStDokVez"] = prenesiVez ? Vrednost(p["PonPStDokVez"]) : 0;
                        red["NaPDokVezZap"] = prenesiVez ? Vrednost(p["PonPDokVezZap"]) : 0;
                        if (p.Table.Columns.Contains("PonPDatDob") && !p.IsNull("PonPDatDob") && koloneNar.Contains("NaPRokDobave")) red["NaPRokDobave"] = p["PonPDatDob"];

                        red["NameOper"] = korisnik; red["Datum"] = sada.Date; red["NaPVpisalIme"] = korisnik; red["NaPVpisalDat"] = sada.Date;
                        red["NaPStNar"] = narudzbina; red["NaPStPos"] = ++pos;
                        red["NaPStatus"] = "OD"; red["NaPAliasStatus"] = "OD";
                        red["NaPVrstDokRef"] = "PON"; red["NaPStDokRef"] = ponuda; red["NaPDokZap"] = s.Zap;
                        red["NaPKolNar"] = s.Kolicina;
                        red["NaPKolNar2"] = Zaokruzi(Broj(p, "PonPKol2") * faktor, 4);
                        red["NaPKolOdpr"] = 0m;
                        foreach (string k in Cene)
                            if (p.Table.Columns.Contains("PonP" + k) && koloneNar.Contains("NaP" + k))
                                red["NaP" + k] = tacno ? Broj(p, "PonP" + k) : Zaokruzi(Broj(p, "PonP" + k) / kurs, 2);
                        if (bezKol)
                        {
                            // Ponuda bez količine nema iznos po jedinici: iznos je količina × cena (EUR) × (1 − rabat); Largo ga preračunava.
                            decimal cenaEur = tacno ? Broj(p, "PonPCenaEM") : Zaokruzi(Broj(p, "PonPCenaEM") / kurs, 2);
                            decimal iznos = Zaokruzi(s.Kolicina * cenaEur * (1m - Broj(p, "PonPProcPopusta") / 100m), 2);
                            red["NaPZnesPost"] = iznos; red["NaPZnesSk"] = iznos; red["NaPZnesPopusta"] = 0m; red["NaPZnesDavka"] = 0m;
                            bezKolicine.Add(Convert.ToInt32(p["PonPStPos"]));
                        }
                        else
                            foreach (string k in Iznosi)
                                red["NaP" + k] = tacno ? Broj(p, "PonP" + k) : Zaokruzi(Broj(p, "PonP" + k) * faktor / kurs, 2);
                        zbir += Convert.ToDecimal(red["NaPZnesPost"]);

                        if (identitet)
                        {
                            red["NaPIntParent"] = roditelj;     // glavna dobija svoj ključ posle INSERT-a
                            s.NoviZap = Ubaci(c, tx, "dbo.NarociloPostav", sablon, KopirajStavku, red, nedostaju, true);
                            if (roditelj == 0)
                                using (var cmd = Db.Command(c, tx, "UPDATE dbo.NarociloPostav SET NaPIntParent = NaPNarZap WHERE NaPNarZap = @z", "@z", s.NoviZap))
                                    cmd.ExecuteNonQuery();
                        }
                        else
                        {
                            s.NoviZap = sledeciZap++;
                            red["NaPNarZap"] = s.NoviZap;
                            red["NaPIntParent"] = roditelj == 0 ? s.NoviZap : roditelj;
                            Ubaci(c, tx, "dbo.NarociloPostav", sablon, KopirajStavku, red, nedostaju, false);
                        }
                        rez.NoviKljucevi.Add(s.NoviZap);

                        if (imaPovezave)
                        {
                            var pov = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                            {
                                { "NameOper", Skrati(PlaniranjeDb.Korisnik, 30) }, { "Datum", sada.Date },
                                { "PovSifVrDokNad", "PON" }, { "PovStZapNad", s.Zap }, { "PovSifVrDokPod", "NAR" }, { "PovStZapPod", s.NoviZap },
                                { "PovKolicina", (double)s.Kolicina }
                            };
                            if (!povIdentitet) pov["PovStZapisa"] = sledecaPov++;
                            Ubaci(c, tx, "dbo.Povezave", null, new string[0], pov, nedostaju, false);
                            povezaveUpisano++;
                        }

                        // Veza na ponudi: samo kad je prazna ili već pokazuje na porudžbinu; veza na radni nalog (RDN…) se ne dira.
                        using (var cmd = Db.Command(c, tx,
                            "UPDATE dbo.PonudbaPostav SET PonPVrstDokVez = 'NAR', PonPStDokVez = @nar, PonPDokVezZap = @novi " +
                            "WHERE PonPPonZap = @zap AND (RTRIM(ISNULL(PonPVrstDokVez, '')) = '' OR RTRIM(PonPVrstDokVez) = 'NAR')",
                            "@nar", narudzbina, "@novi", s.NoviZap, "@zap", s.Zap))
                        {
                            if (cmd.ExecuteNonQuery() > 0) vezaNaPonudi++;
                            else { vezaPreskocena++; cuvaneVeze.Add("RB " + p["PonPStPos"] + " (" + vezPonude + " " + Tekst(p, "PonPStDokVez") + ")"); }
                        }
                    }

                    // Iznos zaglavlja: samo se dodaje zbir prepisanih iznosa (odluka korisnika); tačan iznos daje Largo posle Alati / Preračun.
                    using (var cmd = Db.Command(c, tx, "UPDATE dbo.Narocilo SET NaZnes = ISNULL(NaZnes, 0) + @z WHERE NaStNar = @n", "@z", zbir, "@n", narudzbina))
                        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Iznos porudžbine " + narudzbina + " nije uvećan.");

                    // Provera pre potvrde ili poništavanja: sve nove stavke postoje i pokazuju na ovu ponudu.
                    string kljucevi = string.Join(",", rez.NoviKljucevi.Select(k => k.ToString()));
                    DataTable prov = Db.Table(c, tx,
                        "SELECT (SELECT COUNT(*) FROM dbo.NarociloPostav WHERE NaPStNar = @n AND NaPNarZap IN (" + kljucevi + ") " +
                        "        AND RTRIM(NaPVrstDokRef) = 'PON' AND NaPStDokRef = @p) AS Redova, " +
                        "(SELECT NaZnes FROM dbo.Narocilo WHERE NaStNar = @n) AS Znes", "@n", narudzbina, "@p", ponuda);
                    int redova = Convert.ToInt32(prov.Rows[0]["Redova"]);
                    if (redova != plan.Count)
                        throw new InvalidOperationException("Posle upisa porudžbina " + narudzbina + " ima " + redova + " novih stavki sa vezom na ponudu " + ponuda + " umesto " + plan.Count + " (okidač ili ograničenje).");
                    decimal noviZnes = prov.Rows[0].IsNull("Znes") ? 0m : Convert.ToDecimal(prov.Rows[0]["Znes"]);
                    if (noviZnes != nar.Iznos + zbir)
                        throw new InvalidOperationException("Iznos porudžbine posle upisa (" + noviZnes.ToString("N2") + ") nije stari iznos + zbir stavki (" + (nar.Iznos + zbir).ToString("N2") + ").");

                    rez.Redovi.Insert(0, (probni ? "PROBNI UPIS (ništa se ne čuva): " : "Upisano u Largo: ") + RecStavki(plan.Count) + " iz ponude " + ponuda
                        + " u porudžbinu " + nar.Opis + ", od rednog broja " + prviPos + ".");
                    if (!uEvrima)
                        rez.Redovi.Add("Ponuda je u " + (valutaPonude.Length > 0 ? valutaPonude : "valuti koja nije upisana") + ": cene i iznosi su podeljeni kursom "
                            + kurs.ToString("0.####") + " (1 EUR = " + kurs.ToString("0.####") + " " + valutaPonude + ") i zaokruženi na 2 decimale.");
                    if (!nar.Valuta.Equals(Evro, StringComparison.OrdinalIgnoreCase))
                        rez.Redovi.Add("PAŽNJA: porudžbina je u valuti " + (nar.Valuta.Length > 0 ? nar.Valuta : "(nije upisana)") + ", a stavke su upisane u EUR.");
                    if (nar.Status.Length > 0 && !nar.Status.Equals("OD", StringComparison.OrdinalIgnoreCase))
                        rez.Redovi.Add("Porudžbina je u statusu " + nar.Status + " (upis nije blokiran, odluka 07.12.2026).");
                    rez.Redovi.Add("Iznos porudžbine (NaZnes) uvećan je za " + zbir.ToString("N2") + ": " + nar.Iznos.ToString("N2") + " → " + noviZnes.ToString("N2") + ".");
                    rez.Redovi.Add(imaPovezave ? "Veza dokumenata (dbo.Povezave PON → NAR): upisano redova " + povezaveUpisano + "." : "Tabela dbo.Povezave ne postoji: veza dokumenata nije upisana.");
                    rez.Redovi.Add("Veza na stavkama ponude (NAR " + narudzbina + "): " + vezaNaPonudi + (vezaPreskocena > 0
                        ? "; nije upisana kod " + vezaPreskocena + " (stavka već ima vezu na drugi dokument, ostaje): " + string.Join(", ", cuvaneVeze) : "") + ".");
                    if (bezKolicine.Count > 0)
                        rez.Redovi.Add("Stavke ponude bez količine (RB " + string.Join(", ", bezKolicine) + "): iznos = količina × cena × (1 − rabat), popust i PDV 0 – preračunajte u Largu.");
                    rez.Redovi.Add("Novi ključevi stavki (NaPNarZap): " + kljucevi + (identitet ? " (identity)" : " (MAX + 1 sa arhivom)") + ".");
                    List<string> skraceno = nedostaju.Where(x => x.StartsWith("SKRAĆENO ")).Select(x => x.Substring(9)).Distinct().ToList();
                    List<string> preskoceno = nedostaju.Where(x => !x.StartsWith("SKRAĆENO ")).Distinct().ToList();
                    if (skraceno.Count > 0) rez.Redovi.Add("Tekst duži od kolone je skraćen: " + string.Join("; ", skraceno) + ".");
                    if (preskoceno.Count > 0) rez.Redovi.Add("Kolone koje upis očekuje, a ne postoje u tabeli (preskočene): " + string.Join(", ", preskoceno) + ".");
                    rez.Redovi.Add("Otvorite porudžbinu " + narudzbina + " u Largu i uradite Alati / Preračun (PDV, popust i iznos zaglavlja računa Largo).");

                    if (probni) tx.Rollback(); else tx.Commit();
                    return rez;
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    throw;
                }
            }
        }

        // Redosled kao u ponudi: glavna stavka, pa njene podstavke. Izabrana glavna nosi sve svoje podstavke, srazmerno novoj količini;
        // podstavka izabrana bez glavne ide kao samostalna stavka; podstavka sa količinom 0 se preskače.
        private static List<StavkaPlana> Plan(DataTable stavke, IDictionary<int, decimal> izabrane, List<string> napomene)
        {
            var kljucevi = new HashSet<int>(stavke.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["PonPPonZap"])));
            Func<DataRow, int> glavna = r => Glavna(Convert.ToInt32(r["PonPPonZap"]), r.IsNull("PonPIntParent") ? 0 : Convert.ToInt32(r["PonPIntParent"]), kljucevi);
            var plan = new List<StavkaPlana>();
            var uPlanu = new HashSet<int>();
            int preskoceno = 0;
            foreach (DataRow g in stavke.Rows)
            {
                int zap = Convert.ToInt32(g["PonPPonZap"]);
                bool jeGlavna = glavna(g) == zap;
                decimal kol;
                if (jeGlavna && izabrane.TryGetValue(zap, out kol))
                {
                    plan.Add(new StavkaPlana { Izvor = g, Zap = zap, Kolicina = kol });
                    uPlanu.Add(zap);
                    decimal kolGlavne = Broj(g, "PonPKol");
                    decimal faktor = kolGlavne == 0m ? 1m : kol / kolGlavne;
                    foreach (DataRow m in stavke.Rows)
                    {
                        int zapM = Convert.ToInt32(m["PonPPonZap"]);
                        if (zapM == zap || glavna(m) != zap) continue;
                        decimal kolM = Zaokruzi(Broj(m, "PonPKol") * faktor, 4);
                        if (kolM == 0m) { preskoceno++; continue; }
                        plan.Add(new StavkaPlana { Izvor = m, Zap = zapM, Kolicina = kolM, GlavnaZap = zap });
                        uPlanu.Add(zapM);
                    }
                }
            }
            // Podstavke izabrane bez svoje glavne: samostalne stavke, na kraju, redom iz ponude.
            foreach (DataRow m in stavke.Rows)
            {
                int zap = Convert.ToInt32(m["PonPPonZap"]);
                decimal kol;
                if (uPlanu.Contains(zap) || !izabrane.TryGetValue(zap, out kol)) continue;
                plan.Add(new StavkaPlana { Izvor = m, Zap = zap, Kolicina = kol });
                uPlanu.Add(zap);
                napomene.Add("Podstavka RB " + m["PonPStPos"] + " je preneta bez svoje glavne stavke, kao samostalna stavka.");
            }
            if (preskoceno > 0) napomene.Add("Preskočeno podstavki sa količinom 0: " + preskoceno + ".");
            return plan;
        }

        // Iz šablona: plan stavke; ostale kolone šablona prelaze samo ako su obavezne bez podrazumevane vrednosti.
        private static readonly string[] KopirajStavku = { "NaPStatPlan" };

        private static bool Identitet(SqlConnection c, SqlTransaction tx, string tabela, string kolona)
        {
            object v = Db.Table(c, tx, "SELECT COLUMNPROPERTY(OBJECT_ID(@t), @k, 'IsIdentity')", "@t", tabela, "@k", kolona).Rows[0][0];
            return v != DBNull.Value && Convert.ToInt32(v) == 1;
        }

        private static HashSet<string> Kolone(SqlConnection c, SqlTransaction tx, string tabela)
        {
            return new HashSet<string>(Db.Table(c, tx, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", "@t", tabela).Rows.Cast<DataRow>()
                .Select(r => Convert.ToString(r["name"])), StringComparer.OrdinalIgnoreCase);
        }

        // Najveći broj u koloni, preko svih tabela dokumenta i njegovih arhiva (dbo.<prefiks>…), sa zaključavanjem do kraja transakcije
        // (kao PonudeLargoRepo.Najveci). Prefiks i kolona su konstante iz koda.
        private static int Najveci(SqlConnection c, SqlTransaction tx, string prefiksTabele, string kolona)
        {
            var delovi = new List<string>();
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT t.name AS Tabela FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id " +
                "WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name LIKE @p + N'%' AND c.name = @k ORDER BY t.name", "@p", prefiksTabele, "@k", kolona).Rows)
                delovi.Add("SELECT MAX([" + kolona + "]) AS M FROM dbo.[" + Convert.ToString(r["Tabela"]) + "] WITH (UPDLOCK, HOLDLOCK)");
            if (delovi.Count == 0) return 0;
            object v = Db.Table(c, tx, "SELECT MAX(M) FROM (" + string.Join(" UNION ALL ", delovi) + ") x").Rows[0][0];
            return v == DBNull.Value ? 0 : Convert.ToInt32(v);
        }

        // INSERT jednog reda kao PonudeLargoRepo.Ubaci: kolone iz sys.columns (bez identity, computed i timestamp); vrednost je „preko“,
        // ili iz šablona za kolone sa spiska i za obavezne kolone bez podrazumevane vrednosti. saKljucem: vraća SCOPE_IDENTITY().
        private static int Ubaci(SqlConnection c, SqlTransaction tx, string tabela, DataRow sablon, string[] kopiraj, Dictionary<string, object> preko, List<string> nedostaju, bool saKljucem)
        {
            DataTable kol = Db.Table(c, tx,
                "SELECT name, system_type_id AS Tip, is_nullable AS MozeNull, CASE WHEN default_object_id <> 0 THEN 1 ELSE 0 END AS ImaDefault, " +
                "CASE WHEN system_type_id IN (35, 99) OR max_length = -1 THEN -1 WHEN system_type_id IN (231, 239) THEN max_length / 2 " +
                "WHEN system_type_id IN (167, 175) THEN max_length ELSE 0 END AS Duzina " +
                "FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_identity = 0 AND is_computed = 0 AND system_type_id <> 189 ORDER BY column_id", "@t", tabela);
            var imena = new List<string>(); var vrednosti = new List<string>(); var args = new List<object>();
            var poznate = new HashSet<string>(kol.Rows.Cast<DataRow>().Select(r => Convert.ToString(r["name"])), StringComparer.OrdinalIgnoreCase);
            foreach (string k in preko.Keys) if (!poznate.Contains(k)) nedostaju.Add(tabela + "." + k);
            int n = 0;
            foreach (DataRow k in kol.Rows)
            {
                string ime = Convert.ToString(k["name"]);
                object v;
                if (!preko.TryGetValue(ime, out v))
                {
                    bool obavezna = !Convert.ToBoolean(k["MozeNull"]) && Convert.ToInt32(k["ImaDefault"]) == 0;
                    if (!kopiraj.Contains(ime, StringComparer.OrdinalIgnoreCase) && !obavezna) continue;
                    v = sablon != null && sablon.Table.Columns.Contains(ime) ? sablon[ime] : DBNull.Value;
                }
                int duzina = Convert.ToInt32(k["Duzina"]);
                var s = v as string;
                if (s != null && duzina > 0 && s.Length > duzina)
                {
                    v = s.Substring(0, duzina);
                    nedostaju.Add("SKRAĆENO " + tabela + "." + ime + " na " + duzina + " znakova (bilo " + s.Length + ")");
                }
                string par = "@v" + n++;
                int tip = Convert.ToInt32(k["Tip"]);
                imena.Add("[" + ime + "]");
                vrednosti.Add(tip == 35 ? "CAST(" + par + " AS varchar(max))" : tip == 99 ? "CAST(" + par + " AS nvarchar(max))" : par);
                args.Add(par); args.Add(v ?? DBNull.Value);
            }
            string sql = "INSERT " + tabela + " (" + string.Join(", ", imena) + ") VALUES (" + string.Join(", ", vrednosti) + ")";
            if (!saKljucem)
            {
                using (var cmd = Db.Command(c, tx, sql, args.ToArray())) cmd.ExecuteNonQuery();
                return 0;
            }
            using (var cmd = Db.Command(c, tx, sql + "; SELECT CAST(SCOPE_IDENTITY() AS int)", args.ToArray()))
                return Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Tekst bez praznina na kraju (char kolone Larga), da skraćivanje na dužinu kolone ne prijavljuje same razmake.
        private static object Vrednost(object v)
        {
            var s = v as string;
            return s != null ? s.TrimEnd() : v;
        }

        private static decimal Broj(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToDecimal(r[kolona]) : 0m;
        }

        private static decimal Zaokruzi(decimal v, int decimala)
        {
            return Math.Round(v, decimala, MidpointRounding.AwayFromZero);
        }

        private static string Tekst(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToString(r[kolona]).Trim() : "";
        }

        private static string Skrati(string s, int n)
        {
            return s == null ? null : s.Length <= n ? s : s.Substring(0, n);
        }

        // „1 stavka“, „2 stavke“, „5 stavki“ (11–14 kao 5).
        private static string RecStavki(int n)
        {
            int k = n % 100;
            return n + (k >= 11 && k <= 14 ? " stavki" : n % 10 == 1 ? " stavka" : n % 10 >= 2 && n % 10 <= 4 ? " stavke" : " stavki");
        }
    }
}
