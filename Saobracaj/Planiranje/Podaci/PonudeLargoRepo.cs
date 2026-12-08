using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class LargoRezultat
    {
        internal bool Probni;
        internal int PonStPon;
        internal readonly List<int> PonPPonZap = new List<int>();
        internal int PkStPov;                                   // Tražnja kupca; 0 kad Tražnja nije upisana
        internal readonly List<int> PkPPovZap = new List<int>();
        internal readonly List<string> Redovi = new List<string>();
        internal string Tekst
        {
            get { return string.Join(Environment.NewLine, Redovi); }
        }
    }

    // Faza 4 (SPECIFIKACIJA_PONUDE.md, odeljak 10 i Dodatak A): predpregled i upis ponude u Largo (dbo.Ponudba, dbo.PonudbaPostav).
    // Pravila:
    //  - Zaglavlje i stavka se prave KOPIRANJEM reda iz poslednje Largo ponude istog partnera (kolone se čitaju iz sys.columns, pa ne zavisimo od
    //    popisa kolona koji ne vidimo), a preko njega se upisuju samo vrednosti koje znamo. Značenje kopiranih šifara (referent, način plaćanja,
    //    uslovi isporuke…) korisnik vidi u predpregledu pre upisa.
    //  - Brojači su samo PonStPon i PonPPonZap (ponuda) i PkStPov i PkPPovZap (Tražnja), MAX + 1 sa arhivama pod sp_getapplock.
    //    PonPVrstDokRef / PonPStDokRef / PonPDokZap nisu brojači nego veza stavke ponude na Tražnju (PKU, njen broj, ključ njene stavke).
    //  - Lead (PREDLOG_LEAD_TRAZNJA_PONUDA.md): u jednoj transakciji prvo Tražnja kupca (PovKupcev, PovKupcevPostav, šablon je
    //    poslednja Tražnja istog partnera), pa Ponuda povezana sa njom; tekst mejla je Tekst 3 oba dokumenta.
    //  - Svaki upis ide prvo kao PROBNI (transakcija se poništava, uvek sa Tražnjom). Stvarni upis važi kad je PONUDA_LARGO_UPIS = 1
    //    (OP_042); Tražnja se stvarno upisuje tek kad je i PONUDA_LARGO_TRAZNJA_UPIS = 1 (OP_044), do tada stvarni upis je samo Ponuda.
    internal static class PonudeLargoRepo
    {
        internal const string KljucUpis = "PONUDA_LARGO_UPIS";
        internal const string KljucTraznja = "PONUDA_LARGO_TRAZNJA_UPIS";
        internal const int VaziDana = 15;
        // PkOpomba3 i PonOpomba3 su varchar(2048) na radnoj bazi (30.11.2026); pri upisu se tekst skraćuje na stvarnu dužinu kolone.
        internal const int NajviseTekst3 = 2048;
        internal const string StandardnaNapomena2 = "-zadržavamo pravo na promenu cena u slučaju daljeg povećanja cena energije ili pristupa infrastrukturi";
        // Prazan RTF opis iz ponude 9491 (PonOpis), da u novu ponudu ne uđe opis iz šablona.
        private const string PrazanRtf = "{\\rtf1\\ansi\\deflang9242\\ftnbj\\uc1  {\\fonttbl{\\f0 \\froman \\fcharset0 Times New Roman;}{\\f1 \\fswiss \\fcharset0 Arial;}{\\f2 \\fswiss \\fcharset238   Arial;}}  {\\colortbl ;\\red255\\green255\\blue255 ;\\red0\\green0\\blue0 ;}  {\\stylesheet{\\fs24\\cf2\\cb1 Normal;}{\\cs1\\cf2\\cb1 Default Paragraph Font;}}  \\paperw12240\\paperh15840\\margl1800\\margr1800\\margt1440\\margb1440\\headery720\\footery720\\deftab720\\formshade\\aendnotes\\aftnnrlc\\pgbrdrhead\\pgbrdrfoot  \\sectd\\pgwsxn12240\\pghsxn15840\\marglsxn1800\\margrsxn1800\\margtsxn1440\\margbsxn1440\\headery720\\footery720\\sbkpage\\pgncont\\pgndec  \\plain\\plain\\f1\\fs24\\par}";

        internal static bool UpisOmogucen()
        {
            return Ukljuceno(KljucUpis);
        }

        // Stvarni upis Tražnje (OP_044); bez parametra je isključen.
        internal static bool TraznjaOmogucena()
        {
            return Ukljuceno(KljucTraznja);
        }

        private static bool Ukljuceno(string kljuc)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT TOP 1 Vrednost FROM planiranje.OP_Parametri WHERE Kljuc = @k AND VaziOd <= SYSDATETIME() ORDER BY VaziOd DESC", "@k", kljuc);
                return t.Rows.Count > 0 && !t.Rows[0].IsNull(0) && Convert.ToDecimal(t.Rows[0][0]) == 1m;
            }
        }

        // ---------- Predpregled (samo čitanje) ----------

        // relacija: nazivi stanica stavke prevoza („Stanica1-Stanica2-Stanica3“); na štampi stoje umesto naziva artikla.
        internal static PonudaIspis Ispis(PonudaOP p, Func<PonudaStavkaOP, string> relacija = null)
        {
            var i = new PonudaIspis
            {
                Broj = p.LargoPonStPon.HasValue ? p.LargoPonStPon.Value.ToString() : p.Broj,
                Datum = p.Datum, VaziDo = p.Datum.AddDays(VaziDana), Valuta = p.Valuta,
                PlatilacNaziv = p.PlatilacNaziv, Napomena = p.Napomena, Napomena2 = StandardnaNapomena2,
                Referent = PlaniranjeDb.Korisnik, MestoTroska = null, TekstUpita = p.TekstMaila
            };
            using (var c = Db.Open())
            {
                DataRow pa = Partner(c, null, p.PlatilacID);
                if (pa == null) i.Upozorenja.Add("Platilac " + p.PlatilacID + " nije nađen u dbo.Partnerji.");
                else
                {
                    i.PlatilacNaziv = Tekst(pa, "PaNaziv");
                    i.PlatilacUlica = Tekst(pa, "PaUlicaHisnaSt");
                    i.PlatilacMesto = (Tekst(pa, "PaPostnaSt") + " " + Tekst(pa, "PaKraj")).Trim();
                    i.PlatilacDrzava = Tekst(pa, "PaSifDrzave") == "SRB" ? "SRBIJA" : Tekst(pa, "PaSifDrzave");
                    i.PlatilacPIB = Tekst(pa, "PaDMatSt");
                }
                DataRow sablon = SablonZaglavlja(c, null, p.PlatilacID, i.Upozorenja);
                if (UpozorenjeNacina(p) is string un) i.Upozorenja.Add(un);
                if (sablon != null)
                {
                    i.SablonPonStPon = Convert.ToInt32(sablon["PonStPon"]);
                    i.KontaktOsoba = IstiPartner(sablon, p.PlatilacID) ? Tekst(sablon, "PonKontOseba") : "";
                    i.MestoTroska = Tekst(sablon, "PonSmSifra");
                    // Nazivi šifara iz šifarnika Larga, isti kao RelSel u ponudba.bdf; bez šifarnika ostaje šifra.
                    i.NacinPlacila = NazivSifre(c, "dbo.NacinPlac", "NPlacSifra", "NPlacOpis", Tekst(sablon, "PonNacinPlacila"));
                    int? nacin = NacinDobave(p);
                    i.NacinOtpreme = NazivSifre(c, "dbo.NacinDobave", "NDobSifra", "NDobOpis", nacin.HasValue ? nacin.Value.ToString() : Tekst(sablon, "PonNacinDobave"));
                    i.UsloviIsporuke = NazivSifre(c, "dbo.DobavPogoji", "DobPSifra", "DobPOpis", Tekst(sablon, "PonDobPogoji"));
                    // Referent je PonRefer šablona: šifra radnika u dbo.Delavci (ponudba.bdf, RelSel polja PonRefer).
                    string referent = NazivSifre(c, "dbo.Delavci", "DeSifra", "RTRIM(DeIme) + ' ' + RTRIM(DePriimek)", Tekst(sablon, "PonRefer"));
                    if (!referent.StartsWith("šifra")) i.Referent = referent;
                }
                // Zaglavlje iz Leada ima prednost nad šablonom (to se i upisuje u Tražnju i Ponudu).
                if (!string.IsNullOrWhiteSpace(p.KontaktOsoba)) i.KontaktOsoba = p.KontaktOsoba;
                if (!string.IsNullOrWhiteSpace(p.MestoTroska)) i.MestoTroska = p.MestoTroska;
                if (p.UsloviIsporukeSifra.HasValue) i.UsloviIsporuke = NazivSifre(c, "dbo.DobavPogoji", "DobPSifra", "DobPOpis", p.UsloviIsporukeSifra.Value.ToString());
                if (p.ReferentSifra.HasValue)
                {
                    string referent = NazivSifre(c, "dbo.Delavci", "DeSifra", "RTRIM(DeIme) + ' ' + RTRIM(DePriimek)", p.ReferentSifra.Value.ToString());
                    i.Referent = referent.StartsWith("šifra") ? i.Referent : referent;
                }
            }
            int rb = 0;
            foreach (PonudaStavkaOP s in p.Stavke.OrderBy(x => x.RB))
            {
                bool prevoz = s.Tip == PonudaStavkaOP.Prevoz;
                string stanice = prevoz && relacija != null ? relacija(s) : null;
                i.Redovi.Add(new PonudaIspisRed
                {
                    RB = ++rb, Sifra = s.ArtikalSifra.HasValue ? s.ArtikalSifra.Value.ToString() : "?",
                    Naziv = !string.IsNullOrWhiteSpace(stanice) ? stanice : s.ArtikalNaziv ?? (s.Opis ?? "(artikal nije izabran)"),
                    NHM = NapomenaStavke(s), Cena = s.Cena ?? 0m,
                    JM2 = prevoz ? "T" : null, Kolicina2 = prevoz ? s.MasaT : 0
                });
                if (!s.Cena.HasValue || !s.ImaArtikal) i.Upozorenja.Add("Stavka " + rb + " nema " + (s.ImaArtikal ? "cenu" : "artikal") + ".");
            }
            if (p.TekstMaila != null && p.TekstMaila.Length > NajviseTekst3)
                i.Upozorenja.Add("Tekst mejla ima " + p.TekstMaila.Length.ToString("N0") + " znakova, a u Tekst 3 Tražnje i Ponude u Largu staje " + NajviseTekst3.ToString("N0") + ": ostatak se ne upisuje.");
            return i;
        }

        // ---------- Upis u Largo ----------

        // probni = true: sve se izvrši (uključujući okidače Larga) pa se transakcija poništi; Largo ostaje nepromenjen.
        internal static LargoRezultat Upisi(PonudaOP p, bool probni)
        {
            if (p.ID == 0) throw new FormatException("Prvo sačuvajte Lead.");
            if (p.Status == PonudaOP.Upisana) throw new InvalidOperationException("Ponuda " + p.Broj + " je već upisana u Largo" + (p.LargoPonStPon.HasValue ? " kao ponuda " + p.LargoPonStPon : "") + ".");
            if (p.Status != PonudaOP.Spremna) throw new FormatException("Ponuda " + p.Broj + " nije SPREMNA (status „" + p.Status + "“): sve stavke moraju imati artikal i cenu.");
            if (!probni && !UpisOmogucen()) throw new InvalidOperationException("Stvarni upis u Largo nije uključen (parametar " + KljucUpis + " = 0).");
            bool traznjaUkljucena = probni || TraznjaOmogucena();
            var rez = new LargoRezultat { Probni = probni };

            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Ponuda_" + p.ID);
                    Db.Lock(c, tx, "LARGO_BROJACI");
                    DataTable tr = Db.Table(c, tx, "SELECT Status, LargoPonStPon FROM planiranje.OP_Ponuda WHERE ID = @id", "@id", p.ID);
                    if (tr.Rows.Count == 0) throw new InvalidOperationException("Ponuda " + p.Broj + " ne postoji.");
                    if (Convert.ToString(tr.Rows[0]["Status"]) != PonudaOP.Spremna || !tr.Rows[0].IsNull("LargoPonStPon"))
                        throw new InvalidOperationException("Ponuda " + p.Broj + " je u međuvremenu promenjena ili već upisana u Largo.");

                    DataRow pa = Partner(c, tx, p.PlatilacID);
                    if (pa == null) throw new InvalidOperationException("Platilac " + p.PlatilacID + " nije u dbo.Partnerji.");
                    var napomene = new List<string>();
                    DataRow sablon = SablonZaglavlja(c, tx, p.PlatilacID, napomene);
                    if (UpozorenjeNacina(p) is string un) napomene.Add(un);
                    if (sablon == null) throw new InvalidOperationException("U Largu nema nijedne ponude koja može da posluži kao šablon (dbo.Ponudba je prazna).");
                    int sablonBroj = Convert.ToInt32(sablon["PonStPon"]);
                    DataTable sablonStavke = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.PonudbaPostav WHERE PonPStPon = @n ORDER BY PonPStPos", "@n", sablonBroj);
                    if (sablonStavke.Rows.Count == 0) throw new InvalidOperationException("Šablon ponuda " + sablonBroj + " nema nijednu stavku.");
                    DataRow sablonStavka = sablonStavke.Rows[0];

                    Brojevi b = SledeciBrojevi(c, tx);
                    rez.PonStPon = b.PonStPon;
                    decimal ukupno = p.Stavke.Sum(s => Math.Round(s.Cena ?? 0m, 2, MidpointRounding.AwayFromZero));
                    string korisnik = Skrati(PlaniranjeDb.Korisnik, 16);
                    DateTime sada = DateTime.Now;
                    string smSifra = string.IsNullOrWhiteSpace(p.MestoTroska) ? Tekst(sablon, "PonSmSifra") : p.MestoTroska;
                    string napomena1 = string.IsNullOrWhiteSpace(p.Napomena) ? "" : "Napomena:  " + p.Napomena;
                    var nedostaju = new List<string>();
                    List<PonudaStavkaOP> stavke = p.Stavke.OrderBy(x => x.RB).ToList();

                    // ---------- Tražnja kupca (PKU) ----------
                    // Probni upis je uvek pravi (ako tabele postoje); stvarni samo uz PONUDA_LARGO_TRAZNJA_UPIS = 1.
                    bool tabeleTraznje = Db.Table(c, tx, "SELECT CASE WHEN OBJECT_ID(N'dbo.PovKupcev') IS NOT NULL AND OBJECT_ID(N'dbo.PovKupcevPostav') IS NOT NULL THEN 1 ELSE 0 END AS T")
                        .Rows[0]["T"].Equals(1);
                    bool saTraznjom = tabeleTraznje && traznjaUkljucena;
                    if (saTraznjom)
                    {
                        DataRow sablonT = SablonTraznje(c, tx, p.PlatilacID, napomene);
                        if (sablonT == null) throw new InvalidOperationException("U Largu nema nijedne Tražnje kupca koja može da posluži kao šablon (dbo.PovKupcev je prazna).");
                        int sablonTBroj = Convert.ToInt32(sablonT["PkStPov"]);
                        DataRow sablonTStavka = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.PovKupcevPostav WHERE PkPStPov = @n ORDER BY PkPStPos", "@n", sablonTBroj).Rows.Cast<DataRow>().FirstOrDefault();
                        if (sablonTStavka == null) throw new InvalidOperationException("Šablon Tražnja " + sablonTBroj + " nema nijednu stavku.");
                        rez.PkStPov = Najveci(c, tx, "PovKupcev", "PkStPov") + 1;
                        int zapT = Najveci(c, tx, "PovKupcev", "PkPPovZap") + 1;

                        // Kao Largo posle „Generiši ponudu“ (Tražnje 8928 i 8940 na radnoj bazi, 30.11.2026): zaglavlje u statusu PO,
                        // stavke u OD; PkOznaka = PkStPov kod svih Tražnji.
                        var zagT = new Dictionary<string, object>
                        {
                            { "NameOper", PlaniranjeDb.Korisnik }, { "Datum", sada.Date },
                            { "PkStPov", rez.PkStPov }, { "PkOznaka", rez.PkStPov }, { "PkStatus", "PO" }, { "PkAliasStatus", "PO" },
                            { "PkDatPovpr", p.Datum.Date }, { "PkPart", p.PlatilacID }, { "PkPrejemnik", p.PrimalacID ?? p.PlatilacID },
                            { "PkNaziv", Tekst(pa, "PaNaziv") }, { "PkNaslov", Tekst(pa, "PaUlicaHisnaSt") }, { "PkKraj", Tekst(pa, "PaKraj") },
                            { "PkValutaCene", p.Valuta }, { "PkSmSifra", smSifra },
                            { "PkOpomba1", napomena1 }, { "PkOpomba2", "" }, { "PkOpomba3", p.TekstMaila ?? "" }
                        };
                        // Šablon drugog partnera: njegova kontakt osoba ne prelazi u našu Tražnju; telefon i faks samo iz Tražnje istog partnera.
                        if (!IstiPartner(sablonT, p.PlatilacID, "PkPart")) zagT["PkKontOseba"] = "";
                        else
                            foreach (string k in new[] { "PkTelefon", "PkFaks" })
                                if (sablonT.Table.Columns.Contains(k)) zagT[k] = sablonT[k];
                        ZaglavljeIzLeada(zagT, p, "PkKontOseba", "PkRefer", "PkModul", "PkDobPogoji");
                        Ubaci(c, tx, "dbo.PovKupcev", sablonT, KopirajTraznju, zagT, nedostaju);

                        int rbT = 0;
                        foreach (PonudaStavkaOP s in stavke)
                        {
                            DataRow art = Artikal(c, tx, s);
                            string em1 = Tekst(art, "MpSifEnoteMere1"), oznaka = Tekst(art, "MpSifKarKljInt");
                            // Kao Tražnja 8928: cena stavke je cena iz Leada, NHM je u napomeni, šifra i stara šifra iz artikla; tone se
                            // u Tražnju ne upisuju (PkPEM2 prazno, PkPKol2 = 0 kod Tražnji 8928 i 8940), nego samo u ponudu.
                            var redT = new Dictionary<string, object>
                            {
                                { "NameOper", PlaniranjeDb.Korisnik }, { "Datum", sada.Date },
                                { "PkPPovZap", zapT }, { "PkPStPov", rez.PkStPov }, { "PkPStPos", ++rbT },
                                { "PkPStatus", "OD" }, { "PkPAliasStatus", "OD" },
                                { "PkPOznaka", oznaka.Length > 0 ? oznaka.Substring(0, 1) : "S" },
                                { "PkPSifra", s.ArtikalSifra.Value }, { "PkPStaraSif", Tekst(art, "MpStaraSif") }, { "PkPNaziv", Tekst(art, "MpNaziv") },
                                { "PkPEM", em1.Length > 0 ? em1 : "VOZ" }, { "PkPKol", 1m },
                                { "PkPCena", Math.Round(s.Cena ?? 0m, 2, MidpointRounding.AwayFromZero) },
                                { "PkPOpomba", NapomenaStavke(s) ?? "" },
                                { "PkPBarCode", art.Table.Columns.Contains("MpBarCode") ? art["MpBarCode"] : DBNull.Value }
                            };
                            Ubaci(c, tx, "dbo.PovKupcevPostav", sablonTStavka, KopirajStavkuTraznje, redT, nedostaju);
                            rez.PkPPovZap.Add(zapT++);
                        }
                    }

                    var zag = new Dictionary<string, object>
                    {
                        { "NameOper", korisnik }, { "Datum", sada.Date }, { "PonVpisalIme", korisnik }, { "PonVpisalDat", sada.Date },
                        { "PonStPon", b.PonStPon }, { "PonStatus", "OD" }, { "PonAliasStatus", "OD" },
                        { "PonDatPon", p.Datum.Date }, { "PonDatPovpr", p.Datum.Date }, { "PonDatVelja", p.Datum.Date.AddDays(VaziDana) },
                        { "PonPart", p.PlatilacID }, { "PonPartPrjm", p.PrimalacID ?? p.PlatilacID }, { "PonValutaCene", p.Valuta },
                        // Zaglavlje ponude nema vezu na Tražnju ni kad je ponuda iz nje (9491, 9508): vezu nose samo stavke.
                        { "PonZnes", ukupno }, { "PonVrstDokRef", "" }, { "PonStDokRef", 0 },
                        { "PonNaziv", Tekst(pa, "PaNaziv") }, { "PonUlicaHisnaSt", Tekst(pa, "PaUlicaHisnaSt") }, { "PonKraj", Tekst(pa, "PaKraj") },
                        { "PonDavSt", Tekst(pa, "PaDMatSt") }, { "PonOznPon", b.PonStPon }, { "PonProcPopusta", 0m },
                        { "PonOpomba1", napomena1 }, { "PonOpomba2", StandardnaNapomena2 }, { "PonOpomba3", p.TekstMaila ?? "" }, { "PonOpis", PrazanRtf },
                        { "PonSmSifra", smSifra }
                    };
                    // Šablon drugog partnera (platilac nema raniju ponudu): njegova kontakt osoba ne prelazi u našu ponudu.
                    if (!IstiPartner(sablon, p.PlatilacID, "PonPart")) zag["PonKontOseba"] = "";
                    ZaglavljeIzLeada(zag, p, "PonKontOseba", "PonRefer", "PonModul", "PonDobPogoji");
                    int? nacinDobave = NacinDobave(p);
                    if (nacinDobave.HasValue) zag["PonNacinDobave"] = nacinDobave.Value;
                    Ubaci(c, tx, "dbo.Ponudba", sablon, KopirajZaglavlje, zag, nedostaju);

                    int zap = b.PonPPonZap, rb = 0;
                    for (int k = 0; k < stavke.Count; k++)
                    {
                        PonudaStavkaOP s = stavke[k];
                        bool prevoz = s.Tip == PonudaStavkaOP.Prevoz;
                        decimal cena = Math.Round(s.Cena ?? 0m, 2, MidpointRounding.AwayFromZero);
                        DataRow art = Artikal(c, tx, s);
                        // Kao Largo (ponudba.bdf, SetPostavka i ValidRow): šifra i u PonPSifMpPopa, koda = stara šifra artikla, jedinice mere,
                        // skladište i oznaka iz matičnog podatka, PonPIsCenaEM1 = 1, glavna stavka je sama sebi roditelj (PonPIntParent = PonPPonZap).
                        // PonPVrstDokRef / PonPStDokRef / PonPDokZap nisu brojači nego veza na izvorni dokument: Tražnju (PKU), njen broj
                        // i ključ njene stavke. Bez Tražnje su prazni, kao kad Largo kopira ponudu (Reset1).
                        string em1 = Tekst(art, "MpSifEnoteMere1"), em2 = Tekst(art, "MpSifEnoteMere2"), oznaka = Tekst(art, "MpSifKarKljInt");
                        var red = new Dictionary<string, object>
                        {
                            { "NameOper", korisnik }, { "Datum", sada.Date }, { "PonPVpisalIme", korisnik }, { "PonPVpisalDat", sada.Date },
                            { "PonPPonZap", zap }, { "PonPStPon", b.PonStPon }, { "PonPIntParent", zap }, { "PonPStPos", ++rb },
                            { "PonPStatus", "OD" }, { "PonPAliasStatus", "OD" }, { "PonPOznaka", oznaka.Length > 0 ? oznaka.Substring(0, 1) : "S" },
                            { "PonPSifra", s.ArtikalSifra.Value }, { "PonPSifMpPopa", s.ArtikalSifra.Value.ToString() },
                            { "PonPKoda", Tekst(art, "MpStaraSif") },
                            { "PonPNaziv", Tekst(art, "MpNaziv") },
                            { "PonPEM", em1.Length > 0 ? em1 : "VOZ" }, { "PonPEM2", em2.Length > 0 ? em2 : (prevoz ? "T" : "") },
                            { "PonPKol", 1m }, { "PonPKol2", prevoz ? (decimal)s.MasaT : 0m }, { "PonPCenaEM", cena }, { "PonPIsCenaEM1", 1 },
                            { "PonPProcPopusta", 0m }, { "PonPZnesPopusta", 0m }, { "PonPZnesDavka", 0m }, { "PonPZnesPost", cena }, { "PonPZnesSk", cena },
                            { "PonPOpomba", NapomenaStavke(s) ?? "" },
                            { "PonPVrstDokRef", saTraznjom ? "PKU" : "" }, { "PonPStDokRef", saTraznjom ? rez.PkStPov : 0 },
                            { "PonPDokZap", saTraznjom ? rez.PkPPovZap[k] : 0 },
                            { "PonPVrstDokVez", "" }, { "PonPStDokVez", 0 }, { "PonPDokVezZap", 0 },
                            { "PonPSmSifra", smSifra }, { "PonPLokac", "*" }, { "PonPBarCode", art.Table.Columns.Contains("MpBarCode") ? art["MpBarCode"] : DBNull.Value }
                        };
                        if (art.Table.Columns.Contains("MpOsnSklad") && !art.IsNull("MpOsnSklad")) red["PonPSifSkl"] = art["MpOsnSklad"];
                        Ubaci(c, tx, "dbo.PonudbaPostav", sablonStavka, KopirajStavku, red, nedostaju);
                        rez.PonPPonZap.Add(zap);
                        zap++;
                    }

                    // Provera upisanog (pre poništavanja ili potvrde): broj redova i zbir moraju da se slože sa ponudom.
                    DataTable prov = Db.Table(c, tx,
                        "SELECT (SELECT COUNT(*) FROM dbo.PonudbaPostav WHERE PonPStPon = @n) AS Redova, (SELECT SUM(PonPZnesSk) FROM dbo.PonudbaPostav WHERE PonPStPon = @n) AS Zbir, " +
                        "(SELECT PonZnes FROM dbo.Ponudba WHERE PonStPon = @n) AS Znes", "@n", b.PonStPon);
                    int redova = Convert.ToInt32(prov.Rows[0]["Redova"]);
                    decimal zbir = prov.Rows[0].IsNull("Zbir") ? 0m : Convert.ToDecimal(prov.Rows[0]["Zbir"]);
                    if (redova != p.Stavke.Count) throw new InvalidOperationException("Posle upisa u Largu je " + redova + " stavki umesto " + p.Stavke.Count + " (okidač ili ograničenje).");
                    if (zbir != ukupno) throw new InvalidOperationException("Zbir stavki u Largu (" + zbir.ToString("N2") + ") se razlikuje od ponude (" + ukupno.ToString("N2") + ").");
                    if (saTraznjom)
                    {
                        // Tražnja ima isto stavki kao ponuda, a svaka stavka ponude pokazuje na svoju stavku Tražnje.
                        DataTable provT = Db.Table(c, tx,
                            "SELECT (SELECT COUNT(*) FROM dbo.PovKupcevPostav WHERE PkPStPov = @t) AS Redova, " +
                            "(SELECT COUNT(*) FROM dbo.PonudbaPostav pp JOIN dbo.PovKupcevPostav kp ON kp.PkPPovZap = pp.PonPDokZap AND kp.PkPStPov = pp.PonPStDokRef " +
                            " WHERE pp.PonPStPon = @n AND pp.PonPVrstDokRef = N'PKU' AND kp.PkPStPov = @t) AS Povezano", "@t", rez.PkStPov, "@n", b.PonStPon);
                        int redovaT = Convert.ToInt32(provT.Rows[0]["Redova"]), povezano = Convert.ToInt32(provT.Rows[0]["Povezano"]);
                        if (redovaT != p.Stavke.Count) throw new InvalidOperationException("Posle upisa Tražnja " + rez.PkStPov + " ima " + redovaT + " stavki umesto " + p.Stavke.Count + ".");
                        if (povezano != p.Stavke.Count) throw new InvalidOperationException("Samo " + povezano + " od " + p.Stavke.Count + " stavki ponude pokazuje na stavku Tražnje " + rez.PkStPov + ".");
                    }

                    string dokumenti = (saTraznjom ? "Tražnja " + rez.PkStPov + " i " : "") + "ponuda " + b.PonStPon;
                    rez.Redovi.Add((probni ? "PROBNI UPIS (ništa se ne čuva): " : "Upisano u Largo: ") + dokumenti + ", " + RecStavki(redova) + ", ukupno " + ukupno.ToString("N2") + " " + p.Valuta + ".");
                    if (saTraznjom) rez.Redovi.Add("Ponuda je povezana sa Tražnjom (PKU " + rez.PkStPov + ", stavka na stavku); tekst mejla je Tekst 3 oba dokumenta; Tražnja je u statusu PO.");
                    else if (!tabeleTraznje) rez.Redovi.Add("Tražnja nije upisana: u bazi nema tabela dbo.PovKupcev i dbo.PovKupcevPostav.");
                    else rez.Redovi.Add("Tražnja nije upisana: stvarni upis Tražnje je isključen (" + KljucTraznja + " = 0, OP_044). Ponuda nema vezu na Tražnju.");
                    rez.Redovi.Add("Polja koja Lead ne određuje (način plaćanja, rok plaćanja, jezik…) preuzeta su iz Largo ponude " + sablonBroj + (saTraznjom ? " i poslednje Tražnje" : "") + ".");
                    rez.Redovi.AddRange(napomene);
                    List<string> skraceno = nedostaju.Where(x => x.StartsWith("SKRAĆENO ")).Select(x => x.Substring(9)).Distinct().ToList();
                    List<string> preskoceno = nedostaju.Where(x => !x.StartsWith("SKRAĆENO ")).Distinct().ToList();
                    if (skraceno.Count > 0) rez.Redovi.Add("Tekst duži od kolone je skraćen: " + string.Join("; ", skraceno) + ".");
                    if (preskoceno.Count > 0) rez.Redovi.Add("Kolone koje naš upis očekuje, a ne postoje u tabeli (preskočene): " + string.Join(", ", preskoceno) + ".");
                    rez.Redovi.Add("Brojevi su MAX + 1 (sa arhivom): ponuda " + b.PonStPon + ", ključ stavke ponude od " + b.PonPPonZap
                        + (saTraznjom ? "; Tražnja " + rez.PkStPov + ", ključ stavke Tražnje od " + rez.PkPPovZap[0] : "") + ".");

                    if (probni) { tx.Rollback(); return rez; }

                    bool imaKoloneLeada = PonudeRepo.ImaLeadKolone(c, tx);
                    for (int k = 0; k < rez.PonPPonZap.Count; k++)
                    {
                        PonudaStavkaOP s = stavke[k];
                        using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_PonudaStavka SET LargoPonPPonZap = @z, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id",
                            "@z", rez.PonPPonZap[k], "@k", PlaniranjeDb.Korisnik, "@id", s.ID))
                            cmd.ExecuteNonQuery();
                        if (saTraznjom && imaKoloneLeada)
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_PonudaStavka SET LargoPkPPovZap = @z WHERE ID = @id", "@z", rez.PkPPovZap[k], "@id", s.ID))
                                cmd.ExecuteNonQuery();
                    }
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Ponuda SET Status = N'UPISANA', LargoPonStPon = @n, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv",
                        "@n", b.PonStPon, "@k", PlaniranjeDb.Korisnik, "@id", p.ID, "@rv", p.RowVer);
                    if (saTraznjom && imaKoloneLeada)
                        using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Ponuda SET LargoTraznjaStPov = @t WHERE ID = @id", "@t", rez.PkStPov, "@id", p.ID))
                            cmd.ExecuteNonQuery();
                    PonudeRepo.Dogadjaj(c, tx, p.ID, null, "UPISANA_U_LARGO", "Lead " + p.Broj + " upisan u Largo: " + dokumenti + " (" + RecStavki(redova) + ", šablon ponude " + sablonBroj + ").");
                    tx.Commit();
                    return rez;
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    throw;
                }
            }
        }

        // ---------- Pomoćno ----------

        private sealed class Brojevi { internal int PonStPon, PonPPonZap; }

        // Ponuda troši samo dva broja: PonStPon (zaglavlje) i PonPPonZap (ključ stavke). Largo ih dodeljuje pri čuvanju (ponudba.bdf:
        // PonStPon = 0 do čuvanja, docserialnum.lib), a tabelu brojača lokalna kopija nema (RegisterStevilk je registar šifara), pa je
        // ovde MAX + 1 pod aplikativnim zaključavanjem, i u arhivama (PonudbaArh, PonudbaPArhiv) da se broj ne poklopi sa arhiviranom ponudom.
        // Zaključavaju se samo tabele ponude.
        private static Brojevi SledeciBrojevi(SqlConnection c, SqlTransaction tx)
        {
            return new Brojevi { PonStPon = Najveci(c, tx, "Ponudba", "PonStPon") + 1, PonPPonZap = Najveci(c, tx, "Ponudba", "PonPPonZap") + 1 };
        }

        // Najveći broj u koloni, preko svih tabela dokumenta i njegovih arhiva (dbo.<prefiks>…, npr. Ponudba, PonudbaArh, PonudbaPArhiv),
        // sa zaključavanjem do kraja transakcije. Prefiks je konstanta iz koda.
        internal static int Najveci(SqlConnection c, SqlTransaction tx, string prefiksTabele, string kolona)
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

        // „1 stavka“, „2 stavke“, „5 stavki“ (11–14 kao 5).
        private static string RecStavki(int n)
        {
            int k = n % 100;
            return n + (k >= 11 && k <= 14 ? " stavki" : n % 10 == 1 ? " stavka" : n % 10 >= 2 && n % 10 <= 4 ? " stavke" : " stavki");
        }

        private static DataRow Artikal(SqlConnection c, SqlTransaction tx, PonudaStavkaOP s)
        {
            DataRow art = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.MaticniPodatki WHERE MpSifra = @s", "@s", s.ArtikalSifra.Value).Rows.Cast<DataRow>().FirstOrDefault();
            if (art == null) throw new InvalidOperationException("Artikal " + s.ArtikalSifra + " ne postoji u dbo.MaticniPodatki.");
            return art;
        }

        // Poslednja Tražnja istog partnera; ako je nema, poslednja Tražnja uopšte (uz upozorenje).
        private static DataRow SablonTraznje(SqlConnection c, SqlTransaction tx, int partner, List<string> upozorenja)
        {
            DataRow r = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.PovKupcev WHERE PkPart = @p ORDER BY PkStPov DESC", "@p", partner).Rows.Cast<DataRow>().FirstOrDefault();
            if (r != null) return r;
            r = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.PovKupcev ORDER BY PkStPov DESC").Rows.Cast<DataRow>().FirstOrDefault();
            if (r != null) upozorenja.Add("Partner nema nijednu raniju Tražnju u Largu: podešavanja koja Lead ne određuje preuzeta su iz poslednje Tražnje uopšte (" + r["PkStPov"] + ").");
            return r;
        }

        // Zaglavlje iz Leada (kontakt, referent, modul, uslovi isporuke) ima prednost nad šablonom; prazno polje Leada ostavlja šablon.
        private static void ZaglavljeIzLeada(Dictionary<string, object> zag, PonudaOP p, string kontakt, string referent, string modul, string uslovi)
        {
            if (!string.IsNullOrWhiteSpace(p.KontaktOsoba)) zag[kontakt] = p.KontaktOsoba;
            if (p.ReferentSifra.HasValue) zag[referent] = p.ReferentSifra.Value;
            if (!string.IsNullOrWhiteSpace(p.Modul)) zag[modul] = p.Modul;
            if (p.UsloviIsporukeSifra.HasValue) zag[uslovi] = p.UsloviIsporukeSifra.Value;
        }

        // Naziv šifre iz šifarnika Larga; „šifra N“ kad tabela, kolona ili red ne postoji. Tabela i kolone su konstante iz koda.
        private static string NazivSifre(SqlConnection c, string tabela, string kolonaSifre, string izrazNaziva, string sifra)
        {
            int s;
            if (!int.TryParse(sifra, out s)) return sifra.Length == 0 ? "" : "šifra " + sifra;
            DataTable t = Db.Table(c, null,
                "IF COL_LENGTH(@t, @k) IS NULL SELECT CAST(NULL AS nvarchar(100)) AS Naziv WHERE 1 = 0 " +
                "ELSE BEGIN TRY EXEC (N'SELECT TOP 1 CAST(" + izrazNaziva.Replace("'", "''") + " AS nvarchar(100)) AS Naziv FROM " + tabela + " WHERE " + kolonaSifre + " = " + s + "') END TRY " +
                "BEGIN CATCH SELECT CAST(NULL AS nvarchar(100)) AS Naziv WHERE 1 = 0 END CATCH",
                "@t", tabela, "@k", kolonaSifre);
            return t.Rows.Count > 0 && !t.Rows[0].IsNull(0) && Convert.ToString(t.Rows[0][0]).Trim().Length > 0 ? Convert.ToString(t.Rows[0][0]).Trim() : "šifra " + s;
        }

        // Napomena stavke prevoza (štampa i PonPOpomba): NHM i, kod razdvojene stavke, pravac, jer dva dela imaju isti artikal i masu.
        private static string NapomenaStavke(PonudaStavkaOP s)
        {
            if (s.Tip != PonudaStavkaOP.Prevoz) return null;
            var d = new List<string>();
            if (!string.IsNullOrWhiteSpace(s.NHM)) d.Add("NHM: " + s.NHM);
            if (s.RazdvojeniPravac.HasValue) d.Add(s.OpisRazdvojenog);
            return d.Count == 0 ? null : string.Join("; ", d);
        }

        // Način isporuke (dbo.NacinDobave na radnoj bazi, 28.11.2026) opisuje slučaj prevoza: 5 puno, 6 prazno, 7 prazno/puno, 8 puno/prazno,
        // 9 prazno/prazno, 10 puno/puno. Zaglavlje ima jedan način: kad Lead ima više relacija, važi slučaj prve stavke prevoza
        // (UpozorenjeNacina javlja kad se relacije razlikuju); bez prevoza važi šablon.
        private static int? NacinDobave(PonudaOP p)
        {
            PonudaStavkaOP s = p.Stavke.FirstOrDefault(x => x.Tip == PonudaStavkaOP.Prevoz && x.Pravac1Puno.HasValue);
            if (s == null) return null;
            bool puno1 = s.Pravac1Puno.Value;
            if (!s.Pravac2Puno.HasValue) return puno1 ? 5 : 6;
            bool puno2 = s.Pravac2Puno.Value;
            return puno1 ? (puno2 ? 10 : 8) : (puno2 ? 7 : 9);
        }

        private static string UpozorenjeNacina(PonudaOP p)
        {
            int n = p.Stavke.Where(x => x.Tip == PonudaStavkaOP.Prevoz && x.Pravac1Puno.HasValue)
                .Select(x => Tuple.Create(x.Pravac1Puno.Value, x.Pravac2Puno)).Distinct().Count();
            return n > 1 ? "Relacije Leada imaju različite pravce puno/prazno, a zaglavlje ponude u Largu ima jedan način isporuke: upisan je po prvoj stavci prevoza. Proverite ga u Largu." : null;
        }

        private static bool IstiPartner(DataRow sablon, int platilac, string kolona = "PonPart")
        {
            return sablon.Table.Columns.Contains(kolona) && !sablon.IsNull(kolona) && Convert.ToInt32(sablon[kolona]) == platilac;
        }

        private static DataRow Partner(SqlConnection c, SqlTransaction tx, int sifra)
        {
            return Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Partnerji WHERE PaSifra = @s", "@s", sifra).Rows.Cast<DataRow>().FirstOrDefault();
        }

        // Poslednja Largo ponuda istog platioca; ako je nema, poslednja ponuda uopšte (uz upozorenje).
        private static DataRow SablonZaglavlja(SqlConnection c, SqlTransaction tx, int platilac, List<string> upozorenja)
        {
            DataRow r = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Ponudba WHERE PonPart = @p ORDER BY PonStPon DESC", "@p", platilac).Rows.Cast<DataRow>().FirstOrDefault();
            if (r != null) return r;
            r = Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Ponudba ORDER BY PonStPon DESC").Rows.Cast<DataRow>().FirstOrDefault();
            if (r != null) upozorenja.Add("Platilac nema nijednu raniju ponudu u Largu: referent, plaćanje i uslovi preuzeti su iz poslednje ponude uopšte (" + r["PonStPon"] + "). Proverite ih u Largu.");
            return r;
        }

        // Iz šablona se uzimaju samo podešavanja partnera i dokumenta, ne sadržaj tuđe ponude (opis, objekat, popust, beleške, težine…).
        private static readonly string[] KopirajZaglavlje =
        {
            "PonKontOseba", "PonZastopnik", "PonRefer", "PonSmSifra", "PonSmSifra2", "PonVrsteTec", "PonNacOdg", "PonDobPogoji",
            "PonNacinDobave", "PonNacinPlacila", "PonDniDoPlac", "PonJezikIzp", "PonModul"
        };
        private static readonly string[] KopirajStavku =
        {
            "PonPStatPlan", "PonPStatPlan1", "PonPTipCen", "PonPZDavkom", "PonPDavZapSt", "PonPSifSkl", "PonPPopZnesProc", "PonPStIzjave"
        };
        // Tražnja: iz šablona samo podešavanja partnera i dokumenta (povpkup.bdf), ne sadržaj tuđe Tražnje.
        private static readonly string[] KopirajTraznju =
        {
            "PkKontOseba", "PkRefer", "PkSmSifra", "PkModul", "PkDobPogoji", "PkZastopnik"
        };
        private static readonly string[] KopirajStavkuTraznje = { "PkPDavZapSt" };

        // INSERT jednog reda: kolone iz sys.columns (bez identity, computed i timestamp). Vrednost je „preko“, ili iz šablona za kolone sa spiska
        // i za obavezne kolone bez podrazumevane vrednosti; ostale kolone dobijaju podrazumevanu vrednost tabele.
        internal static void Ubaci(SqlConnection c, SqlTransaction tx, string tabela, DataRow sablon, string[] kopiraj, Dictionary<string, object> preko, List<string> nedostaju)
        {
            // Duzina: broj znakova tekstualne kolone (-1 = max, text i ntext), 0 za ostale tipove.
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
                    v = sablon.Table.Columns.Contains(ime) ? sablon[ime] : DBNull.Value;
                }
                // Tekst duži od kolone (tekst mejla, naziv artikla ili partnera) skraćuje se na dužinu kolone, umesto da upis padne.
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
                // text i ntext se ne dobijaju implicitno iz nvarchar parametra.
                vrednosti.Add(tip == 35 ? "CAST(" + par + " AS varchar(max))" : tip == 99 ? "CAST(" + par + " AS nvarchar(max))" : par);
                args.Add(par); args.Add(v ?? DBNull.Value);
            }
            using (var cmd = Db.Command(c, tx, "INSERT " + tabela + " (" + string.Join(", ", imena) + ") VALUES (" + string.Join(", ", vrednosti) + ")", args.ToArray()))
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
