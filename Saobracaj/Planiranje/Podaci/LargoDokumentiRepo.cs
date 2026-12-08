using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Ponuda (dbo.Ponudba / PonudbaPostav) ili porudžbina (dbo.Narocilo / NarociloPostav) iz Larga. Kolone se razlikuju samo po
    // prefiksu (Pon / Na, PonP / NaP) i u nekoliko imena (datum, platilac, količina), pa jedan opis služi za obe vrste.
    internal sealed class VrstaDokumenta
    {
        internal string Sifra, Naziv, Mnozina, Tabela, TabelaP, Prefiks, Kljuc, KljucP, VezaP, Z, S;
        internal string KolDatum, KolPlatilac, KolPrimalac, KolKol, KolKol2, Brojac;

        internal bool JePonuda { get { return Sifra == "PON"; } }

        internal static readonly VrstaDokumenta Ponuda = new VrstaDokumenta
        {
            Sifra = "PON", Naziv = "Ponuda", Mnozina = "Ponude", Tabela = "dbo.Ponudba", TabelaP = "dbo.PonudbaPostav", Prefiks = "Ponudba",
            Kljuc = "PonStPon", KljucP = "PonPPonZap", VezaP = "PonPStPon", Z = "Pon", S = "PonP",
            KolDatum = "PonDatPon", KolPlatilac = "PonPart", KolPrimalac = "PonPartPrjm", KolKol = "PonPKol", KolKol2 = "PonPKol2",
            Brojac = "LARGO_BROJACI"
        };

        internal static readonly VrstaDokumenta Narudzbina = new VrstaDokumenta
        {
            Sifra = "NAR", Naziv = "Porudžbina", Mnozina = "Porudžbine", Tabela = "dbo.Narocilo", TabelaP = "dbo.NarociloPostav", Prefiks = "Narocilo",
            Kljuc = "NaStNar", KljucP = "NaPNarZap", VezaP = "NaPStNar", Z = "Na", S = "NaP",
            KolDatum = "NaDatNar", KolPlatilac = "NaPartPlac", KolPrimalac = "NaPartPrjm", KolKol = "NaPKolNar", KolKol2 = "NaPKolNar2",
            Brojac = "LARGO_BROJACI_NAR"
        };

        // Polja zaglavlja koja se unose na ekranu: naziv na ekranu → kolona Larga. Izbor polja je po popunjenosti dokumenata od 2025
        // (analiza 07.12.2026): kolone koje su prazne u svim dokumentima (Zastopnik, SmSifra2, Spediter…, Sanitar…) se ne prikazuju.
        internal IList<KeyValuePair<string, string>> Zaglavlje
        {
            get
            {
                var z = new List<KeyValuePair<string, string>>
                {
                    P("Datum", KolDatum), P("PlatilacID", KolPlatilac), P("PrimalacID", KolPrimalac), P("Kontakt", Z + "KontOseba"),
                    P("ReferentID", Z + "Refer"), P("MestoTroska", Z + "SmSifra"), P("Valuta", Z + "ValutaCene"), P("UsloviID", Z + "DobPogoji"),
                    P("NacinDobaveID", Z + "NacinDobave"), P("NacinPlacanjaID", Z + "NacinPlacila"), P("DanaDoPlacanja", Z + "DniDoPlac"),
                    P("Jezik", Z + "JezikIzp"), P("Modul", Z + "Modul"), P("Napomena1", Z + "Opomba1"), P("Napomena2", Z + "Opomba2"), P("Napomena3", Z + "Opomba3")
                };
                if (JePonuda) { z.Add(P("DatumUpita", "PonDatPovpr")); z.Add(P("VaziDo", "PonDatVelja")); }
                else { z.Add(P("BrojKupca", "NaStKupNar")); z.Add(P("ObjekatID", "NaSifObjekt")); }
                return z;
            }
        }

        private static KeyValuePair<string, string> P(string polje, string kolona) { return new KeyValuePair<string, string>(polje, kolona); }
    }

    // Dokument za ekran: zaglavlje (red sa nazivima polja iz VrstaDokumenta.Zaglavlje + Broj, Status, Iznos) i stavke.
    // Otisak je stanje dokumenta pri čitanju; čuvanje ga upoređuje sa bazom, da ne prepiše izmenu iz Larga.
    internal sealed class DokumentLargo
    {
        internal VrstaDokumenta Vrsta;
        internal int? Broj;
        internal DataRow Zaglavlje;
        internal DataTable Stavke;
        internal string Otisak;
    }

    internal sealed class LargoSifarnici
    {
        internal DataTable Partneri, Referenti, Uslovi, NaciniDobave, NaciniPlacanja, Objekti, Artikli;
        internal string[] MestaTroska, Valute, Jezici, Moduli;
    }

    // Unos i izmena ponuda i porudžbina Larga (docs/LARGO_DOKUMENTI.md, 07.12.2026). Pravila:
    //  - Brojevi su MAX + 1 sa arhivama pod aplikativnim zaključavanjem (kao PonudeLargoRepo i PonudaUNarudzbinuRepo).
    //  - Nov red se piše po šablonu: poslednji dokument istog platioca (ili poslednji uopšte) za kolone koje ekran ne određuje.
    //  - Iznos stavke = količina × cena × (1 − rabat %) (98% stavki od 2025); PDV stavke se ne računa: zadržava se odnos iz Larga,
    //    a nova stavka ima PDV 0 (PDV ima 4% stavki; tačan iznos daje Largo posle Alati / Preračun).
    //  - Iznos zaglavlja = zbir „Ukupno“ (ZnesSk) svih stavki (važi za sve dokumente od 2025).
    //  - Zatvorena ponuda (ZA) zatvara i stavke (kao u Largu: 1.175 od 1.175 stavki); kod porudžbine status zaglavlja ne menja stavke.
    //  - Svako čuvanje ide prvo kao PROBNO (transakcija se poništava). Stvarni upis važi kad je LARGO_DOKUMENTI_UPIS = 1 (OP_058).
    internal static class LargoDokumentiRepo
    {
        internal const string KljucUpis = "LARGO_DOKUMENTI_UPIS";
        internal static readonly string[] Statusi = { "OD", "PO", "ZA", "ST" };
        internal static readonly string[] StatusiStavke = { "OD", "ZA" };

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

        // ---------- Šifarnici ----------

        internal static LargoSifarnici Sifarnici()
        {
            var s = new LargoSifarnici();
            using (var c = Db.Open())
            {
                s.Partneri = Db.Table(c, null, "SELECT CAST(PaSifra AS int) AS ID, RTRIM(PaNaziv) + ' (' + CAST(PaSifra AS varchar(10)) + ')' AS Naziv FROM dbo.Partnerji ORDER BY PaNaziv, PaSifra");
                s.Referenti = Db.Table(c, null, "SELECT CAST(DeSifra AS int) AS ID, RTRIM(DePriimek) + ' ' + RTRIM(DeIme) AS Naziv FROM dbo.Delavci ORDER BY DePriimek, DeIme");
                s.Uslovi = Db.Table(c, null, "SELECT CAST(DobPSifra AS int) AS ID, RTRIM(DobPOpis) AS Naziv FROM dbo.DobavPogoji ORDER BY DobPOpis");
                s.NaciniDobave = Db.Table(c, null, "SELECT CAST(NDobSifra AS int) AS ID, RTRIM(NDobOpis) AS Naziv FROM dbo.NacinDobave ORDER BY NDobSifra");
                s.NaciniPlacanja = Db.Table(c, null, "SELECT CAST(NPlacSifra AS int) AS ID, RTRIM(NPlacOpis) AS Naziv FROM dbo.NacinPlac ORDER BY NPlacSifra");
                s.Objekti = Db.Table(c, null, "SELECT CAST(ID AS int) AS ID, RTRIM(Naziv) AS Naziv FROM dbo.TipSaobPrevoza ORDER BY ID");
                s.Artikli = Db.Table(c, null,
                    "SELECT CAST(MpSifra AS int) AS ID, RTRIM(MpNaziv) + ' (' + CAST(MpSifra AS varchar(10)) + ')' AS Naziv FROM dbo.MaticniPodatki " +
                    "WHERE LEN(RTRIM(ISNULL(MpNaziv, ''))) > 0 ORDER BY MpNaziv, MpSifra");
                s.MestaTroska = Vrednosti(c, "SELECT DISTINCT RTRIM(PonSmSifra) FROM dbo.Ponudba WHERE PonDatPon >= @od UNION SELECT DISTINCT RTRIM(NaSmSifra) FROM dbo.Narocilo WHERE NaDatNar >= @od", "VUCA");
                s.Valute = Vrednosti(c, "SELECT DISTINCT RTRIM(PonValutaCene) FROM dbo.Ponudba WHERE PonDatPon >= @od UNION SELECT DISTINCT RTRIM(NaValutaCene) FROM dbo.Narocilo WHERE NaDatNar >= @od", "EUR", "RSD");
                s.Jezici = Vrednosti(c, "SELECT RTRIM(JezSifra) FROM dbo.JezikIzp", "SR", "EN");
                s.Moduli = Vrednosti(c, "SELECT DISTINCT RTRIM(PonModul) FROM dbo.Ponudba WHERE PonDatPon >= @od UNION SELECT DISTINCT RTRIM(NaModul) FROM dbo.Narocilo WHERE NaDatNar >= @od", "INO", "DOMA");
            }
            return s;
        }

        private static string[] Vrednosti(SqlConnection c, string sql, params string[] uvek)
        {
            var v = new List<string>(uvek);
            foreach (DataRow r in Db.Table(c, null, sql, "@od", OdDatuma).Rows)
            {
                string s = r.IsNull(0) ? "" : Convert.ToString(r[0]).Trim();
                if (s.Length > 0 && !v.Contains(s, StringComparer.OrdinalIgnoreCase)) v.Add(s);
            }
            return v.ToArray();
        }

        // ---------- Čitanje ----------

        internal static DataTable Lista(VrstaDokumenta v, DateTime od)
        {
            string Z = v.Z, S = v.S;
            string posebno = v.JePonuda
                ? "h.PonDatVelja AS [Važi do], ISNULL(n.Porudzbine, 0) AS [U porudžbinama] "
                : "RTRIM(h.NaStKupNar) AS [Br. kupca], o.Ponude AS [Iz ponude] ";
            string spoj = v.JePonuda
                ? "LEFT JOIN (SELECT NaPStDokRef, COUNT(DISTINCT NaPStNar) AS Porudzbine FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' GROUP BY NaPStDokRef) n ON n.NaPStDokRef = h.PonStPon "
                : "LEFT JOIN (SELECT NaPStNar, MAX(NaPStDokRef) AS Ponude FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' GROUP BY NaPStNar) o ON o.NaPStNar = h.NaStNar ";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT h." + v.Kljuc + " AS Broj, h." + v.KolDatum + " AS Datum, RTRIM(h." + Z + "AliasStatus) AS Status, RTRIM(h." + Z + "Modul) AS Modul, " +
                    "RTRIM(pa.PaNaziv) AS Platilac, h." + v.KolPlatilac + " AS [Šifra platioca], RTRIM(h." + Z + "ValutaCene) AS Valuta, h." + Z + "Znes AS Iznos, " +
                    "ISNULL(s.Stavki, 0) AS Stavki, " + posebno + ", RTRIM(h." + Z + "VpisalIme) AS Upisao " +
                    "FROM " + v.Tabela + " h " +
                    "LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = h." + v.KolPlatilac + " " +
                    "LEFT JOIN (SELECT " + v.VezaP + ", COUNT(*) AS Stavki FROM " + v.TabelaP + " GROUP BY " + v.VezaP + ") s ON s." + v.VezaP + " = h." + v.Kljuc + " " +
                    spoj +
                    "WHERE h." + v.KolDatum + " >= @od ORDER BY h." + v.KolDatum + " DESC, h." + v.Kljuc + " DESC", "@od", od);
        }

        internal static DokumentLargo Ucitaj(VrstaDokumenta v, int broj)
        {
            using (var c = Db.Open())
            {
                DataTable z = Db.Table(c, null, "SELECT " + SelectZaglavlja(v) + " FROM " + v.Tabela + " h WHERE h." + v.Kljuc + " = @b", "@b", broj);
                if (z.Rows.Count == 0) throw new InvalidOperationException(v.Naziv + " " + broj + " ne postoji u Largu.");
                return new DokumentLargo { Vrsta = v, Broj = broj, Zaglavlje = z.Rows[0], Stavke = Stavke(c, null, v, broj), Otisak = Otisak(c, null, v, broj) };
            }
        }

        private static string SelectZaglavlja(VrstaDokumenta v)
        {
            var d = new List<string> { "h." + v.Kljuc + " AS Broj", "RTRIM(h." + v.Z + "Status) AS Status", "h." + v.Z + "Znes AS Iznos" };
            foreach (KeyValuePair<string, string> p in v.Zaglavlje)
                // Šifre su int (izbor u formi poredi int, a DobPogoji/NacinDobave… su smallint).
                d.Add((p.Key.EndsWith("ID") || p.Key == "DanaDoPlacanja" ? "CAST(h." + p.Value + " AS int)"
                    : p.Key.StartsWith("Datum") || p.Key == "VaziDo" ? "h." + p.Value : "RTRIM(h." + p.Value + ")") + " AS [" + p.Key + "]");
            return string.Join(", ", d);
        }

        // Stavke za ekran. „Zap“ je ključ stavke (prazan za novu), Ref… je veza na izvorni dokument (PON → NAR, PKU → PON).
        private static DataTable Stavke(SqlConnection c, SqlTransaction tx, VrstaDokumenta v, int broj)
        {
            string S = v.S;
            string posebno = v.JePonuda
                ? "ISNULL(n.Kolicina, 0) AS [U porudžbini], CAST(NULL AS decimal(15,4)) AS Otpremljeno "
                : "CAST(NULL AS decimal(15,4)) AS [U porudžbini], s.NaPKolOdpr AS Otpremljeno ";
            string spoj = v.JePonuda
                ? "LEFT JOIN (SELECT NaPDokZap, SUM(NaPKolNar) AS Kolicina FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' AND NaPStDokRef = @b " +
                  "           AND RTRIM(ISNULL(NaPStatus, '')) <> 'ST' GROUP BY NaPDokZap) n ON n.NaPDokZap = s.PonPPonZap "
                : "";
            DataTable t = Db.Table(c, tx,
                "SELECT s." + v.KljucP + " AS Zap, s." + S + "IntParent AS Roditelj, s." + S + "StPos AS RB, RTRIM(s." + S + "Oznaka) AS Oznaka, " +
                "s." + S + "Sifra AS Artikal, RTRIM(m.MpNaziv) AS [Naziv artikla], RTRIM(s." + S + "Naziv) AS Naziv, RTRIM(s." + S + "EM) AS JM, s." + v.KolKol + " AS Kol, " +
                "RTRIM(s." + S + "EM2) AS JM2, s." + v.KolKol2 + " AS Kol2, s." + S + "CenaEM AS Cena, ISNULL(s." + S + "ProcPopusta, 0) AS [Rabat %], " +
                "s." + S + "ZnesPost AS Iznos, s." + S + "ZnesDavka AS PDV, s." + S + "ZnesSk AS Ukupno, RTRIM(s." + S + "Status) AS Status, " +
                "RTRIM(s." + S + "Opomba) AS Napomena, s." + S + "NetoKg AS [Neto kg], " + posebno + ", " +
                "RTRIM(s." + S + "VrstDokRef) AS RefVrsta, s." + S + "StDokRef AS RefBroj, s." + S + "DokZap AS RefZap " +
                "FROM " + v.TabelaP + " s LEFT JOIN dbo.MaticniPodatki m ON m.MpSifra = s." + S + "Sifra " + spoj +
                "WHERE s." + v.VezaP + " = @b ORDER BY s." + S + "StPos, s." + v.KljucP, "@b", broj);
            Pripremi(t);
            return t;
        }

        // Kolone koje menja korisnik; ostale se samo prikazuju. Posle čitanja nijedan red nije izmenjen (AcceptChanges).
        internal static readonly string[] IzmenljiveStavke = { "Kol", "Kol2", "Cena", "Rabat %", "Status", "Napomena", "Neto kg" };

        private static void Pripremi(DataTable t)
        {
            foreach (DataColumn k in t.Columns) k.ReadOnly = false;
            t.AcceptChanges();
        }

        // Prazne stavke iste strukture kao Stavke (za nov dokument).
        internal static DataTable PraznaTabelaStavki(VrstaDokumenta v)
        {
            using (var c = Db.Open())
                return Stavke(c, null, v, -1);
        }

        // Stanje dokumenta u bazi: zaglavlje i zbir stavki. Promena u Largu (ili na drugom računaru) menja otisak.
        private static string Otisak(SqlConnection c, SqlTransaction tx, VrstaDokumenta v, int broj)
        {
            DataTable t = Db.Table(c, tx,
                "SELECT CONVERT(varchar(23), h.Datum, 121) + '|' + RTRIM(h.NameOper) + '|' + RTRIM(h." + v.Z + "Status) + '|' + CAST(h." + v.Z + "Znes AS varchar(30)) + '|' + " +
                "CAST(ISNULL(s.N, 0) AS varchar(10)) + '|' + ISNULL(CONVERT(varchar(23), s.Dat, 121), '') + '|' + CAST(ISNULL(s.Zbir, 0) AS varchar(30)) + '|' + CAST(ISNULL(s.Kol, 0) AS varchar(30)) AS O " +
                "FROM " + v.Tabela + " h LEFT JOIN (SELECT " + v.VezaP + ", COUNT(*) AS N, MAX(Datum) AS Dat, SUM(" + v.S + "ZnesSk) AS Zbir, SUM(" + v.KolKol + ") AS Kol " +
                "FROM " + v.TabelaP + " GROUP BY " + v.VezaP + ") s ON s." + v.VezaP + " = h." + v.Kljuc + " WHERE h." + v.Kljuc + " = @b", "@b", broj);
            return t.Rows.Count == 0 ? null : Convert.ToString(t.Rows[0][0]);
        }

        // Podrazumevano zaglavlje novog dokumenta: poslednji dokument iste vrste tog platioca (uslovi, referent, jezik…).
        internal static DataRow PodrazumevanoZaglavlje(VrstaDokumenta v, int platilac)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT TOP 1 " + SelectZaglavlja(v) + " FROM " + v.Tabela + " h WHERE h." + v.KolPlatilac + " = @p ORDER BY h." + v.Kljuc + " DESC", "@p", platilac);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }

        internal static DataRow Artikal(int sifra)
        {
            using (var c = Db.Open())
                return Artikal(c, null, sifra);
        }

        private static DataRow Artikal(SqlConnection c, SqlTransaction tx, int sifra)
        {
            DataRow r = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.MaticniPodatki WHERE MpSifra = @s", "@s", sifra).Rows.Cast<DataRow>().FirstOrDefault();
            if (r == null) throw new InvalidOperationException("Artikal " + sifra + " ne postoji u dbo.MaticniPodatki.");
            return r;
        }

        // Zadnja cena artikla za platioca (iz ponuda i porudžbina), kao predlog pri dodavanju stavke.
        internal static decimal? ZadnjaCena(VrstaDokumenta v, int platilac, int artikal)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null,
                    "SELECT TOP 1 s." + v.S + "CenaEM FROM " + v.TabelaP + " s JOIN " + v.Tabela + " h ON h." + v.Kljuc + " = s." + v.VezaP + " " +
                    "WHERE h." + v.KolPlatilac + " = @p AND s." + v.S + "Sifra = @a ORDER BY h." + v.KolDatum + " DESC, s." + v.KljucP + " DESC", "@p", platilac, "@a", artikal);
                return t.Rows.Count == 0 || t.Rows[0].IsNull(0) ? (decimal?)null : Convert.ToDecimal(t.Rows[0][0]);
            }
        }

        // ---------- Iznosi ----------

        // Iznos stavke = količina × cena × (1 − rabat %); popust je negativan (kao u Largu); PDV zadržava odnos prema iznosu iz Larga.
        internal static void Izracunaj(DataRow r)
        {
            decimal kol = Dec(r, "Kol"), cena = Dec(r, "Cena"), rabat = Dec(r, "Rabat %");
            decimal staroPost = Dec(r, "Iznos"), staroPdv = Dec(r, "PDV");
            decimal bruto = kol * cena;
            decimal post = Math.Round(bruto * (1m - rabat / 100m), 2, MidpointRounding.AwayFromZero);
            decimal pdv = staroPost != 0m ? Math.Round(staroPdv / staroPost * post, 2, MidpointRounding.AwayFromZero) : 0m;
            if (Dec(r, "Iznos") != post) r["Iznos"] = post;
            if (Dec(r, "PDV") != pdv) r["PDV"] = pdv;
            if (Dec(r, "Ukupno") != post + pdv) r["Ukupno"] = post + pdv;
        }

        private static decimal Dec(DataRow r, string k)
        {
            return r.IsNull(k) ? 0m : Convert.ToDecimal(r[k]);
        }

        // ---------- Čuvanje ----------

        // zaglavlje: vrednosti polja sa ekrana (ključevi iz VrstaDokumenta.Zaglavlje) i "Status". Stavke: redovi Added / Modified / Deleted.
        internal static PrenosRezultat Sacuvaj(DokumentLargo dok, IDictionary<string, object> zaglavlje, bool probni)
        {
            VrstaDokumenta v = dok.Vrsta;
            if (!probni && !UpisOmogucen()) throw new InvalidOperationException("Stvarni upis u Largo nije uključen (parametar " + KljucUpis + " = 0, OP_058).");
            int platilac = Convert.ToInt32(zaglavlje["PlatilacID"]);
            List<DataRow> aktivne = dok.Stavke.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted).ToList();
            if (aktivne.Count == 0) throw new FormatException(v.Naziv + " mora imati bar jednu stavku.");
            foreach (DataRow r in aktivne)
            {
                if (r.IsNull("Artikal")) throw new FormatException("Stavka RB " + r["RB"] + " nema artikal.");
                if (Dec(r, "Kol") <= 0m) throw new FormatException("Količina stavke RB " + r["RB"] + " (" + Convert.ToString(r["Naziv"]) + ") mora biti veća od nule.");
            }

            var rez = new PrenosRezultat { Probni = probni };
            string korisnik = Skrati(PlaniranjeDb.Korisnik, 16);
            DateTime sada = DateTime.Now;
            var nedostaju = new List<string>();
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int broj;
                    bool nov = !dok.Broj.HasValue;
                    DataRow pa = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Partnerji WHERE PaSifra = @s", "@s", platilac).Rows.Cast<DataRow>().FirstOrDefault();
                    if (pa == null) throw new InvalidOperationException("Platilac " + platilac + " nije u dbo.Partnerji.");

                    if (nov)
                    {
                        Db.Lock(c, tx, v.Brojac);
                        broj = PonudeLargoRepo.Najveci(c, tx, v.Prefiks, v.Kljuc) + 1;
                        DataRow sablon = Db.Table(c, tx, "SELECT TOP 1 * FROM " + v.Tabela + " WHERE " + v.KolPlatilac + " = @p ORDER BY " + v.Kljuc + " DESC", "@p", platilac).Rows.Cast<DataRow>().FirstOrDefault();
                        bool istiPartner = sablon != null;
                        if (sablon == null) sablon = Db.Table(c, tx, "SELECT TOP 1 * FROM " + v.Tabela + " ORDER BY " + v.Kljuc + " DESC").Rows.Cast<DataRow>().FirstOrDefault();
                        if (sablon == null) throw new InvalidOperationException("U Largu nema nijednog dokumenta „" + v.Naziv + "“ koji može da posluži kao šablon.");
                        if (!istiPartner) rez.Redovi.Add("Platilac nema raniji dokument ove vrste: kolone koje ekran ne određuje preuzete su iz dokumenta " + sablon[v.Kljuc] + ".");
                        var red = new Dictionary<string, object>
                        {
                            { "NameOper", korisnik }, { "Datum", sada }, { v.Z + "VpisalIme", korisnik }, { v.Z + "VpisalDat", sada },
                            { v.Kljuc, broj }, { v.Z + "Znes", 0m }, { v.Z + "VrstDokRef", "" }, { v.Z + "StDokRef", 0 }, { v.Z + "ProcPopusta", 0m }
                        };
                        if (v.JePonuda) { red["PonOznPon"] = broj; red["PonVrsteTec"] = 1; }
                        else { red["NaStNarModul"] = broj; red["NaVrsteTec"] = 1; if (!istiPartner) red["NaPartSend"] = 0; }
                        if (!istiPartner) red[v.Z + "KontOseba"] = "";
                        Partner(red, v, pa);
                        PoljaZaglavlja(red, v, zaglavlje);
                        string[] kopiraj = { v.Z + "SmSifra2", v.Z + "Zastopnik", v.Z + "Opis", "PonNacOdg", "NaPartSend" };
                        PonudeLargoRepo.Ubaci(c, tx, v.Tabela, sablon, kopiraj, red, nedostaju);
                        rez.Redovi.Add((probni ? "PROBNO (ništa se ne čuva): " : "") + "nov dokument " + v.Naziv.ToLowerInvariant() + " " + broj + ".");
                    }
                    else
                    {
                        broj = dok.Broj.Value;
                        Db.Lock(c, tx, "LARGO_DOK_" + v.Sifra + "_" + broj);
                        string sada0 = Otisak(c, tx, v, broj);
                        if (sada0 == null) throw new InvalidOperationException(v.Naziv + " " + broj + " više ne postoji u Largu.");
                        if (sada0 != dok.Otisak) throw new DBConcurrencyException(v.Naziv + " " + broj + " je u međuvremenu promenjena (u Largu ili na drugom računaru). Osvežite prikaz i ponovite izmenu.");
                        var red = new Dictionary<string, object> { { "NameOper", korisnik }, { "Datum", sada } };
                        int stariPlatilac = Convert.ToInt32(Db.Table(c, tx, "SELECT " + v.KolPlatilac + " FROM " + v.Tabela + " WHERE " + v.Kljuc + " = @b", "@b", broj).Rows[0][0]);
                        if (stariPlatilac != platilac) Partner(red, v, pa);
                        PoljaZaglavlja(red, v, zaglavlje);
                        Azuriraj(c, tx, v.Tabela, v.Kljuc, broj, red, nedostaju);
                        rez.Redovi.Add((probni ? "PROBNO (ništa se ne čuva): " : "") + "izmena dokumenta " + v.Naziv.ToLowerInvariant() + " " + broj + ".");
                    }

                    SacuvajStavke(c, tx, v, broj, dok.Stavke, korisnik, sada, rez, nedostaju);

                    // Zatvorena ponuda zatvara i stavke (kao Largo).
                    string status = Convert.ToString(zaglavlje["Status"]);
                    if (v.JePonuda && status == "ZA")
                        using (var cmd = Db.Command(c, tx, "UPDATE dbo.PonudbaPostav SET PonPStatus = 'ZA', PonPAliasStatus = 'ZA' WHERE PonPStPon = @b AND RTRIM(PonPStatus) <> 'ZA'", "@b", broj))
                        {
                            int n = cmd.ExecuteNonQuery();
                            if (n > 0) rez.Redovi.Add("Ponuda je zatvorena, pa je zatvoreno i " + n + " stavki.");
                        }

                    // Iznos zaglavlja = zbir stavki.
                    using (var cmd = Db.Command(c, tx,
                        "UPDATE " + v.Tabela + " SET " + v.Z + "Znes = ISNULL((SELECT SUM(" + v.S + "ZnesSk) FROM " + v.TabelaP + " WHERE " + v.VezaP + " = @b), 0) WHERE " + v.Kljuc + " = @b", "@b", broj))
                        cmd.ExecuteNonQuery();
                    DataTable prov = Db.Table(c, tx,
                        "SELECT h." + v.Z + "Znes AS Znes, (SELECT COUNT(*) FROM " + v.TabelaP + " WHERE " + v.VezaP + " = @b) AS Stavki FROM " + v.Tabela + " h WHERE h." + v.Kljuc + " = @b", "@b", broj);
                    int stavki = Convert.ToInt32(prov.Rows[0]["Stavki"]);
                    if (stavki != aktivne.Count) throw new InvalidOperationException("Posle upisa dokument ima " + stavki + " stavki umesto " + aktivne.Count + " (okidač ili ograničenje u Largu).");
                    rez.Redovi.Add("Stavki: " + stavki + ", iznos " + Convert.ToDecimal(prov.Rows[0]["Znes"]).ToString("N2") + " " + Convert.ToString(zaglavlje["Valuta"]) + ".");
                    rez.NoviKljucevi.Add(broj);
                    List<string> skraceno = nedostaju.Where(x => x.StartsWith("SKRAĆENO ")).Select(x => x.Substring(9)).Distinct().ToList();
                    List<string> preskoceno = nedostaju.Where(x => !x.StartsWith("SKRAĆENO ")).Distinct().ToList();
                    if (skraceno.Count > 0) rez.Redovi.Add("Tekst duži od kolone je skraćen: " + string.Join("; ", skraceno) + ".");
                    if (preskoceno.Count > 0) rez.Redovi.Add("Kolone koje ne postoje u tabeli (preskočene): " + string.Join(", ", preskoceno) + ".");
                    rez.Redovi.Add("PDV i tačan iznos po podešavanjima Larga: otvorite dokument u Largu i uradite Alati / Preračun.");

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

        private static void Partner(Dictionary<string, object> red, VrstaDokumenta v, DataRow pa)
        {
            red[v.Z + "Naziv"] = Tekst(pa, "PaNaziv");
            red[v.Z + "UlicaHisnaSt"] = Tekst(pa, "PaUlicaHisnaSt");
            red[v.Z + "Kraj"] = Tekst(pa, "PaKraj");
            red[v.Z + "DavSt"] = Tekst(pa, "PaDMatSt");
        }

        private static void PoljaZaglavlja(Dictionary<string, object> red, VrstaDokumenta v, IDictionary<string, object> zaglavlje)
        {
            foreach (KeyValuePair<string, string> p in v.Zaglavlje)
            {
                object x;
                if (!zaglavlje.TryGetValue(p.Key, out x)) continue;
                // Prazan izbor u šifarniku je 0 (Largo ne drži NULL u tim kolonama), prazan tekst je "".
                if (x == null || x == DBNull.Value) x = p.Key.EndsWith("ID") || p.Key == "DanaDoPlacanja" ? (object)0 : p.Key.StartsWith("Datum") || p.Key == "VaziDo" ? (object)DBNull.Value : "";
                red[p.Value] = x;
            }
            string status = Convert.ToString(zaglavlje["Status"]);
            red[v.Z + "Status"] = status;
            red[v.Z + "AliasStatus"] = status;
        }

        private static void Azuriraj(SqlConnection c, SqlTransaction tx, string tabela, string kljuc, int vrednost, Dictionary<string, object> red, List<string> nedostaju)
        {
            DataTable kol = Db.Table(c, tx,
                "SELECT name, system_type_id AS Tip, CASE WHEN system_type_id IN (35, 99) OR max_length = -1 THEN -1 WHEN system_type_id IN (231, 239) THEN max_length / 2 " +
                "WHEN system_type_id IN (167, 175) THEN max_length ELSE 0 END AS Duzina FROM sys.columns WHERE object_id = OBJECT_ID(@t)", "@t", tabela);
            var poznate = kol.Rows.Cast<DataRow>().ToDictionary(r => Convert.ToString(r["name"]), r => r, StringComparer.OrdinalIgnoreCase);
            var delovi = new List<string>(); var args = new List<object>();
            int n = 0;
            foreach (KeyValuePair<string, object> p in red)
            {
                DataRow k;
                if (!poznate.TryGetValue(p.Key, out k)) { nedostaju.Add(tabela + "." + p.Key); continue; }
                object v = p.Value ?? DBNull.Value;
                int duzina = Convert.ToInt32(k["Duzina"]);
                var s = v as string;
                if (s != null && duzina > 0 && s.Length > duzina) { v = s.Substring(0, duzina); nedostaju.Add("SKRAĆENO " + tabela + "." + p.Key + " na " + duzina + " znakova (bilo " + s.Length + ")"); }
                string par = "@v" + n++;
                int tip = Convert.ToInt32(k["Tip"]);
                delovi.Add("[" + p.Key + "] = " + (tip == 35 ? "CAST(" + par + " AS varchar(max))" : tip == 99 ? "CAST(" + par + " AS nvarchar(max))" : par));
                args.Add(par); args.Add(v);
            }
            if (delovi.Count == 0) return;
            args.Add("@k"); args.Add(vrednost);
            using (var cmd = Db.Command(c, tx, "UPDATE " + tabela + " SET " + string.Join(", ", delovi) + " WHERE [" + kljuc + "] = @k", args.ToArray()))
                if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Red " + tabela + " " + vrednost + " nije nađen.");
        }

        private static readonly string[] KopirajStavku = { "StatPlan", "StatPlan1", "TipCen", "ZDavkom", "DavZapSt", "SifSkl", "PopZnesProc", "StIzjave", "SmSifra" };

        private static void SacuvajStavke(SqlConnection c, SqlTransaction tx, VrstaDokumenta v, int broj, DataTable stavke, string korisnik, DateTime sada,
            PrenosRezultat rez, List<string> nedostaju)
        {
            string S = v.S;
            int obrisano = 0, izmenjeno = 0, dodato = 0;

            // Brisanje: stavka ponude koja je preneta u porudžbinu i otpremljena stavka porudžbine se ne brišu.
            foreach (DataRow r in stavke.Rows.Cast<DataRow>().Where(x => x.RowState == DataRowState.Deleted).ToList())
            {
                int zap = Convert.ToInt32(r["Zap", DataRowVersion.Original]);
                if (v.JePonuda)
                {
                    int u = Convert.ToInt32(Db.Table(c, tx, "SELECT COUNT(*) FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' AND NaPDokZap = @z", "@z", zap).Rows[0][0]);
                    if (u > 0) throw new InvalidOperationException("Stavka RB " + r["RB", DataRowVersion.Original] + " je preneta u porudžbinu i ne može da se obriše (zatvorite je: status ZA).");
                }
                else
                {
                    object o = Db.Table(c, tx, "SELECT NaPKolOdpr FROM dbo.NarociloPostav WHERE NaPNarZap = @z", "@z", zap).Rows.Cast<DataRow>().Select(x => x[0]).FirstOrDefault();
                    if (o != null && o != DBNull.Value && Convert.ToDecimal(o) != 0m)
                        throw new InvalidOperationException("Stavka RB " + r["RB", DataRowVersion.Original] + " je otpremljena i ne može da se obriše (zatvorite je: status ZA).");
                    // Veza iz prenosa ponude (Povezave i polja veze na stavci ponude) se briše zajedno sa stavkom.
                    using (var cmd = Db.Command(c, tx, "IF OBJECT_ID(N'dbo.Povezave') IS NOT NULL DELETE dbo.Povezave WHERE RTRIM(PovSifVrDokPod) = 'NAR' AND PovStZapPod = @z", "@z", zap)) cmd.ExecuteNonQuery();
                    using (var cmd = Db.Command(c, tx, "UPDATE dbo.PonudbaPostav SET PonPVrstDokVez = '', PonPStDokVez = 0, PonPDokVezZap = 0 WHERE RTRIM(PonPVrstDokVez) = 'NAR' AND PonPDokVezZap = @z", "@z", zap)) cmd.ExecuteNonQuery();
                }
                using (var cmd = Db.Command(c, tx, "DELETE " + v.TabelaP + " WHERE " + v.KljucP + " = @z AND " + v.VezaP + " = @b", "@z", zap, "@b", broj))
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Stavka " + zap + " nije nađena u Largu.");
                obrisano++;
            }

            foreach (DataRow r in stavke.Rows.Cast<DataRow>().Where(x => x.RowState == DataRowState.Modified))
            {
                Izracunaj(r);
                var red = new Dictionary<string, object>
                {
                    { "NameOper", korisnik }, { "Datum", sada },
                    { v.KolKol, Dec(r, "Kol") }, { v.KolKol2, Dec(r, "Kol2") }, { S + "CenaEM", Dec(r, "Cena") }, { S + "ProcPopusta", Dec(r, "Rabat %") },
                    { S + "ZnesPopusta", Math.Round(-Dec(r, "Kol") * Dec(r, "Cena") * Dec(r, "Rabat %") / 100m, 2, MidpointRounding.AwayFromZero) },
                    { S + "ZnesPost", Dec(r, "Iznos") }, { S + "ZnesDavka", Dec(r, "PDV") }, { S + "ZnesSk", Dec(r, "Ukupno") },
                    { S + "Status", Tekst(r, "Status") }, { S + "AliasStatus", Tekst(r, "Status") }, { S + "Opomba", Tekst(r, "Napomena") }
                };
                if (!r.IsNull("Neto kg") || !r["Neto kg", DataRowVersion.Original].Equals(DBNull.Value)) { red[S + "NetoKg"] = Dec(r, "Neto kg"); red[S + "NetoKgEm"] = Dec(r, "Neto kg"); }
                Azuriraj(c, tx, v.TabelaP, v.KljucP, Convert.ToInt32(r["Zap"]), red, nedostaju);
                izmenjeno++;
            }

            List<DataRow> nove = stavke.Rows.Cast<DataRow>().Where(x => x.RowState == DataRowState.Added).ToList();
            if (nove.Count > 0)
            {
                Db.Lock(c, tx, v.Brojac);
                int zap = PonudeLargoRepo.Najveci(c, tx, v.Prefiks, v.KljucP) + 1;
                object maxPos = Db.Table(c, tx, "SELECT MAX(" + S + "StPos) FROM " + v.TabelaP + " WHERE " + v.VezaP + " = @b", "@b", broj).Rows[0][0];
                int rb = maxPos == DBNull.Value ? 0 : Convert.ToInt32(maxPos);
                DataRow sablon = Db.Table(c, tx, "SELECT TOP 1 * FROM " + v.TabelaP + " WHERE " + v.VezaP + " = @b ORDER BY " + S + "StPos DESC", "@b", broj).Rows.Cast<DataRow>().FirstOrDefault()
                    ?? Db.Table(c, tx, "SELECT TOP 1 * FROM " + v.TabelaP + " ORDER BY " + v.KljucP + " DESC").Rows.Cast<DataRow>().FirstOrDefault();
                if (sablon == null) throw new InvalidOperationException("U Largu nema nijedne stavke koja može da posluži kao šablon (" + v.TabelaP + ").");
                string[] kopiraj = KopirajStavku.Select(k => S + k).ToArray();
                foreach (DataRow r in nove)
                {
                    Izracunaj(r);
                    DataRow art = Artikal(c, tx, Convert.ToInt32(r["Artikal"]));
                    string em1 = Tekst(art, "MpSifEnoteMere1"), em2 = Tekst(art, "MpSifEnoteMere2"), oznaka = Tekst(art, "MpSifKarKljInt");
                    string refVrsta = Tekst(r, "RefVrsta");
                    // Kao Largo (ponudba.bdf / narocilo.bdf, SetPostavka): koda = stara šifra artikla, jedinice mere i oznaka iz matičnog podatka,
                    // glavna stavka je sama sebi roditelj, lokacija „*“.
                    var red = new Dictionary<string, object>
                    {
                        { "NameOper", korisnik }, { "Datum", sada }, { S + "VpisalIme", korisnik }, { S + "VpisalDat", sada },
                        { v.KljucP, zap }, { v.VezaP, broj }, { S + "IntParent", zap }, { S + "StPos", ++rb },
                        { S + "Status", Tekst(r, "Status").Length > 0 ? Tekst(r, "Status") : "OD" }, { S + "AliasStatus", Tekst(r, "Status").Length > 0 ? Tekst(r, "Status") : "OD" },
                        { S + "Oznaka", oznaka.Length > 0 ? oznaka.Substring(0, 1) : "S" },
                        { S + "Sifra", Convert.ToInt32(r["Artikal"]) }, { S + "Koda", Tekst(art, "MpStaraSif") }, { S + "Naziv", Tekst(r, "Naziv").Length > 0 ? Tekst(r, "Naziv") : Tekst(art, "MpNaziv") },
                        { S + "EM", em1.Length > 0 ? em1 : "VOZ" }, { S + "EM2", em2 },
                        { v.KolKol, Dec(r, "Kol") }, { v.KolKol2, Dec(r, "Kol2") }, { S + "CenaEM", Dec(r, "Cena") }, { S + "ProcPopusta", Dec(r, "Rabat %") },
                        { S + "ZnesPopusta", Math.Round(-Dec(r, "Kol") * Dec(r, "Cena") * Dec(r, "Rabat %") / 100m, 2, MidpointRounding.AwayFromZero) },
                        { S + "ZnesPost", Dec(r, "Iznos") }, { S + "ZnesDavka", Dec(r, "PDV") }, { S + "ZnesSk", Dec(r, "Ukupno") },
                        { S + "Opomba", Tekst(r, "Napomena") }, { S + "Lokac", "*" },
                        { S + "VrstDokRef", refVrsta }, { S + "StDokRef", refVrsta.Length > 0 ? r["RefBroj"] : 0 }, { S + "DokZap", refVrsta.Length > 0 ? r["RefZap"] : 0 },
                        { S + "VrstDokVez", "" }, { S + "StDokVez", 0 }, { S + "DokVezZap", 0 },
                        { S + "BarCode", art.Table.Columns.Contains("MpBarCode") ? art["MpBarCode"] : DBNull.Value }
                    };
                    if (!v.JePonuda) red["NaPKolOdpr"] = 0m;
                    if (!r.IsNull("Neto kg")) { red[S + "NetoKg"] = Dec(r, "Neto kg"); red[S + "NetoKgEm"] = Dec(r, "Neto kg"); }
                    if (art.Table.Columns.Contains("MpOsnSklad") && !art.IsNull("MpOsnSklad")) red[S + "SifSkl"] = art["MpOsnSklad"];
                    PonudeLargoRepo.Ubaci(c, tx, v.TabelaP, sablon, kopiraj, red, nedostaju);
                    // Stavka porudžbine iz ponude: veza i na stavci ponude i u Povezave (kao PonudaUNarudzbinuRepo).
                    if (!v.JePonuda && refVrsta == "PON") Povezi(c, tx, broj, zap, Convert.ToInt32(r["RefZap"]), Dec(r, "Kol"));
                    zap++;
                    dodato++;
                }
            }
            rez.Redovi.Add("Stavke: dodato " + dodato + ", izmenjeno " + izmenjeno + ", obrisano " + obrisano + ".");
        }

        private static void Povezi(SqlConnection c, SqlTransaction tx, int narudzbina, int zapNar, int zapPon, decimal kolicina)
        {
            using (var cmd = Db.Command(c, tx,
                "UPDATE dbo.PonudbaPostav SET PonPVrstDokVez = 'NAR', PonPStDokVez = @n, PonPDokVezZap = @z " +
                "WHERE PonPPonZap = @p AND (LEN(RTRIM(ISNULL(PonPVrstDokVez, ''))) = 0 OR RTRIM(PonPVrstDokVez) = 'NAR')", "@n", narudzbina, "@z", zapNar, "@p", zapPon))
                cmd.ExecuteNonQuery();
            if (Db.Table(c, tx, "SELECT OBJECT_ID(N'dbo.Povezave') AS O").Rows[0].IsNull(0)) return;
            Db.Lock(c, tx, "LARGO_POVEZAVE");
            int kljuc = PonudeLargoRepo.Najveci(c, tx, "Povezave", "PovStZapisa") + 1;
            using (var cmd = Db.Command(c, tx,
                "INSERT dbo.Povezave (NameOper, Datum, PovStZapisa, PovSifVrDokNad, PovStZapNad, PovSifVrDokPod, PovStZapPod, PovKolicina) VALUES (@o, @d, @k, 'PON', @p, 'NAR', @z, @q)",
                "@o", Skrati(PlaniranjeDb.Korisnik, 30), "@d", DateTime.Now, "@k", kljuc, "@p", zapPon, "@z", zapNar, "@q", (double)kolicina))
                cmd.ExecuteNonQuery();
        }

        private static string Tekst(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToString(r[kolona]).Trim() : "";
        }

        private static string Skrati(string s, int n)
        {
            return s == null ? null : s.Length <= n ? s : s.Substring(0, n);
        }
    }
}
