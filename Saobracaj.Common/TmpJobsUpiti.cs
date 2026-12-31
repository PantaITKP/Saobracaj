using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.3.1 (PROMPT_v3.3.1 tačka F): SQL upiti forme tmpJobs (aplikacija Saobracaj, TmpCimRepo) – izdvojeni da se proveravaju bez baze (testovi agenta).
    /// Pošiljalac i primalac po grupi (OP_928: PosiljalacID1/2, PrimalacID1/2) ulaze u upite samo kada kolone postoje; bez OP_928 forma radi kao do sada.
    /// </summary>
    public static class TmpJobsUpiti
    {
        /// <summary>Kolone OP_928 (pošiljalac i primalac po grupi).</summary>
        public static readonly string[] KolonePartneraGrupa = { "PosiljalacID1", "PrimalacID1", "PosiljalacID2", "PrimalacID2" };

        /// <summary>Natpis polja / kolone liste za kolonu OP_928.</summary>
        public static readonly Dictionary<string, string> NatpisiPartneraGrupa = new Dictionary<string, string>
        {
            ["PosiljalacID1"] = "Pošiljalac 1", ["PrimalacID1"] = "Primalac 1", ["PosiljalacID2"] = "Pošiljalac 2", ["PrimalacID2"] = "Primalac 2",
        };

        /// <summary>Provera kolone (isti obrazac kao za kolonu Izvor): ne-NULL = postoji.</summary>
        public const string SqlImaPartnereGrupa = "SELECT COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID1') AS d";

        /// <summary>v3.3.6 (M, O – OP_929): kolone IzmenjenoPosleNajave1/2 i NapomenaKorisnika1/2 postoje (ne-NULL = postoje).</summary>
        public const string SqlImaOp929 = "SELECT COL_LENGTH('planiranje.tmpJobs', 'NapomenaKorisnika1') AS d";

        /// <summary>v3.3.7 (A3, K2 – OP_931): kolone PripojenPoslu i ETA1/ETA2 postoje (ne-NULL = postoje).</summary>
        public const string SqlImaOp931 = "SELECT COL_LENGTH('planiranje.tmpJobs', 'ETA1') AS d";

        /// <summary>v3.3.7 (K2): ETA po pravcu – ETA1 (dolazak), ETA2 (odlazak); ETD na relaciji se više ne prikazuje na formi (kolona ostaje).</summary>
        public static readonly string[] KoloneEta = { "ETA1", "ETA2" };

        /// <summary>v3.3.14.1 (B1/B3 – OP_932): utovarno mesto po pravcu – „X (u.m. Y)“ → stanica X, utovarno mesto Y (šifra iz OP_Stanice ili tekst kada ga nema u šifarniku).</summary>
        public static readonly string[] KoloneUtovarnogMesta = { "UtovarnoMesto1ID", "UtovarnoMesto1Tekst", "UtovarnoMesto2ID", "UtovarnoMesto2Tekst" };

        /// <summary>v3.3.14.1: kolone OP_932 postoje (ne-NULL = postoje).</summary>
        public const string SqlImaOp932 = "SELECT COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1ID') AS d";

        /// <summary>v3.8.4 (B8, OP_945): tabela bezbednosnih listova postoji (ne-NULL = postoji).</summary>
        public const string SqlImaOp945 = "SELECT OBJECT_ID(N'planiranje.tmpSds', N'U') AS d";

        // posao i poslovi koji su mu pripojeni
        private const string SdsPosla = "(s.JobID = @id OR s.JobID IN (SELECT p.ID FROM planiranje.tmpJobs p WHERE p.PripojenPoslu = @id))";

        /// <summary>v3.8.4 (B8): broj RID roba i broj onih čiji je SDS stigao, po pravcu.</summary>
        public const string SdsZbir = "SELECT x.Grupa, COUNT(*) AS Ukupno, SUM(x.Stigao) AS Stiglo FROM (SELECT s.Grupa, s.UN, s.NHM, MAX(CASE WHEN s.DokumentID IS NULL AND s.ImeFajla IS NULL THEN 0 ELSE 1 END) AS Stigao" +
            " FROM planiranje.tmpSds s WHERE s.Vrsta = 'ROBA' AND " + SdsPosla + " GROUP BY s.Grupa, s.UN, s.NHM) x GROUP BY x.Grupa";

        /// <summary>v3.8.4 (B8): spisak robe (stigao / nedostaje), zatim svi primljeni SDS-ovi posla.</summary>
        public const string SdsSpisak = "SELECT s.Grupa AS [Pravac], CASE WHEN s.Vrsta = 'SDS' THEN N'bezbednosni list' WHEN s.DokumentID IS NULL AND s.ImeFajla IS NULL THEN N'NEDOSTAJE' ELSE N'stigao' END AS [SDS]," +
            " s.Proizvod AS [Roba / proizvod], s.UN, s.NHM, s.BrojKola AS [Broj kola], s.Klasa, s.GrupaPakovanja AS [Grupa pakovanja], s.Dobavljac AS [Dobavljač], s.DatumRevizije AS [Revizija], s.Verzija, s.Jezik," +
            " s.Napomena, s.ImeFajla AS [Fajl], d.PutanjaFajla FROM planiranje.tmpSds s LEFT JOIN planiranje.tmpDokument d ON d.ID = s.DokumentID WHERE " + SdsPosla +
            " ORDER BY s.Grupa, s.Vrsta, CASE WHEN s.DokumentID IS NULL AND s.ImeFajla IS NULL THEN 0 ELSE 1 END, s.UN, s.NHM";

        /// <summary>v3.8.4 (B8): „1 od 2 – nedostaje“ / „2 od 2“; bez RID robe prazno.</summary>
        public static string SdsStanje(int stiglo, int ukupno) => ukupno <= 0 ? "" : stiglo + " od " + ukupno + (stiglo < ukupno ? " – NEDOSTAJE " + (ukupno - stiglo) : "");

        /// <summary>v3.3.6 (O): napomena korisnika po pravcu – agent je nikad ne piše; korisnik je unosi na formi.</summary>
        public static readonly string[] KoloneNapomeneKorisnika = { "NapomenaKorisnika1", "NapomenaKorisnika2" };
        public const int NajduzaNapomenaKorisnika = 1000;

        /// <summary>v3.3.6 (M): „Najava usklađena“ – briše oznaku ažuriranja posle najave. Parametar @id.</summary>
        public const string NajavaUskladjena = "UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = NULL, IzmenjenoPosleNajave2 = NULL WHERE ID = @id";

        /// <summary>v3.3.6 (M): oznaka ažuriranja posle najave (po grupi) i izmene iz istorije („POSLE_NAJAVE: …“). Parametar @id.</summary>
        public const string PosleNajave =
            "SELECT j.IzmenjenoPosleNajave1, j.IzmenjenoPosleNajave2, j.NajavaID1, j.NajavaID2 FROM planiranje.tmpJobs j WHERE j.ID = @id";

        /// <summary>Kolone koje korisnik sme ručno da unese na formi tmpJobs (ista polja kao forma JOBS; ID i podaci agenta ne) – sa kolonama OP_928 kada postoje.</summary>
        public static string[] RucneKolone(bool imaPartnere) => RucneKolone(imaPartnere, false);

        /// <summary>v3.3.6 (O): i napomena korisnika po pravcu (OP_929), kada kolone postoje.</summary>
        public static string[] RucneKolone(bool imaPartnere, bool imaNapomenuKorisnika) => RucneKolone(imaPartnere, imaNapomenuKorisnika, false);

        /// <summary>v3.3.7 (K2): i ETA po pravcu (OP_931), kada kolone postoje.</summary>
        public static string[] RucneKolone(bool imaPartnere, bool imaNapomenuKorisnika, bool imaEta) => RucneKolone(imaPartnere, imaNapomenuKorisnika, imaEta, false);

        /// <summary>v3.3.14.1 (B3): i utovarno mesto po pravcu (OP_932), kada kolone postoje – ručna izmena se beleži kao ostala ručna polja.</summary>
        public static string[] RucneKolone(bool imaPartnere, bool imaNapomenuKorisnika, bool imaEta, bool imaUtovarnoMesto)
        {
            var l = new List<string>
            {
                "PlatilacID", "OrganizatorID", "TipPrevozaID", "OtpravnaID", "UputnaID", "Status", "Napomena",
                "PreuzimaOdID", "PredajeOperateruID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "ETD",
                "NHM1", "Bruto1", "BrojKola1", "SerijaKola1", "Duzina1", "Neto1", "RIDBroj1", "OMBroj1",
                "NHM2", "Bruto2", "BrojKola2", "SerijaKola2", "Duzina2", "Neto2", "RIDBroj2", "OMBroj2",
            };
            if (imaPartnere) l.AddRange(KolonePartneraGrupa);
            if (imaNapomenuKorisnika) l.AddRange(KoloneNapomeneKorisnika);
            if (imaEta) l.AddRange(KoloneEta);
            if (imaUtovarnoMesto) l.AddRange(KoloneUtovarnogMesta);
            return l.ToArray();
        }

        private static string Poreklo(string alias, string kolona) =>
            "LEFT JOIN planiranje.tmpJobsPolje " + alias + " ON " + alias + ".JobID = j.ID AND " + alias + ".TeretnicaID IS NULL AND " + alias + ".Kolona = N'" + kolona + "' ";

        /// <summary>Naziv partnera iz dbo.Partnerji; kada šifre nema – tekst iz dokumenta iz porekla sa „? “ ispred (forma ga boji), kao Platilac.</summary>
        private static string NazivPartnera(int g, string uloga) =>
            "ISNULL(RTRIM(p" + uloga + g + ".PaNaziv), N'? ' + NULLIF(fp" + uloga + g + ".TekstIzDokumenta, N''))";

        /// <summary>
        /// Lista poslova (kartica JOBS): iste kolone kao lista JOBS (Šifra, Platilac, Stanica 1–3, ETD, Status) + podaci agenta; sa OP_928 i Pošiljalac 1,
        /// Primalac 1, Pošiljalac 2, Primalac 2. Filter „Samo sa praznim partnerom ili stanicom“ NE obuhvata kolone OP_928 (stari poslovi ih nemaju).
        /// Parametri: @od, @do, @t, @t0, @prazni, @iz (samo sa kolonom Izvor).
        /// </summary>
        public static string ListaJobs(bool imaIzvor, bool imaPartnere) => ListaJobs(imaIzvor, imaPartnere, false);

        /// <summary>v3.3.6 (M, O – OP_929): i kolone „Posle najave“ (grupa ažurirana posle prebacivanja u najavu) i „Napomena korisnika“ (da / prazno).</summary>
        public static string ListaJobs(bool imaIzvor, bool imaPartnere, bool imaOp929) => ListaJobs(imaIzvor, imaPartnere, imaOp929, false);

        /// <summary>v3.3.7 (A3, K2 – OP_931): i kolone „Pripojen“ („pripojen poslu X“ – zatvoren posao) i „ETA 1“ / „ETA 2“.</summary>
        public static string ListaJobs(bool imaIzvor, bool imaPartnere, bool imaOp929, bool imaOp931) => ListaJobs(imaIzvor, imaPartnere, imaOp929, imaOp931, false);

        /// <summary>v3.3.11 (K3 – N, A3): opis stanja posla u listi: NAJAVLJENO = „iz najave – mail (čeka dokumentaciju)“, PRIPOJEN = „pripojen“, inače „grupa 1 / grupa 2“ (isto kao kolona [Stanje]).</summary>
        public static string OpisStanja(string grupa1, string grupa2)
        {
            if (grupa1 == "NAJAVLJENO" || grupa2 == "NAJAVLJENO") return "iz najave – mail (čeka dokumentaciju)";
            if (grupa1 == "PRIPOJEN" || grupa2 == "PRIPOJEN") return "pripojen";
            return (grupa1 ?? "") + " / " + (grupa2 ?? "");
        }

        /// <summary>v3.3.11 (K3): sa OP_922 (StanjeGrupe1/2) i kolona [Stanje] (vidi <see cref="OpisStanja"/>), filter @ceka (1 = samo poslovi iz najave koji čekaju dokumentaciju)
        /// i skrivena kolona [PripojenSifra] (posao kome je pripojen – forma otvara taj posao).</summary>
        public static string ListaJobs(bool imaIzvor, bool imaPartnere, bool imaOp929, bool imaOp931, bool imaGrupe) => ListaJobs(imaIzvor, imaPartnere, imaOp929, imaOp931, imaGrupe, false);

        /// <summary>v3.3.14.1 (B3 – OP_932): i kolone „Utovarno mesto 1“ / „Utovarno mesto 2“ (naziv iz OP_Stanice, inače tekst) posle stanica.</summary>
        /// <param name="uslov">Dodatni uslov nad tmpJobs j (kartice Pripreme: <see cref="UslovZaPrebacivanje"/>, <see cref="UslovSaGreskom"/>); null = bez njega.</param>
        public static string ListaJobs(bool imaIzvor, bool imaPartnere, bool imaOp929, bool imaOp931, bool imaGrupe, bool imaUtovarnoMesto, string uslov = null)
        {
            string um = !imaUtovarnoMesto ? "" :
                "ISNULL(RTRIM(um1.Naziv), j.UtovarnoMesto1Tekst) AS [Utovarno mesto 1], ISNULL(RTRIM(um2.Naziv), j.UtovarnoMesto2Tekst) AS [Utovarno mesto 2], ";
            string umSpoj = !imaUtovarnoMesto ? "" :
                "LEFT JOIN planiranje.OP_Stanice um1 ON um1.ID = j.UtovarnoMesto1ID LEFT JOIN planiranje.OP_Stanice um2 ON um2.ID = j.UtovarnoMesto2ID ";
            string stanje = !imaGrupe ? "" :
                ", CASE WHEN (j.StanjeGrupe1 = N'NAJAVLJENO' OR j.StanjeGrupe2 = N'NAJAVLJENO') AND j.Napomena LIKE N'" + TmpJobsNovi.OznakaLike + "' THEN N'ručno unet (čeka dokumentaciju)' " +
                "WHEN j.StanjeGrupe1 = N'NAJAVLJENO' OR j.StanjeGrupe2 = N'NAJAVLJENO' THEN N'iz najave – mail (čeka dokumentaciju)' " +
                "WHEN j.StanjeGrupe1 = N'PRIPOJEN' OR j.StanjeGrupe2 = N'PRIPOJEN' THEN N'pripojen' " +
                "ELSE ISNULL(j.StanjeGrupe1, N'') + N' / ' + ISNULL(j.StanjeGrupe2, N'') END AS [Stanje]" +
                (imaOp931 ? ", j.PripojenPoslu AS [PripojenSifra] " : " ");
            string ceka = !imaGrupe ? "" : "AND (@ceka = 0 OR j.StanjeGrupe1 = N'NAJAVLJENO' OR j.StanjeGrupe2 = N'NAJAVLJENO') ";
            string partneri = "", spojevi = "";
            if (imaPartnere)
                for (int g = 1; g <= 2; g++)
                {
                    partneri += NazivPartnera(g, "s") + " AS [Pošiljalac " + g + "], " + NazivPartnera(g, "r") + " AS [Primalac " + g + "], ";
                    spojevi += "LEFT JOIN dbo.Partnerji ps" + g + " ON ps" + g + ".PaSifra = j.PosiljalacID" + g + " LEFT JOIN dbo.Partnerji pr" + g + " ON pr" + g + ".PaSifra = j.PrimalacID" + g + " "
                               + Poreklo("fps" + g, "PosiljalacID" + g) + Poreklo("fpr" + g, "PrimalacID" + g);
                }
            return
                "SELECT j.ID AS Sifra, " +
                "ISNULL(RTRIM(pl.PaNaziv), N'? ' + NULLIF(fpl.TekstIzDokumenta, N'')) AS Platilac, ISNULL(RTRIM(s1.Naziv), N'? ' + NULLIF(fs1.TekstIzDokumenta, N'')) AS [Stanica 1], " +
                "RTRIM(s2.Naziv) AS [Stanica 2], ISNULL(RTRIM(s3.Naziv), N'? ' + NULLIF(fs3.TekstIzDokumenta, N'')) AS [Stanica 3], " + um + "j.ETD, RTRIM(st.Opis) AS Status, " +
                partneri +
                "j.Referenca AS [Referenca], j.Verzija, " + (imaIzvor ? "j.Izvor" : "N'Agent'") + " AS Izvor, j.Kreirano " +
                (imaOp929 ? ", CASE WHEN j.IzmenjenoPosleNajave1 IS NOT NULL OR j.IzmenjenoPosleNajave2 IS NOT NULL THEN N'da' ELSE N'' END AS [Posle najave], " +
                            "CASE WHEN ISNULL(j.NapomenaKorisnika1, N'') <> N'' OR ISNULL(j.NapomenaKorisnika2, N'') <> N'' THEN N'da' ELSE N'' END AS [Napomena korisnika] " : "") +
                (imaOp931 ? ", j.ETA1 AS [ETA 1], j.ETA2 AS [ETA 2], CASE WHEN j.PripojenPoslu IS NOT NULL THEN N'pripojen poslu ' + CAST(j.PripojenPoslu AS nvarchar(12)) " +
                            "WHEN j.StanjeGrupe1 = N'PRIPOJEN' OR j.StanjeGrupe2 = N'PRIPOJEN' THEN N'pripojen' ELSE N'' END AS [Pripojen] " : "") +
                stanje +
                "FROM planiranje.tmpJobs j " +
                "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                "LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = j.Stanica3ID " +
                "LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID " +
                "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status " + umSpoj +
                Poreklo("fpl", "PlatilacID") + Poreklo("fs1", "Stanica1ID") + Poreklo("fs3", "Stanica3ID") +
                spojevi +
                "WHERE j.Kreirano >= @od AND j.Kreirano < @do " +
                (imaIzvor ? "AND (@iz IS NULL OR j.Izvor = @iz) " : "") +
                "AND (@t IS NULL OR j.Referenca LIKE @t OR pl.PaNaziv LIKE @t OR fpl.TekstIzDokumenta LIKE @t OR so.Naziv LIKE @t OR su.Naziv LIKE @t OR s1.Naziv LIKE @t OR s3.Naziv LIKE @t OR CAST(j.ID AS nvarchar(12)) = @t0) " +
                "AND (@prazni = 0 OR j.PlatilacID IS NULL OR j.PreuzimaOdID IS NULL OR j.PredajeOperateruID IS NULL OR j.OtpravnaID IS NULL OR j.UputnaID IS NULL OR j.Stanica1ID IS NULL OR j.Stanica3ID IS NULL) " +
                ceka +
                (string.IsNullOrEmpty(uslov) ? "" : "AND (" + uslov + ") ") +
                "ORDER BY j.ID DESC";
        }

        // Kartice modula Priprema (zahtev 006): isti uslov filtrira listu forme i broji red na kartici.
        public const string SqlImaOpJobs = "SELECT COL_LENGTH('planiranje.tmpJobs', 'OpJobsID') AS d";

        /// <summary>Posao za prebacivanje: nije u najavi ni u JOBS-u (NajavaID1/2, OpJobsID) i nije pripojen drugom poslu; kolone koje ne postoje se preskaču.</summary>
        public static string UslovZaPrebacivanje(bool imaNajavaId, bool imaPripojen, bool imaOpJobs) =>
            (imaNajavaId ? "j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL" : "1 = 1") + (imaOpJobs ? " AND j.OpJobsID IS NULL" : "") + (imaPripojen ? " AND j.PripojenPoslu IS NULL" : "");

        public const string UslovSaGreskom = "j.ImaGreske = 1";

        /// <summary>Teretnica za prebacivanje: nema dbo teretnicu (TeretnicaID, OP_930) i nije zamenjena novijom.</summary>
        public static string UslovTeretniceZaPrebacivanje(bool imaTeretnicaId) => (imaTeretnicaId ? "t.TeretnicaID IS NULL AND " : "") + "ISNULL(t.Zamenjena, 0) = 0";

        /// <summary>Teretnica upisana danas (po datumu servera).</summary>
        public const string UslovTeretniceDanas = "t.Kreirano >= CAST(CONVERT(char(8), GETDATE(), 112) AS datetime)";

        /// <summary>Podaci agenta (kartica „Agent“): redovi Podatak / Vrednost; sa OP_928 i „Pošiljalac 1 / 2“ i „Primalac 1 / 2“. Parametar @id.</summary>
        public static string PodaciAgenta(bool imaIzvor, bool imaGrupe, bool imaPartnere)
        {
            string Partner(string uloga, string kolona) =>
                "ISNULL(RTRIM(p" + uloga + "1.PaNaziv), ISNULL(N'? ' + NULLIF(f" + uloga + "1.TekstIzDokumenta, N''), N'')) + N' / ' + " +
                "ISNULL(RTRIM(p" + uloga + "2.PaNaziv), ISNULL(N'? ' + NULLIF(f" + uloga + "2.TekstIzDokumenta, N''), N''))";
            string Spoj(string uloga, string kolona, int g) =>
                "LEFT JOIN dbo.Partnerji p" + uloga + g + " ON p" + uloga + g + ".PaSifra = j." + kolona + g + " " +
                "LEFT JOIN planiranje.tmpJobsPolje f" + uloga + g + " ON f" + uloga + g + ".JobID = j.ID AND f" + uloga + g + ".TeretnicaID IS NULL AND f" + uloga + g + ".Kolona = N'" + kolona + g + "' ";
            return
                (imaGrupe
                    ? "SELECT N'Vrsta posla' AS Podatak, ISNULL(j.VrstaPosla, N'') AS Vrednost FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                      "SELECT N'Grupa 1 (dolazak)', ISNULL(j.StanjeGrupe1, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                      "SELECT N'Grupa 2 (odlazak)', ISNULL(j.StanjeGrupe2, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL "
                    : "") +
                "SELECT N'Referenca (r8)' AS Podatak, ISNULL(j.Referenca, N'') AS Vrednost FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'Broj ponude', ISNULL(j.BrojPonude, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'Verzija', CAST(j.Verzija AS nvarchar(10)) FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                // v3.2.3 (C1): NULL (nije pročitano) je prazno, ne „ne“
                "SELECT N'Ima greške (CIM)', CASE j.ImaGreske WHEN 1 THEN N'da' WHEN 0 THEN N'ne' ELSE N'' END FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'KP tovarni list', CASE j.KPTovarniList WHEN 1 THEN N'da' WHEN 0 THEN N'ne' ELSE N'' END FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'Tara 1 / Tara 2 (t)', ISNULL(CAST(j.Tara1 AS nvarchar(20)), N'–') + N' / ' + ISNULL(CAST(j.Tara2 AS nvarchar(20)), N'–') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                (imaPartnere
                    ? "SELECT N'Pošiljalac 1 / 2', " + Partner("s", "PosiljalacID") + " FROM planiranje.tmpJobs j " + Spoj("s", "PosiljalacID", 1) + Spoj("s", "PosiljalacID", 2) + "WHERE j.ID = @id UNION ALL " +
                      "SELECT N'Primalac 1 / 2', " + Partner("r", "PrimalacID") + " FROM planiranje.tmpJobs j " + Spoj("r", "PrimalacID", 1) + Spoj("r", "PrimalacID", 2) + "WHERE j.ID = @id UNION ALL "
                    : "") +
                "SELECT N'Predaje partneru', ISNULL(RTRIM(p.PaNaziv), N'') FROM planiranje.tmpJobs j LEFT JOIN dbo.Partnerji p ON p.PaSifra = j.PredajePartneruID WHERE j.ID = @id UNION ALL " +
                "SELECT N'Izvor', " + (imaIzvor ? "j.Izvor" : "N'Agent'") + " FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'Ključ pošiljke', ISNULL(j.KljucPosiljke, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                "SELECT N'Kreirano / izmenjeno', CONVERT(nvarchar(16), j.Kreirano, 120) + ISNULL(N' / ' + CONVERT(nvarchar(16), j.Izmenjeno, 120), N'') FROM planiranje.tmpJobs j WHERE j.ID = @id";
        }

        // ------------------------------------------------------------------------------------------- ručna izmena (SacuvajRucno)

        /// <summary>UPDATE posla: @v0…@vN, @izm, @id, @rv (RowVer – zapis koji je u međuvremenu promenio agent se ne prepisuje).</summary>
        public static string RucnoPosao(IList<string> kolone) =>
            "UPDATE planiranje.tmpJobs SET " + string.Join(", ", kolone.Select((k, i) => k + " = @v" + i)) + ", Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv";

        /// <summary>Poreklo „Ručno“: RucnoIzmenjeno = 1 (agent vrednost više ne menja). Parametri @id, @k, @v, @t, @izm.</summary>
        public const string RucnoPoreklo =
            "IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona = @k) " +
            "UPDATE planiranje.tmpJobsPolje SET Vrednost = @v, Rubrika = N'Ručno', TekstIzDokumenta = @t, DokumentID = NULL, Pouzdanost = 100, Kandidati = NULL, RucnoIzmenjeno = 1, Izmenio = @izm, Izmenjeno = SYSDATETIME() " +
            "WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona = @k " +
            "ELSE INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, Pouzdanost, RucnoIzmenjeno, Izmenio, Izvor) " +
            "SELECT @id, NULL, @k, @v, @t, N'Ručno', 100, 1, @izm, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id";

        /// <summary>Istorija: razlog RUCNO. Parametri @id, @k, @s, @n, @nap.</summary>
        public const string RucnoIstorija =
            "INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) SELECT @id, @k, @s, @n, 'RUCNO', @nap, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id";
    }
}
