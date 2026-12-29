using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>Podaci jednog obrađenog maila za upis (posle provere i izveštaja).</summary>
    internal sealed class MailZaUpis
    {
        public string MessageId = "";
        /// <summary>v3.0.1 (5): In-Reply-To + References (nit) – za vezu događaja sa poslom ranijeg maila.</summary>
        public List<string> Prethodni = new List<string>();
        public long Uid;
        public string Sanduce = "";
        public string Posiljalac = "";
        public string Naslov = "";
        public DateTime Primljeno = DateTime.Now;
        public string Telo = "";
        public List<(string ime, byte[] sadrzaj)> Prilozi = new List<(string, byte[])>();
        public RezultatProvere Provera;
        /// <summary>Dosije pošiljke sa kojim je mail povezan (oznake ranijih mailova „UID 262“), null = nova pošiljka.</summary>
        public Dosije.Posiljka Dosije;
        /// <summary>v3.0 (2.10): događaji iz teksta maila (novi deo poruke) – samo zapis, polja posla se ne menjaju.</summary>
        public List<Radionica.Dogadjaj> Dogadjaji = new List<Radionica.Dogadjaj>();
        /// <summary>
        /// v3.2.7 (A, UID 1356 „Delim GIPS sa vama“): mail čiji su svi tovarni listovi isti kao u ranijem mailu („UID 1344“), sadržaj rubrika nepromenjen –
        /// upis beleži samo prijem (dokumenti, spisak, događaji); posao ranijeg maila se ne menja. null = obična obrada.
        /// </summary>
        public string IstiListKao;
        /// <summary>v3.5.0 (D3.1, OP_934): klase strana iz klasifikatora – u tmpDokument.Klasa / KlasaOcena / KlasaRazlozi kada kolone postoje.</summary>
        public List<KlasaStrane> Klase = new List<KlasaStrane>();
        /// <summary>v3.8.4 (B8, OP_945): RID roba voza i bezbednosni listovi.</summary>
        public Pravila.SdsVoz Sds;
    }

    /// <summary>Rezultat upisa jednog maila (za log).</summary>

    /// <summary>
    /// v3.3.14 (D10, UID 3803 – R-L462): lista INTERNO napomena maila bez ponavljanja – ista poruka iz dva lista istog maila koja se razlikuje samo u
    /// razmacima i prelomima reda („⏎“) upisuje se jednom.
    /// </summary>
    public sealed class ListaInterno : List<string>
    {
        internal static string Kljuc(string x) => System.Text.RegularExpressions.Regex.Replace(x ?? "", @"[\s⏎]+", "");
        public new void Add(string x) { var k = Kljuc(x); if (!this.Any(y => Kljuc(y) == k)) base.Add(x); }
        public new void AddRange(IEnumerable<string> xs) { foreach (var x in xs ?? Enumerable.Empty<string>()) Add(x); }
        public new bool Contains(string x) { var k = Kljuc(x); return this.Any(y => Kljuc(y) == k); }
    }
    internal sealed class IshodUpisa
    {
        public int Dokumenata, NovihPoslova, IzmenjenihPoslova, IstihPoslova, Teretnica, Stavki, Povezano;
        /// <summary>v3.3.0 (L3, L4): invarijante koje su zaustavile upis, CIT 7 koji čekaju list, predlozi para (samo ista stanica) – dnevna samoprovera.</summary>
        public int InvarijantiZaustavilo, Cit7Ceka, Cit7Primenjen, PredloziPara, SpojenihParova;
        /// <summary>v3.3.7 (A4): spajanja parova („keep ← drop (grupa g): znaci“) – INTERNO i dnevni sažetak.</summary>
        public List<string> SpajanjaParova = new List<string>();
        /// <summary>v3.3.10 (S10): parovi koji su već spojeni (pripojen posao) – samo informacija noćne provere, nije predlog.</summary>
        public List<string> VecSpojeni = new List<string>();
        /// <summary>v3.3.6 (M): poslovi ažurirani posle prebacivanja u najavu (ID) – dnevni sažetak.</summary>
        public List<int> PosleNajave = new List<int>();
        public List<string> Napomene = new List<string>();
        /// <summary>v2.9.2 (3.3): izmene postojećih poslova u ovom mailu („posao 297: Tara1 632.400 → 666.700“) – za kratku internu poruku.</summary>
        public List<string> Promene = new List<string>();
        /// <summary>v3.0 (0a.1): napomene za INTERNO (spisak ≠ tovarni list…) – interna poruka u režimu Test, rezultat.json, Excel i ANALIZA.md.</summary>
        public ListaInterno Interno = new ListaInterno();
        /// <summary>v3.0: poslovi maila posle upisa (ID i ključna polja – rezultat.json, Zbirni Excel CimRadionica).</summary>
        public List<Dictionary<string, object>> Poslovi = new List<Dictionary<string, object>>();
        /// <summary>v3.2.3 (B): prilozi snimljeni u folder posla u ovom mailu; greška foldera (nedostupan) – za dnevni sažetak.</summary>
        public int PrilogaSnimljeno;
        public string PriloziGreska;
        /// <summary>v3.3.13 (D4 / Z4): upisi koje je invarijanta zaustavila – „posao X, grupa g: polja … (razlog)“ – log i SAMOPROVERA sažetka.</summary>
        public List<string> Zaustavljeno = new List<string>();
        /// <summary>v3.3.13 (A / Z1, tačka 3): poslovi koji su u ovom mailu brojani kao „isti“ (isti tovarni list) – kasnija izmena (spisak) ih prebacuje u „izmenjene“.</summary>
        public HashSet<int> IstiBezIzmene = new HashSet<int>();
        /// <summary>v3.3.13 (A / Z1, tačka 3): posao je izmenjen posle napomene „posao se ne menja“ – brojač i tekst se izvode iz stvarnih izmena.</summary>
        public void OznaciIzmenjen(int jobId)
        {
            if (!IstiBezIzmene.Remove(jobId)) return;
            IstihPoslova = Math.Max(0, IstihPoslova - 1);
            IzmenjenihPoslova++;
            for (int i = 0; i < Napomene.Count; i++)
                if (Napomene[i].StartsWith("isti tovarni list kao ", StringComparison.Ordinal) && Napomene[i].EndsWith(" se ne menja", StringComparison.Ordinal))
                    Napomene[i] = Napomene[i].Substring(0, Napomene[i].Length - " se ne menja".Length).Replace("sadržaj rubrika nepromenjen – posao ", "sadržaj rubrika nepromenjen – zaglavlje iz lista se ne menja; posao ")
                                  + " izmenjen drugim dokumentom ovog maila (spisak kola)";
        }
        /// <summary>v3.3.13 (D4 / Z4): zabeleži zaustavljen upis (posao, grupa, polja, razlog) i uveća brojač invarijanti jednom po poslu i grupi.</summary>
        public void ZabeleziZaustavljeno(int jobId, IEnumerable<(string kolona, string zasto)> zastita, string izvor)
        {
            foreach (var g in zastita.GroupBy(z => z.zasto))
            {
                var t = "posao " + jobId + ": polja " + string.Join(", ", g.Select(z => z.kolona).Distinct()) + " – " + g.Key + " (" + izvor + ")";
                if (Zaustavljeno.Contains(t)) continue;
                Zaustavljeno.Add(t);
                InvarijantiZaustavilo++;
            }
        }
        public override string ToString() =>
            "dokumenata " + Dokumenata + ", poslova novih " + NovihPoslova + " / izmenjenih " + IzmenjenihPoslova + " / istih " + IstihPoslova
            + ", teretnica " + Teretnica + " (stavki " + Stavki + ")" + (Povezano > 0 ? ", naknadno povezano " + Povezano : "")
            + (Napomene.Count > 0 ? "; " + string.Join("; ", Napomene) : "")
            + (Zaustavljeno.Count > 0 ? "; INVARIJANTA ZAUSTAVILA: " + string.Join("; ", Zaustavljeno) : "")
            + (Promene.Count > 0 ? "; izmene: " + string.Join("; ", Promene.Take(12)) + (Promene.Count > 12 ? " (+" + (Promene.Count - 12) + ")" : "") : "");
    }

    /// <summary>
    /// v3.3.5 (A2, UID 1829 / 1937): upis prekinut jer je server već vratio transakciju – nosi prvu SQL grešku (pravi uzrok, npr. deadlock 1205).
    /// </summary>
    internal sealed class UpisPrekinutException : Exception
    {
        public SqlException Uzrok { get; }
        public UpisPrekinutException(SqlException uzrok, Exception posledica = null)
            : base("upis prekinut – " + OpisSqlGreske(uzrok) + (posledica != null ? " (posledica: " + posledica.Message + ")" : ""), (Exception)uzrok ?? posledica) { Uzrok = uzrok; }

        public static string OpisSqlGreske(SqlException ex) =>
            ex == null ? "transakcija je već vraćena na serveru (uzrok nije zabeležen)"
                : "SQL greška " + ex.Number + (ex.Number == 1205 ? " (deadlock)" : ex.Number == 1222 ? " (zaključavanje – istek čekanja)" : ex.Number == -2 ? " (istek vremena)" : "") + ": " + ex.Message;

        /// <summary>Privremena greška upisa (ponavlja se): deadlock 1205, istek čekanja zaključavanja 1222, istek vremena -2, prekid veze.</summary>
        public static bool JePrivremena(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                var s = e as SqlException ?? (e as UpisPrekinutException)?.Uzrok;
                if (s != null && PrivremeniBrojevi.Contains(s.Number)) return true;
                // v3.4.0 (F0.6, UID 3841 16.12. 02:03 – „transakcija je već vraćena na serveru (uzrok nije zabeležen)“, zastoj sa probnom obradom na laptopu):
                // transakcija koju je server vratio bez zabeležene greške (žrtva zastoja čija greška nije stigla do čitača) je privremena – cela se ponavlja
                if (e is UpisPrekinutException up && up.Uzrok == null) return true;
                if (e is InvalidOperationException && (e.Message ?? "").IndexOf("SqlTransaction has completed", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        public static string PraviUzrok(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (e is UpisPrekinutException u) return u.Message;
                if (e is SqlException s) return OpisSqlGreske(s);
            }
            return ex?.Message ?? "";
        }

        internal static readonly HashSet<int> PrivremeniBrojevi = new HashSet<int> { 1205, 1222, -2, 53, 64, 121, 233, 10053, 10054, 10060, 40143, 40197, 40501, 40613 };
    }

    /// <summary>
    /// v2.9.0: upis obrađenog maila u privremene tabele planiranje.tmp* (tačka 4 zahteva). Jedan mail = jedna transakcija; greška
    /// → rollback i izuzetak pozivaocu (provera i izveštaj se ne menjaju). Agent piše samo u planiranje.tmp*, šifarnike samo čita.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        public const string Korisnik = "CimProvera";
        /// <summary>Prefiks tmp tabela; za lokalne probe „planiranje.tmpProba“ (iste tabele pod drugim imenom, validate --prefiks).</summary>
        public const string PodrazumevaniPrefiks = "planiranje.tmp";
        public string Prefiks = PodrazumevaniPrefiks;
        private const int DanaZaVezu = 10;
        private readonly string konekcija;
        private readonly Log log;
        private readonly PraviloKp kp;
        private Sifarnici sif;

        /// <summary>v3.6.0 (T1): stvarne dužine tekstualnih kolona šeme planiranje i skraćeni tekstovi tekućeg maila.</summary>
        private readonly DuzineKolona duz = new DuzineKolona();
        internal DuzineKolona Duzine => duz;
        private Poklapanje pk;
        private SqlConnection c;
        private SqlTransaction tx;

        public UpisUBazu(string konekcija, Log log, PraviloKp kp) { this.konekcija = konekcija; this.log = log; this.kp = kp; }

        /// <summary>
        /// v3.0.3 (3.5, OP_919): izvor podataka u planiranje.tmp* – „Agent“ (CimProvera) ili „Alat“ (CimRadionica). Novi redovi dobijaju izvor
        /// preko CONTEXT_INFO (podrazumevana vrednost kolone Izvor), a pretrage (ključ, dosije, ista kola, nepovezani spiskovi, nedavni poslovi)
        /// vide samo svoj izvor – alat i agent ne spajaju podatke.
        /// </summary>
        public string Izvor = IzvorAgent;
        public const string IzvorAgent = "Agent", IzvorAlat = "Alat";
        /// <summary>v3.1 (tačka 3): provera ispravki na laptopu (--proveri-folder) – redovi se posle izveštaja brišu (OP_920 dodaje vrednost u CHECK).</summary>
        public const string IzvorProvera = "Provera";

        /// <summary>v3.1: izvor iz podešavanja („Alat“, „Provera“, inače „Agent“).</summary>
        public static string NormIzvor(string izvor) =>
            string.Equals(izvor, IzvorAlat, StringComparison.OrdinalIgnoreCase) ? IzvorAlat : string.Equals(izvor, IzvorProvera, StringComparison.OrdinalIgnoreCase) ? IzvorProvera : IzvorAgent;

        /// <summary>CONTEXT_INFO za podrazumevanu vrednost kolone Izvor (OP_919/OP_920): „Alat“ 0x416C6174, „Prov“ 0x50726F76, inače prazno (Agent).</summary>
        internal static string KontekstIzvora(string izvor) => NormIzvor(izvor) == IzvorAlat ? "0x416C6174" : NormIzvor(izvor) == IzvorProvera ? "0x50726F76" : "0x00";
        private bool? imaIzvor;

        /// <summary>v3.0.3: šifarnici pre prve provere (grupe NHM za vrstu dokumenta – Provere.NhmGrupe); greška se samo beleži.</summary>
        public void UcitajSifarnike()
        {
            if (sif != null) return;
            using (var c0 = Otvori(konekcija)) Sifarnici = Sifarnici.Ucitaj(c0, log, null, Prefiks);
        }

        /// <summary>„ AND [alias.]Izvor = 'Alat'“ – prazno dok OP_919 nije pokrenut (kolona ne postoji).</summary>
        private string Iz(string alias = null)
        {
            if (imaIzvor == null) imaIzvor = Skalar("SELECT COL_LENGTH('planiranje.tmpJobs', 'Izvor')") is object o && !(o is DBNull);
            return imaIzvor.Value ? " AND " + (alias != null ? alias + "." : "") + "Izvor = '" + NormIzvor(Izvor) + "'" : "";
        }

        /// <summary>Šifarnici (za testove se mogu zadati unapred).</summary>
        public Sifarnici Sifarnici { get => sif; set { sif = value; pk = value == null ? null : new Poklapanje(value); } }

        /// <summary>v2.9.1: partneri za dopunu šifarnika (nije nađen / nema UIC / nema oznaku Prevoznik) – dnevna interna lista.</summary>
        public IEnumerable<string> ZaSifarnik => pk?.ZaSifarnik ?? Enumerable.Empty<string>();

        /// <summary>v2.9.1: SRB kodovi stanica iz dokumenata kojih nema u šifarniku: kod → „naziv iz dokumenta;predlog“.</summary>
        public IDictionary<string, string> KodoviBezSifre => pk?.KodoviBezSifre ?? new SortedDictionary<string, string>();

        /// <summary>CSV predlog kodova stanica (kod;naziv u dokumentu;predlog ID) – šifarnik se ne menja.</summary>
        public static void SacuvajPredlogKodova(IDictionary<string, string> kodovi, string put)
        {
            if (kodovi.Count == 0) return;
            var postojeci = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (System.IO.File.Exists(put))
                foreach (var red in System.IO.File.ReadAllLines(put, Encoding.UTF8).Skip(1))
                {
                    var i = red.IndexOf(';');
                    if (i > 0) postojeci[red.Substring(0, i)] = red.Substring(i + 1);
                }
            foreach (var kv in kodovi) if (!postojeci.ContainsKey(kv.Key)) postojeci[kv.Key] = kv.Value;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(put));
            System.IO.File.WriteAllLines(put, new[] { "Kod;NazivUDokumentu;PredlogStanica" }.Concat(postojeci.Select(kv => kv.Key + ";" + kv.Value)), new UTF8Encoding(true));
        }

        public static SqlConnection Otvori(string konekcija)
        {
            var k = new SqlConnection(konekcija);
            k.Open();
            // baza je na nivou kompatibilnosti 80: filtrirani indeksi tmp tabela traže ove opcije pri svakom upisu
            using (var cmd = new SqlCommand("SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF; SET XACT_ABORT ON;", k))
                cmd.ExecuteNonQuery();
            return k;
        }

        public IshodUpisa Upisi(MailZaUpis m) => Upisi(m, null);

        /// <summary>Upis u zadatoj konekciji/transakciji (integracioni test sa rollback-om), inače nova konekcija i transakcija.</summary>
        public IshodUpisa Upisi(MailZaUpis m, SqlTransaction spoljna)
        {
            var ishod = new IshodUpisa();
            promeneMaila = ishod.Promene;
            posleNajaveMaila.Clear();
            ishodUpisa = ishod; izvorUpisa = null;
            istiListIzUid.Clear();
            dokumentiMaila.Clear();
            priloziMaila.Clear();
            noviPosloviMaila.Clear();
            grupaDokumenata.Clear();   // v3.2: poslovi ovog maila (znak „ista prepiska“ i Grupa događaja) – samo za tekući mail
            spiskoviMaila.Clear();
            skraceneTeretnice.Clear();
            omZaCuvanje = default;
            var svoja = spoljna == null;
            PrvaSqlGreska = null;
            c = svoja ? Otvori(konekcija) : spoljna.Connection;
            try
            {
                if (sif == null) Sifarnici = Sifarnici.Ucitaj(c, log, spoljna, Prefiks);
                tx = svoja ? c.BeginTransaction(IsolationLevel.ReadCommitted) : spoljna;
                Izvrsi("SET CONTEXT_INFO " + KontekstIzvora(Izvor));   // v3.0.3 (OP_919): podrazumevana vrednost kolone Izvor
                duz.Ucitaj(c, tx); duz.Skraceno.Clear();   // v3.6.0 (T1): stvarne dužine kolona (pre i posle OP_935)
                Iz(); ImaZamenjena(); TaraDozvoljavaNull(); ImaKolonu("tmpJobs", "StanjeGrupe1"); ImaKolonu("tmpJobs", "PripojenPoslu");   // provera kolona pre prvog otvorenog čitača (konekcija bez MARS)
                try
                {
                    // v3.3.8 (W7, 3698 / 3699: Izmenjeno 9.12., a Izmenio „Ispravka 3.3.7“): svaki posao koji agent menja u ovom mailu dobija Izmenio = CimProvera
                    var t0 = Skalar("SELECT SYSDATETIME()");
                    ishod = UpisiMailZasticeno(m, ishod);   // v3.8.4 (A1): nijedna grupa ne sme da ostane bez teretnice, tare, neta ili kola
                    PriloziPosiljkeUPosao(ishod);
                    SinhronizujPriloge(m, ishod);
                    if (t0 is DateTime t0d) Izvrsi("UPDATE planiranje.tmpJobs SET Izmenio = @kor WHERE Izmenjeno >= @t0 AND ISNULL(Izmenio, N'') <> @kor" + Iz(), "@kor", Korisnik, "@t0", t0d);
                    PosloviMaila(m, ishod);
                    DodataKolaOdlaska(ishod);   // v3.8.4 (K7)
                    foreach (var x in duz.PorukeIPrazni()) if (!ishod.Interno.Contains(x)) ishod.Interno.Add(x);
                    if (svoja) tx.Commit();
                    SacuvajOmZahteve(svoja);   // v3.8.5 (A1): posle COMMIT-a
                    UpisiSds(m.Sds, svoja);   // v3.8.4 (B8): posle COMMIT-a
                }
                catch (Exception ex)
                {
                    if (svoja && tx.Connection != null) try { tx.Rollback(); } catch { }
                    // v3.3.5 (A2): pravi uzrok (npr. deadlock 1205) umesto „This SqlTransaction has completed“
                    if (!(ex is UpisPrekinutException) && !(ex is SqlException) && PrvaSqlGreska != null) throw new UpisPrekinutException(PrvaSqlGreska, ex);
                    throw;
                }
            }
            finally
            {
                if (svoja) { tx?.Dispose(); c.Dispose(); }
                tx = null; c = null;
            }
            return ishod;
        }

        // ------------------------------------------------------------------------------------------- tok upisa

        internal static readonly string[] KljucnaPolja = { "ID", "Verzija", "OtpravnaID", "UputnaID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "PlatilacID", "NHM1", "BrojKola1", "Neto1", "Tara1", "Bruto1",
            "NHM2", "BrojKola2", "Neto2", "Tara2", "Bruto2", "Referenca", "BrojPonude", "KljucPosiljke" };

        /// <summary>v3.0: poslovi maila (tmpDokument po UID-u i sandučetu) sa ključnim poljima – samo čitanje, u istoj transakciji.</summary>
        private void PosloviMaila(MailZaUpis m, IshodUpisa ishod)
        {
            try
            {
                var ids = Kolona("SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz(), "@u", m.Uid, "@s", N(m.Sanduce, 200));
                foreach (var id in ids.Select(x => Convert.ToInt32(x)).OrderBy(x => x))
                {
                    var red = Red("SELECT " + string.Join(", ", KljucnaPolja) + " FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
                    if (red != null) ishod.Poslovi.Add(red);
                }
            }
            catch (Exception ex) { log?.Upozorenje("  poslovi maila nisu pročitani: " + ex.Message); }
        }

        /// <summary>v3.8.4 (K7, odluka 28.12.): kola odlaska kojih nije bilo u dolasku, kada je bar 80 % kola dolaska i dalje u vozu. Čista funkcija.</summary>
        internal static List<string> DodataKola(ICollection<string> dolazak, ICollection<string> odlazak)
        {
            if (dolazak == null || odlazak == null || dolazak.Count == 0 || odlazak.Count == 0) return new List<string>();
            if (dolazak.Count(odlazak.Contains) < 0.8 * dolazak.Count) return new List<string>();
            return odlazak.Where(x => !dolazak.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        /// <summary>v3.8.4 (K7): posao maila čiji odlazak ima dodata kola – napomena u istoriji i INTERNO, jednom za isti skup.</summary>
        private void DodataKolaOdlaska(IshodUpisa ishod)
        {
            foreach (var id in ishod.Poslovi.Where(x => x != null && x.ContainsKey("ID")).Select(x => Convert.ToInt32(x["ID"])).Distinct().ToList())
            {
                List<string> Kola(int g) => Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = @g AND s.BrojKola IS NOT NULL AND ISNULL(s.Otkacena, 0) = 0"
                    + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : ""), "@j", id, "@g", (byte)g).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
                var dodata = DodataKola(Kola(1), Kola(2));
                if (dodata.Count == 0) continue;
                var nap = PodaciPosla.Skrati("u odlasku dodata kola (" + dodata.Count + "): " + string.Join(", ", dodata), 400);
                if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = 'BrojKola2' AND Napomena = @n", "@j", id, "@n", nap) != null) continue;
                Istorija(id, null, "BrojKola2", null, null, null, "SPISAK_KOLA", nap);
                ishod.Interno.Add("Posao " + id + ": " + nap + " – isti posao (≥ 80 % istih kola, v3.8.4 K7).");
            }
        }

        private void UpisiMail(MailZaUpis m, IshodUpisa ishod)
        {
            var r = m.Provera;
            // v2.9.1 (5.7): ponovljeni mail (isti prilozi, odgovor se ne šalje) – prijem se beleži (BrojPrijema) i tekst maila ide u Napomenu posla
            if (r == null)
            {
                UpisiPonovljeni(m, ishod);
                // v3.3.9 (A, N1): najava u tekstu maila bez priloga otvara / menja posao iz najave
                if (m.Prilozi.Count == 0) UpisiNajave(m, new List<Dokument>(), _ => null, ishod);
                UpisiDogadjaje(m, ishod);
                DogadjajiNiti(m, ishod);
                return;
            }
            var dokumenti = r.Dokumenti.Where(d => !d.IzDosijea).ToList();
            // 1. prijem: svaki prilog (isti heš = isti red)
            var fajlovi = new List<Prilog>();
            foreach (var (ime, b) in m.Prilozi) fajlovi.AddRange(Raspakivanje.Raspakuj(ime, b, new List<string>()));
            foreach (var f in fajlovi) if (f.Sadrzaj != null && !priloziMaila.ContainsKey(f.Hes)) priloziMaila[f.Hes] = f;   // v3.2.3 (B)
            var dokId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in fajlovi.GroupBy(x => x.Hes).Select(g => g.First()))
            {
                if (Raspakivanje.Ukras(f) != null) continue;
                if (Raspakivanje.SopstveniPrimer(f) != null) continue;   // v2.9.2 (3.1c): sopstveni PDF primer se ne upisuje
                var docs = dokumenti.Where(d => IstiFajl(d.Fajl, f.Naziv)).ToList();
                dokId[f.Naziv] = UpisiDokument(m, f, docs);
                ishod.Dokumenata++;
            }
            int? DokId(string fajl) => dokId.Where(kv => IstiFajl(fajl, kv.Key)).Select(kv => (int?)kv.Value).FirstOrDefault();
            // v3.8.4 (A1): ponovljen prolaz – prilozi koji bi oštetili grupu posla se samo čuvaju i vezuju za taj posao
            if (zadrzaniFajlovi != null)
            {
                foreach (var kv in dokId.Where(x => Zadrzan(x.Key)))
                    if (zadrzaniFajlovi.Where(z => z.Key != "*" && IstiFajl(kv.Key, z.Key)).Select(z => (int?)z.Value).FirstOrDefault() is int zj)
                        Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", zj, "@d", kv.Value);
                r = BezZadrzanih(r, Zadrzan);
                dokumenti = dokumenti.Where(d => !Zadrzan(d.Fajl)).ToList();
            }

            // 2. tovarni listovi → kopije istog lista se spajaju (4.1) → listovi istog voza su jedan posao (4.2, 4.3)
            var posloviMaila = new List<(int id, PodaciPosla p)>();
            var listovi = new List<ListPosla>();
            // v3.1 (3.0.6 tačka 2.3): list koji nije KP pošiljka (prevozni put bez Srbije) ne otvara posao
            // v3.2.6 (B1): spisak kola u istom mailu je deo minimuma za posao – samo kada je u mailu jedan tovarni list (UID 1219: spisak „Apafa, 8 wg“ ne daje
            // minimum listu „LOKO CIM … SUBOTICA, 3 wg.docx“ bez stanica i kola)
            var sviListovi = r.Listovi.Concat(r.KopijeListova).ToList();
            var tovarnihListova = sviListovi.Where(x => x.Cim != null).Select(x => x.Dokument?.Fajl + "|" + (x.Dokument?.Strane.FirstOrDefault() ?? 0)).Distinct().Count();
            var spisakUMailu = tovarnihListova == 1 && dokumenti.Any(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0 && d.Spisak[0].Kola.Count > 0);
            // v3.3.1 (C): MRN svih listova maila (znak veze kopije – „MRN iz r99 ili iz drugog dokumenta istog maila“)
            var mrnMaila = new HashSet<string>(sviListovi.Where(x => x.Cim != null).SelectMany(x => MrnLista(x.Cim)));
            // v3.2.7 (A, UID 1356): isti tovarni list kao u ranijem mailu, sadržaj rubrika nepromenjen – posao tog maila se ne menja; dokumenti se samo vezuju
            var poslovIstog = m.IstiListKao != null && Regex.Match(m.IstiListKao, @"\d+") is Match mu && mu.Success
                ? Kolona("SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz(), "@u", long.Parse(mu.Value), "@s", N(m.Sanduce, 200)).Select(x => Convert.ToInt32(x)).ToList()
                : new List<int>();
            if (poslovIstog.Count > 0)
            {
                foreach (var l in sviListovi.Where(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac) && !x.NijeKp))
                {
                    var p = PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, pk, kp, m.Naslov, m.Posiljalac);
                    foreach (var jid in poslovIstog) posloviMaila.Add((jid, p));
                    if (DokId(l.Dokument?.Fajl) is int did)
                        Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", poslovIstog[0], "@d", did);
                }
                foreach (var jid in poslovIstog)
                {
                    var dokIst = DokId(sviListovi.FirstOrDefault()?.Dokument?.Fajl);
                    MailUIstoriju(jid, m, dokIst, "PONOVLJEN_MAIL");
                    // v3.2.7 (odluka korisnika 29.11., 264F): jedini izuzetak – „u.m. Y“ u naslovu ili tekstu maila. v3.3.14.1 (B2, 16.12.): Y više nije Stanica2 –
                    // upisuje se u utovarno mesto pravca (samo prazno i ne ručno), stanica ostaje X
                    if (UpisiUtovarnoMesto(jid, PosaoIzDokumenata.UtovarnoMestoPravca(pk, ("naslov maila", m.Naslov), ("tekst maila", m.Telo)), dokIst, "NOVA_VERZIJA_CIM", ishod))
                        ishod.IzmenjenihPoslova++;
                    else { ishod.IstihPoslova++; ishod.IstiBezIzmene.Add(jid); }
                }
                ishod.Napomene.Add("isti tovarni list kao " + m.IstiListKao + ", sadržaj rubrika nepromenjen – posao " + string.Join(", ", poslovIstog) + " se ne menja");
            }
            foreach (var l in sviListovi.Where(x => poslovIstog.Count == 0 && x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac) && !x.NijeKp))
            {
                var p = PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, pk, kp, m.Naslov, m.Posiljalac);
                if (p.KljucPosiljke == null)
                {
                    // v3.3.0 (F3, UID 1556 4632_001.pdf): list bez ključa koji nosi isti MRN (r99) kao drugi list maila je kopija tog lista na drugom obrascu
                    var mrnL = MrnLista(l.Cim);
                    // v3.3.1 (C): kopija / overena verzija lista iz ranijeg maila – bar dva znaka (kola, r25, MRN, pošiljalac + primalac)
                    if (VeziOverenuIliKopiju(l, p, DokId(l.Dokument?.Fajl), mrnMaila, ishod)) continue;
                    if (mrnL.Count > 0) { kopijePoMrn.Add((l, mrnL)); continue; }
                    ishod.Napomene.Add(l.Oznaka + ": tovarni list bez ključa pošiljke – posao nije upisan"); continue;
                }
                // v3.3.1 (C, UID 1566): list bez čitljivog r62 i bez stanica (overeni sken, kopija na drugom obrascu) – postojeći posao uz bar dva znaka
                var bezStanica = !(p.V.TryGetValue("OtpravnaID", out var oC) && oC != null) && !(p.V.TryGetValue("UputnaID", out var uC) && uC != null);
                if (bezStanica && Citanje.LokalniCitac.KljucR62(l.Cim.R62) == null && VeziOverenuIliKopiju(l, p, DokId(l.Dokument?.Fajl), mrnMaila, ishod)) continue;
                // v3.7.0 (N51, UID 4245 „PRIMER ID 241940“ → posao 8548): primer / uzorak lista (naslov maila) ne otvara posao – samo INTERNO; postojeći posao istog ključa se dopunjuje
                if (PrimerMaila(m.Naslov) is string primer && Skalar("SELECT ID FROM planiranje.tmpJobs WHERE KljucPosiljke = @k" + Iz(), "@k", p.KljucPosiljke) == null)
                {
                    ishod.Interno.Add(l.Oznaka + ": mail je primer lista („" + primer + "“ u naslovu) – posao nije otvoren; ručna provera (N51).");
                    continue;
                }
                // v3.2.6 (B1, 1936/2001): bez minimuma podataka posao se ne otvara – INTERNO
                if (PosaoIzDokumenata.IspodMinimuma(p, l.Cim, spisakUMailu) is string malo)
                {
                    var poruka = l.Oznaka + ": " + malo + " – posao nije otvoren.";
                    // v3.2.6 (A2, UID 1305: str. 1 i 3 „nije KP pošiljka“, str. 2 posao samo iz r10): drugi delovi istog fajla nisu KP pošiljka
                    if (sviListovi.Any(x => x != l && x.NijeKp && x.Dokument != null && l.Dokument != null && IstiFajl(x.Dokument.Fajl, l.Dokument.Fajl)))
                        poruka = l.Oznaka + ": nesigurno: delovi istog dokumenta se ne slažu (drugi listovi u „" + l.Dokument.Fajl + "“ nisu KP pošiljka) – posao nije otvoren.";
                    foreach (var x in p.Interno) if (!ishod.Interno.Contains(x)) ishod.Interno.Add(x);
                    ishod.Interno.Add(poruka);
                    ishod.Napomene.Add(poruka);
                    continue;
                }
                var did = DokId(l.Dokument?.Fajl);
                // v3.3.0 (F1, UID 1566): list pročitan preko API-ja (šablon nije poravnat) bez otpravne, uputne i r62 ne otvara posao – po istim kolima
                // (zapis TL ili teretnica) vezuje se za postojeći posao kao overena / skenirana verzija; posao se ne menja
                if (l.Cim.Sablon == "API" && !(p.V.TryGetValue("OtpravnaID", out var oA) && oA != null) && !(p.V.TryGetValue("UputnaID", out var uA) && uA != null)
                    && Citanje.LokalniCitac.KljucR62(l.Cim.R62) == null)
                {
                    // v3.3.1 (C): veza sa postojećim poslom traži bar dva znaka (VeziOverenuIliKopiju gore) – sama kola više nisu dovoljna
                    var istiPosao = PosaoPoKolima(p.Kola);
                    ishod.Interno.Add(l.Oznaka + ": list pročitan preko API-ja bez otpravne, uputne i r62" + (istiPosao.HasValue ? " (ista kola kao posao " + istiPosao + ", ali bez drugog znaka – r25, MRN, pošiljalac i primalac)" : p.Kola.Count > 0 ? " (" + p.Kola.Count + " kola nisu ni u jednom poslu)" : "") + " – posao nije otvoren ni vezan; ručna provera.");
                    continue;
                }
                listovi.Add(new ListPosla { P = p, DokId = did, Oznaka = l.Oznaka, Fajl = l.Dokument?.Fajl ?? "", SviDokumenti = did.HasValue ? new List<int> { did.Value } : new List<int>() });
            }
            // v3.8.4 (4812, UID 3180: str. 1 skena pročitana sa pogrešnim šablonom – r1 „(Narne“, r4 „zernlja)“, bez r62, masa i kola – otvorila drugi posao istog voza)
            foreach (var (l, pravi) in listovi.Select(x => (x, KopijaPoMasama(x, listovi))).Where(x => x.Item2 != null).ToList())
            {
                listovi.Remove(l);
                foreach (var d in l.SviDokumenti.Where(d => !pravi.SviDokumenti.Contains(d))) pravi.SviDokumenti.Add(d);
                ishod.Interno.Add(l.Oznaka + ": kopija lista " + pravi.Oznaka + " (iste mase, broj kola i uputna, a referenca i otpravna nisu pouzdano pročitane) – nov posao nije otvoren (v3.8.4).");
            }
            foreach (var l in listovi.Where(x => PogresnoPoravnat(x, listovi)).ToList())
            {
                listovi.Remove(l);
                var dobar = listovi.First(x => IstiFajl(x.Fajl, l.Fajl));
                foreach (var d in l.SviDokumenti.Where(d => !dobar.SviDokumenti.Contains(d))) dobar.SviDokumenti.Add(d);
                ishod.Interno.Add(l.Oznaka + ": strana nije pouzdano pročitana (bez broja otpravljanja, masa, kola i partnera), a isti fajl nosi pročitan tovarni list " + dobar.Oznaka + " – nov posao nije otvoren (v3.8.4).");
            }
            var spojeni = SpojiKopije(listovi);
            var mrnListova = sviListovi.Where(x => x.Cim != null).GroupBy(x => x.Oznaka).ToDictionary(g => g.Key, g => MrnLista(g.First().Cim));
            if (spojeni.Count < listovi.Count) ishod.Napomene.Add(listovi.Count + " listova = " + spojeni.Count + " tovarnih listova (kopije spojene)");
            var vozoviMaila = new List<(VozListova voz, int id)>();
            poslovPoOznaciLista.Clear();
            // v3.3.9 (#141, V5): CIM bez broja voza dobija broj voza sa spiska istog maila ili dosijea sa istim kolima (GG058 / GG059 – voz 46960 = jedan posao)
            BrojVozaSaSpiska(spojeni, r.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0)
                .Select(d => (d.Fajl, d.Spisak[0].Kola.Select(k => k.Broj).ToList(), d.Spisak[0].BrojVoza ?? "")).ToList());
            // v3.8.2 (B14): broj kola lista sa spiska u istom fajlu
            var spiskoviFajla = r.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0).Select(d => (fajl: d.Fajl ?? "", spisak: d.Spisak[0])).ToList();
            foreach (var x in BrojKolaSaSpiskaFajla(spojeni, spiskoviFajla)) ishod.Interno.Add(x);
            var vozoviSvi = Vozovi(spojeni, GlavnaStanica).ToList();
            // v3.8.2 (B12, B14): delovi istog voza koje je razdvojila cifra broja ugovora ili više CUV-a uz puna kola
            foreach (var x in SpojiDeloveVoza(vozoviSvi, GlavnaStanica)) { ishod.Interno.Add(x); ishod.Napomene.Add(x); }
            smerMaila.Clear();
            vozovaUMailu = vozoviSvi.Count;
            foreach (var voz in vozoviSvi)
            {
                var id = UpisiVoz(voz, m, ishod);
                vozoviMaila.Add((voz, id));
                foreach (var l in voz.Listovi) poslovPoOznaciLista[l.Oznaka ?? ""] = id;
                foreach (var l in voz.Listovi)
                {
                    var smL = l.P.Smer == 2 ? 2 : 1;
                    smerMaila[id] = smerMaila.TryGetValue(id, out var smS) && smS != smL ? 0 : smL;
                    posloviMaila.Add((id, l.P));
                    foreach (var x in l.P.Interno) if (!ishod.Interno.Contains(x)) ishod.Interno.Add(x);   // v3.1: npr. „uputna stanica … nije u šifarniku“
                    foreach (var did in l.SviDokumenti.Distinct())
                        // v2.9.2 (3a.7): isti fajl primljen ponovo ne „odvaja“ raniji posao od dokumenta – JobID se ne prepisuje
                        Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j), KljucPosiljke = ISNULL(KljucPosiljke, @k) WHERE ID = @d", "@j", id, "@k", PodaciPosla.Skrati(l.P.KljucPosiljke, 200), "@d", did);
                }
            }

            // v3.3.0 (F3): kopija lista po MRN (r99) – dokument se vezuje za posao lista sa istim MRN-om
            foreach (var (l, mrnL) in kopijePoMrn)
            {
                var orig = vozoviMaila.SelectMany(v => v.voz.Listovi.Select(x => (x, v.id))).FirstOrDefault(x => mrnListova.TryGetValue(x.x.Oznaka, out var mo) && mo.Overlaps(mrnL));
                if (orig.x != null && DokId(l.Dokument?.Fajl) is int dk)
                {
                    Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", orig.id, "@d", dk);
                    ishod.Napomene.Add(l.Oznaka + ": kopija lista " + orig.x.Oznaka + " na drugom obrascu (isti MRN " + string.Join(", ", mrnL.Intersect(mrnListova[orig.x.Oznaka])) + ") – vezan za posao " + orig.id);
                }
                else ishod.Napomene.Add(l.Oznaka + ": tovarni list bez ključa pošiljke (MRN " + string.Join(", ", mrnL) + " nema drugi list maila) – posao nije upisan");
            }
            kopijePoMrn.Clear();

            // 3. spiskovi kola → teretnice (spiskovi istih kola u istom mailu – Excel i PDF – su jedan spisak)
            // v3.3.7 (V3, UID 2682: „T1-1.pdf“ / „T1-2.pdf“ → 5 stavki teretnice 3703): fajl tranzitne/izvozne deklaracije nikad nije spisak kola (i iz keša starijeg čitača)
            foreach (var dT in dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && FajlDeklaracije(d.Fajl)).ToList())
                ishod.Napomene.Add("„" + System.IO.Path.GetFileName(dT.Fajl ?? "") + "“: carinska deklaracija (T1/T2/TAD/MRN/EAD) – kola sa nje nisu spisak, ne upisuju se u teretnicu (v3.3.7 V3)");
            var spiskovi = dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0 && d.Spisak[0].Kola.Count > 0 && !FajlDeklaracije(d.Fajl)).ToList();
            var grupe = new List<List<Dokument>>();
            // u istom mailu (ista verzija) Excel/Word ima prednost nad PDF-om i skenom, pa spisak sa više podataka
            // v3.3.2 (A1, B4): jedan izvor redosleda po teretnici – spisak koji pokriva kola grupe, po prioritetu izvora (tekst/Excel, teretnica prevoznika →
            // K-200/KOL-65 PDF → OCR → API → fotografija), pa po podacima; ostali spiskovi samo dopunjuju prazna polja po broju kola
            // v3.8.3 (B10, UID 5187): K-200 / KOL-65 celog voza uz spiskove delova (listovi 9 + 5 + 3 + 7 kola) – jedna grupa, redosled i sastav sa K-200
            var celiVoz = GrupaCelogVoza(spiskovi);
            if (celiVoz != null && OznakaBezLista(celiVoz, dokumenti) is string oznakaBez)
            {
                ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(celiVoz[0].Fajl ?? "") + "“ pokriva i kola pošiljke " + oznakaBez + ", čiji tovarni list nije u mailu – spiskovi ostaju odvojeni (v3.8.3 R-L695)");
                celiVoz = null;
            }
            if (celiVoz != null) MaseSaDelova(celiVoz);
            if (celiVoz != null)
                ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(celiVoz[0].Fajl ?? "") + "“ (" + celiVoz[0].Spisak[0].Kola.Count + " kola) je spisak celog voza za " + (celiVoz.Count - 1) + " drugih spiskova maila – sastav i redosled kola po njemu (v3.8.3 B10)");
            foreach (var d in spiskovi.Where(x => celiVoz == null || !celiVoz.Contains(x)).OrderBy(PrioritetSpiska).ThenByDescending(x => x.Spisak[0].Kola.Count).ThenByDescending(Bogatstvo))
            {
                var g = grupe.FirstOrDefault(x => Preklapanje(x[0].Spisak[0], d.Spisak[0]) >= 0.6);
                if (g != null) g.Add(d); else grupe.Add(new List<Dokument> { d });
            }
            for (int gi = 0; gi < grupe.Count; gi++) grupe[gi] = RedosledGrupe(grupe[gi]);
            if (celiVoz != null) grupe.Insert(0, celiVoz);
            // v3.8.2 (B12): spiskovi različitih kola istog maila idu u teretnicu redom listova u mailu (14 pa 15 kola), a ne po broju kola
            if (grupe.Count > 1 && Enumerable.Range(0, grupe.Count).All(i => Enumerable.Range(i + 1, grupe.Count - i - 1).All(j => Preklapanje(grupe[i][0].Spisak[0], grupe[j][0].Spisak[0]) == 0)))
                grupe = grupe.OrderBy(x => x.Min(d => dokumenti.IndexOf(d))).ToList();
            // v3.0 (0a.2): spisak uz natovaren tovarni list istog maila (bez oznake praznih kola) je spisak natovarenih kola i kada ima
            // samo taru (Zmajevo soy: OCR spisak uz CIM nije nova verzija spiska praznih kola istih brojeva)
            natovareniUzList.Clear();
            var natovarenTlUMailu = posloviMaila.Any(x => !x.p.Prazna) && !posloviMaila.Any(x => x.p.Prazna);
            // v3.3.0 (F6, UID 1631: mase 644 → 322 → 644 u jednom mailu): posao iz spiskova se računa jednom po mailu, posle svih spiskova – za svaki posao
            // i vrstu spiska (prazna / natovarena) samo poslednja teretnica, a zbir obuhvata sve aktivne teretnice posla
            var odlozeno = new List<(int job, int tid, int? dok, SpisakKola spisak, bool? stanje)>();
            var samoSpisak = new List<(int job, int tid, SpisakKola spisak, int? dok, string kako, bool poStanicama)>();
            foreach (var g in grupe)
            {
                var glavni = g[0];
                var spisak = Spoji(g);
                IspraviKontrolnuCifruIzBaze(spisak);   // v3.8.2 (B14)
                // v3.3.4 (D4, UID 1764 – „10337300000-1“ na skenu spiska 10 kola 31 75 4960 …): broj koji prolazi kontrolnu cifru, a šifra zemlje (cifre 3–4) nije poznata,
                // dok su ostala kola sa poznatom šifrom – nije broj kola (OCR, broj kontejnera); ne ulazi u teretnicu, INTERNO
                // (arhiva UID 197: Excel spisak mešovitog voza „37 80 …“ uz 31 kola – Excel i tekst PDF-a se ne filtriraju, samo spisak pročitan OCR-om / API-jem)
                var spisakSaSkena = g.Any(x => string.Equals(x.Izvor, "ocr", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Izvor, "api", StringComparison.OrdinalIgnoreCase));
                var vanSerije = spisakSaSkena ? KolaVanSerije(spisak) : new List<KolaNaSpisku>();
                // v3.3.6 (K1, UID 2105 / posao 3477: „33 85 4850 350-1“ odbačeno, teretnica 17 umesto 18): kola sa ispravnom kontrolnom cifrom se ne odbacuju zbog druge
                // serije ili zemlje kada spisak SA njima ima tačno onoliko kola koliko tovarni list istog maila (33 85 i 35 80 u istom vozu su normalni)
                var brojeviListova = BrojeviKolaListova(posloviMaila.Select(x => x.p));
                // v3.3.6 (K1, 2105: „33 85 4850 350-1“ je na CIT 23 xlsx, K200 i Kol65 – tekst/Excel): kola sa spiska pouzdanog izvora (Excel, tekst PDF-a) istog maila
                // nisu greška OCR-a – ostaju, bez obzira na broj kola tovarnog lista
                if (vanSerije.Count > 0)
                {
                    var pouzdana = new HashSet<string>(grupe.SelectMany(x => x).Where(x => !string.Equals(x.Izvor, "ocr", StringComparison.OrdinalIgnoreCase) && !string.Equals(x.Izvor, "api", StringComparison.OrdinalIgnoreCase))
                        .SelectMany(x => x.Spisak).SelectMany(s => s.Kola).Select(k => BrojKolaUic.Cifre(k.Broj)));
                    var naPouzdanom = vanSerije.Where(k => pouzdana.Contains(BrojKolaUic.Cifre(k.Broj))).ToList();
                    if (naPouzdanom.Count > 0)
                    {
                        ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: kola druge serije/zemlje zadržana (" + string.Join(", ", naPouzdanom.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)))
                                           + ") – ista kola su na spisku iz Excela/teksta PDF-a istog maila (v3.3.6 K1)");
                        vanSerije.RemoveAll(naPouzdanom.Contains);
                    }
                }
                if (vanSerije.Count > 0 && brojeviListova.Contains(spisak.Kola.Count))
                {
                    ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: kola druge serije/zemlje zadržana (" + string.Join(", ", vanSerije.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)))
                                       + ") – broj kola spiska (" + spisak.Kola.Count + ") = broj kola tovarnog lista (v3.3.6 K1)");
                    vanSerije.Clear();
                }
                // tovarni list u mailu, a ni bez tih kola broj se ne slaže – kola sa ispravnom kontrolnom cifrom ostaju (K1: nikad se ne odbacuju naslepo), INTERNO
                else if (vanSerije.Count > 0 && brojeviListova.Count > 0 && !brojeviListova.Contains(spisak.Kola.Count - vanSerije.Count))
                {
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: kola druge serije/zemlje (" + string.Join(", ", vanSerije.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)))
                                      + ") zadržana – kontrolna cifra je ispravna, a broj kola spiska (" + spisak.Kola.Count + ") ne odgovara tovarnom listu (" + string.Join("/", brojeviListova) + ") ni bez njih; proveriti (v3.3.6 K1).");
                    vanSerije.Clear();
                }
                foreach (var lazna in vanSerije)
                {
                    spisak.Kola.Remove(lazna);
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: „" + BrojKolaUic.ZaTeretnicu(lazna.Broj) + "“ nije broj kola ove pošiljke (prve cifre i šifra zemlje se razlikuju od serije ostalih kola – OCR ili broj kontejnera) – ne upisuje se u teretnicu.");
                }
                // v3.3.7 (K21, 3481: „91 56 6383 220-1“ kao 19. stavka): broj koji počinje sa 9x je vučno vozilo (lokomotiva) – nikad stavka teretnice
                // v3.3.14 (A3, N6 – UID 3735 EMU CRRC Koper–Zemun, posao 6311): vozila koja su predmet prevoza (NHM 8601–8606 u r24 lista ili na spisku,
                // ili broj vozila naveden u r21 kao pošiljka) su roba na sopstvenim točkovima – upisuju se u teretnicu; lokomotiva koja vuče voz ostaje izvan
                var vozilaRoba = VozilaKaoRoba(spisak, dokumenti);
                // code-review 3.3.14: kada redovi spiska nose NHM vozila (8601–8606), vozilo 9x bez tog NHM-a je lokomotiva koja vuče voz – ne upisuje se
                bool Nhm86(KolaNaSpisku k) => System.Text.RegularExpressions.Regex.IsMatch(k.Nhm ?? "", @"^\s*860[1-6]");
                var nhmPoRedu = spisak.Kola.Any(Nhm86);
                var vucna = !vozilaRoba ? spisak.Kola.Where(k => JeVucnoVozilo(k.Broj)).ToList()
                    : nhmPoRedu ? spisak.Kola.Where(k => JeVucnoVozilo(k.Broj) && !Nhm86(k)).ToList() : new List<KolaNaSpisku>();
                if (vozilaRoba && spisak.Kola.Any(k => JeVucnoVozilo(k.Broj) && !vucna.Contains(k)))
                    ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: vozila " + string.Join(", ", spisak.Kola.Where(k => JeVucnoVozilo(k.Broj) && !vucna.Contains(k)).Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)))
                                       + " su roba na sopstvenim točkovima (NHM 8601–8606 / r21) – upisana u teretnicu (v3.3.14 A3)");
                foreach (var v in vucna) spisak.Kola.Remove(v);
                if (vucna.Count > 0)
                    ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: vučno vozilo " + string.Join(", ", vucna.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj))) + " nije kola – nije upisano u teretnicu (v3.3.7 K21)");
                for (int rbI = 0; rbI < spisak.Kola.Count; rbI++) spisak.Kola[rbI].Rb = rbI + 1;
                // v3.3.2 (A3): broj kola koji ne prolazi kontrolnu cifru UIC se ne upisuje
                if (spisak.NeispravniBrojevi.Count > 0)
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: nepročitan broj kola (kontrolna cifra UIC) – " + string.Join(", ", spisak.NeispravniBrojevi.Take(12))
                                      + (spisak.NeispravniBrojevi.Count > 12 ? " …" : "") + "; ne upisuje se u teretnicu" + (spisak.NeispravniBrojevi.Any(x => x.Contains("→")) ? " (→ ispravka sa drugog spiska istih kola)" : "") + ".");
                if (spisak.KakoPise.Count > 0)
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: proveriti kontrolnu cifru – broj kola je upisan kako piše u dokumentu: " + string.Join(", ", spisak.KakoPise.Take(12).Select(BrojKolaUic.ZaTeretnicu))
                                      + (spisak.KakoPise.Count > 12 ? " …" : "") + ".");
                // v3.0.1 (3.4): spisak praznih kola – jedina masa je tara (i u stavkama teretnice)
                if (PosaoIzDokumenata.NormalizujPrazna(spisak, glavni.Fajl)) ishod.Napomene.Add("spisak praznih kola (" + spisak.Kola.Count + " kola) – masa sa spiska je tara, neto 0");
                // v3.3.5 (B6, odluka 2.12.): provera smislenosti tare po kolima (≈ 10–40 t; tolerancija 8–45 t) – tara van opsega se ne upisuje, INTERNO
                var losaTara = TaraVanOpsega(spisak);
                if (losaTara.Count > 0)
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“: tara van opsega po kolima (8–45 t) – nije upisana: " + string.Join(", ", losaTara.Take(8)) + (losaTara.Count > 8 ? " …" : "") + "; proveriti jedinicu (kg/t) i kolonu.");
                if (natovarenTlUMailu && Natovaren(spisak) != true && !spisak.Kola.Any(k => k.Prazna)) natovareniUzList.Add(spisak);
                spisakTudjihKolaInterno = null;
                var jobId = PoveziSpisak(spisak, glavni, posloviMaila, m);
                // v3.6.0 (A16 N35, UID 4042 „RE: Voz PL-RS za Drenik ND“, „CIT 23.xls 33 vagona.xls“ → posao 2231 po niti, a sva 33 kola su u teretnici 3393 posla 3484):
                // kola spiska bez lista u mailu odlučuju – posao čija aktivna teretnica ima ≥ 80 % kola spiska ima prednost nad niti / dosijeom (C1 invarijanta: ista kola ne u dva posla)
                // v3.6.0 (A16 N36, UID 4038 „CIM … Beograd Prokop (6 wagons)“ → posao 5812 Kragujevac, a 6 kola su u teretnici 6190 posla 6310): važi i kada je list u mailu –
                // posao lista već ima svoja (druga) kola, pa spisak tuđih aktivnih kola ne postaje druga aktivna teretnica iste grupe; „jedan ili dva posla“ čeka korisnika (INTERNO)
                if (PosaoAktivnihKolaSpiska(spisak, jobId) is int jKola && jKola != jobId)
                {
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (" + spisak.Kola.Count + " kola): kola su već u aktivnoj teretnici posla " + jKola
                                      + (jobId.HasValue ? " – vezan za taj posao, a ne za posao " + jobId + (posloviMaila.Count > 0 ? " (posao tovarnog lista u mailu – proveriti da li je to jedan voz)" : " (nit / dosije)") : "")
                                      + " (v3.6.0 " + (posloviMaila.Count > 0 ? "N36" : "N35") + ", C1).");
                    jobId = jKola;
                }
                // v3.8.4 (K2): spisak otkazanog voza ne menja posao – teretnica ostaje bez posla
                if (jobId.HasValue && Otkazan(jobId.Value))
                {
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ odgovara poslu " + jobId + ", koji je OTKAZANO – posao nije menjan (v3.8.4 K2).");
                    jobId = null;
                }
                var tudjiSpisak = spisakTudjihKolaInterno != null;
                // v3.6.0 (A17 N47, UID 4202 „Dokumentacija za predaju ID 1701 … I deo“: 4 lista po 1 kola + „Kol65.pdf“ / „K200.pdf“ sa 18 kola → teretnica bez posla 7923):
                // K-200 / KOL-65 je KP-ov izveštaj teretnice celog voza (deo voza C1) – kola sa listom idu u posao lista (početna teretnica iz r18/r21 i spisak lista),
                // ostala kola su „deo voza bez lista“ – samo INTERNO, bez nove teretnice bez posla
                if (tudjiSpisak && !jobId.HasValue && posloviMaila.Count > 0 && KpIzlazSpisak(glavni.Fajl))
                {
                    var kolaListova = new HashSet<string>(posloviMaila.SelectMany(x => x.p.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
                    var bezLista = spisak.Kola.Where(k => !kolaListova.Contains(BrojKolaUic.Cifre(k.Broj))).Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)).ToList();
                    var t47 = "Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (KP izveštaj teretnice voza, " + spisak.Kola.Count + " kola): " + (spisak.Kola.Count - bezLista.Count)
                              + " kola imaju tovarni list u mailu (posao lista), " + bezLista.Count + " kola su deo voza bez lista – teretnica bez posla nije napravljena"
                              + (bezLista.Count > 0 ? " (" + string.Join(", ", bezLista.Take(6)) + (bezLista.Count > 6 ? " …" : "") + ")" : "") + "; proveriti ostale listove voza (v3.6.0 N47, C1).";
                    ishod.Interno.Add(t47); ishod.Napomene.Add(t47);
                    // code-review 3.6.0: dokument KP izveštaja ostaje vezan za posao lista sa najviše njegovih kola (prilozi posla, D7) – teretnica se ne pravi
                    var jLista = posloviMaila.Select(x => (x.id, n: x.p.Kola.Select(BrojKolaUic.Cifre).Count(k => spisak.Kola.Any(sk => BrojKolaUic.Cifre(sk.Broj) == k))))
                        .Where(x => x.n > 0).OrderByDescending(x => x.n).Select(x => (int?)x.id).FirstOrDefault();
                    if (jLista.HasValue)
                        foreach (var d in g) if (DokId(d.Fajl) is int dk)
                            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", jLista.Value, "@d", dk);
                    continue;
                }
                if (tudjiSpisak) { ishod.Interno.Add(spisakTudjihKolaInterno); ishod.Napomene.Add(spisakTudjihKolaInterno); }
                // v3.3.4 (H): samo spisak (CIT 23) bez tovarnog lista u mailu – posao kojim su kola ušla (po kolima gore, inače po stanicama spiska)
                string kakoSamo = null; var poStanicama = false;
                (int id, string tekst)? verovatno = null;   // v3.3.13 (C12)
                if (posloviMaila.Count == 0)
                {
                    // v3.3.5 (C1, voz 280: CIT 23 natovarenog voza upisan kao grupa 2 starog posla 1730 – isti broj voza šatla od prošle nedelje):
                    // „samo CIT 23“ važi samo za PRAZNA kola (povratak praznih); natovaren spisak bez lista ide samo uz posao istog obrta (B11) –
                    // list istih kola/voza iz poslednja 3 dana ili prazan dolazak istih kola čija grupa 2 još čeka; inače teretnica bez posla + INTERNO
                    var natovarenSpisak = StanjeSpiska(spisak) == true || spisak.Kola.Any(k => k.NetoKg > 0);
                    if (jobId.HasValue && natovarenSpisak && !PosaoIstogObrta(jobId.Value, spisak, m.Primljeno, out var zastoObrt, m.Naslov + " " + System.IO.Path.GetFileNameWithoutExtension(glavni.Fajl ?? "")))
                    {
                        ishod.Interno.Add("Natovaren spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (" + spisak.Kola.Count + " kola) nije vezan za posao " + jobId + " – " + zastoObrt
                                          + "; teretnica čeka tovarni list (CIM/CUV) istog voza.");
                        jobId = null;
                    }
                    // v3.3.5 (C3): zahtev za OM broj nije CIT 23 – ne primenjuje „samo CIT 23“ (samo dopuna teretnice istih kola i RID)
                    if (jobId.HasValue && (natovarenSpisak || JeZahtevZaOm(m.Naslov) || JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(glavni.Fajl ?? "")))) kakoSamo = null;
                    else if (jobId.HasValue) kakoSamo = "ista kola kao posao " + jobId;
                    // v3.3.8 (C1, UID 2789 / 2793 → 3703): natovaren spisak je drugi deo voza posla koji već postoji – dopunjuje njegovu teretnicu (ne teretnica bez posla)
                    else if (natovarenSpisak && PosaoDelaSpiska(spisak, m.Primljeno, out var jDeo, out var gDeo, out var tDeo, out var zastoDeo))
                    {
                        if (tDeo > 0) { DopuniTeretnicuDelom(jDeo, gDeo, tDeo, spisak, g.Select(x => DokId(x.Fajl)).ToList(), glavni.Fajl, zastoDeo, ishod); spiskoviMaila.Add(jDeo); continue; }
                        jobId = jDeo;
                        ishod.Napomene.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ vezan za posao " + jDeo + " – " + zastoDeo + " (v3.3.8 C1).");
                    }
                    else if (natovarenSpisak)
                    {
                        verovatno = VerovatanPosaoSpiska(spisak, m.Naslov, glavni.Fajl);
                        ishod.Interno.Add("Upisan spisak bez posla: „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (" + spisak.Kola.Count + " natovarenih kola) – nema tovarnog lista istog voza; "
                                          + "CIM/CUV koji stigne kasnije pripaja teretnicu svom poslu." + (verovatno != null ? " " + verovatno.Value.tekst : ""));
                    }
                    // v3.3.8 (W5, UID 2853 GG058/GG059 empty back): posao kojim su kola ušla – prvo po brojevima kola (aktivne teretnice tekućeg obrta), pa po stanicama
                    else if (PosaoUlaskaPoKolima(spisak, out var opisK) is int jK) { jobId = jK; kakoSamo = opisK; poStanicama = true; }
                    else if (PosaoUlaskaPoStanicama(spisak, out var opisSt) is int jSt) { jobId = jSt; kakoSamo = opisSt; poStanicama = true; }
                    else
                    {
                        verovatno = VerovatanPosaoSpiska(spisak, m.Naslov, glavni.Fajl);
                        ishod.Interno.Add("Upisan spisak bez posla: „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (" + spisak.Kola.Count + " kola"
                                          + (SvaKola31(spisak) ? ", kola 31 – CIM nije potreban" : ", nedostaje CIM/CUV") + ") – posao kojim su kola ušla nije pronađen (" + opisK + "; " + opisSt + "); proveriti."
                                          + (verovatno != null ? " " + verovatno.Value.tekst : ""));
                    }
                }
                // v3.7.0 (N51): spisak iz maila koji je primer lista ne otvara teretnicu bez posla
                if (!jobId.HasValue && PrimerMaila(m.Naslov) is string primerS)
                {
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“ (" + spisak.Kola.Count + " kola) iz maila koji je primer („" + primerS + "“) – teretnica nije upisana (N51).");
                    continue;
                }
                if (jobId.HasValue) spiskoviMaila.Add(jobId.Value);
                posloviMailaZaSpisak = new HashSet<int>(posloviMaila.Select(x => x.id));
                var tid = UpisiTeretnicu(spisak, glavni, jobId, g.Select(x => DokId(x.Fajl)).FirstOrDefault(x => x.HasValue), m, ishod);
                // v3.3.13 (C12): predlog posla teretnice bez posla ide u napomenu teretnice (forma – „Dodeli posao“ ga stavlja prvog)
                if (!jobId.HasValue && verovatno != null)
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(@n + ISNULL(N'; ' + Napomena, N''), " + duz.Max("tmpTeretnica", "Napomena") + ") WHERE ID = @t AND JobID IS NULL", "@n", verovatno.Value.tekst, "@t", tid);
                // v3.3.13 (C7, odluka korisnika 14.12. O7 = B: „obradjuje ali obavezno salje I mail za rucnu proveru“): RIV narudžbenica D248 se obrađuje kao
                // spisak, uz obavezno INTERNO za ručnu proveru
                if (RivNarudzbenica(m.Naslov, glavni.Fajl))
                    ishod.Interno.Add("RUČNA PROVERA – RIV narudžbenica D248: proveriti da li je spisak voza (teretnica " + tid + ", „" + System.IO.Path.GetFileName(glavni.Fajl ?? "") + "“, " + spisak.Kola.Count + " kola).");
                foreach (var d in g) if (DokId(d.Fajl) is int di) Izvrsi("UPDATE planiranje.tmpDokument SET TeretnicaID = @t, JobID = ISNULL(JobID, @j) WHERE ID = @d", "@t", tid, "@j", (object)jobId ?? DBNull.Value, "@d", di);
                if (jobId.HasValue && kakoSamo != null) samoSpisak.Add((jobId.Value, tid, spisak, DokId(glavni.Fajl), kakoSamo, poStanicama));
                // v3.3.6 (L4): spisak tuđih kola samo dopunjuje teretnicu posla koji ima ta kola (prioritet izvora) – ne menja posao
                if (jobId.HasValue && !poStanicama && !tudjiSpisak) { Stanica2IzSpiska(jobId.Value, g.Select(x => x.Spisak[0].OtpravnaTekst).Concat(g.Select(x => System.IO.Path.GetFileNameWithoutExtension(x.Fajl ?? ""))).Concat(new[] { m.Naslov }).ToList(), DokId(glavni.Fajl)); odlozeno.Add((jobId.Value, tid, DokId(glavni.Fajl), zadrzaneTeretnice.Contains(tid) ? null : spisak, StanjeSpiska(spisak))); }
            }
            // v3.8.2 (B14): svaka kola dobijaju RID svog lista (dva RID-a u istom vozu) – samo prazno polje, pre zbira posla
            foreach (var job in posloviMaila.Select(x => x.id).Distinct().ToList())
                foreach (var (kola, rid) in RidKolaPoFajlu(vozoviMaila.Where(v => v.id == job).SelectMany(v => v.voz.Listovi).Select(l => (l.Fajl, l.P.V.TryGetValue("RIDBroj1", out var rv) ? rv as string : null)), spiskoviFajla))
                    Izvrsi("UPDATE s SET RID = @r FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND s.BrojKola = @k AND (s.RID IS NULL OR LTRIM(s.RID) = '')",
                        "@r", PodaciPosla.Skrati(rid, 60), "@j", job, "@k", kola);
            foreach (var grp in odlozeno.GroupBy(x => (x.job, x.stanje)))
            {
                var posl = grp.Last();
                PosaoIzTeretnice(posl.job, posl.tid, posl.dok, "SPISAK_KOLA", ishod, posl.spisak);
                // ranije teretnice iste vrste iz ovog maila dobijaju grupu poslednje (zbir ih je obuhvatio)
                foreach (var ran in grp.Take(grp.Count() - 1))
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Grupa = (SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @p) WHERE ID = @t AND Grupa IS NULL", "@p", posl.tid, "@t", ran.tid);
                // v3.3.2 (A6): grupa teretnice je sada poznata – stanice od / do po delu puta te grupe
                foreach (var x in grp) StaniceTeretnice(x.job, x.tid);
                BrutoBezVodeceCifre(posl.job, posl.tid, ishod);
            }

            // v3.3.4 (H): samo CIT 23 – spisak je grupa 2 posla kojim su kola ušla (posao iz teretnice: grupa, mase, Stanica3), pa uputna i INTERNO
            foreach (var x in samoSpisak)
            {
                if (x.poStanicama) { PosaoIzTeretnice(x.job, x.tid, x.dok, "SPISAK_KOLA", ishod, x.spisak); StaniceTeretnice(x.job, x.tid); }
                DopunaOdlaskaIzSpiska(x.job, x.tid, x.spisak, x.dok, x.kako, ishod);
            }

            // v3.3.2 (A7, posao 2409): jedna kola iz domaćeg / K501 lista bez posebnog spiska – teretnica sa jednom stavkom iz tovarnog lista
            foreach (var (id, p) in posloviMaila.GroupBy(x => x.id).Select(x => x.First()).ToList())
            {
                var k1 = p.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12 && BrojKolaUic.KontrolnaIspravna(x)).Distinct().ToList();
                if (k1.Count != 1 || !(p.VrstaLista == "DOMACI" || string.Equals(p.Obrazac, "K501", StringComparison.OrdinalIgnoreCase))) continue;
                if (Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0", "@j", id) != null) continue;
                var fajlL = p.Poreklo.Select(x => x.Fajl).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "tovarni list";
                var jedna = new SpisakKola { Kola = { new KolaNaSpisku { Broj = k1[0], Serija = p.V.TryGetValue("SerijaKola1", out var se1) ? se1 as string ?? "" : "", TaraKg = p.TaraKg, NetoKg = p.NetoKg ?? (p.Prazna ? 0 : (double?)null), BrutoKg = p.BrutoKg, Prazna = p.Prazna } } };
                var dokL = DokId(fajlL);
                var t1 = UpisiTeretnicu(jedna, new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajlL, Izvor = "tekst" }, id, dokL, m, ishod);
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Grupa = ISNULL(Grupa, 1), Napomena = LEFT(ISNULL(Napomena, N'') + N' (jedna kola iz tovarnog lista)', " + duz.Max("tmpTeretnica", "Napomena") + ") WHERE ID = @t", "@t", t1);
                StaniceTeretnice(id, t1);
                ishod.Napomene.Add("teretnica " + t1 + " sa jednim kolima iz tovarnog lista (" + k1[0] + ") – posao " + id);
            }

            // v3.3.2 (E2): dužina voza iz najave partnera popunjava samo praznu dužinu (grupa 1) posla maila
            foreach (var dn in dokumenti.Where(d => d.Tip == TipDokumenta.Najava && !string.IsNullOrEmpty(d.TekstNajave)))
            {
                var duz = Citanje.NajavaVoza.DuzinaIzNajave(dn.TekstNajave);
                var jobs = posloviMaila.Select(x => x.id).Concat(spiskoviMaila).Distinct().ToList();
                // najava pripada jedinom poslu maila (dokument se vezuje; događaj predaje ide istim putem kao ostali događaji maila)
                if (jobs.Count == 1 && DokId(dn.Fajl) is int dnId) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", jobs[0], "@d", dnId);
                if (!duz.HasValue || jobs.Count != 1) continue;
                var st = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobs[0]);
                if (st == null || (st.TryGetValue("Duzina1", out var d1) && d1 != null && !(d1 is DBNull))) continue;
                var pz = new PodaciPosla(); pz.Postavi("Duzina1", duz.Value, "dužina voza iz najave (" + System.IO.Path.GetFileName(dn.Fajl ?? "") + ")", "najava", 70);
                PrimeniPromene(jobs[0], st, pz, new List<string> { "Duzina1" }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobs[0]), DokId(dn.Fajl), "SPISAK_KOLA", null);
            }

            // v3.3.9 (A, N1–N4, odluke 5.12. i 8.12.): najava bez tovarnog lista i spiska u mailu otvara / menja posao „iz najave – mail“
            // (najava i dokument u istom mailu – N5.8: posao iz dokumenta, najava samo dopunjuje)
            if (posloviMaila.Count == 0 && spiskoviMaila.Count == 0 && !r.ImaTovarniList && zadrzaniFajlovi == null) UpisiNajave(m, dokumenti, DokId, ishod);

            // 3a. spisak koji je stigao pre tovarnog lista: nepovezane teretnice za nove/izmenjene poslove
            foreach (var (id, p) in posloviMaila) ishod.Povezano += PoveziNepovezane(id, p, m, ishod);
            // v3.3.9 (B1, #136, V5): dva spiska istog voza i grupe (druga kola) posle svih spiskova maila – jedna aktivna teretnica grupe; posao u najavi se ne dira
            foreach (var id in posloviMaila.Select(x => x.id).Distinct().ToList())
            {
                if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobs WHERE ID = @j AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)", "@j", id) != null) continue;
                for (var k = 0; k < 5; k++)
                {
                    var tids = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0 ORDER BY ID DESC", "@j", id).Select(int.Parse).ToList();
                    if (tids.Count < 2 || !tids.Any(t => SpojiNaknadnoPovezan(id, t, ishod))) break;
                }
            }
            // v3.8.4 (A2, K5): obrazac za OM broj – samo prazan RID / OM broj na poslu istih kola, posle svih spiskova maila
            // v3.8.5 (A1): i kada mail nosi samo tovarni list – raniji zahtev za OM se poredi sa listom
            if (dokumenti.Any(d => d.Om != null) || posloviMaila.Count > 0) UpisiOm(dokumenti, DokId, m, ishod);
            // v3.3.8 (W1): instrukcija za CIM nije tovarni list – samo INTERNO (posao iz instrukcije: N, 3.3.9)
            foreach (var di in dokumenti.Where(d => d.Tip == TipDokumenta.Uputstvo && (d.Opis == Prilozi.ExcelCitac.OpisInstrukcije || Prilozi.ExcelCitac.InstrukcijaZaCim(System.IO.Path.GetFileNameWithoutExtension(d.Fajl ?? "")))))
                ishod.Interno.Add("Instrukcija za CIM „" + System.IO.Path.GetFileName(di.Fajl ?? "") + "“ – nalog KP-u za ispostavljanje tovarnog lista (nije tovarni list): ne proverava se, ništa nije poslato pošiljaocu, obrazac ne otvara posao kao tovarni list (instrukcija za utovar je najava – posao NAJAVLJENO iz teksta maila, v3.3.9 V13); CIM koji KP ispostavi otvara/dopunjuje posao.");
            // v3.3.8 (B2): partneri upisani po najbližem nazivu (ocena 0,70–0,85) – INTERNO za proveru
            if (pk != null && pk.NajbliziNazivi.Count > 0)
            {
                // v3.3.11 (T1/T2): i stanica upisana po pravilu reči (#156) – zapis počinje sa „Stanica“
                foreach (var x in pk.NajbliziNazivi.Distinct()) ishod.Interno.Add((x.StartsWith("Stanica ", StringComparison.Ordinal) ? x : "Partner upisan po najbližem nazivu: " + x) + " – proveriti.");
                pk.NajbliziNazivi.Clear();
            }
            // v3.3.8 (B1, odluka 2.12. / 9.12.): početna teretnica iz r18/r21 svih listova grupe (4048: 4 CIM-a po jedna kola) – posle svih spiskova maila
            foreach (var id in posloviMaila.Select(x => x.id).Distinct().ToList())
                try { PocetnaTeretnica(id, m, ishod); }
                catch (Exception ex) when (!(ex is SqlException)) { ZabeleziIzuzetak(ex); ishod.Interno.Add("Posao " + id + ": početna teretnica iz r18/r21 nije upisana – " + ex.Message); }
            // v3.7.0 (A7 / N56): voz za više uputnih stanica – uputna lista na stavke njegovih kola (aktivna teretnica grupe 1)
            foreach (var (voz, id) in vozoviMaila)
                try { UputnePoListovima(voz, id, ishod); }
                catch (Exception ex) when (!(ex is SqlException)) { ZabeleziIzuzetak(ex); ishod.Interno.Add("Posao " + id + ": uputna po stavkama (voz za više stanica) nije upisana – " + ex.Message); }
            // v3.2.3 (A6): treća masa grupe iz dve poznate (bruto = neto + tara …), uz poreklo „izračunato“
            foreach (var id in posloviMaila.Select(x => x.id).Concat(spiskoviMaila).Distinct().ToList()) TrecaMasa(id, ishod);
            // v3.3.2 (C3): CUV-CUV sa istim kolima – prazna tara grupe iz druge grupe (IZRACUNATO)
            foreach (var id in posloviMaila.Select(x => x.id).Concat(spiskoviMaila).Distinct().ToList()) TaraIzDrugeGrupe(id, ishod);
            // v3.2.1 (tačke 2 i 3): grupa sa nepoznatim brojem kola ili masama (NULL) posle tovarnih listova i spiskova – INTERNO
            foreach (var id in posloviMaila.Select(x => x.id).Distinct()) NepoznateMase(id, ishod);
            // v3.6.0 (C3): prazan platilac – predlog iz ranijih poslova iste relacije (samo kandidat i INTERNO; polje se ne upisuje)
            foreach (var id in posloviMaila.Select(x => x.id).Distinct())
                try { PredlogPlatioca(id, ishod); }
                catch (Exception ex) when (!(ex is SqlException)) { ZabeleziIzuzetak(ex); ishod.Napomene.Add("predlog platioca za posao " + id + " nije urađen: " + ex.Message); }
            // v3.1 (3.0.6 tačka 5.6): nevezani događaji BROJ_VOZA ranijih mailova (10 dana) sa brojem voza novog/izmenjenog posla – naknadno vezivanje
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null)
                foreach (var (id, p) in posloviMaila.Where(x => x.p.BrojVoza.Length >= 2).GroupBy(x => x.id).Select(g => g.First()))
                {
                    var vezano = IzvrsiBroj(@"UPDATE planiranje.tmpJobsDogadjaj SET JobID = @j WHERE JobID IS NULL AND Tip = 'BROJ_VOZA' AND Vrednost = @v
AND Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz(), "@j", id, "@v", p.BrojVoza, "@dana", DanaZaVezu);
                    if (vezano > 0) ishod.Napomene.Add("naknadno vezano " + vezano + " događaja BROJ_VOZA " + p.BrojVoza + " za posao " + id);
                }

            // 4. CIT 7 povezan sa poslom – v3.2.4 (B1): posle svih tovarnih listova i spiskova ovog maila, jer menja već upisano
            var promenjenaStanica2 = new List<int>();
            // v3.3.0 (B3): čekajući CIT 7 iz ranijeg maila nosi svoj red tmpDokument
            foreach (var c7 in r.Cit7) if (PrimeniCit7(c7, c7.CekajuciDokId ?? DokId(c7.Fajl), m, ishod) is int pj) promenjenaStanica2.Add(pj);
            // v3.2.4 (B4): posle primene CIT 7 (nova Stanica2) ponovo se traži par grupa za poslove ovog maila
            foreach (var a in promenjenaStanica2.Distinct()) PonovoParPosleCit7(a, vozoviMaila, m, ishod);
            // v3.3.0 (C1): spajanje se proverava svaki put kada se posao promeni – svi poslovi ovog maila (listovi, spiskovi, CIT 7), i postojeći
            try
            {
                var promenjeni = vozoviMaila.Select(x => x.id).Concat(posloviMaila.Select(x => x.id)).Concat(spiskoviMaila)
                    .Concat(r.Cit7.Where(x => x.PrimenjenNaPosao.HasValue).Select(x => x.PrimenjenNaPosao.Value))
                    .Where(x => Skalar("SELECT ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", x) != null).Distinct().ToList();
                ProveriParove(promenjeni, ishod, "posle upisa maila");
                // v3.3.7 (1.1.1) predlog → v3.3.10 (C1, #16): tranzit istih kola u suprotnom smeru – automatsko spajanje (ista odluka kao noćna provera)
                SpojiTranzite(promenjeni, ishod, "posle upisa maila");
                // v3.3.0 (L3): broj kola grupe = broj stavki aktivnih teretnica te grupe, ili INTERNO
                foreach (var j in promenjeni.Where(x => Skalar("SELECT ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", x) != null))
                    for (int g = 1; g <= 2; g++)
                    {
                        // v3.5.0 (A3.1, 3697: 56 stavki za 28 kola): dve aktivne teretnice iste grupe sa istim kolima – zadržava se bolji izvor
                        DupleTeretniceGrupe(j, g, ishod);
                        // v3.8.4 (C9 N108 – 5813: 5 teretnica za 24 kola; K13 – 7284: 22 + 15): delovi istog maila su jedna teretnica grupe
                        SpojiTeretniceMaila(j, g, ishod);
                        var bk = Skalar("SELECT BrojKola" + g + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                        var stavki = Skalar("SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, @g) = @g AND ISNULL(s.Otkacena, 0) = 0", "@j", j, "@g", (byte)g);
                        // v3.3.10 (C3, #14): pri upisu teretnice – ista kola aktivna i u drugom otvorenom poslu iste grupe → INTERNO (upis se ne briše; #144 premešta kada list nosi kola)
                        // v3.4.0 (A3, O7): odlazak drugog posla pre dolaska ovog posla je raniji obrt (6315 / 3211) – nije „ista kola u dva posla“
                        // v3.7.0 (C1, N50 8648 → 8650): spisak ovog posla obuhvata SVA kola drugog svežeg posla iste otpravne i Stanica2 – deo istog voza (drugi list) → pripaja se
                        if (stavki is int nd0 && nd0 >= 2) { PripojiDeoVoza(j, g, ishod); if (PripojiIstiVoz(j, g, ishod) != j) break; }   // v3.8.3 (B3): raniji posao istog voza sa istim kolima; j je pripojen – dalje nema provere
                        if (stavki is int nc && nc >= 2 && KolaUTrecemPoslu(new[] { j }, g, KolaGrupePosla(j, g).ToList(), g == 2 ? DatumGrupePosla(j, 1) : null, odlazakPara: g == 1 ? DatumGrupePosla(j, 2) : null) is string dva)
                            ishod.Interno.Add(PorukaKolaUDvaPosla(j, g, dva));
                        // v3.3.7 (V4, 3476 / 2611 UID 2688): grupa je STIGLA, a nema ni masa ni spiska kola – INTERNO (čeka CIT 23)
                        if (stavki is int n0 && n0 == 0
                            && Skalar("SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @j AND StanjeGrupe" + g + " = 'STIGLA' AND Bruto" + g + " IS NULL AND Neto" + g + " IS NULL AND Tara" + g + " IS NULL", "@j", j) is int bm && bm > 0)
                            ishod.Interno.Add(PorukaGrupaBezMasa(j, g));
                        // v3.3.14 (A6, N15 – 1932: Duzina2 448,68 m, a teretnica 12 kola = 168,04 m; 4788: BrojKola2 28, aktivnih stavki 0 od 82): zbir grupe se
                        // izvodi iz aktivnih stavki – dužina (izvor je samo teretnica) se osvežava kada sve stavke imaju dužinu; grupa bez aktivne teretnice → INTERNO
                        if (stavki is int nd && nd > 0) OsveziDuzinuGrupe(j, g, nd, ishod);
                        // v3.6.0 (C1): invarijante teretnice grupe – masa grupe = zbir aktivnih stavki (±0,5 %), nema aktivne teretnice bez stavki
                        if (stavki is int nm && nm > 0) foreach (var x in InvarijanteMaseGrupe(j, g)) ishod.Interno.Add(x);
                        // v3.6.0 (C1, N37 – 7284: teretnice 7221 (22 kola) i 7222 (15 kola) iste grupe): grupa ima jednu aktivnu teretnicu; više njih (delovi voza
                        // sa različitim kolima) → INTERNO sa brojkama (spajanje u jednu teretnicu je ručno do menadžera teretnice)
                        var aktivne = Kolona("SELECT CAST(t.ID AS varchar(12)) + ':' + CAST((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID AND ISNULL(s.Otkacena, 0) = 0) AS varchar(12))"
                                             + " FROM planiranje.tmpTeretnica t WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0", "@j", j, "@g", (byte)g);
                        if (aktivne.Count > 1)
                            ishod.Interno.Add("Posao " + j + ", grupa " + g + ": " + aktivne.Count + " aktivne teretnice (" + string.Join(", ", aktivne.Select(x => x.Replace(":", " – ") + " stavki"))
                                              + ") – delovi voza; grupa treba da ima jednu teretnicu, proveriti (invarijanta C1, v3.6.0).");
                        foreach (var tPrazna in Kolona("SELECT CAST(t.ID AS varchar(12)) FROM planiranje.tmpTeretnica t WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0"
                                 + " AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID)", "@j", j, "@g", (byte)g))
                            ishod.Interno.Add("Posao " + j + ", grupa " + g + ": aktivna teretnica " + tPrazna + " nema stavki – proveriti (invarijanta C1, v3.6.0).");
                        if (stavki is int nz0 && nz0 == 0 && bk is int bz && bz > 0
                            && Skalar("SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Grupa, @g) = @g AND ISNULL(Zamenjena, 0) = 1", "@j", j, "@g", (byte)g) is int zam && zam > 0)
                            ishod.Interno.Add("Posao " + j + ", grupa " + g + ": broj kola " + bz + ", a grupa nema aktivnu teretnicu (" + zam + " zamenjenih) – proveriti zamenu teretnica (invarijanta, v3.3.14 A6).");
                        if (bk is int b && b > 0 && stavki is int n && n > 0 && n != b)
                        {
                            // v3.3.6 (K1.3 / L5, UID 2105: BrojKola2 23, a list i spisak 18): broj kola koji nije ni broj iz tovarnog lista (r18/r21) ni broj stavki
                            // teretnice nema izvor – briše se (NULL) uz INTERNO i brojač „invarijanti zaustavilo upis“; broj iz lista ostaje (L5: list 23, spisak 22)
                            var izLista = Skalar("SELECT TOP 1 Vrednost FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND Rubrika IN ('r18/r21', 'tovarni listovi', 'r18', 'r21') ORDER BY ID DESC", "@j", j, "@k", "BrojKola" + g);
                            var kolaLista = izLista != null && int.TryParse(Convert.ToString(izLista, CultureInfo.InvariantCulture), out var kl) ? kl : 0;
                            var rucnoBk = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", j, "@k", "BrojKola" + g) != null;
                            // v3.3.7 (K4 – M / F10 do kraja, 3481 7.12. „posao je u najavi, ne menja se (invarijanta)“): NajavaID ne zaustavlja ažuriranje –
                            // čuva se samo ručno menjano polje; posao u najavi se ažurira i označava (istorija + INTERNO posle najave)
                            var najavaBk = Skalar("SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @j AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)", "@j", j) is int nz && nz > 0;
                            if (kolaLista > 0 && b != kolaLista && !rucnoBk)
                            {
                                Izvrsi("UPDATE planiranje.tmpJobs SET BrojKola" + g + " = NULL, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@j", j);
                                Istorija(j, null, "BrojKola" + g, b.ToString(CultureInfo.InvariantCulture), null, null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"),
                                    "broj kola " + b + " nema izvor (tovarni list " + (kolaLista > 0 ? kolaLista.ToString(CultureInfo.InvariantCulture) : "–") + ", teretnica " + n + ") – obrisan (v3.3.6 K1)");
                                ishod.InvarijantiZaustavilo++;
                                ishod.Interno.Add("Posao " + j + ", grupa " + g + ": broj kola " + b + " ne odgovara ni tovarnom listu (" + (kolaLista > 0 ? kolaLista.ToString(CultureInfo.InvariantCulture) : "nema") + ") ni teretnici (" + n
                                                  + " stavki) – BrojKola" + g + " obrisan, upisati ručno (invarijanta, v3.3.6 K1)" + (najavaBk ? "; posao je u najavi – izmena posle najave (M), proveriti najavu" : "") + ".");
                            }
                            else
                                ishod.Interno.Add("Posao " + j + ", grupa " + g + ": broj kola " + b + " ≠ stavki aktivne teretnice " + n
                                                  + (b == 2 * n || b == 3 * n ? " – broj kola grupe sumnjiv (" + b / n + "× spisak: isti list sabran više puta?)" : "")
                                                  + (b == kolaLista ? " – broj iz tovarnog lista ostaje; proveriti kola koja nedostaju na spisku" : rucnoBk ? " – ručno upisan broj se ne menja" : "") + (najavaBk ? " – posao je u najavi (proveriti najavu)" : "") + " (invarijanta).");
                        }
                    }
            }
            catch (Exception ex) when (!(ex is SqlException)) { ZabeleziIzuzetak(ex); ishod.Interno.Add("provera para poslova nije urađena: " + ex.Message); }
            // v3.3.6 (M): jedna INTERNO poruka po poslu ažuriranom posle prebacivanja u najavu, sa svim izmenama ovog maila
            foreach (var kv in posleNajaveMaila)
            {
                ishod.PosleNajave.Add(kv.Key);
                ishod.Interno.Add(PorukaPosleNajave(kv.Key, kv.Value.grupe, NajavePosla(kv.Key), kv.Value.izmene, m.Uid));
            }

            // 5. v3.0 (2.10): događaji iz teksta maila
            UpisiDogadjaje(m, ishod);
            // v3.7.0 (C2): nevezani događaji čekaju nit; posao ovog maila vezuje čekajuće događaje iste niti
            DogadjajiNiti(m, ishod);
        }

        /// <summary>
        /// v3.6.0 (C1): masa grupe prema zbiru aktivnih stavki teretnice (t): bruto = Σ(tara + neto), tara = Σ tara – razlika &gt; 0,5 % → INTERNO (upis se ne menja).
        /// Kada nijedna stavka nema taru ni neto, ništa.
        /// </summary>
        private List<string> InvarijanteMaseGrupe(int j, int g)
        {
            var rez = new List<string>();
            var r = Red(@"SELECT SUM(CAST(ISNULL(s.Tara, 0) AS decimal(18,3))) AS T, SUM(CAST(ISNULL(s.Neto, 0) AS decimal(18,3))) AS N, SUM(CASE WHEN ISNULL(s.Tara, 0) > 0 THEN 1 ELSE 0 END) AS ST, COUNT(*) AS C
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = @g AND ISNULL(s.Otkacena, 0) = 0", "@j", j, "@g", (byte)g);
            var p = Red("SELECT Bruto" + g + " AS B, Tara" + g + " AS T FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
            if (r == null || p == null || !(r["ST"] is int st) || !(r["C"] is int c) || st != c) return rez;   // samo kada sve stavke imaju taru
            var tara = r["T"] is decimal t0 ? t0 : 0m; var neto = r["N"] is decimal n0 ? n0 : 0m;
            // samo bruto: podelu neta i tare po tovarnim jedinicama proverava merenje M4 (v3.8.4 K1: tara je samo tara kola i na poslu i na stavkama)
            var razlika = InvarijantaMase(p["B"] is decimal b ? b : (decimal?)null, tara + neto, "bruto");
            if (razlika != null) rez.Add("Posao " + j + ", grupa " + g + ": " + razlika + " (" + c + " stavki) – upis nije menjan, proveriti (invarijanta C1, v3.6.0).");
            return rez;
        }

        /// <summary>v3.6.0 (C1): razlika mase grupe i zbira stavki veća od 0,5 % (i 0,1 t) – opis; null kada se slažu ili masa grupe nije upisana. Čista funkcija.</summary>
        internal static string InvarijantaMase(decimal? grupa, decimal zbir, string naziv)
        {
            if (!grupa.HasValue || grupa.Value <= 0 || zbir <= 0) return null;
            var raz = Math.Abs(grupa.Value - zbir);
            if (raz <= 0.1m || raz <= grupa.Value * 0.005m) return null;
            return naziv + " grupe " + grupa.Value.ToString("0.###", CultureInfo.InvariantCulture) + " t ≠ zbir stavki " + zbir.ToString("0.###", CultureInfo.InvariantCulture) + " t";
        }

        /// <summary>v3.6.0 (C3): oznaka predloga platioca u kandidatima polja (merenje „kandidat“).</summary>
        internal const string PrefiksPredlogaPlatioca = "predlog platioca: ";

        /// <summary>
        /// v3.6.0 (C3): posao bez platioca (ni ručno upisanog) – platilac ranijih poslova iste relacije (ista otpravna i uputna, 120 dana, ne pripojeni); kada je jedan
        /// platilac u ≥ 2/3 tih poslova (najmanje 2), dopisuje se u kandidate polja PlatilacID i INTERNO „predlog“. PlatilacID se ne upisuje (KP7: bira se ručno).
        /// </summary>
        private void PredlogPlatioca(int id, IshodUpisa ishod)
        {
            var j = Red("SELECT PlatilacID, OtpravnaID, UputnaID FROM planiranje.tmpJobs WHERE ID = @j", "@j", id);
            // v3.8.0 (R-L642): Red() vraća null (ne DBNull) za NULL – „is DBNull“ je zaustavljao svaki predlog platioca
            if (j == null || j.Count == 0 || !Prazna(j["PlatilacID"]) || !(j["OtpravnaID"] is int o) || !(j["UputnaID"] is int u)) return;
            if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = 'PlatilacID' AND (RucnoIzmenjeno = 1 OR Kandidati LIKE @p"
                      // code-review 3.6.0: KP naveden kao platilac (KP7-NIJE-PLATILAC – bira se ručno, bez predloga) i postojeći predlog A11 („(predlog:“) – bez drugog predloga
                      + " OR Kandidati LIKE N'%KP7-NIJE-PLATILAC%' OR Kandidati LIKE N'%(predlog:%')", "@j", id, "@p", PrefiksPredlogaPlatioca + "%") != null) return;
            var raniji = Kolona(@"SELECT CAST(PlatilacID AS varchar(12)) FROM planiranje.tmpJobs WHERE ID <> @j AND OtpravnaID = @o AND UputnaID = @u AND PlatilacID IS NOT NULL
  AND Kreirano >= DATEADD(day, -120, SYSDATETIME()) AND ISNULL(StanjeGrupe1, '') <> '" + StanjePripojen + "' AND ISNULL(StanjeGrupe2, '') <> '" + StanjePripojen + "'" + Iz(), "@j", id, "@o", o, "@u", u);
            var (pl, n, ukupno) = PredlogIzRanijih(raniji);
            if (pl == null) return;
            var tekst = PrefiksPredlogaPlatioca + pl + " (" + n + "/" + ukupno + " ranijih poslova iste relacije, v3.6.0 C3)";
            if (IzvrsiBroj("UPDATE planiranje.tmpJobsPolje SET Kandidati = LEFT(@k + CASE WHEN ISNULL(Kandidati, N'') = N'' THEN N'' ELSE N'; ' + Kandidati END, " + duz.Max("tmpJobsPolje", "Kandidati") + ") WHERE ID = (SELECT MAX(ID) FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = 'PlatilacID')",
                    "@k", tekst, "@j", id) == 0) return;
            ishod.Interno.Add("Posao " + id + ": platilac nije upisan – " + tekst + "; samo predlog, bira se ručno na formi.");
        }

        /// <summary>v3.6.0 (C3): najčešći platilac ranijih poslova – (id, broj, ukupno) kada je u ≥ 2/3 poslova i bar 2; inače (null, 0, ukupno). Čista funkcija.</summary>
        internal static (string pl, int n, int ukupno) PredlogIzRanijih(IList<string> platioci)
        {
            var l = (platioci ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (l.Count < 2) return (null, 0, l.Count);
            var g = l.GroupBy(x => x).OrderByDescending(x => x.Count()).First();
            return g.Count() >= 2 && g.Count() * 3 >= l.Count * 2 ? (g.Key, g.Count(), l.Count) : (null, 0, l.Count);
        }

        /// <summary>v3.3.14 (A6): dužina grupe = zbir dužina aktivnih stavki (kada je imaju sve); ručno menjana dužina se ne dira – razlika ide u INTERNO.</summary>
        private void OsveziDuzinuGrupe(int j, int g, int stavki, IshodUpisa ishod)
        {
            const string aktivne = " FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = @g AND ISNULL(s.Otkacena, 0) = 0";   // code-review 3.3.14: teretnica bez grupe ne menja dužinu grupe
            var saDuzinom = Skalar("SELECT COUNT(*)" + aktivne + " AND s.Duzina > 0", "@j", j, "@g", (byte)g) is int sd ? sd : 0;
            if (saDuzinom != stavki) return;
            var zbir = Skalar("SELECT SUM(CAST(s.Duzina AS decimal(18,3)))" + aktivne, "@j", j, "@g", (byte)g);
            if (!(zbir is decimal z) || z <= 0) return;
            var sada = Skalar("SELECT Duzina" + g + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
            var stara = sada == null ? (decimal?)null : Convert.ToDecimal(sada, CultureInfo.InvariantCulture);
            if (stara.HasValue && Math.Abs(stara.Value - z) <= 0.5m) return;
            var rucno = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", j, "@k", "Duzina" + g) != null;
            var opis = "dužina grupe " + (stara.HasValue ? stara.Value.ToString("0.##", CultureInfo.InvariantCulture) : "–") + " m ≠ zbir aktivnih stavki " + z.ToString("0.##", CultureInfo.InvariantCulture) + " m (" + stavki + " kola)";
            if (rucno) { ishod.Interno.Add("Posao " + j + ", grupa " + g + ": " + opis + " – ručno upisana dužina se ne menja, proveriti (v3.3.14 A6)."); return; }
            Izvrsi("UPDATE planiranje.tmpJobs SET Duzina" + g + " = @d, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@d", z, "@j", j);
            Istorija(j, null, "Duzina" + g, stara?.ToString(CultureInfo.InvariantCulture), z.ToString(CultureInfo.InvariantCulture), null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"), opis + " – dužina osvežena iz teretnice (v3.3.14 A6)");
            ishod.Napomene.Add("Posao " + j + ", grupa " + g + ": " + opis + " – dužina osvežena iz teretnice");
        }

        /// <summary>
        /// v3.0 (2.10, faza 1): događaji iz teksta maila → planiranje.tmpJobsDogadjaj (posao maila, dokument maila), jedan red u Napomeni
        /// posla i zapis u istoriji (DOGADJAJ). Polja posla se iz teksta NE menjaju. Bez tabele (OP_918 nije pokrenut) – samo napomena u logu.
        /// </summary>
        /// <summary>v3.3.13 (C7, O7): RIV narudžbenica kola – „D248“ uz „RIV“ u naslovu maila ili imenu fajla (UID 2096 „RIV 51.1 D248_2026_Ea_Agrochimtranspack…“).</summary>
        internal static bool RivNarudzbenica(string naslov, string fajl)
        {
            var t = (naslov ?? "") + " " + System.IO.Path.GetFileNameWithoutExtension(fajl ?? "");
            return System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(?<![a-z0-9])D\s?248(?![0-9])") && System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(?<![a-z])RIV(?![a-z])");
        }

        /// <summary>v3.3.13 (C4, O4): pošiljalac maila je sa domena kprevoz.co.rs (i poddomena) – događaji iz teksta se ne uzimaju.</summary>
        internal static bool InterniPosiljalacDogadjaja(string posiljalac) =>
            System.Text.RegularExpressions.Regex.IsMatch(posiljalac ?? "", @"@([a-z0-9-]+\.)*kprevoz\.co\.rs(?![a-z0-9.-])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private void UpisiDogadjaje(MailZaUpis m, IshodUpisa ishod)
        {
            if (m.Dogadjaji == null || m.Dogadjaji.Count == 0) return;
            // v3.1 (3.0.6 tačka 2.3, UID 021): mail sa pošiljkom van Srbije (nije KP pošiljka) – događaji se ne upisuju
            if (m.Provera != null && m.Provera.SamoNijeKp) { ishod.Napomene.Add("događaji iz teksta (" + m.Dogadjaji.Count + ") nisu upisani – nije KP pošiljka"); return; }
            // v3.3.13 (C4, odluka korisnika 14.12. O4: „Kada je posiljalac sa domena @kprevoz.co.rs ne uzima u obzir.“): događaji iz mailova KP-a se ne upisuju
            // (tekst maila ostaje u tmpDokument). Dokumenti, spiskovi i najave iz istih mailova se obrađuju kao i ranije.
            // v3.4.0 (A6, O10 – odluka 16.12., UID 3525 „ETA Vrsac: 15.12.2026. at 11:00“, R-L510–R-L513): izuzetak – ETA/ETD SA SATOM iz odgovora KP-a u
            // niti prevoznika (In-Reply-To/References ka mailu čiji pošiljalac nije @kprevoz.co.rs) se upisuje, a posao se određuje samo po niti; ostali
            // tekst KP-a (i ETA bez sata – UID 3858 „in the morning“) ne
            var kpUpis = DogadjajiKpOdgovora(m.Posiljalac, m.Prethodni, m.Telo, InterniPosiljalacDogadjaja(m.Posiljalac) ? PosiljaociNiti(m) : null, m.Dogadjaji, out var kpRazlog);
            // v3.8.4 (K7, odluka 28.12.): mail od disp@kprevoz.co.rs sa oznakom voza i tačnim vremenom – ETA/ETD se upisuje i van niti prevoznika (menja O4 samo za to)
            if (kpUpis != null && kpUpis.Count == 0 && DogadjajiDispecera(m.Posiljalac, m.Naslov, m.Telo, m.Dogadjaji) is List<Radionica.Dogadjaj> disp && disp.Count > 0)
            {
                ishod.Napomene.Add("mail dispečera KP sa oznakom voza: upisuje se samo ETA/ETD sa satom (" + disp.Count + ", v3.8.4 K7)");
                var sviD = m.Dogadjaji; m.Dogadjaji = disp;
                try { UpisiDogadjajeMaila(m, ishod, false); } finally { m.Dogadjaji = sviD; }
                return;
            }
            if (kpUpis != null && kpUpis.Count == 0) { ishod.Napomene.Add("događaji iz teksta (" + m.Dogadjaji.Count + ") nisu upisani – " + kpRazlog); return; }
            if (kpUpis == null) { UpisiDogadjajeMaila(m, ishod, false); return; }
            ishod.Napomene.Add(kpRazlog);
            var svi = m.Dogadjaji;
            m.Dogadjaji = kpUpis;
            try { UpisiDogadjajeMaila(m, ishod, true); }
            finally { m.Dogadjaji = svi; }
        }

        /// <summary>v3.4.0 (A6): upis događaja maila; <paramref name="poNiti"/> – odgovor KP-a u niti prevoznika: posao samo iz niti (In-Reply-To/References,
        /// naslov niti), bez posla iz dokumenata maila, oznake voza, relacije…</summary>
        private void UpisiDogadjajeMaila(MailZaUpis m, IshodUpisa ishod, bool poNiti)
        {
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") == null)
            {
                ishod.Napomene.Add("događaji iz teksta (" + m.Dogadjaji.Count + ") nisu upisani – tabela planiranje.tmpJobsDogadjaj ne postoji (OP_918)");
                return;
            }
            var dokument = Skalar("SELECT MIN(ID) FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s" + Iz(), "@u", m.Uid, "@s", N(m.Sanduce, 200));
            var dokId = dokument == null ? (int?)null : Convert.ToInt32(dokument);
            var poslovi = poNiti ? new List<int?>() : PosloviBezPotpisa("UID = @u AND Sanduce = @s" + Iz(), "@u", m.Uid, "@s", N(m.Sanduce, 200)).Select(x => (int?)x).ToList();   // v3.8.5 (B8)
            // v3.1 (3.0.6 tačka 5.5, UID 018/029/045 – ID najave uz isti list kao ranije): posao maila i preko dokumenata ovog maila koji su već primljeni
            // (isti heš – red tmpDokument nosi UID ranijeg maila)
            if (!poNiti && poslovi.Count == 0 && dokumentiMaila.Count > 0)
                poslovi = PosloviBezPotpisa("ID IN (" + string.Join(",", dokumentiMaila.Distinct()) + ")" + Iz()).Select(x => (int?)x).ToList();
            // v3.0.1 (5): mail bez svog posla (bez dokumenata) – veza redom: nit, ID najave, broj voza / referenca, relacija + datum;
            // bez sigurne veze događaj ostaje bez posla, sa kandidatima (rezultat.json / ANALIZA.md)
            var veza = poslovi.Count > 0 ? "posao maila" : "";
            // v3.2.6 (B3, UID 1305 → 2001 „samo uputna Milatovac“, a tekst „trailer on HER-SAD 86“ → 1858): posao maila ispod minimuma ne odlučuje kada mail
            // ima referencu ili broj voza drugog posla
            if (poslovi.Count > 0 && PrednostOznake(m, poslovi.Where(x => x.HasValue).Select(x => x.Value), "posla maila") is var boljiMail && boljiMail.HasValue)
            {
                poslovi = new List<int?> { boljiMail.Value.id }; veza = boljiMail.Value.veza;
                ishod.Napomene.Add("događaji vezani za posao " + boljiMail.Value.id + " (" + veza + ")");
            }
            var kandidati = new List<string>();
            grupaPoruke = null;
            if (poslovi.Count == 0)
            {
                var (jd, vz, kand) = PosaoZaDogadjaje(m, poNiti);
                if (jd.HasValue) { poslovi.Add(jd); veza = vz; ishod.Napomene.Add("događaji vezani za posao " + jd + " (" + vz + ")"); }
                else
                {
                    // v3.4.0 (A10, N22 – UID 3855 „Moze li CIM za danasnji SAD-HER 93?“): voz šatla bez posla – kandidat je posao povratka istog šatla
                    // (HER-SAD93 = 5105) kome grupa 2 još ne postoji; samo predlog u INTERNO, bez vezivanja
                    var povratak = KandidatiPovratkaSatla(m);
                    kandidati = kand ?? new List<string>();
                    // v3.8.3 (B17, UID 5243–5262 BC_GR07): kandidat iz iste niti starije od 14 dana, a INTERNO jednom po niti (vozu), ne za svaku poruku
                    kandidati.AddRange(KandidatiStareNiti(m));
                    if (NitVecJavljena(m) is long uidJ) ishod.Napomene.Add("događaji bez posla – nit je već javljena INTERNO (UID " + uidJ + ", v3.8.3 B17)" + (kandidati.Count > 0 ? "; kandidati: " + string.Join("; ", kandidati) : ""));
                    else if (kandidati.Count > 0) ishod.Interno.Add("događaji bez posla – kandidati: " + string.Join("; ", kandidati.Concat(povratak.Select(x => "povratak istog šatla: " + x + "?"))));
                    // v3.3.11 (X6, UID 3315 / 3317 DB aviso „56535 010 empty train …“): voz bez posla – INTERNO (ranije se događaji tiho nisu vezivali)
                    else if (NapomenaBezPosla(m.Dogadjaji, povratak) is string bez) ishod.Interno.Add(bez);
                    kandidati.AddRange(povratak.Select(x => x + " – povratak istog šatla"));
                }
            }
            // v3.3.7 (K18, UID 2496: BROJ_VOZA „006BARNIS26 // Bar – Nis“ vezan za 3477 „007NISBAR26“): oznaka voza maila ima prednost – posao čija je referenca
            // oznaka voza suprotnog smera se nikad ne vezuje; događaj ostaje nevezan sa kandidatom (INTERNO)
            var oznakeMaila = m.Dogadjaji.Where(d => d.Tip == "BROJ_VOZA").Select(d => d.Vrednost).Concat(CeleOznake(m.Naslov)).Select(NormOznaka).Where(x => x.Length >= 8).Distinct().ToList();
            foreach (var j in poslovi.Where(x => x.HasValue).Select(x => x.Value).ToList())
            {
                var refP = NormOznaka(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string);
                var suprotna = oznakeMaila.FirstOrDefault(o => SuprotanSmerOznake(o, refP));
                if (suprotna == null) continue;
                // v3.3.14 (A5, N1/N9 – UID 3684 / 3834 Aviso SAD-HER 92, posao 3710 HER-SAD91 + teretnica grupe 2 „Novi Sad-Herne 92“): oznaka voza maila je
                // oznaka druge grupe istog posla (spisak/teretnica grupe) – to nije suprotan smer, nego odlazak istog posla
                if (OznakeGrupePosla(j).TryGetValue(suprotna, out var grupaOzn))
                {
                    if (veza.Length == 0 || veza == "posao maila") veza = (veza.Length > 0 ? veza + ", " : "") + "oznaka voza " + suprotna + " = grupa " + grupaOzn + " posla";
                    ishod.Napomene.Add("događaji vezani za posao " + j + " grupa " + grupaOzn + " (oznaka voza " + suprotna + " je oznaka teretnice grupe " + grupaOzn + "; referenca posla " + refP + ")");
                    continue;
                }
                poslovi.Remove(j);
                kandidati.Add("posao " + j + ": referenca " + refP + " je voz suprotnog smera od " + suprotna);
                ishod.Interno.Add("događaji nisu vezani za posao " + j + " – oznaka voza " + suprotna + " je suprotan smer od reference posla " + refP + " (K18); kandidat: posao " + j + ", proveriti.");
                if (poslovi.Count == 0) veza = "";
            }
            // v3.8.4 (K2): događaj otkazanog voza ne menja posao; mail koji javlja otkaz menja status posla
            foreach (var j in poslovi.Where(x => x.HasValue).Select(x => x.Value).Where(Otkazan).ToList())
            {
                poslovi.Remove(j);
                kandidati.Add("posao " + j + ": OTKAZANO");
                ishod.Interno.Add("Događaji iz teksta se odnose na posao " + j + ", koji je OTKAZANO – posao nije menjan (v3.8.4 K2).");
                if (poslovi.Count == 0) veza = "";
            }
            if (m.Dogadjaji.FirstOrDefault(d => d.Tip == "OTKAZ_VOZA") is var otkazVoza && otkazVoza != null && poslovi.Count == 1 && poslovi[0].HasValue)
                OtkazIzTeksta(poslovi[0].Value, otkazVoza.Recenica, dokId, m, ishod);
            foreach (var d in m.Dogadjaji)
            {
                // v3.3.14 (D1, N2 – UID 3684 „expected arrival … at Rajka station 15:00“): ETA na stanici van mreže Srbije (ili mesta koje nije u šifarniku)
                // je prolaz voza, ne ETA posla – OSTALO_VAZNO „prolaz: Rajka – ETA …“ (#145)
                if (ProlazVanSrbije(d, id => sif?.Stanice.FirstOrDefault(x => x.Id == id)?.Drzava) && !OdredisteMaila(d.MestoTekst, m.Naslov + "\n" + m.Telo))
                {
                    d.Vrednost = PodaciPosla.Skrati(("prolaz: " + d.MestoTekst + " – ETA " + (d.VremeTekst ?? "") + (string.IsNullOrEmpty(d.Vrednost) ? "" : "; " + d.Vrednost)).Trim(), 200);
                    d.Tip = "OSTALO_VAZNO";
                }
                d.Posao = string.Join(", ", poslovi.Where(x => x.HasValue).Select(x => x.Value));
                d.Veza = d.Posao.Length > 0 ? veza : "";
                d.Kandidati = d.Posao.Length > 0 ? new List<string>() : kandidati;
            }
            if (poslovi.Count == 0) poslovi.Add(null);
            // v3.4.0 (A10, N22 – UID 3855/3856, R-L516): broj voza iz mail-pitanja („Moze li CIM za danasnji SAD-HER 93?“) služi samo za vezu i INTERNO –
            // ne upisuje se kao događaj voza
            var zaUpis = m.Dogadjaji.Where(d => !d.IzPitanja).ToList();
            if (zaUpis.Count < m.Dogadjaji.Count) ishod.Napomene.Add("broj voza iz pitanja (" + string.Join(", ", m.Dogadjaji.Where(d => d.IzPitanja).Select(d => d.Vrednost).Distinct()) + ") se ne upisuje kao događaj (N22)");
            if (zaUpis.Count == 0) return;
            var red = "Događaji (" + ZaglavljeNapomene(m) + "): " + string.Join("; ", zaUpis.Select(d => d.Tip + " " + string.Join(" ", new[] { d.MestoTekst, d.VremeTekst, d.VremenskaZona, d.Vrednost }.Where(x => !string.IsNullOrEmpty(x)))));
            var upisano = 0;
            foreach (var jobId in poslovi)
            {
                foreach (var d in zaUpis)
                {
                    // v3.8.0 (B1, M6): mail bez posla – događaj šatla (SAD-HER / HER-SAD N) ide u posao svoje oznake iz rečenice (PosaoSatla)
                    var jobD = jobId; object grupaSatla = null;
                    if (jobD == null && !poNiti)
                        try
                        {
                            if (PosaoSatla(d.Recenica, m.Primljeno) is var pss && pss.HasValue)
                            {
                                jobD = pss.Value.job; grupaSatla = pss.Value.grupa.HasValue ? (object)(byte)pss.Value.grupa.Value : DBNull.Value;
                                d.Posao = jobD.Value.ToString(System.Globalization.CultureInfo.InvariantCulture); d.Veza = pss.Value.veza; d.Kandidati = new List<string>();
                                ishod.Napomene.Add("događaj „" + PodaciPosla.Skrati(d.Recenica, 60) + "“ vezan za posao " + jobD + " (" + pss.Value.veza + ")");
                            }
                        }
                        catch (System.Data.SqlClient.SqlException ex) { ZabeleziSqlGresku(ex); }
                    var (tip0, vr0) = TipZaBazu(d);
                    var isti = Skalar(@"SELECT TOP 1 ID FROM planiranje.tmpJobsDogadjaj WHERE ISNULL(JobID, 0) = ISNULL(@j, 0) AND Tip = @t AND ISNULL(Vrednost, '') = @v
  AND ISNULL(VremeTekst, '') = @vt AND ISNULL(Recenica, '') = @r" + Iz(), "@j", (object)jobD ?? DBNull.Value, "@t", tip0, "@v", Prazno(N(vr0, 200)), "@vt", Prazno(N(d.VremeTekst, 100)), "@r", Prazno(N(d.Recenica, 1000)));
                    if (isti != null) continue;
                    // v3.2 (2.2): Grupa = grupa voza ovog maila u tom poslu (dolazak/odlazak); NULL = ceo posao (OP_922 – bez kolone: kao ranije)
                    var grupaDog = grupaSatla ?? (jobD.HasValue && grupaDokumenata.TryGetValue(jobD.Value, out var gd) && gd > 0 ? (object)(byte)gd
                        : jobD.HasValue && jobD == jobId && grupaPoruke.HasValue ? (object)(byte)grupaPoruke.Value : DBNull.Value);   // v3.8.2 (B7)
                    var saGrupom = ImaKolonu("tmpJobsDogadjaj", "Grupa");
                    var (tipB, vrednostB) = TipZaBazu(d);
                    // v3.7.0 (C2): ID događaja bez posla – čeka posao svoje niti (DogadjajiNiti)
                    var noviDog = Skalar(@"INSERT planiranje.tmpJobsDogadjaj (JobID, DokumentID, Tip, MestoID, MestoTekst, Vreme, VremeTekst, VremenskaZona, Vrednost, Recenica, Jezik, Pouzdanost" + (saGrupom ? ", Grupa" : "") + @")
OUTPUT INSERTED.ID VALUES (@j, @d, @t, @mid, @m, @vr, @vt, @z, @v, @r, @jez, @p" + (saGrupom ? ", @g" : "") + ")", "@j", (object)jobD ?? DBNull.Value, "@d", (object)dokId ?? DBNull.Value, "@t", tipB,
                        "@mid", (object)d.MestoID ?? DBNull.Value, "@m", N(d.MestoTekst, 200), "@vr", d.Vreme.HasValue ? (object)d.Vreme.Value.DateTime : DBNull.Value,
                        "@vt", N(d.VremeTekst, 100), "@z", N(d.VremenskaZona, 10), "@v", N(vrednostB, 200), "@r", N(d.Recenica, 1000), "@jez", N(d.Jezik, 5), "@p", (byte)Math.Max(0, Math.Min(100, d.Pouzdanost)), "@g", grupaDog);
                    if (jobD == null && noviDog != null && !(noviDog is DBNull)) nevezaniDogadjajiMaila.Add(Convert.ToInt32(noviDog));
                    upisano++;
                    // v3.3.7 (K2): ETA po pravcu – ETA1 (dolazak) / ETA2 (odlazak), po srpskom vremenu; noviji mail važi, istorija „staro → novo“
                    if (tipB == "ETA" && jobD.HasValue && d.Vreme.HasValue) EtaPravca(jobD.Value, grupaDog is byte gb ? gb : (int?)null, d, dokId, ishod, m.Primljeno);
                }
                if (jobId == null) continue;
                // v3.2 (provera 24.11., tačka 13): događaji idu u tmpJobsDogadjaj i istoriju (jednom po mailu), ne u Napomenu posla
                var redIst = PodaciPosla.Skrati(red, 400);
                if (Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'DOGADJAJ' AND Napomena = @n", "@j", jobId.Value, "@n", redIst) == null)
                    Istorija(jobId, null, null, null, null, dokId, "DOGADJAJ", red);
            }
            if (upisano > 0) ishod.Napomene.Add("događaja iz teksta maila: " + upisano);
        }

        /// <summary>
        /// v3.3.10 (E1, #145): ETA/ETD/predaja menja polja posla samo za prepoznatu stanicu na mreži Srbije (OP_Stanice.Drzava = SRB). Strana stanica
        /// (Dobova, Štúrovo, Tovarnik, Piatra Olt, Craiova …) ili događaj bez mesta – ne. Čista funkcija (test V3310 E1).
        /// </summary>
        // v3.3.10 (E5, UID 3123 „confirm take over in Subotica, 13.12 at 02:00“): predložena predaja / događaj niske pouzdanosti (< 60) ne menja polje.
        /// <summary>v3.3.14 (D1, R-L464): ETA sa imenovanim mestom koje nije stanica mreže Srbije (strana ili nepoznata stanica) – prolaz, ne ETA posla. Čista funkcija.</summary>
        /// <summary>
        /// v3.3.14 (zlatni skup 3322, UID 130 „destination Ghergani“ – ETA Ghergani 17.12. veče): mesto koje mail navodi kao odredište pošiljke
        /// („destination X“, „Bestimmung X“, „odredište X“, „uputna X“) nije prolaz na putu (D1 važi za granice na putu, Rajka) – ETA ostaje ETA. Čista funkcija.
        /// </summary>
        internal static bool OdredisteMaila(string mesto, string tekst)
        {
            var m = Provere.N(mesto ?? "").Trim();
            if (m.Length < 3) return false;
            return Regex.IsMatch(" " + Provere.N(tekst ?? "") + " ", @"(?:destination|destinatie|destinatia|bestimmung\w*|odrediste|uputna(?: stanica)?|do stanice)\s*:?\s*(?:station\s+|statia\s+)?" + Regex.Escape(m) + @"\b");
        }

        internal static bool ProlazVanSrbije(Radionica.Dogadjaj d, Func<int, string> drzava) =>
            d != null && d.Tip == "ETA" && !string.IsNullOrWhiteSpace(d.MestoTekst)
            && (!d.MestoID.HasValue ? StranoMestoUTekstu(d.MestoTekst)
                : drzava?.Invoke(d.MestoID.Value) is string dr && dr.Trim().Length > 0 && !string.Equals(dr.Trim(), "SRB", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// code-review 3.3.14: mesto bez šifre je prolaz samo kada je poznato strano mesto ili država (srpsko ime u padežu – „u Šidu“ – ili neučitan šifarnik
        /// ne pretvaraju ETA u prolaz).
        /// </summary>
        internal static bool StranoMestoUTekstu(string t) =>
            Regex.IsMatch(" " + Provere.N(t ?? "") + " ", @" (rajka|hegyeshalom|kelebia|szeged|budapest\w*|gyor|sopron|komarom|dobova|zidani most|ljubljana|tovarnik|vinkovci|zagreb\w*|stamora\w*|moravita|timisoara\w*|curtici|arad|jimbolia|craiova|vidin|kulata|sofia|dragoman|tabanovc\w*|skopje|bratislava|sturovo|wien\w*|villach|tarvisio|hungary|ungarn|madjarsk\w*|romania|rumunij\w*|croatia|hrvatsk\w*|bulgaria|bugarsk\w*|slovenia|slovenij\w*|austria|austrij\w*|italy|italia|germany|deutschland) ");

        internal static bool EtaMenjaPosao(int? mestoId, Func<int, string> drzava, int pouzdanost) =>
            pouzdanost >= 60 && mestoId.HasValue &&string.Equals((drzava?.Invoke(mestoId.Value) ?? "").Trim(), "SRB", StringComparison.OrdinalIgnoreCase);

        /// <summary>v3.6.0 (A16 N34): ETA više od sat vremena pre vremena maila (zastareo red obrasca najave) – nije ETA posla. Čista funkcija.</summary>
        internal static bool EtaPreMaila(DateTime eta, DateTime? primljeno) => primljeno.HasValue && primljeno.Value.Year > 2000 && eta < primljeno.Value.AddHours(-1);

        /// <summary>v3.3.7 (K2, 1.1.7): vreme po srpskom vremenu (Europe/Belgrade) iz vremena sa zonom.</summary>
        internal static DateTime SrpskoVreme(DateTimeOffset v)
        {
            try { return TimeZoneInfo.ConvertTime(v, TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time")).DateTime; }
            catch (TimeZoneNotFoundException) { return v.DateTime; }
        }

        /// <summary>
        /// v3.3.7 (K2): ETA događaja → tmpJobs.ETA1 / ETA2. Pravac: grupa voza maila; bez grupe – mesto = Stanica3 → pravac 2, inače pravac 1.
        /// Ručno menjano polje se ne dira; bez kolone (OP_931 nije pokrenut) ništa.
        /// </summary>
        private void EtaPravca(int jobId, int? grupa, Radionica.Dogadjaj d, int? dokId, IshodUpisa ishod, DateTime? primljeno = null)
        {
            if (!ImaKolonu("tmpJobs", "ETA1") || !d.Vreme.HasValue) return;
            // v3.3.10 (E1, #145, UID 3118 „Dobova handover is today at 12:00“ → ETA1 posla 3473): ETA na stanici van mreže Srbije ili bez prepoznatog mesta
            // ne menja polja posla – ostaje samo događaj u istoriji (napomena)
            if (!EtaMenjaPosao(d.MestoID, id => sif?.Stanice.FirstOrDefault(x => x.Id == id)?.Drzava, d.Pouzdanost))
            {
                ishod.Napomene.Add("Posao " + jobId + ": ETA " + (d.Pouzdanost < 60 ? "niske pouzdanosti (" + d.Pouzdanost + (string.IsNullOrEmpty(d.Vrednost) ? "" : ", " + d.Vrednost) + ")"
                    : string.IsNullOrEmpty(d.MestoTekst) ? "bez prepoznatog mesta" : "„" + d.MestoTekst + "“ (stanica van mreže Srbije ili nepoznata)") + " – polje ETA posla nije menjano (#145)");
                return;
            }
            var j = Red("SELECT ETA1, ETA2, Stanica3ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null || j.Count == 0) return;
            var g = grupa ?? (d.MestoID.HasValue && j["Stanica3ID"] is int s3 && s3 == d.MestoID.Value ? 2 : 1);
            var kol = "ETA" + g;
            if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", jobId, "@k", kol) != null) return;
            var novo = SrpskoVreme(d.Vreme.Value);
            novo = new DateTime(novo.Year, novo.Month, novo.Day, novo.Hour, novo.Minute, 0);
            // v3.6.0 (A16 N34 – UID 4097 „nova najava … 16.00.xlsx“ 17.12. 17:38: „planned handover 17.12.2026. 08:00“ upisan kao ETA2 posla 4052): ETA ranija od
            // vremena maila nije ETA – polje posla se ne menja, INTERNO
            if (EtaPreMaila(novo, primljeno))
            {
                ishod.Interno.Add("Posao " + jobId + ": ETA " + novo.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(d.MestoTekst) ? "" : " (" + d.MestoTekst + ")")
                                  + " je pre vremena maila " + primljeno.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " – " + kol + " nije menjan; proveriti (v3.6.0 N34).");
                return;
            }
            var staro = j[kol] is DateTime sd ? sd : (DateTime?)null;
            if (staro.HasValue && staro.Value == novo) return;
            Izvrsi("UPDATE planiranje.tmpJobs SET " + kol + " = @v, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@v", novo, "@j", jobId);
            var f = "dd.MM.yyyy HH:mm";
            Istorija(jobId, null, kol, staro?.ToString(f, CultureInfo.InvariantCulture), novo.ToString(f, CultureInfo.InvariantCulture), dokId, "DOGADJAJ",
                PodaciPosla.Skrati("ETA pravac " + g + ": " + (staro.HasValue ? staro.Value.ToString(f, CultureInfo.InvariantCulture) + " → " : "") + novo.ToString(f, CultureInfo.InvariantCulture)
                    + (string.IsNullOrEmpty(d.MestoTekst) ? "" : " (" + d.MestoTekst + ")") + (string.IsNullOrEmpty(d.VremenskaZona) ? "" : ", zona " + d.VremenskaZona + " → srpsko vreme"), 400));
            ishod.Napomene.Add("Posao " + jobId + ": " + kol + " " + novo.ToString(f, CultureInfo.InvariantCulture));
        }

        private string definicijaTipaDogadjaja;

        /// <summary>
        /// v3.2.5 (A1, A2): tip i vrednost za tmpJobsDogadjaj. KOLA_ISKLJUCENA i POZICIJA traže OP_926 (prošireno ograničenje CK_tmpJobsDogadjaj_Tip); bez
        /// njega se upisuju kao OTKACENA_KOLA („isključiti: <broj kola>“) i OSTALO_VAZNO („pozicija: <mesto>; …“), da agent ne padne na staroj šemi.
        /// </summary>
        /// <summary>v3.2.5: broj avize bez OP_926 se upisuje kao OSTALO_VAZNO sa ovim prefiksom (i tako se traži pri vezivanju).</summary>
        internal const string PrefiksAvize = "aviza: ";

        private (string tip, string vrednost) TipZaBazu(Radionica.Dogadjaj d)
        {
            // v3.3.4 (registar R-L130, R-L136): OTKAZ_VOZA i PRIJEM_PLAN – bez proširenog ograničenja tipa kao OSTALO_VAZNO sa opisom (šema se ne menja)
            // v3.3.5 (A2, UID 1937 – CHECK CK_tmpJobsDogadjaj_Tip): SVAKI tip se proverava prema ograničenju baze; tip koji baza ne zna
            // ide kao OSTALO_VAZNO sa opisom – jedan događaj nikad ne obara upis celog maila.
            // ograničenje tipa (OP_918/OP_926): definicija se čita jednom; bez ograničenja – svaki tip je dozvoljen
            // v3.3.5 (A2, UID 1937): nalog servera (svc) NE VIDI definiciju ograničenja (bez VIEW DEFINITION → NULL), pa je 3.3.4 zaključivala
            // „svaki tip je dozvoljen“ i upisala PRIJEM_PLAN → CHECK 547 → rollback celog maila. Nevidljiva definicija = poznata lista OP_926.
            if (definicijaTipaDogadjaja == null)
            {
                var postoji = Skalar("SELECT 1 FROM sys.objects WHERE name = N'CK_tmpJobsDogadjaj_Tip'") != null
                              || Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null;
                definicijaTipaDogadjaja = Skalar("SELECT definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsDogadjaj_Tip'") as string
                                          ?? (postoji ? TipoviOp926 : "*");
            }
            return TipZaOgranicenje(d, definicijaTipaDogadjaja);
        }

        /// <summary>v3.3.5 (A2): tipovi koje dozvoljava CK_tmpJobsDogadjaj_Tip posle OP_926 (kada nalog ne vidi definiciju ograničenja).</summary>
        internal const string TipoviOp926 = "'ETA','ETD','DOLAZAK','POLAZAK','KASNJENJE','OTKACENA_KOLA','KOLA_ISKLJUCENA','BROJ_KOLA','ID_NAJAVE','BROJ_VOZA','BROJ_AVIZE','MRN','POZICIJA','OSTALO_VAZNO'";

        /// <summary>v3.3.5 (A2): tip i vrednost za datu definiciju ograničenja („*“ = bez ograničenja) – izdvojeno radi testa.</summary>
        internal static (string tip, string vrednost) TipZaOgranicenje(Radionica.Dogadjaj d, string definicija)
        {
            if (definicija == "*" || definicija.Contains("'" + d.Tip + "'")) return (d.Tip, d.Vrednost);
            switch (d.Tip)
            {
                case "KOLA_ISKLJUCENA": return ("OTKACENA_KOLA", ("isključiti: " + d.Vrednost).Trim());
                case "BROJ_AVIZE": return ("OSTALO_VAZNO", (PrefiksAvize + d.Vrednost).Trim());
                case "OTKAZ_VOZA": return ("OSTALO_VAZNO", string.IsNullOrEmpty(d.Vrednost) ? Radionica.IzvlacenjeDogadjaja.OpisOtkaza : d.Vrednost);
                case "PRIJEM_PLAN": return ("OSTALO_VAZNO", string.IsNullOrEmpty(d.Vrednost) ? Radionica.IzvlacenjeDogadjaja.OpisPrijema : d.Vrednost);
                case "POZICIJA": return ("OSTALO_VAZNO", ("pozicija: " + d.MestoTekst + (string.IsNullOrEmpty(d.Vrednost) ? "" : "; " + d.Vrednost)).Trim());
                default:
                    var opis = (d.Tip.ToLowerInvariant().Replace('_', ' ') + ": " + (d.Vrednost ?? "") + (string.IsNullOrEmpty(d.MestoTekst) ? "" : " (" + d.MestoTekst + ")")).Trim().TrimEnd(':');
                    return ("OSTALO_VAZNO", opis);
            }
        }

        /// <summary>v3.3.0 (B, UID 1608: doc..pdf nosi CUV Sombor → Szolnok i CUV Portogruaro, a CIT 7 je za drugi): posao svakog lista ovog maila po oznaci lista.</summary>
        private readonly Dictionary<string, int> poslovPoOznaciLista = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>v3.3.0 (F3): listovi bez ključa sa MRN-om – vezuju se za posao lista sa istim MRN-om (posle upisa vozova).</summary>
        private readonly List<(RezultatLista l, HashSet<string> mrn)> kopijePoMrn = new List<(RezultatLista, HashSet<string>)>();

        /// <summary>v3.3.0 (F1): poslednji posao čiji zapis TL ili aktivna teretnica ima bar 2 od zadatih kola (bar polovinu); null kada nema.</summary>
        private int? PosaoPoKolima(IEnumerable<string> kola)
        {
            var k = kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().Take(20).ToList();
            if (k.Count < 2) return null;
            var poPoslu = new Dictionary<int, int>();
            foreach (var b in k)
            {
                foreach (var j in Kolona("SELECT DISTINCT JobID FROM planiranje.tmpJobsPolje WHERE TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND TekstIzDokumenta LIKE @b" + Iz(), "@b", "%\"" + b + "\"%")
                             .Concat(Kolona("SELECT DISTINCT t.JobID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID IS NOT NULL AND ISNULL(t.Zamenjena, 0) = 0 AND s.BrojKola = @b" + Iz("t"), "@b", BrojKolaUic.ZaTeretnicu(b)))
                             .Distinct())
                    if (int.TryParse(j, out var ji)) poPoslu[ji] = (poPoslu.TryGetValue(ji, out var n) ? n : 0) + 1;
            }
            var naj = poPoslu.Where(x => x.Value >= 2 && x.Value * 2 >= k.Count).OrderByDescending(x => x.Value).ThenByDescending(x => x.Key).Select(x => (int?)x.Key).FirstOrDefault();
            return naj;
        }

        /// <summary>v3.3.0 (F3): MRN brojevi iz r99 (i r9) lista – 18 znakova, godina + zemlja.</summary>
        internal static HashSet<string> MrnLista(CimList c)
        {
            var t = ((Motor.RubrikaLista(c, "99")?.Tekst ?? "") + " " + (Motor.RubrikaLista(c, "9")?.Tekst ?? "")).ToUpperInvariant();
            return MrnIzTeksta(t);
        }

        /// <summary>
        /// v3.3.1 (C, 4632_001.pdf „26S1006044685633K7“): MRN = 2 cifre godine + 2 slova zemlje + 14 znakova; OCR u oznaci zemlje meša slova i cifre
        /// (I/1, O/0, S/5, B/8) – oznaka zemlje se ispravlja pre poređenja (26S1… → 26SI…).
        /// </summary>
        internal static HashSet<string> MrnIzTeksta(string tekst)
        {
            var t = (tekst ?? "").ToUpperInvariant();
            var rez = new HashSet<string>();
            foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])\d{2}[A-Z0-9]{2}[A-Z0-9]{14}(?![A-Z0-9])"))
            {
                var v = m.Value;
                var z = new string(v.Substring(2, 2).Select(ch => ch == '1' ? 'I' : ch == '0' ? 'O' : ch == '5' ? 'S' : ch == '8' ? 'B' : ch).ToArray());
                if (!z.All(char.IsLetter) || !Regex.IsMatch(v.Substring(2, 2), "[A-Z]")) continue;   // bar jedno pravo slovo u oznaci zemlje
                v = v.Substring(0, 2) + z + v.Substring(4);
                if (v.Count(char.IsDigit) >= 6) rez.Add(v);
            }
            return rez;
        }

        /// <summary>v3.2.4 (B4): poslovi otvoreni u tekućem mailu (INSERT) – samo takav posao sme da se spoji sa drugim posle CIT 7.</summary>
        private readonly HashSet<int> noviPosloviMaila = new HashSet<int>();

        /// <summary>
        /// v3.2.4 (B4): CIT 7 je posao <paramref name="a"/> dao novu Stanicu2 – za svaki drugi posao otvoren u ovom mailu (dolazak/odlazak) ponovo se traži par
        /// grupa (ista pravila: Stanica2, znak para, kola). Kada je par upravo posao A, posao B se briše (otvoren je u ovom mailu, nema ranijih podataka), a
        /// njegova grupa se ponovo upisuje – u posao A. Bez znaka para ništa se ne spaja.
        /// </summary>
        private void PonovoParPosleCit7(int a, List<(VozListova voz, int id)> vozovi, MailZaUpis m, IshodUpisa ishod)
        {
            for (int i = 0; i < vozovi.Count; i++)
            {
                var (voz, b) = vozovi[i];
                if (b == a || !noviPosloviMaila.Contains(b) || voz.Listovi.Count == 0) continue;
                var l0 = voz.Listovi.OrderByDescending(x => !x.P.Prazna).ThenByDescending(x => x.BrojKola).First();
                if (l0.P.VrstaLista != "DOLAZAK" && l0.P.VrstaLista != "ODLAZAK") continue;
                var (par, opis) = ParGrupa(voz, m, ishod);
                if (par != a) continue;
                var premestene = Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @b", "@b", b).Select(int.Parse).ToList();
                foreach (var t in premestene)
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @a WHERE ID = @t", "@a", a, "@t", t);
                StaniceTeretnicePosla(a, premestene);   // v3.3.10 (S2, #148)
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = NULL WHERE JobID = @b", "@b", b);
                if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @a WHERE JobID = @b", "@a", a, "@b", b);
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @b; DELETE FROM planiranje.tmpJobsIstorija WHERE JobID = @b; DELETE FROM planiranje.tmpJobs WHERE ID = @b", "@b", b);
                noviPosloviMaila.Remove(b); grupaDokumenata.Remove(b); ishod.NovihPoslova--;
                var novi = UpisiVoz(voz, m, ishod);
                // v3.3.0 (C, UID 1608): pripojena grupa nosi svoju stranu – grupa 2: uputna, Stanica3, PredajeOperateru (uputna iz CIT 7 je bila uputna dolaska)
                var sm = l0.P.Smer == 2 ? 2 : 1;
                var rucnoN = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@j", novi), StringComparer.OrdinalIgnoreCase);
                foreach (var kol in sm == 2 ? new[] { "UputnaID", "Stanica3ID", "PredajeOperateruID" } : new[] { "OtpravnaID", "Stanica1ID", "PreuzimaOdID" })
                    if (l0.P.V.TryGetValue(kol, out var vK) && vK is int iK)
                    {
                        var staro = Skalar("SELECT " + kol + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", novi);
                        if (staro is int sK && sK == iK) continue;
                        var napPar = "grupa " + sm + " pripojena posle CIT 7 – strana grupe iz njenog lista";
                        if (rucnoN.Contains(kol))
                        {
                            // v3.3.1 (A1–A3): ručna vrednost jednaka Stanici2 → sme da se zameni; inače ostaje, uz predlog
                            var st2 = Skalar("SELECT Stanica2ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", novi);
                            if (!RucnaStranaSmePar(kol, staro, st2))
                            {
                                if (kol == "UputnaID" || kol == "OtpravnaID")
                                    ishod.Interno.Add("Posao " + novi + " – " + kol + " je ručno " + VrednostZaRazliku(kol, staro) + " i ostaje; predlog: " + (kol == "UputnaID" ? "uputna odlaska " : "otpravna dolaska ") + VrednostZaRazliku(kol, iK) + ".");
                                continue;
                            }
                            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", novi, "@k", kol);
                            napPar = PorukaRucnaStranaPara(kol, VrednostZaRazliku(kol, staro), VrednostZaRazliku(kol, iK));
                            ishod.Interno.Add("Posao " + novi + " – " + napPar + ".");
                        }
                        Izvrsi("UPDATE planiranje.tmpJobs SET " + kol + " = @v WHERE ID = @j", "@v", iK, "@j", novi);
                        Istorija(novi, null, kol, Tekst(staro), iK.ToString(), null, "PAR_GRUPA", PodaciPosla.Skrati(napPar, 400));
                    }
                foreach (var l in voz.Listovi)
                    foreach (var did in l.SviDokumenti.Distinct())
                        Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j), KljucPosiljke = ISNULL(KljucPosiljke, @k) WHERE ID = @d", "@j", novi, "@k", PodaciPosla.Skrati(l.P.KljucPosiljke, 200), "@d", did);
                foreach (var t in Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @a AND ISNULL(Zamenjena, 0) = 0", "@a", novi).Select(int.Parse).ToList())
                    PosaoIzTeretnice(novi, t, Skalar("SELECT DokumentID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", t) is int dt ? dt : (int?)null, "SPISAK_KOLA", ishod);
                Istorija(novi, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("posle CIT 7 (nova Stanica2): grupa posla " + b + " spojena sa poslom " + novi + " – " + opis + "; posao " + b + " je obrisan", 400));
                ishod.Interno.Add("Posao " + b + " (otvoren u ovom mailu) spojen sa poslom " + novi + " posle primene CIT 7 – nova Stanica2, par grupa: " + opis + "; posao " + b + " je obrisan.");
                vozovi[i] = (voz, novi);
            }
        }

        /// <summary>v3.3.6 (K1): broj kola koji navode tovarni listovi maila (r21 / BrojKola grupe, inače broj kola iz r18/r21).</summary>
        internal static HashSet<int> BrojeviKolaListova(IEnumerable<PodaciPosla> listovi)
        {
            var rez = new HashSet<int>();
            foreach (var p in listovi)
            {
                foreach (var k in new[] { "BrojKola1", "BrojKola2" })
                    if (p.V.TryGetValue(k, out var v) && v != null && int.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var n) && n > 0) rez.Add(n);
                if (p.Kola.Count > 0) rez.Add(p.Kola.Count);
            }
            return rez;
        }

        /// <summary>v3.3.6 (L4): poruka INTERNO iz PoveziSpisak (spisak tuđih kola) – upisuje je pozivalac.</summary>
        private string spisakTudjihKolaInterno;

        /// <summary>
        /// v3.3.6 (L4, UID 2279): spisak nije spisak tovarnih listova maila kada listovi imaju pročitana kola, manje od polovine kola spiska su kola
        /// listova i listovi navode manje od polovine broja kola spiska (CUV 1 kola ↔ K200 27 kola). Vraća opis ili null.
        /// List koji u r18 navodi samo prva kola, a u r21 broj kola voza, nije „tuđ“ (broj kola iz r21).
        /// </summary>
        internal static string SpisakTudjihKola(IList<string> kolaSpiska, IEnumerable<PodaciPosla> listovi, double? brutoSpiskaKg = null)
        {
            var sp = kolaSpiska.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
            if (sp.Count < 3) return null;
            var ls = listovi.ToList();
            var tl = new HashSet<string>(ls.SelectMany(p => p.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12));
            if (tl.Count == 0) return null;
            if (ListPoGrupiKola(sp, ls, brutoSpiskaKg)) return null;
            var isti = sp.Count(tl.Contains);
            var navedeno = BrojeviKolaListova(ls).DefaultIfEmpty(0).Max();
            if (isti * 2 >= sp.Count || navedeno * 2 >= sp.Count) return null;
            return "tovarni listovi imaju " + navedeno + " kola, od kola spiska " + isti + " su kola listova";
        }

        /// <summary>
        /// v3.3.13 (B5, UID 3603 Euro Gas: 5 CIM listova, svaki za grupu kola – r18 samo prvo kolo, r25 zbir grupe 2 / 7 / 2 / 5 / 8 kola): list čije je kolo iz r18
        /// na spisku, a bruto r25 podeljen brojem kola spiska je masa jednih kola (15–100 t), i bruto spiska (ako je pročitan) isti ± 0,5 % – spisak je spisak tog lista.
        /// </summary>
        internal static bool ListPoGrupiKola(IList<string> kolaSpiska, IEnumerable<PodaciPosla> listovi, double? brutoSpiskaKg)
        {
            var sp = new HashSet<string>(kolaSpiska.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12));
            if (sp.Count < 2) return false;
            foreach (var p in listovi)
            {
                var kl = p.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
                if (kl.Count == 0 || kl.Count > 2 || !kl.All(sp.Contains) || !(p.BrutoKg > 0)) continue;
                var poKolima = p.BrutoKg.Value / sp.Count;
                if (poKolima < 15000 || poKolima > 100000) continue;
                if (brutoSpiskaKg > 0 && Math.Abs(brutoSpiskaKg.Value - p.BrutoKg.Value) > 0.005 * p.BrutoKg.Value) continue;
                return true;
            }
            return false;
        }

        /// <summary>v3.3.4 (D4): kola sa nepoznatom UIC šifrom zemlje kada su bar 3 kola i bar 80 % ostalih iz poznatih zemalja (Poklapanje.UicZemlje).</summary>
        internal static List<KolaNaSpisku> KolaVanSerije(SpisakKola s)
        {
            // (v3.3.4 D4) dominantna serija: bar 80 % kola ima iste prve 4 cifre (vrsta + zemlja); broj koji se od nje razlikuje i u prve dve cifre (razmenljivost)
            // i u šifri zemlje (cifre 3–4) nije kolo te pošiljke (OCR, broj kontejnera) – spisak različitih vlasnika (HER-SAD) nema dominantnu seriju, pa se ništa ne izbacuje
            var c = s.Kola.Select(k => (k, b: BrojKolaUic.Cifre(k.Broj))).Where(x => x.b.Length == 12).ToList();
            if (c.Count < 4) return new List<KolaNaSpisku>();
            var dom = c.GroupBy(x => x.b.Substring(0, 4)).OrderByDescending(g => g.Count()).First();
            if (dom.Count() * 10 < c.Count * 8) return new List<KolaNaSpisku>();
            var d = dom.Key;
            // v3.8.5 (B1, N148 – 10576 „33 80 7818 133-0“ uz kola 31/37): broj teretnih kola sa ispravnom kontrolnom cifrom se ne odbacuje zbog druge serije ili zemlje
            return c.Where(x => x.b.Substring(0, 2) != d.Substring(0, 2) && x.b.Substring(2, 2) != d.Substring(2, 2) && !(BrojKolaUic.KontrolnaIspravna(x.b) && BrojTeretnihKola(x.b))).Select(x => x.k).ToList();
        }

        /// <summary>v3.8.5 (B1): prve dve cifre su oznaka teretnih kola (01–09, 11–19, 21–29, 31–39, 40–49, 80–89), a cifre 3–4 UIC šifra zemlje – „10 33 …“ (kontejner, OCR) nije. Čista funkcija.</summary>
        internal static bool BrojTeretnihKola(string broj) =>
            System.Text.RegularExpressions.Regex.IsMatch(BrojKolaUic.Cifre(broj), @"^(?:0[1-9]|[123][1-9]|[48]\d)(?:10|2[0-9]|3[0-3]|4[0-4]|49|5[0-9]|6[0-8]|7[0-68-9]|8[0-8]|9[0-9])\d{8}$");

        /// <summary>v3.3.4 (B5): smer (grupa 1/2) tovarnih listova ovog maila po poslu; 0 = mešano.</summary>
        private readonly Dictionary<int, int> smerMaila = new Dictionary<int, int>();

        /// <summary>v2.9.2: poslovi tovarnih listova maila koji se upisuje (za prebacivanje teretnice istog spiska).</summary>
        private HashSet<int> posloviMailaZaSpisak;
        /// <summary>
        /// v3.2.1 (tačke 2 i 3): INTERNO za grupu posla koja je stigla, a broj kola ili mase nisu poznati (NULL) ni posle spiska kola.
        /// Prazna kola: neto 0, tara i bruto se traže (CUV ili spisak); natovarena: neto, tara, bruto.
        /// </summary>
        private void NepoznateMase(int jobId, IshodUpisa ishod)
        {
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (r == null) return;
            for (int i = 1; i <= 2; i++)
            {
                var stanje = r.TryGetValue("StanjeGrupe" + i, out var sv) ? sv as string : null;
                var imaNesto = r["NHM" + i] is int || (r["BrojKola" + i] is int bk0 && bk0 > 0) || r["Neto" + i] is decimal;
                if (stanje != "STIGLA" && !(stanje == null && imaNesto)) continue;
                var prazna = r["NHM" + i] is int nid && (sif.Nhm.FirstOrDefault(z => z.Id == nid)?.Kod8 ?? "").StartsWith("992", StringComparison.Ordinal);
                bool Nema(string k) => !(r[k] is decimal d) || (d == 0 && !(prazna && k.StartsWith("Neto", StringComparison.Ordinal)));
                var nema = new List<string>();
                if (!(r["BrojKola" + i] is int bk && bk > 0)) nema.Add("broj kola");
                if (!prazna && Nema("Neto" + i)) nema.Add("neto");
                if (Nema("Tara" + i)) nema.Add("tara");
                if (Nema("Bruto" + i)) nema.Add("bruto");
                if (nema.Count > 0)
                    ishod.Interno.Add("Posao " + jobId + ", grupa " + i + (prazna ? " (prazna kola)" : "") + ": nije poznato – " + string.Join(", ", nema)
                                      + " (nema ga u tovarnom listu ni na spisku kola) – NULL, proveriti ručno.");
            }
        }

        /// <summary>
        /// v3.2.1 (tačke 2 i 3): nepoznata tara je NULL. Kolone Tara1/Tara2 u planiranje.tmpJobs su NOT NULL do OP_924 – tada 0 (kao ranije).
        /// </summary>
        internal object TaraZaUpis(decimal? t) => t.HasValue ? (object)t.Value : TaraDozvoljavaNull() ? null : (object)0m;

        private bool? taraNull;
        internal bool TaraDozvoljavaNull() => (taraNull ?? (taraNull = Skalar("SELECT CAST(is_nullable AS int) FROM sys.columns WHERE object_id = OBJECT_ID('planiranje.tmpJobs') AND name = 'Tara1'") is object o && !(o is DBNull) && Convert.ToInt32(o) == 1)).Value;

        /// <summary>v3.2 (tačka 10): poslovi koji su u tekućem mailu već dobili spisak kola.</summary>
        private readonly HashSet<int> spiskoviMaila = new HashSet<int>();

        /// <summary>v3.2: kolona postoji u planiranje.tmp* (OP_922) – keširano po konekciji.</summary>
        private readonly Dictionary<string, bool> imaKolonu = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool ImaKolonu(string tabela, string kolona)
        {
            var k = tabela + "." + kolona;
            if (!imaKolonu.TryGetValue(k, out var ima)) imaKolonu[k] = ima = Skalar("SELECT COL_LENGTH('planiranje." + tabela + "', '" + kolona + "')") is object o && !(o is DBNull);
            return ima;
        }

        /// <summary>v3.0 (0a.2): spiskovi maila koji su priloženi uz natovaren tovarni list (stanje „natovaren“ i kada imaju samo taru).</summary>
        private readonly HashSet<SpisakKola> natovareniUzList = new HashSet<SpisakKola>();

        /// <summary>Stanje kola spiska: natovaren (true), prazan (false), nepoznato (null) – uz kontekst maila.</summary>
        private bool? StanjeSpiska(SpisakKola s) => natovareniUzList.Contains(s) ? true : Natovaren(s);

        private static bool IstiFajl(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string N(string x) => x.Replace('\\', '/').Trim();
            return string.Equals(N(a), N(b), StringComparison.OrdinalIgnoreCase) || string.Equals(System.IO.Path.GetFileName(N(a)), System.IO.Path.GetFileName(N(b)), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// v3.3.2 (B4): prioritet spiska za teretnicu i mase (manji = pouzdaniji): 1 tekst (PDF tekst, Excel, Word) spisak uz tovarni list ili teretnica
        /// stranog prevoznika; 2 K-200 / KOL-65 PDF; 3 OCR; 4 API; 5 fotografija (samo kada drugog nema).
        /// </summary>
        internal static int PrioritetSpiska(Dokument d)
        {
            // v3.3.8 (B1): početna teretnica iz r18/r21 tovarnih listova – najniži prioritet (svaki spisak / CIT 23 je zamenjuje i potvrđuje)
            if (d.Izvor == IzvorR18) return PrioritetR18;
            var ime = (d.Fajl ?? "").ToLowerInvariant();
            // v3.3.5 (C3, arhiva UID 732 – „ZAHTEV ZA OM BROJ I ODGOVOR NA ZAHTEV … .xlsx“ potisnuo K200, tara 644,39 → 321,95): zahtev za OM broj nikad nije glavni
            // spisak (izvor redosleda i masa) – najniži prioritet, samo dopunjuje prazna polja
            if (JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(d.Fajl ?? ""))) return 6;
            if (Regex.IsMatch(ime, @"\.(jpe?g|png|heic|bmp|gif|tiff?|webp)$")) return 5;
            if (d.Izvor == "api") return 4;
            if (d.Izvor == "ocr") return 3;
            var s = d.Spisak.FirstOrDefault();
            if (s != null && s.TeretnicaPrevoznika) return 1;
            if (d.Izvor != "excel" && d.Izvor != "word" && (s?.InterniObrazacKp == true || Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(System.IO.Path.GetFileNameWithoutExtension(ime)).Replace(" ", ""), @"k-?200|kol-?65"))) return 2;
            return 1;
        }

        /// <summary>
        /// v3.3.2 (A1): glavni spisak grupe (prvi) – po prioritetu izvora, pa po broju ispravnih kola (OCR sa lažnim „kolima“ se ne računa), pa po podacima.
        /// </summary>
        internal static List<Dokument> RedosledGrupe(List<Dokument> g)
        {
            if (g.Count < 2) return g;
            // pokrivanje po ispravnim brojevima kola (OCR spisak sa lažnim „kolima“ – spojene tara i bruto – ne pokriva više od teretnice prevoznika)
            int Ispravnih(Dokument x) => x.Spisak[0].Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(k => k.Length == 12 && BrojKolaUic.KontrolnaIspravna(k)).Distinct().Count();
            // prioritet izvora odlučuje; u istom prioritetu – spisak sa više ispravnih kola (spisak uz jedan od dva lista istog voza ne određuje redosled),
            // pa spisak sa više podataka. K-200 / KOL-65 (granični spisak celog voza, i kola drugih pošiljki) nikad ne potiskuje spisak pošiljke iz teksta/Excela.
            var red = g.OrderBy(PrioritetSpiska).ThenByDescending(Ispravnih).ThenByDescending(Bogatstvo).ToList();
            // v3.3.4 (arhiva UID 316: T1 str. 3 – tekst PDF-a sa 3 kola – potisnuo je spisak 12 kola): delimičan spisak (manje od 60 % kola najpotpunijeg
            // spiska grupe) ne određuje redosled ni kada je izvor višeg prioriteta – glavni je najpotpuniji
            // (granični K-200 / KOL-65 celog voza – i kola drugih pošiljki – nikad ne preuzima redosled od spiska pošiljke: V332 B4, GG056)
            var kandidati = red.Where(x => PrioritetSpiska(x) != 2).ToList();
            var najvise = kandidati.Count > 0 ? kandidati.Max(Ispravnih) : 0;
            if (najvise >= 4 && Ispravnih(red[0]) < 0.6 * najvise)
            {
                var pun = kandidati.First(x => Ispravnih(x) == najvise);
                red.Remove(pun); red.Insert(0, pun);
            }
            return red;
        }

        private static int Bogatstvo(Dokument d)
        {
            var s = d.Spisak[0];
            return s.Kola.Count(k => k.TaraKg.HasValue || k.NetoKg.HasValue) * 3 + s.Kola.Count(k => k.Osovine.HasValue || k.DuzinaM.HasValue) + (d.Izvor == "excel" ? 1 : 0);
        }

        internal static double Preklapanje(SpisakKola a, SpisakKola b)
        {
            var x = new HashSet<string>(a.Kola.Select(k => k.Broj)); var y = new HashSet<string>(b.Kola.Select(k => k.Broj));
            if (x.Count == 0 || y.Count == 0) return 0;
            return (double)x.Intersect(y).Count() / Math.Min(x.Count, y.Count);
        }

        /// <summary>Spisak sa najviše podataka, dopunjen podacima drugih spiskova istih kola iz istog maila.</summary>
        internal static SpisakKola Spoji(List<Dokument> g)
        {
            var s = g[0].Spisak[0];
            // v3.3.4 (registar R-L230, UID 1764 posao 2603: CIT 23 str. 2 „Tara kola“ = „Bruto masa“ = 34,85 t za svaka natovarena kola – kola + kontejner; Cinkoturk
            // lista str. 3 „WAGON DARA“ 27,55–27,70 t, zbir 276,1 = r25 tara): kada je na glavnom spisku tara jednaka bruto masi za sva natovarena kola (bez neta),
            // ta kolona nije tara vagona – tara po kolima se uzima sa drugog spiska istih kola na kome je tara manja od te mase
            var nat = s.Kola.Where(k => !k.Prazna).ToList();
            if (nat.Count >= 2 && nat.All(k => k.TaraKg.HasValue && k.BrutoKg.HasValue && Math.Abs(k.TaraKg.Value - k.BrutoKg.Value) < 1 && !(k.NetoKg > 0))
                && g.Skip(1).Any(d => d.Spisak[0].Kola.Count(z => z.TaraKg.HasValue && nat.Any(k => k.Broj == z.Broj && z.TaraKg < k.BrutoKg - 1000)) >= 0.8 * nat.Count))
                foreach (var k in nat) k.TaraKg = null;
            foreach (var d in g.Skip(1))
            {
                var o = d.Spisak[0];
                if (s.R62.Broj.Length == 0 && o.R62.Broj.Length > 0) s.R62 = o.R62;
                if (s.BrojVoza.Length == 0) s.BrojVoza = o.BrojVoza;
                if (s.OtpravnaTekst.Length == 0) s.OtpravnaTekst = o.OtpravnaTekst;
                if (s.UputnaTekst.Length == 0) s.UputnaTekst = o.UputnaTekst;
                if (s.NhmZaglavlje.Length == 0) s.NhmZaglavlje = o.NhmZaglavlje;
                s.NetoRobeKg = s.NetoRobeKg ?? o.NetoRobeKg; s.TaraJedinicaIzostavljena |= o.TaraJedinicaIzostavljena;   // v3.0.2 (3.7): čista roba iz Trainlist-a – napomena
                foreach (var k in s.Kola)
                {
                    var z = o.Kola.FirstOrDefault(x => x.Broj == k.Broj);
                    if (z == null) continue;
                    k.TaraKg = k.TaraKg ?? z.TaraKg; k.NetoKg = k.NetoKg ?? z.NetoKg; k.BrutoKg = k.BrutoKg ?? z.BrutoKg; k.Osovine = k.Osovine ?? z.Osovine; k.DuzinaM = k.DuzinaM ?? z.DuzinaM;
                    if (k.Serija.Length == 0) k.Serija = z.Serija;
                    if (k.Nhm.Length == 0) k.Nhm = z.Nhm;
                    if (k.Napomena.Length == 0) k.Napomena = z.Napomena;
                    if (k.KemlerUn.Length == 0) k.KemlerUn = z.KemlerUn;
                    // v3.3.2 (A2): RB se ne preuzima iz drugih spiskova (redosled je redosled glavnog spiska, RB = 1…N)
                }
            }
            // v3.3.2 (A3): broj kola koji ne prolazi kontrolnu cifru UIC se ne upisuje – ispravka sa drugog spiska istih kola na istom mestu (ako postoji)
            var glavniTekst = TekstualniIzvor(g[0].Fajl) && s.Kola.Count(k => BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(k.Broj))) * 2 >= s.Kola.Count;
            for (int i = 0; i < s.Kola.Count; i++)
            {
                var k = s.Kola[i];
                if (BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(k.Broj))) continue;
                var zamena = g.Skip(1).Select(d => d.Spisak[0].Kola).Where(o => o.Count == s.Kola.Count && i < o.Count)
                    .Select(o => o[i]).FirstOrDefault(z => BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(z.Broj)) && !s.Kola.Any(x => x.Broj == z.Broj));
                if (zamena != null) { s.NeispravniBrojevi.Add(k.Broj + " → " + zamena.Broj); k.Broj = zamena.Broj; if (k.Serija.Length == 0) k.Serija = zamena.Serija; continue; }
                // v3.8.4 (K15, posao 4544 – 17 kola u Excelu, upisano 13): broj sa 12 cifara iz Excela ili teksta se prepisuje kako piše, uz INTERNO; sa skena važi staro pravilo
                if (glavniTekst && BrojKolaUic.Cifre(k.Broj).Length == 12) { s.KakoPise.Add(BrojKolaUic.Cifre(k.Broj)); continue; }
                s.NeispravniBrojevi.Add(k.Broj);
                // v3.3.3 (A3): mesto u spisku i mase izostavljenih kola (za ispravku iz kasnijeg izvora istih kola)
                s.IzostavljenaKola.Add(new KolaNaSpisku { Broj = k.Broj, Rb = i + 1, TaraKg = k.TaraKg, NetoKg = k.NetoKg, BrutoKg = k.BrutoKg, Osovine = k.Osovine, DuzinaM = k.DuzinaM, Serija = k.Serija, Nhm = k.Nhm, Prazna = k.Prazna });
            }
            s.Kola = s.Kola.Where(k => BrojUpisiv(s, k.Broj)).ToList();
            return s;
        }

        /// <summary>v3.8.4 (K15): broj kola sme u teretnicu – ispravna kontrolna cifra ili prepisan iz Excela / teksta. Čista funkcija.</summary>
        internal static bool BrojUpisiv(SpisakKola s, string broj) =>
            BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(broj)) || (s?.KakoPise != null && s.KakoPise.Contains(BrojKolaUic.Cifre(broj)));

        /// <summary>
        /// v3.8.4 (K15): parovi (neispravan, ispravan) broj istih kola u dva spiska – najviše dve različite cifre, ista tara (± 100 kg) i uzajamno jedini kandidat. Čista funkcija.
        /// </summary>
        internal static List<(string los, string dobar)> IstaKolaPoCifri(IEnumerable<(string broj, decimal? tara)> stare, IEnumerable<(string broj, decimal? tara)> nove)
        {
            var s = stare.Where(x => (x.broj ?? "").Length == 12).ToList(); var n = nove.Where(x => (x.broj ?? "").Length == 12).ToList();
            var parovi = new List<(string los, string dobar)>();
            void Trazi(List<(string broj, decimal? tara)> a, List<(string broj, decimal? tara)> b)
            {
                foreach (var x in a.Where(x => !BrojKolaUic.KontrolnaIspravna(x.broj) && b.All(y => y.broj != x.broj)))
                {
                    var k = b.Where(y => BrojKolaUic.KontrolnaIspravna(y.broj) && a.All(z => z.broj != y.broj) && Enumerable.Range(0, 12).Count(i => x.broj[i] != y.broj[i]) <= 2
                                         && (!(x.tara > 0) || !(y.tara > 0) || Math.Abs(x.tara.Value - y.tara.Value) <= 0.1m)).ToList();
                    if (k.Count == 1) parovi.Add((x.broj, k[0].broj));
                }
            }
            Trazi(s, n); Trazi(n, s);
            return parovi.GroupBy(p => p.dobar).Where(g => g.Count() == 1).Select(g => g.First()).ToList();
        }

        /// <summary>v3.8.4 (K15): spisak iz Excela, Word-a ili teksta (ne PDF ni slika – tamo broj može biti pogrešno pročitan).</summary>
        internal static bool TekstualniIzvor(string fajl) => Regex.IsMatch(System.IO.Path.GetExtension(fajl ?? ""), @"(?i)^\.(xlsx?|xlsm|xlsb|csv|ods|docx?|rtf|odt|txt|html?)$");

        // ------------------------------------------------------------------------------------------- dokumenti

        internal static string TipZaBazu(IEnumerable<Dokument> docs, string ime)
        {
            var t = docs.Select(d => d.Tip).ToList();
            if (t.Contains(TipDokumenta.Cim)) return "CIM";
            if (t.Contains(TipDokumenta.Cuv)) return "CUV";
            if (t.Contains(TipDokumenta.Cit7)) return "CIT7";
            if (t.Contains(TipDokumenta.SpisakKola)) return Regex.IsMatch(ime ?? "", @"(?i)load\s*list|train\s*list|ladeliste") ? "LOADLIST" : "SPISAK_KOLA";
            if (t.Contains(TipDokumenta.SpisakJedinica)) return "LOADLIST";
            // v3.8.2 (B5, N70): obrazac KP „K200.pdf“ / „Kol65.pdf“ je spisak kola i kada je čitač odlučio samo po imenu (5 od 26 fajlova je bilo OSTALO)
            if (t.Contains(TipDokumenta.Interni) && Citanje.Klasifikator.ImeK200.IsMatch(System.IO.Path.GetFileNameWithoutExtension(ime ?? ""))) return "SPISAK_KOLA";
            if (t.Contains(TipDokumenta.TranzitnaDeklaracija)) return "T1";
            if (t.Contains(TipDokumenta.IzvoznaDeklaracija) || t.Contains(TipDokumenta.DrugaCarinska)) return "JCI";
            if (t.Contains(TipDokumenta.Najava)) return "NAJAVA";
            if (t.Contains(TipDokumenta.SastavVoza)) return "SASTAV_VOZA";
            return "OSTALO";
        }

        /// <summary>v3.1 (3.0.6 tačka 5.5): dokumenti ovog maila (i već primljeni ranije – isti heš) – za vezu događaja sa poslom maila.</summary>
        private readonly List<int> dokumentiMaila = new List<int>();

        // ------------------------------------------------------------------------------------------- v3.2.3 (B): prilozi po poslu

        /// <summary>v3.2.3 (B): koren foldera priloga po poslu (server: \\192.168.1.6\ai\Agent CIM; provera: &lt;izlaz&gt;\_Prilozi); prazno = isključeno.</summary>
        public string PriloziFolder;
        private PriloziPosla prilozi;
        /// <summary>Prilozi tekućeg maila po hešu (sadržaj za folder posla).</summary>
        private readonly Dictionary<string, Prilog> priloziMaila = new Dictionary<string, Prilog>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// v3.2.3 (B): prilozi maila u folder posla – dokument sa poslom u folder svog posla, dokument bez posla u folder svakog posla ovog maila
        /// (prilozi „mailova vezanih za posao“), inače u _bez_posla; dokumenti ranijih mailova čiji se posao promenio (spajanje, naknadno vezivanje
        /// spiska) se prebacuju. Folder nedostupan: obrada se ne prekida – INTERNO i greška za dnevni sažetak (prilog ostaje u arhivi pošte).
        /// </summary>
        /// <summary>Tipovi pratećih dokumenata pošiljke (faktura, EUR.1, carinski, T1/TAD …) koji se vezuju za jedini posao maila (v3.4.0 P2).</summary>
        internal static readonly string[] TipoviPratecih = { "OSTALO", "T1", "JCI" };

        /// <summary>
        /// v3.4.0 (P2, UID 3882 / 3942 → 6712: faktura, carinska faktura .xls, EUR.1, T1/TAD bili u folderu posla, ali sa JobID NULL – forma ih nije prikazivala):
        /// prateći dokument maila (OSTALO, T1, JCI) dobija JobID kada mail ima tačno jedan posao. Spiskovi, CIM/CUV, CIT 7 i najave se vezuju svojim pravilima;
        /// mail sa više poslova – dokument ostaje bez posla (kopija u folderima, kao do sada). Vraća broj vezanih dokumenata.
        /// </summary>
        private int PriloziPosiljkeUPosao(IshodUpisa ishod)
        {
            if (dokumentiMaila.Count == 0) return 0;
            var ids = string.Join(",", dokumentiMaila.Distinct());
            var poslovi = PosloviBezPotpisa("ID IN (" + ids + ")");
            if (poslovi.Count != 1) return 0;
            var uslov = " WHERE ID IN (" + ids + ") AND JobID IS NULL AND TipDokumenta IN ('" + string.Join("','", TipoviPratecih) + "')";
            var n = Skalar("SELECT COUNT(*) FROM planiranje.tmpDokument" + uslov) is int c0 ? c0 : 0;
            if (n > 0) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j)" + uslov, "@j", poslovi[0]);   // R-E220: postojeći posao dokumenta se nikad ne prepisuje
            if (n > 0) ishod.Napomene.Add(n + " pratećih dokumenata maila (faktura, carinski, T1 …) vezano za posao " + poslovi[0]);
            return n;
        }

        /// <summary>v3.8.5 (B8, N156): poslovi dokumenata po uslovu, bez slika iz potpisa (<see cref="Citanje.LokalniCitac.SlikaNijeVeza"/>).</summary>
        private List<int> PosloviBezPotpisa(string uslov, params object[] arg)
        {
            var rez = new List<int>();
            using (var cmd = Komanda("SELECT JobID, TipDokumenta, ImeFajla, ISNULL(BrojPrijema, 1) FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND " + uslov + " ORDER BY ID", arg))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    if (!Citanje.LokalniCitac.SlikaNijeVeza(r[1] as string, r[2] as string, Convert.ToInt32(r.GetValue(3))) && !rez.Contains(Convert.ToInt32(r.GetValue(0)))) rez.Add(Convert.ToInt32(r.GetValue(0)));
            return rez;
        }

        private void SinhronizujPriloge(MailZaUpis m, IshodUpisa ishod)
        {
            if (string.IsNullOrWhiteSpace(PriloziFolder)) return;
            prilozi = prilozi != null && prilozi.Koren == PriloziFolder ? prilozi : new PriloziPosla(PriloziFolder);
            var kol = ImaKolonu("tmpDokument", "PutanjaFajla");
            // v3.3.11 D7 (#135): grupa dokumenta za podfolder pravac1/pravac2 spojenog posla
            var kolGr = kol && ImaKolonu("tmpDokument", "Grupa");
            var redovi = new List<(int id, int? job, string hes, string ime, DateTime prim, string put, int? grupa)>();
            void Citaj(string sql, params object[] arg)
            {
                using (var cmd = Komanda(sql, arg))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                        redovi.Add((r.GetInt32(0), r.IsDBNull(1) ? (int?)null : r.GetInt32(1), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3),
                                    r.IsDBNull(4) ? m.Primljeno : r.GetDateTime(4), kol && !r.IsDBNull(5) ? r.GetString(5) : null,
                                    kolGr && !r.IsDBNull(6) ? Convert.ToInt32(r.GetValue(6)) : (int?)null));
            }
            var kolPut = kol ? "PutanjaFajla" : "CAST(NULL AS nvarchar(1))";
            var kolGrupa = kolGr ? "Grupa" : "CAST(NULL AS int)";
            if (dokumentiMaila.Count > 0)
                Citaj("SELECT ID, JobID, HashFajla, ImeFajla, Primljeno, " + kolPut + ", " + kolGrupa + " FROM planiranje.tmpDokument WHERE ID IN (" + string.Join(",", dokumentiMaila.Distinct()) + ")");
            // dokumenti ranijih mailova čiji folder više nije folder njihovog posla (spajanje poslova, spisak vezan naknadno)
            if (kol)
                Citaj("SELECT ID, JobID, HashFajla, ImeFajla, Primljeno, PutanjaFajla, " + kolGrupa + " FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND PutanjaFajla IS NOT NULL"
                      + " AND PutanjaFajla NOT LIKE @k + CAST(JobID AS varchar(12)) + '\\%'" + Iz(), "@k", prilozi.Koren.TrimEnd('\\') + "\\");
            var posloviMaila = redovi.Where(x => dokumentiMaila.Contains(x.id) && x.job.HasValue).Select(x => x.job.Value).Distinct().ToList();
            // v3.3.8 (A6, UID 2785 / 2789): prilozi ranijih mailova se premeštaju samo za poslove koje ovaj mail menja (svoji poslovi, poslovi upisa i spajanja)
            var menja = PosloviKojeMailMenja(posloviMaila, ishod);
            // v3.3.11 D7 (#135): posao sa dokumentima obe grupe (spojen) – prilozi u pravac1/pravac2; prilozi ranijih mailova iz korena foldera spojenog posla
            // koji ovaj mail menja premeštaju se u svoj pravac (kopija, provera heša, pa uklanjanje – Prebaci)
            var spojeni = new HashSet<int>();
            if (kolGr)
                foreach (var j in menja.Concat(posloviMaila).Distinct())
                    if (Skalar("SELECT COUNT(DISTINCT Grupa) FROM planiranje.tmpDokument WHERE JobID = @j AND Grupa IN (1, 2)" + Iz(), "@j", j) is object sg && !(sg is DBNull) && Convert.ToInt32(sg) == 2)
                    {
                        spojeni.Add(j);
                        Citaj("SELECT ID, JobID, HashFajla, ImeFajla, Primljeno, PutanjaFajla, Grupa FROM planiranje.tmpDokument WHERE JobID = @j AND Grupa IN (1, 2) AND PutanjaFajla IS NOT NULL"
                              + " AND PutanjaFajla LIKE @k + CAST(JobID AS varchar(12)) + '\\%' AND PutanjaFajla NOT LIKE @k + CAST(JobID AS varchar(12)) + '\\pravac%'" + Iz(),
                              "@j", j, "@k", prilozi.Koren.TrimEnd('\\') + "\\");
                    }
            redovi = redovi.Where(x => dokumentiMaila.Contains(x.id) || (x.job.HasValue && menja.Contains(x.job.Value))).ToList();
            if (redovi.Count == 0) return;
            var uradjeno = new HashSet<int>();
            // v3.3.10 (S5): greška jednog priloga (Defender „file contains a virus“) navodi fajl, UID i posao; ostali prilozi se i dalje snimaju
            foreach (var d in redovi)
            {
                int? tekuciPosao = d.job;
                try
                {
                    if (!uradjeno.Add(d.id) || !PriloziPosla.JeDokument(d.ime)) continue;
                    var ciljevi = d.job.HasValue ? new List<int?> { d.job } : posloviMaila.Count > 0 ? posloviMaila.Select(x => (int?)x).ToList() : new List<int?> { null };
                    string prva = null;
                    foreach (var j in ciljevi)
                    {
                        tekuciPosao = j;
                        var pr = PriloziPosla.PravacPriloga(d.grupa, j.HasValue && spojeni.Contains(j.Value));
                        if (prilozi.UFolderuPosla(d.put, j, pr) && System.IO.File.Exists(d.put)) { prva = prva ?? d.put; continue; }
                        string put;
                        if (priloziMaila.TryGetValue(d.hes, out var f) && f.Sadrzaj != null)
                        {
                            var (p, nov) = prilozi.Smesti(prilozi.FolderPosla(j, pr), d.ime, f.Sadrzaj, m.Primljeno);
                            put = p; if (nov) ishod.PrilogaSnimljeno++;
                            // isti dokument je ranije bio u drugom folderu (_bez_posla ili ranijeg posla) – ostaje samo u folderu posla
                            if (j.HasValue && !string.IsNullOrEmpty(d.put) && System.IO.File.Exists(d.put) && !prilozi.UFolderuPosla(d.put, j, pr) && ciljevi.Count == 1
                                && !string.Equals(System.IO.Path.GetFullPath(d.put), System.IO.Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase))
                                prilozi.Prebaci(d.put, j.Value, d.prim, d.ime, pr);
                        }
                        else if (j.HasValue && !string.IsNullOrEmpty(d.put) && System.IO.File.Exists(d.put))
                        {
                            put = prilozi.Prebaci(d.put, j.Value, d.prim, d.ime, pr);
                            ishod.Napomene.Add("prilog „" + PriloziPosla.ImeFajla(d.ime) + "“ prebačen u folder posla " + j + (pr.HasValue ? "\\pravac" + pr : ""));
                        }
                        else
                        {
                            // v3.3.8 (A6): prilog ranijeg maila – spisak u log i analizu (Napomene), ne u INTERNO; prilog ovog maila ostaje bitan INTERNO (W5)
                            if (!string.IsNullOrEmpty(d.put) || d.job.HasValue)
                                (dokumentiMaila.Contains(d.id) ? (Action<string>)ishod.Interno.Add : ishod.Napomene.Add)("Prilog „" + PriloziPosla.ImeFajla(d.ime) + "“ (dokument " + d.id + ") nije u folderu posla " + j + " – sadržaj nije dostupan u ovom mailu (ostaje u arhivi pošte).");
                            continue;
                        }
                        prva = prva ?? put;
                    }
                    if (kol && prva != null && !string.Equals(prva, d.put, StringComparison.OrdinalIgnoreCase))
                        Izvrsi("UPDATE planiranje.tmpDokument SET PutanjaFajla = @p WHERE ID = @id", "@p", N(prva, 500), "@id", d.id);
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is NotSupportedException || ex is ArgumentException)
                {
                    var (interno, upoz) = PorukaGreskePriloga(PriloziPosla.ImeFajla(d.ime), d.id, m.Uid, tekuciPosao, prilozi.Koren, ex);
                    ishod.PriloziGreska = ex.GetType().Name + ": " + ex.Message;
                    if (!ishod.Interno.Contains(interno)) ishod.Interno.Add(interno);
                    log?.Upozorenje(upoz);
                }
            }
        }

        /// <summary>
        /// v3.3.10 (S5, 11.12. 13:01 / 13:35 „prilozi posla: Operation did not complete successfully because the file contains a virus…“): poruka greške
        /// priloga navodi fajl, dokument, UID i posao – korisnik zna šta fali u folderu posla. Bez zaobilaženja (Defender se ne dira, fajl se ne preimenuje).
        /// </summary>
        internal static (string interno, string upozorenje) PorukaGreskePriloga(string ime, int dokId, long uid, int? posao, string koren, Exception ex)
        {
            var virus = (ex?.Message ?? "").IndexOf("virus", StringComparison.OrdinalIgnoreCase) >= 0;
            var gde = "„" + ime + "“ (dokument " + dokId + ", UID " + uid + ", posao " + (posao.HasValue ? posao.Value.ToString(CultureInfo.InvariantCulture) : "bez posla") + ")";
            var interno = virus
                ? "Prilog " + gde + " nije snimljen u folder posla – Windows Defender ga je blokirao (" + ex.Message + "). Fajl ostaje u arhivi pošte; javiti IT-u (bez izuzetaka u Defender-u)."
                : "Prilog " + gde + " nije snimljen u folder posla „" + koren + "“ (" + ex?.Message + ") – ostaje u arhivi pošte; obrada se nastavlja.";
            return (interno, "  prilozi posla: " + gde + (virus ? " – blokirao Defender: " : ": ") + ex?.Message);
        }

        /// <summary>
        /// v3.3.8 (A6): poslovi koje mail menja – poslovi dokumenata maila, poslovi iz ishoda upisa (kolona ID) i oba posla svakog spajanja („keep ← drop“).
        /// Čista funkcija (test V338).
        /// </summary>
        internal static HashSet<int> PosloviKojeMailMenja(IEnumerable<int> posloviDokumenata, IshodUpisa ishod)
        {
            var h = new HashSet<int>(posloviDokumenata ?? Enumerable.Empty<int>());
            if (ishod == null) return h;
            foreach (var p in ishod.Poslovi)
                if (p != null && p.TryGetValue("ID", out var v) && v != null && int.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var id)) h.Add(id);
            foreach (var s in ishod.SpajanjaParova)
            {
                var mm = System.Text.RegularExpressions.Regex.Match(s ?? "", @"^(\d+) ← (\d+)");
                if (mm.Success) { h.Add(int.Parse(mm.Groups[1].Value)); h.Add(int.Parse(mm.Groups[2].Value)); }
            }
            return h;
        }

        private int UpisiDokument(MailZaUpis m, Prilog f, List<Dokument> docs)
        {
            var id = UpisiDokument0(m, f, docs);
            dokumentiMaila.Add(id);
            return id;
        }

        private int UpisiDokument0(MailZaUpis m, Prilog f, List<Dokument> docs)
        {
            var hes = f.Hes;
            var postoji = Skalar("SELECT ID FROM planiranje.tmpDokument WHERE HashFajla = @h" + Iz(), "@h", hes);
            if (postoji != null)
            {
                Izvrsi("UPDATE planiranje.tmpDokument SET BrojPrijema = BrojPrijema + 1, PoslednjePrimljeno = @p WHERE ID = @id", "@p", m.Primljeno, "@id", Convert.ToInt32(postoji));
                return Convert.ToInt32(postoji);
            }
            var strane = string.Join(", ", docs.Where(d => d.Strane.Count > 0).Select(d => "str." + (d.Strane.Count == 1 ? d.Strane[0].ToString() : d.Strane.Min() + "–" + d.Strane.Max()) + " " + d.Tip));
            var novi = Convert.ToInt32(Skalar(@"INSERT planiranje.tmpDokument (MessageID, UID, Sanduce, Posiljalac, Naslov, Primljeno, ImeFajla, HashFajla, TipDokumenta, Strane, TekstMaila, PoslednjePrimljeno)
OUTPUT INSERTED.ID VALUES (@mid, @uid, @san, @pos, @nas, @pri, @ime, @h, @tip, @str, @tekst, @pri)",
                "@mid", N(m.MessageId, 400), "@uid", m.Uid > 0 ? (object)m.Uid : DBNull.Value, "@san", N(m.Sanduce, 200), "@pos", N(m.Posiljalac, 320), "@nas", N(m.Naslov, 500),
                "@pri", m.Primljeno, "@ime", N(f.Naziv, 400), "@h", hes, "@tip", TipZaBazu(docs, f.Naziv), "@str", N(strane, 100), "@tekst", (object)m.Telo ?? DBNull.Value));
            // v3.5.0 (D3.1, OP_934 – pokreće korisnik): klasa fajla iz klasifikatora; bez kolona (pre OP_934) se ništa ne menja
            if (KlasaFajla(m.Klase, f.Naziv) is var kf && kf.klasa != null && ImaKolonu("tmpDokument", "Klasa"))
                Izvrsi("UPDATE planiranje.tmpDokument SET Klasa = @k, KlasaOcena = @o, KlasaRazlozi = @r WHERE ID = @id",
                    "@k", N(kf.klasa, 20), "@o", (decimal)Math.Round(kf.ocena, 2), "@r", N(kf.razlozi, 1000), "@id", novi);
            return novi;
        }

        /// <summary>v3.5.0 (D3.1): klasa fajla = klasa sa najviše strana (pri istom broju – sigurnija i bolje ocenjena); ocena = najniža ocena strana te klase; razlozi po stranama.</summary>
        internal static (string klasa, double ocena, string razlozi) KlasaFajla(List<KlasaStrane> klase, string fajl)
        {
            var ks = (klase ?? new List<KlasaStrane>()).Where(k => k != null && !string.IsNullOrEmpty(k.Klasa) && string.Equals(k.Fajl ?? "", fajl ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
            if (ks.Count == 0) return (null, 0, "");
            var g = ks.GroupBy(k => k.Klasa).OrderByDescending(x => x.Count()).ThenByDescending(x => x.Count(k => k.Sigurna)).ThenByDescending(x => x.Max(k => k.Ocena)).First();
            var razlozi = string.Join(" | ", ks.OrderBy(k => k.Strana).Select(k => "str." + k.Strana + " " + k.Klasa + " " + k.Ocena.ToString("0.00", CultureInfo.InvariantCulture)
                                                                                    + (k.Razlozi.Count > 0 ? ": " + string.Join("; ", k.Razlozi.Take(4)) : "")));
            return (g.Key, g.Min(k => k.Ocena), razlozi.Length > 1000 ? razlozi.Substring(0, 997) + "…" : razlozi);
        }

        // ------------------------------------------------------------------------------------------- posao

        /// <summary>Zaglavlje bloka napomene za mail: „&lt;datum vreme&gt; &lt;pošiljalac&gt;: &lt;naslov&gt;“ (po njemu se mail upisuje tačno jednom).</summary>
        internal static string ZaglavljeNapomene(MailZaUpis m) =>
            m.Primljeno.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " " + m.Posiljalac + ": " + Regex.Replace(m.Naslov ?? "", @"\s+", " ").Trim();

        private static readonly Regex Pozdrav = new Regex(@"(?i)^\s*(s\s+po[šs]tovanjem|srda[čc]an\s+pozdrav|s\s+pozdravom|pozdrav|lp|best\s+regards|kind\s+regards|regards|br|thanks?\s*(?:&|and)\s*regards|mit\s+freundlichen\s+gr(?:ü|u)(?:ß|ss)en|mfg|viele\s+gr(?:ü|u)(?:ß|ss)e|üdvözlettel|udvozlettel|cu\s+stim[aă]|cordiali\s+saluti|saygılarımla|z\s+pozdravem|s\s+pozdravom)[\s,.!]*$");
        private static readonly Regex Odricanje = new Regex(@"(?i)^\s*(disclaimer|confidential|this (e-?mail|message) (and any|is|may)|ova (poruka|e-?mail)|napomena o poverljivosti|the information (contained|in this)|diese (e-?mail|nachricht)|before printing|please consider the environment)");

        /// <summary>
        /// Blok napomene: zaglavlje + telo bez citata; v2.9.1 (5.8): posle pozdrava („S poštovanjem“, „Best regards“, „Mit freundlichen
        /// Grüßen“, „S pozdravom“, „Üdvözlettel“…) ostaje samo ime (prvi sledeći red), bez potpisa, pravnih upozorenja, linkova i telefona.
        /// </summary>
        internal static string BlokNapomene(MailZaUpis m)
        {
            var telo = Obrada.TekstPosiljaoca("", m.Telo ?? "");
            var redovi = telo.Replace("\r", "").Split('\n').Select(x => x.TrimEnd()).ToList();
            var kraj = redovi.FindIndex(x => Odricanje.IsMatch(x));
            if (kraj >= 0) redovi = redovi.Take(kraj).ToList();
            var poz = redovi.FindIndex(x => Pozdrav.IsMatch(x));
            if (poz >= 0)
            {
                // ime posle pozdrava (TekstPosiljaoca se zaustavlja na pozdravu – ime se uzima iz celog tela)
                var sirovi = (m.Telo ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).ToList();
                var ip = sirovi.FindIndex(x => Pozdrav.IsMatch(x));
                var ime = redovi.Skip(poz + 1).FirstOrDefault(x => x.Trim().Length > 0) ?? (ip >= 0 ? sirovi.Skip(ip + 1).FirstOrDefault(x => x.Length > 0) : null);
                redovi = redovi.Take(poz + 1).ToList();
                if (ime != null && ime.Trim().Length <= 60 && !Regex.IsMatch(ime, @"\d|@|http|www\.")) redovi.Add(ime.Trim());
            }
            redovi = redovi.Select(x => Regex.Replace(x, @"(?i)\b(?:https?://|www\.)\S+|<mailto:[^>]+>|<https?:[^>]+>", "").TrimEnd())
                .Where(x => !Regex.IsMatch(x, @"^\s*(?:(?:tel|phone|mob|mobile|fax|t|m|f|e|e-mail|email)\.?\s*[:.]?\s*)?[+\d][\d\s/().\-]{6,}\s*$", RegexOptions.IgnoreCase)).ToList();
            var t = Regex.Replace(string.Join("\n", redovi), @"\n{3,}", "\n\n").Trim();
            return ZaglavljeNapomene(m) + (t.Length > 0 ? "\n" + t : "");
        }

        /// <summary>Napomena sa blokom maila na vrhu; null kada je mail već upisan (isto zaglavlje) – svaki mail tačno jednom.</summary>
        private static string NovaNapomena(int jobId, MailZaUpis m, string blok, string stara)
        {
            var z = ZaglavljeNapomene(m);
            if (!string.IsNullOrEmpty(stara) && stara.Contains(z)) return null;
            return SpojiNapomenu(blok, stara);
        }

        /// <summary>Novi blok na početak, stari ostaju (najnoviji gore); preko 2000 znakova skraćuju se najstariji blokovi („…“).</summary>
        /// <summary>v3.0.2 (5.4): dve vrednosti iste dužine koje se razlikuju samo po znakovima koje OCR meša (0/O, 1/I/l, 5/S, 8/B, 2/Z).</summary>
        /// <summary>v3.3.13 (D5, R-L436): OCR varijanta upisane vrednosti se zadržava samo kada nova nije pouzdanija (nepoznata pouzdanost = zadržava, kao do 3.3.12).</summary>
        internal static bool OcrVarijantaZadrzava(string stara, string nova, int? pouzdanostStare, int? pouzdanostNove) =>
            OcrVarijanta(stara, nova) && !(pouzdanostStare.HasValue && pouzdanostNove.HasValue && pouzdanostNove.Value > pouzdanostStare.Value);

        private int? PouzdanostPolja(int jid, string kolona) =>
            Skalar("SELECT TOP 1 Pouzdanost FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", jid, "@k", kolona) is object o && !(o is DBNull) ? Convert.ToInt32(o) : (int?)null;

        internal static bool OcrVarijanta(string a, string b)
        {
            if (a == null || b == null || a == b || a.Length != b.Length) return false;
            string Klasa(char c)
            {
                switch (char.ToUpperInvariant(c))
                {
                    case '0': case 'O': case 'D': case 'Q': return "0";
                    case '1': case 'I': case 'L': case '|': return "1";
                    case '5': case 'S': return "5";
                    case '8': case 'B': return "8";
                    case '2': case 'Z': return "2";
                    default: return char.ToUpperInvariant(c).ToString();
                }
            }
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i] && Klasa(a[i]) != Klasa(b[i])) return false;
            return true;
        }

        internal static string SpojiNapomenu(string nova, string stara)
        {
            var t = string.IsNullOrWhiteSpace(stara) ? nova : nova + "\n\n" + stara;
            return t.Length <= 2000 ? t : t.Substring(0, 1999) + "…";
        }

        /// <summary>
        /// v3.2 (provera 24.11., tačka 13): red Napomene posla – kratka napomena agenta („Grupa 1: 27 tov. + 1 praz. kola“, „r16 ≠ r62“):
        /// jedan red, do prve crte objašnjenja („ – “) i najviše 140 znakova. Ceo tekst ostaje u istoriji i analizi.
        /// </summary>
        internal static string KratkaNapomena(string t)
        {
            var x = Regex.Replace(t ?? "", @"\s+", " ").Trim();
            var i = x.IndexOf(" – ", StringComparison.Ordinal);
            if (i >= 20) x = x.Substring(0, i);
            return x.Length <= 140 ? x : x.Substring(0, 139) + "…";
        }

        /// <summary>
        /// v3.2 (tačka 13): Napomena posla sa novim kratkim redovima na vrhu (bez ponavljanja); null kada nema ničeg novog. Tekstovi mailova i
        /// događaji NE idu u Napomenu – oni su u Istoriji (Mail, DOGADJAJ) i Događajima, kao na pravoj formi Jobs.
        /// </summary>
        internal static string NapomenaRedovi(string stara, IEnumerable<string> novi)
        {
            var redovi = (stara ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            var dodati = new List<string>();
            foreach (var r in (novi ?? Enumerable.Empty<string>()).Select(KratkaNapomena).Where(x => x.Length > 0))
                if (!redovi.Contains(r) && !dodati.Contains(r)) dodati.Add(r);
            if (dodati.Count == 0) return null;
            var t = string.Join("\n", dodati.Concat(redovi));
            return t.Length <= 2000 ? t : t.Substring(0, 1999) + "…";
        }

        /// <summary>v3.2 (tačka 13): tekst maila (zaglavlje + telo bez citata i potpisa) u istoriju posla – tačno jednom po mailu i poslu.</summary>
        private void MailUIstoriju(int jobId, MailZaUpis m, int? dokId, string razlog)
        {
            var z = PodaciPosla.Skrati(ZaglavljeNapomene(m), 400);
            if (Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = 'Mail' AND Napomena = @z", "@j", jobId, "@z", z) != null) return;
            Istorija(jobId, null, "Mail", null, BlokNapomene(m), dokId, razlog, z);
        }

        /// <summary>
        /// Nov posao (<paramref name="postojeci"/> null) ili nova verzija postojećeg: samo promenjena polja, Verzija + 1, istorija.
        /// Ključ posla se ne menja (posao voza ima ključ glavnog lista grupe 1). Tekst maila ide u Napomenu tačno jednom (v2.9.1).
        /// </summary>
        private int UpisiPosao(PodaciPosla p, int? postojeci, int? dokId, MailZaUpis m, string razlog, IshodUpisa ishod)
        {
            object id = postojeci;
            var poVozu = true;
            // v3.2: baza bez OP_922 (nove kolone grupa) – vrsta posla i stanja grupa se ne upisuju
            if (!ImaKolonu("tmpJobs", "VrstaPosla")) foreach (var k in new[] { "VrstaPosla", "StanjeGrupe1", "StanjeGrupe2" }) p.V.Remove(k);
            // v3.3.0 (H3): baza bez OP_928 – pošiljalac i primalac se ne upisuju
            if (!ImaKolonu("tmpJobs", "PosiljalacID1")) foreach (var k in PosaoIzDokumenata.KolonePartnera) p.V.Remove(k);
            p.V.Remove("PosiljalacID"); p.V.Remove("PrimalacID");
            // v3.3.14.1 (OP_932): baza bez kolona utovarnog mesta – ne upisuje se; ključevi lista bez pravca nisu kolone
            if (!ImaKolonu("tmpJobs", "UtovarnoMesto1ID")) foreach (var k in PosaoIzDokumenata.KoloneUtovarnogMesta) p.V.Remove(k);
            p.V.Remove("UtovarnoMestoID"); p.V.Remove("UtovarnoMestoTekst");
            // v3.2 (tačka 13): u Napomenu samo kratke napomene agenta; tekst maila ide u istoriju (Mail)
            if (id == null)
            {
                // ključ posla je jedinstven (UX_tmpJobs_Kljuc): drugi voz sa istim ključem „ref:“ dobija nastavak „#2“, „#3“…
                if (p.V.TryGetValue("KljucPosiljke", out var kv0) && kv0 is string k0 && k0.Length > 0)
                    for (int n = 2; Skalar("SELECT ID FROM planiranje.tmpJobs WHERE KljucPosiljke = @k" + Iz(), "@k", p.V["KljucPosiljke"]) != null && n < 50; n++)
                        p.V["KljucPosiljke"] = PodaciPosla.Skrati(k0, 195) + "#" + n;
                var kol = PosaoIzDokumenata.Kolone.Where(k => p.V.ContainsKey(k)).ToList();
                var sql = "INSERT planiranje.tmpJobs (" + string.Join(", ", kol) + ", Napomena, Kreirao, Verzija, PoslednjiDokumentID) OUTPUT INSERTED.ID VALUES ("
                          + string.Join(", ", kol.Select(k => "@" + k)) + ", @Napomena, @Kreirao, 1, @dok)";
                var arg = new List<object>();
                foreach (var k in kol) { arg.Add("@" + k); arg.Add(Db(p.V[k])); }
                arg.AddRange(new object[] { "@Napomena", (object)NapomenaRedovi(null, p.Napomene) ?? DBNull.Value, "@Kreirao", Korisnik, "@dok", (object)dokId ?? DBNull.Value });
                var novi = Convert.ToInt32(Skalar(sql, arg.ToArray()));
                foreach (var po in p.Poreklo) UpisiPoreklo(novi, null, po, dokId);
                noviPosloviMaila.Add(novi);   // v3.2.4 (B4)
                Istorija(novi, null, null, null, "Ključ " + p.KljucPosiljke, dokId, "NOVI_POSAO", null);
                MailUIstoriju(novi, m, dokId, "NOVI_POSAO");
                ishod.NovihPoslova++;
                return novi;
            }
            var jid = Convert.ToInt32(id);
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jid);
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jid);
            // spisak kola ima prednost: kada posao ima teretnicu, zbirni podaci tovarnog lista ne menjaju kolone spiska
            // samo kolone čija je vrednost zaista sa spiska (poreklo „spisak“) – npr. bruto ostaje iz lista kada spisak nema taru
            var izSpiska = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND Rubrika IN ('spisak', 'istorija')", "@id", jid), StringComparer.OrdinalIgnoreCase);
            var promene = Uporedi(stari, p.V, PosaoIzDokumenata.Kolone.Where(k => !izSpiska.Contains(k) && !(poVozu && k == "KljucPosiljke")));
            // vrednost koja u novoj verziji nije pročitana (NULL / 0, pouzdanost 0) ne briše vrednost koja je već pronađena
            foreach (var k in promene.ToList())
            {
                var nova = p.V[k]; var stara = stari.TryGetValue(k, out var sv) ? sv : null;
                var prazna = nova == null || (nova is decimal dn && dn == 0) || (nova is int i && i == 0 && k.StartsWith("BrojKola"));
                var nijeProcitano = p.Poreklo.FirstOrDefault(x => x.Kolona == k)?.Pouzdanost == 0;
                if (stara != null && prazna && nijeProcitano)
                {
                    promene.Remove(k);
                    Istorija(jid, null, k, Tekst(stara), Tekst(nova), dokId, razlog, "u novom dokumentu nije pročitano – zadržana ranija vrednost");
                }
                // v3.0.2 (5.4, Zmajevo SBGT26_SRB04 → SBGT26_SRBO4): nova vrednost koja se razlikuje samo po znakovima koje OCR meša
                // (0/O, 1/I/l, 5/S, 8/B, 2/Z) ne menja tačan tekst
                // v3.3.13 (D5, R-L436, posao 3702 SBGT26_SRBOS → SBGT26_SRB05): „tačan tekst“ je pouzdaniji izvor – nova verzija iz teksta PDF-a (pouzdanija od
                // ranijeg OCR-a) menja OCR varijantu; zadržava se samo kada nova vrednost nije pouzdanija od upisane
                else if (stara is string ss && nova is string ns && OcrVarijantaZadrzava(ss, ns, PouzdanostPolja(jid, k), p.Poreklo.FirstOrDefault(x => x.Kolona == k)?.Pouzdanost))
                {
                    promene.Remove(k);
                    Istorija(jid, null, k, ss, ns, dokId, razlog, "OCR varijanta iste vrednosti – zadržan tačan tekst");
                }
            }
            // v3.2.7 (A, posao 1963: 27 → 54 kola, neto 1.526,82 → 3.053,64, bruto 2.109,187): zaštita pre upisa izmena kola i masa
            var zastitaP = ZastitaKolaIMasa(stari, p.V, promene, g => KolaAktivneTeretnice(jid, g), g => StavkiAktivnihTeretnica(jid, g));
            if (zastitaP.Count > 0) ishod.ZabeleziZaustavljeno(jid, zastitaP, "tovarni list");
            foreach (var (kol, zasto) in zastitaP)
            {
                if (!promene.Remove(kol)) continue;
                Istorija(jid, null, kol, Tekst(stari.TryGetValue(kol, out var s0) ? s0 : null), Tekst(p.V[kol]), dokId, razlog, PodaciPosla.Skrati("nije upisano: " + zasto, 400));
                var poruka = "Posao " + jid + ": " + zasto + " – izmena nije upisana, ostaje ranija vrednost; proveriti.";
                if (!ishod.Interno.Contains(poruka)) ishod.Interno.Add(poruka);
            }
            IsprazniLoseMase(jid, stari, p, zastitaP, rucno, dokId, razlog, ishod);
            var napomena = NapomenaRedovi(stari["Napomena"] as string, p.Napomene);
            MailUIstoriju(jid, m, dokId, razlog);
            if (promene.Count == 0)
            {
                Izvrsi("UPDATE planiranje.tmpJobs SET PoslednjiDokumentID = ISNULL(@dok, PoslednjiDokumentID)" + (napomena != null ? ", Napomena = @nap" : "") + " WHERE ID = @id",
                    "@dok", (object)dokId ?? DBNull.Value, "@id", jid, "@nap", (object)napomena ?? DBNull.Value);
                ishod.IstihPoslova++;
                return jid;
            }
            PrimeniPromene(jid, stari, p, promene, rucno, dokId, razlog, napomena);
            ishod.IzmenjenihPoslova++;
            return jid;
        }

        /// <summary>
        /// v3.2.7 (A, posao 1963): izmene kola i masa postojećeg posla koje se ne upisuju – vraća (kolona, razlog) za kolone iz <paramref name="promene"/>.
        /// (1) broj kola grupe posle izmene je tačno 2× stari, a aktivna teretnica grupe ima stari broj kola → ni kola ni mase te grupe;
        /// (2) posle izmene bruto ≠ neto + tara (više od 0,5 t i 0,5 %) → mase te grupe. <paramref name="kolaSpiska"/>: broj stavki aktivne teretnice grupe (null = nema).
        /// </summary>
        internal static List<(string kolona, string zasto)> ZastitaKolaIMasa(IDictionary<string, object> stari, IDictionary<string, object> novi, IList<string> promene, Func<int, int?> kolaSpiska, Func<int, int?> stavkiSpiska = null)
        {
            var rez = new List<(string, string)>();
            decimal? D(object v) => v == null || v is DBNull ? (decimal?)null : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
            object Posle(string k) => promene.Contains(k) && novi.ContainsKey(k) ? novi[k] : stari.TryGetValue(k, out var s) ? s : null;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            for (int g = 1; g <= 2; g++)
            {
                var kolMasa = new[] { "Neto" + g, "Tara" + g, "Bruto" + g };
                var kolGrupe = kolMasa.Concat(new[] { "BrojKola" + g }).Where(promene.Contains).ToList();
                if (kolGrupe.Count == 0) continue;
                // v3.3.13 (A / Z1, 2546: grupa 1 sa 50 aktivnih stavki za 25 kola): ista kola dva puta u aktivnim teretnicama grupe – nijedna masa, broj kola
                // ni NHM te grupe se ne menjaju (invarijanta ZAUSTAVLJA, ne samo prijavljuje)
                var kolGrupeNhm = kolGrupe.Concat(new[] { "NHM" + g }.Where(promene.Contains)).ToList();
                if (stavkiSpiska?.Invoke(g) is int sv && kolaSpiska(g) is int kr && kr > 0 && sv > kr)
                {
                    var z = "grupa " + g + ": aktivne teretnice imaju " + sv + " stavki za " + kr + " kola (ista kola dva puta) – invarijanta zaustavila upis";
                    foreach (var k in kolGrupeNhm) rez.Add((k, z));
                    continue;
                }
                // v3.3.13 (A / Z1): prazna kola (neto 0) preko natovarene grupe (neto > 0) – mase i NHM te grupe se ne menjaju
                var netoStaro = D(stari.TryGetValue("Neto" + g, out var ns0) ? ns0 : null);
                if (promene.Contains("Neto" + g) && novi.TryGetValue("Neto" + g, out var nn0) && D(nn0) == 0 && netoStaro > 0)
                {
                    var z = "grupa " + g + ": upis praznih kola (neto 0) preko natovarene grupe (neto " + netoStaro.Value.ToString("N3", sr) + " t) – invarijanta zaustavila upis";
                    foreach (var k in kolGrupeNhm) rez.Add((k, z));
                    continue;
                }
                var kStaro = D(stari.TryGetValue("BrojKola" + g, out var ks) ? ks : null); var kNovo = D(Posle("BrojKola" + g));
                // v3.3.13 (zlatni skup 15.12., UID 3617 – sken lista sa jednim pročitanim kolom r18): tovarni list ne smanjuje broj kola ispod spiska grupe
                // (CIT 23 je merodavan) kada bruto po kolima nije moguć (> 135 t) – broj kola lista je pogrešno pročitan; mase proverava pravilo ispod
                if (promene.Contains("BrojKola" + g) && kNovo > 0 && kolaSpiska(g) is int nsp && nsp > kNovo && D(Posle("Bruto" + g)) is decimal bp && bp / kNovo.Value > 135m)
                    rez.Add(("BrojKola" + g, "grupa " + g + ": tovarni list nosi " + kNovo.Value.ToString("0", sr) + " kola uz bruto " + bp.ToString("N3", sr) + " t (više od 135 t po kolima), a spisak grupe ima " + nsp + " kola – broj kola lista nije pročitan; ostaje spisak"));
                if (promene.Contains("BrojKola" + g) && kStaro > 0 && kNovo == 2 * kStaro && kolaSpiska(g) is int ns && ns == (int)kStaro.Value)
                {
                    var z = "grupa " + g + ": broj kola " + kStaro.Value.ToString("0", sr) + " → " + kNovo.Value.ToString("0", sr) + " (tačno dvostruko), a spisak kola ima " + ns + " – isti list sabran dvaput";
                    foreach (var k in kolGrupe) rez.Add((k, z));
                    continue;
                }
                if (!kolMasa.Any(promene.Contains)) continue;
                var n = D(Posle("Neto" + g)); var t = D(Posle("Tara" + g)); var b = D(Posle("Bruto" + g));
                if (n == null || t == null || b == null || b <= 0) continue;
                var razlika = b.Value - (n.Value + t.Value);
                if (Math.Abs(razlika) > 0.5m && Math.Abs(razlika) > 0.005m * b.Value)
                {
                    var z = "grupa " + g + ": mase se ne slažu – bruto " + b.Value.ToString("N3", sr) + " t ≠ neto " + n.Value.ToString("N3", sr) + " + tara " + t.Value.ToString("N3", sr) + " t (razlika " + razlika.ToString("N3", sr) + " t)";
                    foreach (var k in kolMasa.Where(promene.Contains)) rez.Add((k, z));
                }
            }
            return rez;
        }

        /// <summary>
        /// v3.3.11 (D5 / K5b iz 3.3.7, 3701): mase grupe u kojoj je izmena odbijena zbog bruto ≠ neto + tara, a ni ranije (upisane) mase te grupe
        /// ne zadovoljavaju invarijantu – takve mase ne ostaju („ostaju ranije vrednosti“), nego se brišu (prazno + INTERNO). Dosledne ranije mase ostaju.
        /// </summary>
        internal static List<string> MaseZaPraznjenje(IDictionary<string, object> stari, IEnumerable<(string kolona, string zasto)> zastita)
        {
            var rez = new List<string>();
            decimal? D(string k) => stari.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : (decimal?)null;
            foreach (var g in zastita.Select(z => z.kolona).Where(k => Regex.IsMatch(k ?? "", "^(Neto|Tara|Bruto)[12]$")).Select(k => k.Substring(k.Length - 1)).Distinct())
            {
                var n = D("Neto" + g); var t = D("Tara" + g); var b = D("Bruto" + g);
                if (n == null || t == null || b == null || b <= 0) continue;
                var razlika = b.Value - (n.Value + t.Value);
                if (Math.Abs(razlika) > 0.5m && Math.Abs(razlika) > 0.005m * b.Value)
                    rez.AddRange(new[] { "Neto" + g, "Tara" + g, "Bruto" + g });
            }
            return rez;
        }

        /// <summary>v3.3.11 (K5b): briše (NULL) mase iz <see cref="MaseZaPraznjenje"/> koje nisu ručno menjane, uz istoriju i INTERNO.</summary>
        private void IsprazniLoseMase(int jid, IDictionary<string, object> stari, PodaciPosla p, IEnumerable<(string kolona, string zasto)> zastita, IList<string> rucno, int? dokId, string razlog, IshodUpisa ishod)
        {
            var kol = MaseZaPraznjenje(stari, zastita).Where(k => rucno == null || !rucno.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            if (kol.Count == 0) return;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            var bilo = string.Join(", ", kol.Select(k => k + " " + Convert.ToDecimal(stari[k], CultureInfo.InvariantCulture).ToString("N3", sr)));
            Izvrsi("UPDATE planiranje.tmpJobs SET " + string.Join(", ", kol.Select(k => k + " = NULL")) + " WHERE ID = @id", "@id", jid);
            // code-review 3.3.11 (bezbednost 5 prompta 3.3.11): grupa već prebačena u najavu se ažurira, ali uz oznaku POSLE_NAJAVE i INTERNO „uskladiti najavu“
            var najave = NajavePosla(jid);
            foreach (var k in kol)
            {
                var pn = NajavaZaKolonu(k, najave);
                if (pn != null) ZabeleziPosleNajave(jid, pn.Value.grupe, k + " " + VrednostZaRazliku(k, stari[k]) + " → prazno (K5: ranije mase krše bruto = neto + tara)");
                Istorija(jid, null, k, Tekst(stari[k]), null, dokId, razlog, "K5: ranije mase krše bruto = neto + tara – polje ispražnjeno" + (pn != null ? "; " + pn.Value.napomena : ""));
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND ISNULL(RucnoIzmenjeno, 0) = 0", "@j", jid, "@k", k);
                stari[k] = null;
                if (p?.V != null) p.V.Remove(k);
            }
            var poruka = "Posao " + jid + ": ranije mase ne zadovoljavaju bruto = neto + tara (" + bilo + " t) – nisu zadržane, polja su prazna; upisati ručno.";
            if (!ishod.Interno.Contains(poruka)) ishod.Interno.Add(poruka);
        }

        /// <summary>v3.3.13 (A / Z1): broj SVIH stavki (ne različitih kola) aktivnih teretnica grupe – veći od broja različitih kola = ista kola dva puta.</summary>
        private int? StavkiAktivnihTeretnica(int jobId, int grupa)
        {
            var x = Skalar("SELECT NULLIF(COUNT(s.BrojKola), 0) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Grupa, 1) = @g AND ISNULL(s.Otkacena, 0) = 0"
                           + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : ""), "@j", jobId, "@g", (byte)grupa);
            return x == null || x is DBNull ? (int?)null : Convert.ToInt32(x);
        }

        /// <summary>v3.2.7 (A): broj stavki aktivne (nezamenjene) teretnice grupe posla; null = grupa nema teretnicu.</summary>
        private int? KolaAktivneTeretnice(int jobId, int grupa)
        {
            // v3.3.4 (arhiva UID 94/211 Lukavac#2 part1/part2: isti list u dva dela, dva spiska po 13 RAZLIČITIH kola – 26 je tačno): broj različitih kola u svim
            // aktivnim teretnicama grupe, ne samo u poslednjoj
            var x = Skalar("SELECT NULLIF(COUNT(DISTINCT s.BrojKola), 0) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Grupa, 1) = @g"
                           + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : ""), "@j", jobId, "@g", (byte)grupa);
            return x == null || x is DBNull ? (int?)null : Convert.ToInt32(x);
        }

        /// <summary>Kolone čija se vrednost razlikuje (poređenje kao tekst: brojevi bez suvišnih nula, bit kao 0/1).</summary>
        internal static List<string> Uporedi(IDictionary<string, object> stari, IDictionary<string, object> novi, IEnumerable<string> kolone) =>
            kolone.Where(k => novi.ContainsKey(k) && !IstaVrednost(k, stari.TryGetValue(k, out var s) ? s : null, novi[k])).ToList();

        /// <summary>v3.8.5 (A4): ista vrednost kolone; kod RID broja znak razdvajanja, red i stari oblik zapisa nisu razlika.</summary>
        internal static bool IstaVrednost(string kolona, object a, object b) =>
            kolona.StartsWith("RIDBroj", StringComparison.Ordinal) ? Common.RidSpisak.Isti(Tekst(a), Tekst(b)) : Tekst(a) == Tekst(b);

        /// <summary>
        /// v3.8.5 (A4): kasniji dokument iste grupe samo dopunjuje RID brojeve koji nedostaju; nova verzija lista ih zamenjuje, a list zamenjuje i broj koji je poznat samo iz
        /// zahteva za OM (UN 1007 iz zahteva i 1077 sa lista – važi list). Vraća vrednost za upis. Čista funkcija.
        /// </summary>
        internal static string DopunaRid(string staro, string novo, bool novaVerzija, bool staroSamoIzZahteva) =>
            string.IsNullOrWhiteSpace(staro) || string.IsNullOrWhiteSpace(novo) || novaVerzija || staroSamoIzZahteva ? novo : SpojiRid(new[] { staro, novo });

        internal static string Tekst(object v)
        {
            if (v == null || v is DBNull) return null;
            switch (v)
            {
                case bool b: return b ? "1" : "0";
                case decimal d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case double d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case DateTime t: return t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>v2.9.2 (3.3): izmene poslova u mailu koji se trenutno upisuje.</summary>
        private List<string> promeneMaila = new List<string>();

        /// <summary>
        /// v3.2.1 (ODLUKE 17.10, opšte pravilo kasnijeg dokumenta): ko upisuje u tmpJobs. Postavlja ga pozivalac pre upisa (tovarni listovi voza,
        /// spisak kola, CIT 7); bez njega (null) važi najstrože: kasniji dokument samo popunjava prazna polja.
        /// </summary>
        internal sealed class IzvorUpisa
        {
            /// <summary>Opis dokumenta za INTERNO („tovarni list 12345“, „spisak kola (teretnica 77)“, „CIT 7“).</summary>
            public string Dokument = "";
            /// <summary>Grupe čiji su dokumenti u ovom upisu (zapis dodat ili zamenjen) – zbir te grupe (kola, mase, NHM…) se ponovo računa.</summary>
            public HashSet<int> Grupe = new HashSet<int>();
            /// <summary>Grupe čiji je glavni dokument nova verzija ranijeg ISTOG dokumenta iste grupe – sme da zameni i polja zaglavlja.</summary>
            public HashSet<int> NovaVerzija = new HashSet<int>();
            /// <summary>Grupe koje stižu prvi put dok druga grupa već postoji – preuzimaju svoje kolone zaglavlja (grupa 2: Uputna, Stanica3, PredajeOperateru).</summary>
            public HashSet<int> Preuzima = new HashSet<int>();
            /// <summary>Posao ima obe grupe – kolone zaglavlja pripadaju grupi (1: Otpravna, Stanica1, PreuzimaOd; 2: Uputna, Stanica3, PredajeOperateru).</summary>
            public bool ObeGrupe;
            /// <summary>
            /// v3.2.2 (odluka 1): kolone koje nova verzija ISTOG dokumenta sme da isprazni – model nove vrste ih propisuje kao prazne (dolazak: Stanica3,
            /// odlazak: Stanica1, tranzit/domaći: polja grupe 2), a upisala ih je ranija verzija tog dokumenta (po poreklu polja). Vrednost: opis promene vrste.
            /// </summary>
            public Dictionary<string, string> Isprazni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>
            /// v3.2.2 (odluka 3, CIT 7 = izmena ugovora o prevozu): samo ove kolone smeju da se menjaju (ono što dokument izričito navodi); null = bez ograničenja.
            /// Svaka upisana izmena ide u INTERNO.
            /// </summary>
            public HashSet<string> SamoKolone;
            /// <summary>
            /// v3.3.1 (A): spajanje dolaska i odlaska – strana posla koju pripojena grupa nosi (grupa 2: UputnaID, grupa 1: OtpravnaID) sme da zameni ručnu
            /// vrednost samo kada je ručna vrednost jednaka Stanici2 (korisnik je ispravio samo odredište dolaska / polazište odlaska).
            /// </summary>
            public HashSet<string> RucnoSmePar;
            /// <summary>v3.8.4 (K4): kolone koje ispravljen list istog voza sme da zameni (nova uputna).</summary>
            public HashSet<string> Ispravka = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private readonly Dictionary<string, bool> razloziIstorije = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>v3.3.5 (A2): razlozi koje dozvoljava CK_tmpJobsIstorija_Razlog (stanje baze 2.12.2026).</summary>
        internal const string RazloziOp925 = "'PREBACENO_U_NAJAVU','IZRACUNATO','RUCNO','PAR_GRUPA','CIT18_BEZ_ORIGINALA','CIT18','DOGADJAJ','PONOVLJEN_MAIL','POVRATAK_PRAZNIH','CIT7','SPISAK_KOLA','NOVA_VERZIJA_CIM','NOVI_POSAO'";

        /// <summary>v3.2.3: razlog istorije koji baza dozvoljava (CK_tmpJobsIstorija_Razlog; novi razlozi dolaze sa OP_925) – inače zamena.</summary>
        internal string RazlogIstorije(string zeljeni, string zamena)
        {
            if (!razloziIstorije.TryGetValue(zeljeni, out var ima))
                // v3.3.5 (A2): nalog bez VIEW DEFINITION vidi definiciju kao NULL – tada važi poznata lista (OP_925), ne „sve je dozvoljeno“
                razloziIstorije[zeljeni] = ima = Skalar("SELECT definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog'") is string def
                    ? def.Contains("'" + zeljeni + "'")
                    : RazloziOp925.Contains("'" + zeljeni + "'")
                      // v3.3.13 (C6): razlog koji dodaje skripta korisnika (OP_925_PRAZNO_KANDIDAT.sql upisuje jedan red sa tim razlogom) – red postoji samo ako CHECK dozvoljava
                      || Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE Razlog = @r", "@r", zeljeni) != null;
            return ima ? zeljeni : zamena;
        }

        /// <summary>Trenutni izvor upisa (null = samo popunjavanje praznih polja) i INTERNO tekućeg maila.</summary>
        private IzvorUpisa izvorUpisa;
        private IshodUpisa ishodUpisa;

        private static readonly Regex KolonaGrupe = new Regex(@"^(NHM|Bruto|BrojKola|Duzina|Neto|Tara|RIDBroj|OMBroj|SerijaKola)([12])$", RegexOptions.Compiled);

        /// <summary>Izvedene kolone (računaju se iz svih dokumenata posla) – pravilo kasnijeg dokumenta ih ne zadržava.</summary>
        private static readonly HashSet<string> IzvedeneKolone = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "VrstaPosla", "StanjeGrupe1", "StanjeGrupe2", "ImaGreske", "KljucPosiljke" };
        /// <summary>Kolone koje dokumenti ne čitaju (popunjava ih korisnik) – popunjena vrednost se tiho zadržava.</summary>
        private static readonly HashSet<string> KoloneKorisnika = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Status", "OrganizatorID", "TipPrevozaID", "ETD" };

        /// <summary>v3.2.1 (17.10): grupa kojoj kolona pripada – 1, 2 ili 0 (zajednička). Kolone zaglavlja pripadaju grupi samo kada posao ima obe grupe.</summary>
        internal static int GrupaKolone(string k, bool obeGrupe)
        {
            var m = KolonaGrupe.Match(k ?? "");
            if (m.Success) return m.Groups[2].Value == "1" ? 1 : 2;
            if (!obeGrupe) return 0;
            switch (k)
            {
                case "OtpravnaID": case "Stanica1ID": case "PreuzimaOdID": return 1;
                case "UputnaID": case "Stanica3ID": case "PredajeOperateruID": return 2;
                default: return 0;
            }
        }

        /// <summary>Prazna vrednost: NULL; za kola i mase (osim neta – 0 t je pravi neto praznih kola) i 0. KP „ne“ nije prazno.</summary>
        internal static bool PraznaVrednost(string k, object v)
        {
            if (v == null || v is DBNull) return true;
            if (v is string s) return s.Trim().Length == 0;
            if (k.StartsWith("Neto", StringComparison.Ordinal)) return false;
            if (v is decimal d) return d == 0;
            if (v is int i) return i == 0 && (k.StartsWith("BrojKola", StringComparison.Ordinal) || k.StartsWith("Duzina", StringComparison.Ordinal));
            if (v is double x) return x == 0;
            return false;
        }

        /// <summary>
        /// v3.2.1 (ODLUKE 17.10, opšte pravilo; Bor KP, SAD-HER 81, Zmajevo Stanica3 – kasniji dokument je brisao ili menjao raniji dobar podatak):
        /// <list type="bullet">
        /// <item>prazno polje sme da popuni svaki dokument – osim polja druge grupe;</item>
        /// <item>upis jedne grupe nikad ne dira polja druge grupe (kola, mase, NHM grupe; kada posao ima obe grupe i Otpravna/Stanica1/PreuzimaOd odn. Uputna/Stanica3/PredajeOperateru);</item>
        /// <item>popunjena vrednost se nikad ne briše (ne postaje NULL);</item>
        /// <item>KP „da“ ostaje „da“ („ne“ → „da“ sme: KP važi kada je bar jedan list KP-ov);</item>
        /// <item>popunjenu vrednost menja samo nova verzija istog dokumenta iste grupe (<see cref="IzvorUpisa.NovaVerzija"/>), ponovo izračunat zbir grupe čiji su
        /// dokumenti u ovom upisu (<see cref="IzvorUpisa.Grupe"/>; spisak kola ima prednost nad zbirom tovarnih listova svoje grupe), grupa koja stiže prvi put za
        /// svoje kolone zaglavlja (<see cref="IzvorUpisa.Preuzima"/>) i pročitana vrednost umesto pretpostavljene (pouzdanost ≤ 60).</item>
        /// </list>
        /// Vraća kolone koje se upisuju; zadržane razlike („polje, staro, novo“) idu u INTERNO.
        /// </summary>
        internal static List<string> PraviloKasnijegDokumenta(IDictionary<string, object> stari, IDictionary<string, object> novi, IEnumerable<string> promene,
            IzvorUpisa izvor, Func<string, int?> pouzdanostStare, List<(string kolona, object staro, object novo)> razlike,
            List<(string kolona, object staro)> ispraznjeno = null)
        {
            izvor = izvor ?? new IzvorUpisa();
            var upisi = new List<string>();
            foreach (var k in promene)
            {
                var staro = stari != null && stari.TryGetValue(k, out var s0) ? s0 : null;
                var novo = novi.TryGetValue(k, out var n0) ? n0 : null;
                if (IzvedeneKolone.Contains(k)) { upisi.Add(k); continue; }
                var staroPrazno = PraznaVrednost(k, staro);
                var novoPrazno = PraznaVrednost(k, novo);
                if (staroPrazno && novoPrazno) { upisi.Add(k); continue; }
                // v3.2.2 (odluka 1): nova verzija istog dokumenta, promenjena vrsta – prazni polje koje je upisala ranija verzija tog dokumenta
                if (!staroPrazno && novoPrazno && izvor.Isprazni.ContainsKey(k)) { upisi.Add(k); ispraznjeno?.Add((k, staro)); continue; }
                // v3.2.2 (odluka 3): CIT 7 menja samo ono što izričito navodi
                if (izvor.SamoKolone != null)
                {
                    if (izvor.SamoKolone.Contains(k) && !novoPrazno) upisi.Add(k);
                    else if (!novoPrazno || !staroPrazno) razlike.Add((k, staro, novo));
                    continue;
                }
                var vlasnik = GrupaKolone(k, izvor.ObeGrupe);
                // polje druge grupe: ni popunjavanje ni izmena
                if (vlasnik > 0 && !izvor.Grupe.Contains(vlasnik) && !izvor.NovaVerzija.Contains(vlasnik) && !izvor.Preuzima.Contains(vlasnik))
                {
                    if (!novoPrazno && (staroPrazno || Tekst(staro) != Tekst(novo))) razlike.Add((k, staro, novo));
                    continue;
                }
                if (staroPrazno) { upisi.Add(k); continue; }
                if (KoloneKorisnika.Contains(k)) continue;
                if (!novoPrazno && izvor.Ispravka.Contains(k)) { upisi.Add(k); continue; }   // v3.8.4 (K4)
                // popunjena vrednost se nikad ne briše
                if (novoPrazno) { razlike.Add((k, staro, novo)); continue; }
                if (k == "KPTovarniList")
                {
                    if (staro is bool kps && kps) { razlike.Add((k, staro, novo)); continue; }
                    upisi.Add(k); continue;
                }
                var dozvoljeno = vlasnik > 0
                    ? izvor.Grupe.Contains(vlasnik) && KolonaGrupe.IsMatch(k) || izvor.NovaVerzija.Contains(vlasnik) || izvor.Preuzima.Contains(vlasnik)
                    : izvor.NovaVerzija.Count > 0;
                if (!dozvoljeno && pouzdanostStare?.Invoke(k) is int pz && pz <= 60) dozvoljeno = true;
                if (dozvoljeno) upisi.Add(k); else razlike.Add((k, staro, novo));
            }
            return upisi;
        }

        /// <summary>v3.2.3 (C2): kolone koje je korisnik ručno uneo (tmpJobsPolje.RucnoIzmenjeno = 1) agent nikad ne menja – izdvajaju se pre upisa.</summary>
        internal static (List<string> rucne, List<string> ostale) RazdvojiRucne(IEnumerable<string> promene, IEnumerable<string> rucno)
        {
            var r = new HashSet<string>(rucno ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var l = (promene ?? Enumerable.Empty<string>()).ToList();
            return (l.Where(r.Contains).ToList(), l.Where(k => !r.Contains(k)).ToList());
        }

        /// <summary>
        /// v3.3.1 (A1, A3, odluka korisnika 30.11. – posao 2296): pri spajanju dolaska i odlaska ručna UputnaID (OtpravnaID) sme da se zameni stranom
        /// pripojene grupe samo kada je jednaka Stanica2ID – korisnik je tada ispravio samo odredište dolaska (polazište odlaska). Stanica2 ostaje ručna.
        /// </summary>
        internal static bool RucnaStranaSmePar(string kolona, object rucnaVrednost, object stanica2) =>
            (kolona == "UputnaID" || kolona == "OtpravnaID") && rucnaVrednost is int r && stanica2 is int s && r == s;

        internal static string PorukaRucnaStranaPara(string kolona, string stara, string nova) =>
            (kolona == "UputnaID" ? "uputna" : "otpravna") + " posla promenjena posle spajanja: " + stara + " → " + nova
            + " (ručna vrednost je bila " + (kolona == "UputnaID" ? "odredište dolaska" : "polazište odlaska") + ")";

        /// <summary>Vrednost za tekst INTERNO: stanica imenom, KP da/ne, prazno „(prazno)“.</summary>
        private string VrednostZaRazliku(string k, object v)
        {
            if (PraznaVrednost(k, v)) return "(prazno)";
            if (v is bool b) return b ? "da" : "ne";
            if (v is int id && (k.StartsWith("Stanica", StringComparison.Ordinal) || k == "OtpravnaID" || k == "UputnaID"))
            {
                var opis = sif.Stanice.FirstOrDefault(x => x.Id == id)?.Opis;
                return string.IsNullOrEmpty(opis) ? id.ToString(CultureInfo.InvariantCulture) : opis + " (" + id + ")";
            }
            if (v is decimal d) return d.ToString("#,0.###", CultureInfo.GetCultureInfo("sr-Latn-RS"));
            return Tekst(v);
        }

        private void PrimeniPromene(int jid, IDictionary<string, object> stari, PodaciPosla p, List<string> promene, List<string> rucno, int? dokId, string razlog, string napomena)
        {
            var dok = (izvorUpisa?.Dokument ?? "").Length > 0 ? izvorUpisa.Dokument : razlog;
            // v3.8.4 (K2): poslednja brana – otkazan posao agent ne menja
            if (promene.Count > 0 && Otkazan(jid))
            {
                ishodUpisa?.Interno.Add("Posao " + jid + " je OTKAZANO – " + dok + " ga ne menja (" + string.Join(", ", promene.Take(6)) + (promene.Count > 6 ? " …" : "") + "; v3.8.4 K2).");
                promene.Clear();
                return;
            }
            // v3.3.1 (A1): spajanje dolaska i odlaska – ručna uputna (otpravna) jednaka Stanici2 je odredište dolaska (polazište odlaska), pa je sme zameniti strana pripojene grupe
            var rucnoPar = new List<string>();
            if (izvorUpisa?.RucnoSmePar != null && rucno != null)
                foreach (var k in promene.Where(x => izvorUpisa.RucnoSmePar.Contains(x) && rucno.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList())
                    if (RucnaStranaSmePar(k, stari.TryGetValue(k, out var rs) ? rs : null, stari.TryGetValue("Stanica2ID", out var s2r) ? s2r : null) && !PraznaVrednost(k, p.V[k]) && Tekst(stari[k]) != Tekst(p.V[k]))
                        rucnoPar.Add(k);
            if (rucnoPar.Count > 0) rucno = rucno.Where(x => !rucnoPar.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
            // v3.2.3 (C2): agent nikad ne prepisuje ručno unetu vrednost; dokument koji kaže drugačije → INTERNO „razlika sa ručnim unosom“
            var (rucne, ostale) = RazdvojiRucne(promene, rucno);
            foreach (var k in rucne)
            {
                // v3.3.1 (A4): dokument (npr. CIT 7) daje istu vrednost kao ručni unos – nema konflikta, ni INTERNO poruke
                if (IstaVrednost(k, stari[k], p.V[k])) continue;
                Istorija(jid, null, k, Tekst(stari[k]), Tekst(p.V[k]), dokId, razlog, "ručno izmenjeno – nije menjano");
                if (!PraznaVrednost(k, p.V[k]))
                    ishodUpisa?.Interno.Add("Posao " + jid + " – razlika sa ručnim unosom: " + k + " ručno " + VrednostZaRazliku(k, stari[k]) + ", dokument " + VrednostZaRazliku(k, p.V[k]) + " (" + dok + ") – ručna vrednost ostaje"
                                            + (izvorUpisa?.RucnoSmePar != null && izvorUpisa.RucnoSmePar.Contains(k) ? "; predlog: " + (k == "UputnaID" ? "uputna odlaska " : "otpravna dolaska ") + VrednostZaRazliku(k, p.V[k]) : "") + ".");
            }
            foreach (var k in rucnoPar)
            {
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", jid, "@k", k);
                var t = PorukaRucnaStranaPara(k, VrednostZaRazliku(k, stari[k]), VrednostZaRazliku(k, p.V[k]));
                Istorija(jid, null, k, Tekst(stari[k]), Tekst(p.V[k]), dokId, "PAR_GRUPA", PodaciPosla.Skrati(t, 400));
                ishodUpisa?.Interno.Add("Posao " + jid + " – " + t + ".");
            }
            promene = ostale;
            // v3.8.5 (A4): RID brojevi iste grupe se dopunjuju
            if (izvorUpisa != null && izvorUpisa.SamoKolone == null)
                foreach (var k in promene.Where(x => x.StartsWith("RIDBroj", StringComparison.Ordinal)).ToList())
                {
                    var gr = k[k.Length - 1] - '0';
                    if (!izvorUpisa.Grupe.Contains(gr) && !izvorUpisa.Preuzima.Contains(gr) && !izvorUpisa.NovaVerzija.Contains(gr)) continue;
                    var staroRid = Tekst(stari.TryGetValue(k, out var sr) ? sr : null); var novoRid = Tekst(p.V[k]);
                    if (string.IsNullOrEmpty(staroRid) || string.IsNullOrEmpty(novoRid)) continue;
                    var izZahteva = Skalar("SELECT Rubrika FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", jid, "@k", k) as string == "zahtev za OM";
                    var spojeno = DopunaRid(staroRid, novoRid, izvorUpisa.NovaVerzija.Contains(gr), izZahteva);
                    if (IstaVrednost(k, staroRid, spojeno)) promene.Remove(k); else p.V[k] = spojeno;
                }
            // v3.2.1 (17.10): opšte pravilo kasnijeg dokumenta – zadržane razlike u INTERNO i istoriju
            var razlike = new List<(string kolona, object staro, object novo)>();
            var ispraznjeno = new List<(string kolona, object staro)>();
            var dozvoljene = PraviloKasnijegDokumenta(stari, p.V, promene, izvorUpisa,
                k => Skalar("SELECT Pouzdanost FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", jid, "@k", k) is object pz && !(pz is DBNull) ? Convert.ToInt32(pz) : (int?)null,
                razlike, ispraznjeno);
            // v3.2.2 (odluka 1): „Posao X – vrsta promenjena (staro → novo) novom verzijom dokumenta; ispražnjeno: <polje> (bilo <vrednost>)“
            foreach (var g in ispraznjeno.GroupBy(x => izvorUpisa.Isprazni[x.kolona]))
                ishodUpisa?.Interno.Add("Posao " + jid + " – " + g.Key + " novom verzijom dokumenta (" + dok + "); ispražnjeno: "
                                        + string.Join(", ", g.Select(x => x.kolona + " (bilo " + VrednostZaRazliku(x.kolona, x.staro) + ")")) + ".");
            // v3.2.2 (odluka 3): izmena ugovora o prevozu (CIT 7) – svaka upisana izmena u INTERNO
            if (izvorUpisa?.SamoKolone != null)
                foreach (var k in dozvoljene.Where(k => !IzvedeneKolone.Contains(k) && !rucno.Contains(k, StringComparer.OrdinalIgnoreCase)))
                    ishodUpisa?.Interno.Add("Posao " + jid + " – " + dok + " (izmena ugovora o prevozu): " + k + " " + VrednostZaRazliku(k, stari.TryGetValue(k, out var sk) ? sk : null)
                                            + " → " + VrednostZaRazliku(k, p.V[k]) + " – upisano; proveriti.");
            foreach (var (k, s, n) in razlike)
            {
                var t = "razlika: " + k + " " + VrednostZaRazliku(k, s) + " → " + VrednostZaRazliku(k, n) + " (" + dok + ")";
                Istorija(jid, null, k, Tekst(s), Tekst(n), dokId, razlog, PodaciPosla.Skrati("kasniji dokument – zadržana postojeća vrednost; " + t, 400));
                ishodUpisa?.Interno.Add("Posao " + jid + " – " + t + " – zadržana postojeća vrednost.");
            }
            var menja = promene.Where(dozvoljene.Contains).ToList();
            if (menja.Count == 0)
            {
                if (napomena != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @nap, PoslednjiDokumentID = ISNULL(@dok, PoslednjiDokumentID) WHERE ID = @id", "@nap", napomena, "@dok", (object)dokId ?? DBNull.Value, "@id", jid);
                return;
            }
            var sql = "UPDATE planiranje.tmpJobs SET " + string.Join(", ", menja.Select(k => k + " = @" + k))
                      // Verzija raste sa novom verzijom tovarnog lista (i CIT 7); podaci sa spiska kola je ne menjaju
                      + (razlog == "SPISAK_KOLA" || razlog == "IZRACUNATO" ? "" : ", Verzija = Verzija + 1")
                      + ", Izmenio = @izm, Izmenjeno = SYSDATETIME(), PoslednjiDokumentID = ISNULL(@dok, PoslednjiDokumentID)"
                      + (napomena != null ? ", Napomena = @nap" : "") + " WHERE ID = @id";
            var arg = new List<object>();
            foreach (var k in menja) { arg.Add("@" + k); arg.Add(Db(p.V[k])); }
            arg.AddRange(new object[] { "@izm", Korisnik, "@dok", (object)dokId ?? DBNull.Value, "@id", jid });
            if (napomena != null) { arg.Add("@nap"); arg.Add(napomena); }
            Izvrsi(sql, arg.ToArray());
            // v3.3.6 (M, odluka 5.12.): grupa koja je već prebačena u najavu se ažurira, ali uz oznaku – istorija „POSLE_NAJAVE: najava N“,
            // kolona IzmenjenoPosleNajave1/2 (OP_929) i jedna INTERNO poruka po mailu
            var najave = NajavePosla(jid);
            foreach (var k in menja)
            {
                var posleNajave = IzvedeneKolone.Contains(k) ? null : NajavaZaKolonu(k, najave);
                if (posleNajave != null) ZabeleziPosleNajave(jid, posleNajave.Value.grupe, k + " " + VrednostZaRazliku(k, stari[k]) + " → " + VrednostZaRazliku(k, p.V[k]) + " (" + dok + ")");
                Istorija(jid, null, k, Tekst(stari[k]), Tekst(p.V[k]), dokId, razlog, posleNajave?.napomena);
                if (stari[k] != null && !(stari[k] is DBNull)) promeneMaila.Add("posao " + jid + ": " + k + " " + Tekst(stari[k]) + " → " + Tekst(p.V[k]) + " (" + razlog + ")");
                var po = p.Poreklo.FirstOrDefault(x => string.Equals(x.Kolona, k, StringComparison.OrdinalIgnoreCase));
                if (po != null) UpisiPoreklo(jid, null, po, dokId);
            }
        }

        /// <summary>v3.3.6 (K6.1): naslov maila kao referenca teretnice samo kada nije opšti (Dosije.OpstiNaslov) i ima cifru; inače null.</summary>
        internal static string NaslovKaoReferenca(string naslov)
        {
            var n = (naslov ?? "").Trim();
            if (n.Length == 0 || !Regex.IsMatch(n, @"\d") || Dosije.OpstiNaslov(Dosije.Naslov(n))) return null;
            return n;
        }

        /// <summary>v3.3.6 (M): izmene poslova u najavi u ovom mailu – posao → (grupe sa najavom, izmene „polje staro → novo (dokument)“).</summary>
        private readonly Dictionary<int, (SortedSet<int> grupe, List<string> izmene)> posleNajaveMaila = new Dictionary<int, (SortedSet<int>, List<string>)>();

        /// <summary>v3.3.6 (M): NajavaID1 / NajavaID2 posla (null kada grupa nije u najavi).</summary>
        private (int? n1, int? n2) NajavePosla(int jid)
        {
            var r = Red("SELECT NajavaID1, NajavaID2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jid);
            int? N(string k) => r != null && r.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToInt32(v) : (int?)null;
            return (N("NajavaID1"), N("NajavaID2"));
        }

        /// <summary>
        /// v3.3.6 (M): grupa kolone sa najavom – kolona grupe 1 → NajavaID1, grupe 2 → NajavaID2, zajednička kolona → sve grupe sa najavom.
        /// Null kada izmenjena grupa nije u najavi.
        /// </summary>
        internal static (SortedSet<int> grupe, string napomena)? NajavaZaKolonu(string kolona, (int? n1, int? n2) najave)
        {
            if (!najave.n1.HasValue && !najave.n2.HasValue) return null;
            var g = GrupaKolone(kolona, true);
            var grupe = new SortedSet<int>();
            if ((g == 1 || g == 0) && najave.n1.HasValue) grupe.Add(1);
            if ((g == 2 || g == 0) && najave.n2.HasValue) grupe.Add(2);
            if (grupe.Count == 0) return null;
            var ids = grupe.Select(x => x == 1 ? najave.n1.Value : najave.n2.Value).Distinct().Select(x => x.ToString(CultureInfo.InvariantCulture));
            return (grupe, "POSLE_NAJAVE: najava " + string.Join(", ", ids));
        }

        /// <summary>v3.3.6 (M): beleži izmenu grupe u najavi – oznaka na poslu (IzmenjenoPosleNajave1/2, ako postoji OP_929) i izmena za INTERNO maila.</summary>
        private void ZabeleziPosleNajave(int jid, SortedSet<int> grupe, string izmena)
        {
            if (!posleNajaveMaila.TryGetValue(jid, out var z)) posleNajaveMaila[jid] = z = (new SortedSet<int>(), new List<string>());
            foreach (var g in grupe)
                if (z.grupe.Add(g) && ImaKolonu("tmpJobs", "IzmenjenoPosleNajave" + g))
                    Izvrsi("UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave" + g + " = SYSDATETIME() WHERE ID = @j", "@j", jid);
            if (!z.izmene.Contains(izmena)) z.izmene.Add(izmena);
        }

        /// <summary>v3.3.6 (M): teretnica ili dokument grupe u najavi – oznaka bez izmene polja (grupa 0 = nepoznata → sve grupe sa najavom).</summary>
        private void ZabeleziPosleNajave(int jid, int grupa, string izmena)
        {
            var n = NajavePosla(jid);
            var grupe = new SortedSet<int>();
            if ((grupa == 1 || grupa == 0) && n.n1.HasValue) grupe.Add(1);
            if ((grupa == 2 || grupa == 0) && n.n2.HasValue) grupe.Add(2);
            if (grupe.Count > 0) ZabeleziPosleNajave(jid, grupe, izmena);
        }

        internal static string PorukaPosleNajave(int jid, IEnumerable<int> grupe, (int? n1, int? n2) najave, IEnumerable<string> izmene, object uid)
        {
            var g = grupe.ToList();
            var ids = g.Select(x => x == 1 ? najave.n1 : najave.n2).Where(x => x.HasValue).Select(x => x.Value).Distinct().ToList();
            return "Posao " + jid + " (grupa " + string.Join(" i ", g) + ") je već u najavi " + string.Join(", ", ids) + " – posle prebacivanja ažurirano iz UID " + Convert.ToString(uid, CultureInfo.InvariantCulture) + ": "
                   + string.Join("; ", izmene) + " – uskladiti najavu ručno (v3.3.6 M).";
        }

        private void UpisiPoreklo(int? jobId, int? teretnicaId, PoljePorekla po, int? dokId)
        {
            // v3.4.0 (A11, odluka 16.12. „samo predlog“, R-L544): prazan platilac (nije KP-greška) dobija kandidate iz referenca/serije, ranijih poslova, najava i relacije –
            // samo u Kandidati (tmpJobsPolje) i red PRAZNO_KANDIDAT; PlatilacID se ne upisuje
            if (jobId.HasValue && teretnicaId == null && PlatilacZaPredlog(po))
            {
                string predlog = null;
                try { predlog = KandidatiPlatioca(jobId.Value); }
                catch (UpisPrekinutException) { throw; }
                catch (Exception ex) { ZabeleziSqlGresku(ex as SqlException); log?.Upozorenje("  predlog platioca nije izračunat: " + ex.Message); }
                if (predlog != null)
                    po = new PoljePorekla { Kolona = po.Kolona, Vrednost = null, Tekst = po.Tekst, Rubrika = po.Rubrika, Pouzdanost = po.Pouzdanost, Fajl = po.Fajl,
                                            Kandidati = PodaciPosla.Skrati(predlog + (string.IsNullOrWhiteSpace(po.Kandidati) ? "" : "; " + po.Kandidati), 1000) };
            }
            const string sql = @"IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE ((@t IS NULL AND JobID = @j AND TeretnicaID IS NULL) OR (TeretnicaID = @t)) AND Kolona = @k)
    UPDATE planiranje.tmpJobsPolje SET Vrednost = @v, TekstIzDokumenta = @tekst, Rubrika = @r, DokumentID = @d, Pouzdanost = @p, Kandidati = @kan, Izmenjeno = SYSDATETIME()
    WHERE ((@t IS NULL AND JobID = @j AND TeretnicaID IS NULL) OR (TeretnicaID = @t)) AND Kolona = @k AND RucnoIzmenjeno = 0
ELSE
    INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati)
    VALUES (@j, @t, @k, @v, @tekst, @r, @d, @p, @kan)";
            Izvrsi(sql, "@j", (object)jobId ?? DBNull.Value, "@t", (object)teretnicaId ?? DBNull.Value, "@k", po.Kolona, "@v", N(Tekst(po.Vrednost), 400),
                "@tekst", Db(po.Tekst), "@r", N(po.Rubrika, 50), "@d", (object)dokId ?? DBNull.Value, "@p", (byte)Math.Max(0, Math.Min(100, po.Pouzdanost)), "@kan", Db(po.Kandidati));
            // v3.3.13 (C6, odluka 14.12. O6 = A): partner / stanica ostavljeni prazni uz kandidate – red istorije PRAZNO_KANDIDAT (polje, do 3 kandidata, izvor).
            // Dok korisnik ne pokrene OP_925_PRAZNO_KANDIDAT.sql, CHECK ne dozvoljava razlog – tada IZRACUNATO sa istim tekstom (bez pada).
            if (jobId.HasValue && teretnicaId == null && PraznoKandidat(po) is string pk
                && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = @k AND Napomena = @n", "@j", jobId.Value, "@k", po.Kolona, "@n", N(pk, 400)) == null)
            {
                try { Istorija(jobId, null, po.Kolona, null, null, dokId, RazlogIstorije("PRAZNO_KANDIDAT", "IZRACUNATO"), pk); }
                catch (Exception ex) { log?.Upozorenje("  PRAZNO_KANDIDAT nije upisan (" + po.Kolona + "): " + ex.Message); }
            }
        }

        /// <summary>v3.4.0 (A11, R-L544): platilac je prazan, a nije KP-greška (KP7-NIJE-PLATILAC – platilac se bira ručno, odluka 1.12.) → traži se predlog.</summary>
        internal static bool PlatilacZaPredlog(PoljePorekla po)
            => po != null && string.Equals(po.Kolona, "PlatilacID", StringComparison.OrdinalIgnoreCase) && po.Vrednost == null
               && (po.Kandidati ?? "").IndexOf("KP7-NIJE-PLATILAC", StringComparison.Ordinal) < 0 && (po.Kandidati ?? "").IndexOf("(predlog:", StringComparison.Ordinal) < 0;

        /// <summary>v3.4.0 (A11): serija reference („Budamar Coal 15“ → „Budamar Coal“) – tekst bez završnog broja, bar dve reči / 6 slova; inače null (broj voza, ugovor).</summary>
        internal static string SerijaReference(string referenca)
        {
            var m = Regex.Match((referenca ?? "").Trim(), @"^(?<s>\p{L}[\p{L}\.\-&]*(?:\s+\p{L}[\p{L}\.\-&]*)+)\s*[\-#/]?\s*\d{1,4}$");
            if (!m.Success) return null;
            var s = m.Groups["s"].Value.Trim();
            return Regex.Matches(s, @"\p{L}").Count >= 6 ? s : null;
        }

        /// <summary>
        /// v3.4.0 (A11, odluka 16.12. „samo predlog“, R-L544): kandidati za platioca (do 3, bez KP = PaSifra 1) iz (prioritet, izvor, platilac, naziv, broj): jači izvor
        /// ima prednost, pa češći. Oblik „2251 PANSPED CG (predlog: izvor N×) 0.70“ – isti kao Kandidati partnera, pa ga PRAZNO_KANDIDAT (C6) i forma vide kao kandidata.
        /// </summary>
        internal static string PredlogPlatioca(IEnumerable<(int prioritet, string izvor, int platilac, string naziv, int n)> izvori)
        {
            var kan = (izvori ?? Enumerable.Empty<(int, string, int, string, int)>())
                .Where(x => x.platilac > 1)
                .OrderBy(x => x.prioritet).ThenByDescending(x => x.n)
                .GroupBy(x => x.platilac).Select(g => g.First()).Take(3)
                .Select(x => x.platilac + " " + Regex.Replace((x.naziv ?? "").Trim(), @"[;|\r\n]+", " ") + " (predlog: " + x.izvor + " " + x.n + "×) "
                             + (x.prioritet <= 1 ? "0.80" : x.prioritet == 2 ? "0.75" : x.prioritet == 3 ? "0.70" : x.prioritet == 4 ? "0.65" : "0.60"))
                .ToList();
            return kan.Count == 0 ? null : string.Join("; ", kan);
        }

        /// <summary>
        /// v3.4.0 (A11): izvori predloga platioca za posao (samo čitanje; planiranje.tmpJobs Izvor Agent i dbo.Najava): 1 ista referenca ili serija, 2 raniji posao istog
        /// pošiljaoca i primaoca, 3 najave istog pošiljaoca i primaoca, 4 ista relacija (otpravna i uputna), 5 posao istog pošiljaoca, 6 najave istog pošiljaoca.
        /// Najave vezane za sam posao (NajavaID1/2) se ne broje. Ponuda (BrojPonude → platilac ponude) je već pravilo upisa (v2.9.2).
        /// </summary>
        private bool? citaNajave;

        private string KandidatiPlatioca(int jobId)
        {
            var j = Red("SELECT Referenca, ISNULL(PosiljalacID1, PosiljalacID2) Pos, ISNULL(PrimalacID1, PrimalacID2) Prim, OtpravnaID, UputnaID, NajavaID1, NajavaID2, PlatilacID FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j.Count == 0 || j["PlatilacID"] != null) return null;
            var refe = (j["Referenca"] as string ?? "").Trim();
            var serija = SerijaReference(refe);
            const string posao = " FROM planiranje.tmpJobs o JOIN dbo.Partnerji p ON p.PaSifra = o.PlatilacID WHERE o.ID <> @j AND o.Izvor = N'Agent' AND o.PlatilacID IS NOT NULL AND ";
            const string najava = " FROM dbo.Najava n JOIN dbo.Partnerji p ON p.PaSifra = n.Platilac WHERE n.Platilac IS NOT NULL AND n.ID <> ISNULL(@n1, -1) AND n.ID <> ISNULL(@n2, -1) AND ";
            const string sel = "SELECT CAST(@pr AS varchar(2)) + '|' + CAST(PlatilacID AS varchar(12)) + '|' + RTRIM(PaNaziv) + '|' + CAST(N AS varchar(12)) FROM (SELECT ";
            string Upit(int pr, string izvor, string iz, string uslov, string plat)
                => sel.Replace("@pr", pr.ToString(CultureInfo.InvariantCulture)) + plat + " PlatilacID, p.PaNaziv, COUNT(*) N" + iz + uslov + " GROUP BY " + plat + ", p.PaNaziv) x";
            var delovi = new List<(int, string, string)>();
            if (refe.Length > 0) delovi.Add((1, "ista referenca", Upit(1, "", posao, "(o.Referenca = @ref" + (serija != null ? " OR o.Referenca LIKE @ser" : "") + ")", "o.PlatilacID")));
            // dbo.Najava samo kada nalog sme da je čita (XACT_ABORT ON: greška prava bi vratila ceo upis maila)
            if (!citaNajave.HasValue) citaNajave = Convert.ToInt32(Skalar("SELECT ISNULL(HAS_PERMS_BY_NAME('dbo.Najava', 'OBJECT', 'SELECT'), 0)") ?? 0) == 1;
            if (j["Pos"] != null && j["Prim"] != null)
            {
                delovi.Add((2, "posao pošiljalac+primalac", Upit(2, "", posao, "ISNULL(o.PosiljalacID1, o.PosiljalacID2) = @pos AND ISNULL(o.PrimalacID1, o.PrimalacID2) = @prim", "o.PlatilacID")));
                if (citaNajave == true) delovi.Add((3, "najave pošiljalac+primalac", Upit(3, "", najava, "n.Posiljalac = @pos AND n.Primalac = @prim", "n.Platilac")));
            }
            if (j["OtpravnaID"] != null && j["UputnaID"] != null) delovi.Add((4, "relacija", Upit(4, "", posao, "o.OtpravnaID = @otp AND o.UputnaID = @up", "o.PlatilacID")));
            if (j["Pos"] != null)
            {
                delovi.Add((5, "posao pošiljalac", Upit(5, "", posao, "ISNULL(o.PosiljalacID1, o.PosiljalacID2) = @pos", "o.PlatilacID")));
                if (citaNajave == true) delovi.Add((6, "najave pošiljalac", Upit(6, "", najava, "n.Posiljalac = @pos", "n.Platilac")));
            }
            var izvori = new List<(int, string, int, string, int)>();
            foreach (var (pr, opis, sql) in delovi)
            {
                List<string> redovi;
                try
                {
                    redovi = Kolona(sql, "@j", jobId, "@ref", N(refe, 200), "@ser", serija != null ? (object)(serija + "%") : DBNull.Value, "@pos", j["Pos"] ?? DBNull.Value, "@prim", j["Prim"] ?? DBNull.Value,
                                    "@otp", j["OtpravnaID"] ?? DBNull.Value, "@up", j["UputnaID"] ?? DBNull.Value, "@n1", j["NajavaID1"] ?? DBNull.Value, "@n2", j["NajavaID2"] ?? DBNull.Value);
                }
                catch (Exception ex) { ZabeleziSqlGresku(ex as SqlException); log?.Upozorenje("  predlog platioca (" + opis + ") nije pročitan: " + ex.Message); continue; }
                foreach (var r in redovi)
                {
                    var d = r.Split('|');
                    if (d.Length == 4 && int.TryParse(d[1], out var pl) && int.TryParse(d[3], out var n)) izvori.Add((pr, opis, pl, d[2], n));
                }
            }
            return PredlogPlatioca(izvori);
        }

        /// <summary>v3.3.13 (C6): tekst „PRAZNO_KANDIDAT: …“ za polje partnera/stanice koje je ostalo prazno, a ima kandidate; inače null.</summary>
        internal static string PraznoKandidat(PoljePorekla po)
        {
            if (po == null || po.Vrednost != null || string.IsNullOrWhiteSpace(po.Kandidati)) return null;
            if (!System.Text.RegularExpressions.Regex.IsMatch(po.Kolona ?? "", @"^(Platilac|Organizator|Otpravna|Uputna|Stanica[123]|PreuzimaOd|PredajeOperateru|PredajePartneru|Posiljalac|Primalac)ID$")) return null;
            var kan = po.Kandidati.Split(new[] { ';', '|', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim())
                .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^\d+\s+\S.*\s[01][.,]\d+$")).Take(3).ToList();   // „1304 MILSPED DOO BEOGRAD (SRB) 0.84“ – objašnjenje nije kandidat
            if (kan.Count == 0) return null;
            return PodaciPosla.Skrati("PRAZNO_KANDIDAT: " + po.Kolona + " prazno – kandidati: " + string.Join("; ", kan) + " (izvor: " + (string.IsNullOrEmpty(po.Rubrika) ? "?" : po.Rubrika)
                                      + (string.IsNullOrEmpty(po.Fajl) ? "" : ", " + po.Fajl) + ")", 400);
        }

        private void Istorija(int? jobId, int? teretnicaId, string kolona, string stara, string nova, int? dokId, string razlog, string napomena)
        {
            Izvrsi(@"INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena)
VALUES (@j, @t, @k, @s, @n, @d, @r, @nap)", "@j", (object)jobId ?? DBNull.Value, "@t", (object)teretnicaId ?? DBNull.Value, "@k", N(kolona, 128), "@s", Db(stara), "@n", Db(nova),
                "@d", (object)dokId ?? DBNull.Value, "@r", razlog, "@nap", Db(napomena));   // v3.6.0 (T1): dužinu određuje kolona (DuzineKolona)
        }

        // ------------------------------------------------------------------------------------------- spisak → posao

        private sealed class KandidatPosla { public int Id; public string Kljuc = ""; public string Referenca = ""; public string Naslovi = ""; public int Otpravna; public int Uputna; public DateTime? Poslednje; }

        private List<KandidatPosla> NedavniPoslovi()
        {
            var l = new List<KandidatPosla>();
            using (var cmd = Komanda(@"SELECT j.ID, ISNULL(j.KljucPosiljke, ''), ISNULL(j.Referenca, ''), ISNULL(j.OtpravnaID, 0), ISNULL(j.UputnaID, 0),
    ISNULL((SELECT TOP 1 d.Naslov FROM planiranje.tmpDokument d WHERE d.JobID = j.ID ORDER BY d.ID DESC), ''),
    (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID)
FROM planiranje.tmpJobs j WHERE j.Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz("j") + Aktivan("j"), "@dana", DanaZaVezu))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) l.Add(new KandidatPosla { Id = r.GetInt32(0), Kljuc = r.GetString(1), Referenca = r.GetString(2), Otpravna = r.GetInt32(3), Uputna = r.GetInt32(4), Naslovi = r.GetString(5), Poslednje = r.IsDBNull(6) ? (DateTime?)null : r.GetDateTime(6) });
            return l;
        }

        private static string R62Kljuc(Identifikacija r)
        {
            string C(string x) => Regex.Replace(x ?? "", @"\D", "");
            // v3.0 (e): r62 sa nesigurnim ciframa (rukom pisano, nizak OCR) nije siguran ključ
            if (r == null || r.NepouzdanaZaOdluke || (r.NesigurniDelovi?.Count ?? 0) > 0) return null;
            return C(r?.Zemlja).Length == 2 && C(r?.Stanica).Length >= 5 && C(r?.Preduzece).Length == 4 && C(r?.Broj).Length >= 5
                ? "r62:" + C(r.Zemlja) + "-" + C(r.Stanica) + "-" + C(r.Preduzece) + "-" + C(r.Broj) : null;
        }

        /// <summary>
        /// Posao za spisak (tačka 4.3): isti mail → identifikacija sa spiska (r62) → referenca (broj voza iz r8 / naslova) → brojevi
        /// kola (teretnica istih kola) → dosije pošiljke. null = posao još ne postoji (spisak pre tovarnog lista).
        /// </summary>
        private int? PoveziSpisak(SpisakKola s, Dokument d, List<(int id, PodaciPosla p)> posloviMaila, MailZaUpis m)
        {
            var kola = s.Kola.Select(k => k.Broj).ToList();
            // v3.3.6 (L4, UID 2279: CUV jednih kola + K200 voza 293 sa 27 kola → teretnica 27 stavki na poslu jednih kola 3488): spisak čija kola
            // većinom nisu kola tovarnih listova maila ne ide na posao tih listova – ide na posao koji već ima ta kola, inače bez posla + INTERNO
            if (posloviMaila.Count > 0 && SpisakTudjihKola(kola, posloviMaila.Select(x => x.p), s.UkupnoBrutoKg ?? s.BrutoKg) is string tudji)
            {
                var tk = TeretnicaIstihKola(kola, true, StanjeSpiska(s) == true ? true : (bool?)null);
                var jt = tk?.jobId is int jx && !posloviMaila.Any(x => x.id == jx) ? jx : (int?)null;
                spisakTudjihKolaInterno = "Spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ (" + kola.Count + " kola) nije spisak tovarnog lista ovog maila (" + tudji + ")"
                    + (jt.HasValue ? " – vezan za posao " + jt + " koji već ima ta kola (v3.3.6 L4)." : " – upisan bez posla; proveriti (v3.3.6 L4).");
                return jt;
            }
            if (posloviMaila.Count == 1) return posloviMaila[0].id;
            if (posloviMaila.Count > 1)
            {
                var ids = posloviMaila.Select(x => x.id).Distinct().ToList();
                var po = posloviMaila.OrderByDescending(x => x.p.Kola.Intersect(kola).Count()).First();
                if (ids.Count == 1 || po.p.Kola.Intersect(kola).Any()) return po.id;
                // v3.8.2 (B16, UID 3192: „wagon list 26G749.xlsx“ sabran sa praznim kolima voza 281 – 28 + 28 kola): oznaka voza u imenu fajla spiska presuđuje
                if (PosaoPoOznaciSpiska(d?.Fajl, posloviMaila.Select(x => (x.id, x.p.V.TryGetValue("Referenca", out var rf) ? rf as string : null))) is int jo) return jo;
                // v3.2 (provera 24.11., tačka 10 – Srem: dva CUV-a, dva posla, spiskovi bez kola u listovima): spisak ide uz posao čiji list ima
                // istu masu (tara / neto ± 0,5 %), pa uz jedini posao istog stanja (prazna / natovarena) koji u ovom mailu još nema spisak
                double? Zbir(Func<KolaNaSpisku, double?> f) => s.Kola.Any(k => f(k) > 0) ? s.Kola.Sum(k => f(k) ?? 0) : (double?)null;
                var ta = s.UkupnoTaraKg > 0 ? s.UkupnoTaraKg : Zbir(k => k.TaraKg);
                var ne = s.UkupnoNetoKg > 0 ? s.UkupnoNetoKg : Zbir(k => k.NetoKg);
                bool Isto(double? a, double? b) => a > 0 && b > 0 && Math.Abs(a.Value - b.Value) <= 0.005 * Math.Max(a.Value, b.Value);
                var poMasi = posloviMaila.Where(x => Isto(ta, x.p.TaraKg) || Isto(ne, x.p.NetoKg)).Select(x => x.id).Distinct().ToList();
                if (poMasi.Count == 1) return poMasi[0];
                var natS = Natovaren(s);
                var slobodni = ids.Where(j => !spiskoviMaila.Contains(j) && (natS == null || posloviMaila.Any(x => x.id == j && x.p.Prazna == (natS == false)))).ToList();
                if (slobodni.Count == 1) return slobodni[0];
                return po.id;
            }
            // v2.9.2: natovaren spisak ne ide uz posao praznih kola (exLDC7 prazan, pa LDC8 natovaren – ista kola, isti dosije)
            var nat = StanjeSpiska(s) == true;
            int? Dozvoljen(int? j) => j.HasValue && nat && PosaoPraznih(j.Value) ? null : j;
            var r62 = R62Kljuc(s.R62);
            if (r62 != null && Skalar("SELECT ID FROM planiranje.tmpJobs WHERE KljucPosiljke = @k" + Iz() + Aktivan(), "@k", r62) is object o && Dozvoljen(Convert.ToInt32(o)) is int j62) return j62;
            var voz = BrojVozaSpiska(s, d, m);
            var nedavni = NedavniPoslovi();
            if (voz.Length > 0)
            {
                // v3.3.7 (V1, voz 288: spisak vezan za posao 1853 prethodnog obrta): posao istog broja voza iz ranijeg obrta (poslednji dokument > 4 dana) se ne uzima
                var istiVoz = nedavni.Where(j => (ExcelCitac.BrojVozaIzReference(j.Referenca) == voz || ExcelCitac.BrojVoza(j.Naslovi) == voz) && !SpisakRanijegObrta(j.Poslednje, m.Primljeno)).OrderByDescending(j => j.Id).ToList();
                if (istiVoz.Count >= 1 && Dozvoljen(istiVoz[0].Id) is int jv) return jv;
            }
            // v2.9.2: natovaren spisak ne ide uz posao praznih istih kola (exLDC7 → LDC8); spisak praznih kola sme uz natovaren posao
            // (povratak praznih kola – grupa 2)
            var tKola = TeretnicaIstihKola(kola, true, StanjeSpiska(s) == true ? true : (bool?)null);
            // v3.3.7 (V1, UID 2762: CIT 23 voza 288 → kandidat 3488, kola Eurolog šatla): oznaka voza spiska presuđuje između spiskova – posao drugog broja voza ne uzima spisak
            if (tKola?.jobId is int jkv && voz.Length > 0)
            {
                var vozK = ExcelCitac.BrojVozaIzReference(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", jkv) as string ?? "");
                if (vozK.Length > 0 && NormOznaka(vozK).TrimEnd('E', 'F').TrimStart('0') != NormOznaka(voz).TrimEnd('E', 'F').TrimStart('0')) tKola = null;
            }
            if (Dozvoljen(tKola?.jobId) is int jk) return jk;
            // v3.0.2 (3.6): ista prepiska (dosije) ne spaja različite vozove – spisak voza 256 ne ide u posao voza 258 (UID 57)
            var jd = Dozvoljen(PosaoIzDosijea(m));
            if (jd is int jdv && voz.Length > 0)
            {
                var vozPosla = ExcelCitac.BrojVozaIzReference(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", jdv) as string ?? "");
                if (vozPosla.Length > 0 && vozPosla != voz) return null;
            }
            return jd;
        }

        /// <summary>
        /// v3.3.5 (C1, B11 – šatl, jedan posao po obrtu): natovaren spisak bez tovarnog lista u mailu sme uz posao samo kada je to isti obrt:
        /// (a) posao ima tovarni list sa ≥ 80 % istih kola, upisan najviše 3 dana pre maila; ili (b) posao je otvoren dolaskom PRAZNIH istih kola
        /// (≥ 80 %), a grupa 2 (odlazak) još nema kola. Stara grupa drugog voza/datuma se nikad ne prepisuje.
        /// </summary>
        private bool PosaoIstogObrta(int jobId, SpisakKola s, DateTime primljeno, out string zasto, string spisakNaslov = null)
        {
            zasto = "";
            var kolaS = s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12).Distinct().ToList();
            var j = Red("SELECT BrojKola1, Neto1, Tara1, BrojKola2, Kreirano, Izmenjeno, StanjeGrupe2 = " + (ImaKolonu("tmpJobs", "StanjeGrupe2") ? "StanjeGrupe2" : "CAST(NULL AS varchar(20))") + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null || j.Count == 0) { zasto = "posao ne postoji"; return false; }
            DateTime? Dt(object v) => v is DateTime d ? d : (DateTime?)null;
            // vreme posla = poslednji primljen mail posla (ne vreme upisa – ponovna obrada arhive upisuje sada)
            var poslednje = Dt(Skalar("SELECT MAX(Primljeno) FROM planiranje.tmpDokument WHERE JobID = @j" + Iz(), "@j", jobId)) ?? Dt(j["Izmenjeno"]) ?? Dt(j["Kreirano"]) ?? DateTime.MinValue;
            foreach (var z in ZapisiTl(jobId).Values)
            {
                var kz = z.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).ToList();
                if (kz.Count > 0 && kolaS.Count > 0 && UdeoIstihKola(kz, kolaS) >= 0.8 && !z.Prazna && (primljeno - poslednje).TotalDays <= 3) return true;
            }
            // (c) aktivna teretnica posla sa ≥ 80 % istih kola iz maila u poslednja 3 dana – nova verzija istog spiska (Odjava 13:49 → CIT 23 15:54, 26G742)
            foreach (var t in Kolona("SELECT t.ID FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND d.Primljeno >= DATEADD(day, -3, @t)", "@j", jobId, "@t", primljeno).Select(int.Parse))
            {
                var kt = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).ToList();
                if (kt.Count > 0 && kolaS.Count > 0 && UdeoIstihKola(kt, kolaS) >= 0.8) return true;
            }
            // (d) natovaren list posla istog broja voza (r8 / naslov spiska) iz maila u poslednja 3 dana
            if ((primljeno - poslednje).TotalDays <= 3)
                foreach (var z in ZapisiTl(jobId).Values.Where(z => !z.Prazna && !string.IsNullOrEmpty(z.Ref) && !ReferencaUgovora(z.Ref)))   // v3.3.11 (D2)
                    if (IstiVozOznake(z.Ref, s.BrojVoza) || IstiVozOznake(spisakNaslov ?? "", z.Ref)) return true;
            var kolaJ = KolaPosla(jobId).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).ToList();
            var prazanDolazak = j["BrojKola1"] is int k1 && k1 > 0 && (j["Neto1"] == null || Convert.ToDecimal(j["Neto1"]) == 0m) && j["Tara1"] != null && Convert.ToDecimal(j["Tara1"]) > 0m;
            var g2Prazna = !(j["BrojKola2"] is int k2 && k2 > 0) && Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = 2 AND ISNULL(Zamenjena, 0) = 0", "@j", jobId) == null;
            if (prazanDolazak && g2Prazna && kolaJ.Count > 0 && kolaS.Count > 0 && UdeoIstihKola(kolaJ, kolaS) >= 0.8) return true;
            zasto = !prazanDolazak ? "posao nije otvoren dolaskom praznih istih kola i nema tovarni list ovih kola iz poslednja 3 dana (drugi obrt šatla)"
                  : !g2Prazna ? "grupa 2 posla već ima kola (drugi voz)" : "kola se ne poklapaju (< 80 %)";
            return false;
        }

        /// <summary>
        /// v3.8.2 (B16): posao maila čija je Referenca ista kao oznaka voza u imenu fajla spiska („wagon list 26G749.xlsx“ ↔ 26G749); tačno jedan, inače null.
        /// „ex281“ nije oznaka ovog voza (kola su došla tim vozom).
        /// </summary>
        internal static int? PosaoPoOznaciSpiska(string fajl, IEnumerable<(int id, string referenca)> poslovi)
        {
            var ime = System.IO.Path.GetFileNameWithoutExtension(fajl ?? "");
            var o = PosaoIzDokumenata.OznakaVozaIzTeksta(ime);
            if (string.IsNullOrEmpty(o) || Regex.IsMatch(ime, @"(?i)(?<![\p{L}])ex[\s\-]?" + Regex.Escape(o))) return null;
            var n = OceneIdentiteta.Norm(o);
            var ids = poslovi.Where(x => !string.IsNullOrEmpty(x.referenca) && OceneIdentiteta.Norm(x.referenca) == n).Select(x => x.id).Distinct().ToList();
            return ids.Count == 1 ? ids[0] : (int?)null;
        }

        /// <summary>v2.9.2: posao samo praznih kola (NHM 9921/9922, CUV) – svi zapisi tovarnih listova su prazna kola.</summary>
        private bool PosaoPraznih(int jobId)
        {
            var tl = ZapisiTl(jobId).Values.ToList();
            return tl.Count > 0 && tl.All(z => z.Prazna);
        }

        /// <summary>Broj voza za spisak: zaglavlje spiska, ime fajla, naslov maila.</summary>
        private static string BrojVozaSpiska(SpisakKola s, Dokument d, MailZaUpis m) =>
            new[] { s.BrojVoza, ExcelCitac.BrojVoza(System.IO.Path.GetFileNameWithoutExtension(d?.Fajl ?? "")), ExcelCitac.BrojVoza(m.Naslov) }.FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";

        /// <summary>Posao iz ranijeg maila istog dosijea pošiljke (oznake „UID 262“ → tmpDokument.UID).</summary>
        private int? PosaoIzDosijea(MailZaUpis m)
        {
            if (m.Dosije == null) return null;
            foreach (var oz in m.Dosije.Mailovi.AsEnumerable().Reverse())
            {
                var u = Regex.Match(oz ?? "", @"^UID (\d+)$");
                if (!u.Success) continue;
                var j = Skalar("SELECT TOP 1 JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz() + " ORDER BY ID DESC", "@u", long.Parse(u.Groups[1].Value), "@s", N(m.Sanduce, 200));
                if (j != null) return Convert.ToInt32(j);
            }
            return null;
        }

        /// <summary>Teretnica sa bar 60 % istih kola (poslednjih 10 dana); samoSaPoslom = samo teretnice povezane sa poslom.</summary>
        /// <summary>
        /// v2.9.2 (3a.2): spisak natovarenih kola (neto na kolima koja nisu prazna) – true; spisak praznih kola – false; bez masa – null.
        /// Ista kola u suprotnom stanju su drugi voz (exLDC7 prazan Kiskőrös → Šid, pa LDC8 natovaren Šid → Hamm).
        /// </summary>
        internal static bool? Natovaren(SpisakKola s)
        {
            if (s == null || s.Kola.Count == 0) return null;
            if (s.Kola.Any(k => !k.Prazna && (k.NetoKg ?? 0) > 0) || (s.UkupnoNetoKg ?? 0) > 0 && !s.Kola.All(k => k.Prazna)) return true;
            if (s.Kola.All(k => k.Prazna) || s.Kola.Any(k => k.TaraKg > 0) && s.Kola.All(k => (k.NetoKg ?? 0) == 0)) return false;
            return null;
        }

        private (int id, int? jobId)? TeretnicaIstihKola(List<string> kola, bool samoSaPoslom, bool? natovaren = null)
        {
            if (kola.Count == 0) return null;
            var brojevi = kola.Select(BrojKolaUic.ZaTeretnicu).ToList();
            var parametri = new List<object>();
            var imena = new List<string>();
            for (int i = 0; i < brojevi.Count && i < 200; i++) { imena.Add("@k" + i); parametri.Add("@k" + i); parametri.Add(brojevi[i]); }
            parametri.Add("@dana"); parametri.Add(DanaZaVezu);
            parametri.Add("@nat"); parametri.Add(natovaren.HasValue ? (object)(natovaren.Value ? 1 : 0) : DBNull.Value);
            var sql = @"SELECT TOP 1 t.ID, t.JobID, COUNT(*) AS n, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice = t.ID) AS ukupno
FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
WHERE s.BrojKola IN (" + string.Join(", ", imena) + ") AND t.Kreirano >= DATEADD(day, -@dana, SYSDATETIME()) AND ISNULL(t.Zamenjena, 0) = 0" + Iz("t") + (samoSaPoslom ? " AND t.JobID IS NOT NULL" : "") + @"
  AND (@nat IS NULL OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke y WHERE y.BrojTeretnice = t.ID) OR
       (CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice = t.ID AND x.Neto > 0) THEN 1 ELSE 0 END) = @nat)
GROUP BY t.ID, t.JobID ORDER BY COUNT(*) DESC, t.ID DESC";
            using (var cmd = Komanda(sql, parametri.ToArray()))
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return null;
                var n = r.GetInt32(2); var ukupno = r.GetInt32(3);
                if (n < 0.6 * Math.Min(brojevi.Count, Math.Max(1, ukupno))) return null;
                return (r.GetInt32(0), r.IsDBNull(1) ? (int?)null : r.GetInt32(1));
            }
        }

        // ------------------------------------------------------------------------------------------- teretnica

        internal sealed class StavkaVrednosti
        {
            public int Rb; public string BrojKola = ""; public string Serija; public decimal Osovine; public decimal? Duzina; public decimal Tara; public decimal Neto;
            public string Vrnp; public string Rid; public string Primedba;
            /// <summary>v3.3.11 (D1): list stavke (početna teretnica iz r18/r21) – nije kolona za poređenje.</summary>
            public int? DokumentId;
            public Dictionary<string, object> Kolone() => new Dictionary<string, object>
            {
                ["RB"] = Rb, ["Serija"] = Serija, ["BrojOsovina"] = Osovine, ["Duzina"] = Duzina, ["Tara"] = Tara, ["Neto"] = Neto, ["VRNP"] = Vrnp, ["RID"] = Rid, ["Primedba"] = Primedba,
            };
        }

        /// <summary>Stavke teretnice sa spiska (jedinice kao dbo.TeretnicaStavke: dužina u m, tara i neto u t – 19.990 / 59.757; bez podatka 0).</summary>
        /// <summary>
        /// v3.3.2 (A4, 2451: 10 i 11 osovina umesto 4): broj osovina sa spiska važi kada je 2–12 i (do 8, ili isti kao po UIC broju kola); inače iz broja kola
        /// (šifra vrste kola), a kada ni to nije poznato – vrednost sa spiska u opsegu 2–12 ili 0.
        /// </summary>
        internal static int OsovineStavke(int? saSpiska, string broj)
        {
            var uic = BrojKolaUic.Osovine(broj);
            if (saSpiska is int o && o >= 2 && o <= 12 && (o <= 8 || uic == 0 || o == uic)) return o;
            return uic > 0 ? uic : 0;
        }

        /// <summary>
        /// v3.8.4 (7284, GG047.xlsx: NHM 2806, 2815, 2808 i 2828 u jednom spisku, a sva kola dobila 2808): Excel sa bar dve različite robe daje NHM po kolima, kada je
        /// među njima i roba posla (kolona je zaista NHM) i kada je upisan za sva kola. Inače null. Čista funkcija.
        /// </summary>
        internal static Dictionary<string, string> NhmIzExcela(SpisakKola s, string izvor, string nhmPosla)
        {
            if (izvor != "excel" || s == null || s.Kola.Count < 2) return null;
            var p = s.Kola.GroupBy(k => BrojKolaUic.Cifre(k.Broj)).ToDictionary(g => g.Key, g => Poklapanje.Nhm4(g.First().Nhm ?? "") ?? "");
            if (p.Values.Any(x => !Regex.IsMatch(x, @"^\d{4}$") || x.StartsWith("992", StringComparison.Ordinal)) || p.Values.Distinct().Count() < 2) return null;
            return p.ContainsValue(Poklapanje.Nhm4(nhmPosla ?? "") ?? "") ? p : null;
        }

        internal static List<StavkaVrednosti> Stavke(SpisakKola s, string nhmPosla, Dictionary<string, string> nhmPoKolima = null)
        {
            var l = new List<StavkaVrednosti>();
            int rb = 0;
            foreach (var k in s.Kola.Where(x => BrojUpisiv(s, x.Broj)))
            {
                rb++;
                // v3.3.2 (A5, 2452/1: VRNP 3001 umesto 7302): VRNP stavke = NHM robe posla (grupe); NHM sa spiska samo kada posao nema NHM ili su kola prazna
                var nhmSp = k.Nhm.Length > 0 ? k.Nhm : s.NhmZaglavlje;
                var praznaSp = k.Prazna || nhmSp.StartsWith("9921") || nhmSp.StartsWith("9922");
                var nhm = Poklapanje.Nhm4(nhmPosla.Length > 0 && !(praznaSp && !nhmPosla.StartsWith("992")) ? nhmPosla : nhmSp.Length > 0 ? nhmSp : praznaSp ? "9922" : nhmPosla);   // v3.3.11 (B3, #151): prazna kola bez NHM-a – 9922, ne NHM natovarenog posla
                if (!praznaSp && nhmPoKolima != null && nhmPoKolima.TryGetValue(BrojKolaUic.Cifre(k.Broj), out var nhmLista)) nhm = nhmLista;   // v3.8.4 (C9, N109)
                var bruto = k.BrutoKg; var tara = k.TaraKg; var neto = k.NetoKg;
                if (neto == null && bruto.HasValue && tara.HasValue) neto = bruto - tara;
                if (neto < 0) { neto = null; tara = null; }   // v3.8.4 (A3, 5813 / UID 3919: OCR zamenio taru i bruto – neto −7,65 t): bruto manji od tare nije masa
                // v2.9.1: prazna kola (9921/9922) sa jednom masom na spisku – to je tara kola
                if ((k.Prazna || nhm.StartsWith("9921") || nhm.StartsWith("9922")) && tara == null && neto > 0) { tara = neto; neto = 0; }
                // v3.8.4 (C4, N129 – posao 10204: 31 Zaes kao roba, NHM 8606): na sopstvenim točkovima je sopstvena masa kola masa robe – neto = masa vozila, tara 0
                if (Regex.IsMatch(nhm, "^860[1-6]") && !(neto > 0) && tara > 0) { neto = tara; tara = 0; }
                var serija = k.Serija.Length > 0 ? k.Serija : BrojKolaUic.Slovo(k.Broj);
                l.Add(new StavkaVrednosti
                {
                    // v3.3.2 (A2): RB = 1…N redom glavnog spiska; (A4) osovine van 2–12 su greška čitanja – iz broja kola
                    Rb = rb, BrojKola = BrojKolaUic.ZaTeretnicu(k.Broj), Serija = serija.Length == 0 ? null : serija,
                    Osovine = OsovineStavke(k.Osovine, k.Broj), Duzina = k.DuzinaM.HasValue ? Math.Round((decimal)k.DuzinaM.Value, 3) : (decimal?)null,
                    Tara = Math.Round((decimal)(tara ?? 0) / 1000m, 3), Neto = Math.Round((decimal)(neto ?? 0) / 1000m, 3), Vrnp = nhm.Length == 0 ? null : nhm,
                    Rid = k.KemlerUn.Length > 0 ? k.KemlerUn : null, Primedba = k.Napomena.Length > 0 ? k.Napomena : null, DokumentId = k.DokumentId,
                });
            }
            return l;
        }

        private string KljucSpiska(SpisakKola s, Dokument d, MailZaUpis m)
        {
            var r62 = R62Kljuc(s.R62);
            if (r62 != null) return r62;
            var voz = BrojVozaSpiska(s, d, m);
            if (voz.Length > 0) return "voz:" + voz;
            // v2.9.2: ista kola prazna i natovarena su dva spiska (exLDC7 prazan → LDC8 natovaren)
            var stanjeKola = StanjeSpiska(s) == true ? "|n" : StanjeSpiska(s) == false ? "|p" : "";
            return "kola:" + Prilog.Sha256(Encoding.UTF8.GetBytes(string.Join(",", s.Kola.Select(k => k.Broj).OrderBy(x => x, StringComparer.Ordinal)))).Substring(0, 16) + stanjeKola;
        }

        /// <summary>
        /// v3.3.6 (L3.2, UID 2261 → 2271: teretnica 3388 oduzeta poslu 2612 i prebačena na nov posao 3493): teretnica se sa posla prebacuje samo kada
        /// taj posao nema sopstveni tovarni list (CIM/CUV) i nije u najavi – inače ostaje gde jeste, a neslaganje ide u INTERNO.
        /// </summary>
        private bool TeretnicaOstajeNaPoslu(int stariJob, int noviJob, int tid, IshodUpisa ishod)
        {
            var imaList = Skalar("SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV')", "@j", stariJob) is int n && n > 0;
            var najava = Skalar("SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @j AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)", "@j", stariJob) is int z && z > 0;
            if (!imaList && !najava) return false;
            // v3.3.9 (#144, V6, UID 3002 → teretnica 4515 voza 291 na poslu 3488 jednih kola Vrbas → Sl. Brod): teretnica pripada poslu čiji tovarni list nosi ta kola –
            // stari posao ima svoj list, ali nijedan njegov list ne nosi kola teretnice (0 istih, a broj kola listova je mnogo manji), dok listovi novog posla nose
            // ta kola (≥ 80 % istih ili isti broj kola, ili isti broj voza kao spisak) – teretnica se premešta, uz INTERNO
            if (!najava && TeretnicaPripadaNovom(stariJob, noviJob, tid) is string zasto)
            {
                ishod.Interno.Add("Teretnica " + tid + " premeštena sa posla " + stariJob + " na posao " + noviJob + ": " + zasto + " (pravilo #144 – teretnica pripada poslu čiji tovarni list nosi ta kola); proveriti posao " + stariJob + ".");
                return false;
            }
            ishod.Interno.Add("Teretnica " + tid + " pripada poslu " + stariJob + (najava ? " (u najavi)" : " (ima svoj tovarni list)") + ", a spisak istih kola je stigao uz list posla "
                + noviJob + " – teretnica se ne prebacuje; proveriti da li su " + stariJob + " i " + noviJob + " isti posao (v3.3.6 L3).");
            return true;
        }

        /// <summary>
        /// v3.3.9 (B1, #136): jedina aktivna teretnica grupe posla koju drugi spisak istog voza dopunjuje – grupa maila je poznata, teretnica grupe je tačno jedna,
        /// nijedna kola novog spiska nisu u njoj, teretnica nije početna (r18/r21) i zbir kola ne prelazi broj kola grupe sa tovarnih listova. Inače tid = 0
        /// (kada bi grupa dobila drugu aktivnu teretnicu – INTERNO).
        /// </summary>
        private (int tid, int grupa, string opis) DrugiSpisakIstogVoza(int jobId, List<string> kolaNove, IshodUpisa ishod)
        {
            if (kolaNove == null || kolaNove.Count == 0 || !smerMaila.TryGetValue(jobId, out var g) || g < 1 || g > 2) return (0, 0, null);
            // teretnica prvog spiska istog maila još nema grupu (grupa se upisuje posle svih spiskova – PosaoIzTeretnice)
            var t = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0 AND ISNULL(Grupa, @g) = @g", "@j", jobId, "@g", (byte)g).Select(int.Parse).ToList();
            if (t.Count != 1) return (0, 0, null);
            var kolaT = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t[0]).Select(BrojKolaUic.Cifre).ToList();
            var bk = Skalar("SELECT BrojKola" + g + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) is int b ? b : (int?)null;
            var izvor = Skalar("SELECT TOP 1 d.ImeFajla FROM planiranje.tmpTeretnica x JOIN planiranje.tmpDokument d ON d.ID = x.DokumentID WHERE x.ID = @t", "@t", t[0]) as string;
            var r18 = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Napomena LIKE N'%r18%'", "@t", t[0]) != null;
            var odluka = OdlukaDrugogSpiska(kolaT, kolaNove, bk, r18, ListovaGrupe(jobId, g));
            if (odluka == null)
            {
                if (kolaT.Count > 0 && !kolaNove.Intersect(kolaT).Any() && !r18)
                    ishod.Interno.Add("Posao " + jobId + ", grupa " + g + ": drugi spisak (" + kolaNove.Count + " kola) nije dopisan u teretnicu " + t[0] + " (" + kolaT.Count + " kola) – broj kola grupe "
                                      + (bk?.ToString() ?? "nije poznat") + "; grupa bi imala dve aktivne teretnice – proveriti (pravilo #136: jedna teretnica grupe).");
                return (0, 0, null);
            }
            return (t[0], g, odluka + (izvor != null ? "; prvi spisak „" + izvor + "“" : ""));
        }

        /// <summary>v3.8.3 (B12): broj različitih tovarnih listova grupe posla (zapisi TL).</summary>
        private int ListovaGrupe(int jobId, int g) => ZapisiTl(jobId).Values.Count(z => z.GrupaPosla == g);

        /// <summary>v3.3.9 (B1, #136): čista odluka – drugi spisak istog voza dopunjuje teretnicu (opis) ili ne (null).</summary>
        internal static string OdlukaDrugogSpiska(List<string> kolaTeretnice, List<string> kolaSpiska, int? brojKolaGrupe, bool pocetnaIzR18, int listovaGrupe = 0)
        {
            if (pocetnaIzR18 || kolaTeretnice.Count == 0 || kolaSpiska.Count == 0) return null;
            if (kolaSpiska.Intersect(kolaTeretnice).Any()) return null;   // ista kola – nova verzija spiska, ne drugi deo
            // v3.8.3 (B12, UID 5178: 17 + 16 kola, r18 bez broja kola; B1, 5133: listovi 13 + 13, spiskovi 15 + 15): grupa ima dva ili više tovarnih listova –
            // spiskovi različitih kola su njihovi delovi i kada broj kola grupe nije pročitan ili je manji od spiskova
            if (listovaGrupe >= 2 && kolaTeretnice.Count + kolaSpiska.Count is var zbir && zbir <= MaxKolaVoza
                && (!brojKolaGrupe.HasValue || kolaTeretnice.Count < brojKolaGrupe.Value && zbir <= 1.25 * brojKolaGrupe.Value))
                return "drugi spisak istog voza i grupe (" + listovaGrupe + " tovarna lista, pravilo #136): teretnica " + kolaTeretnice.Count + " + " + kolaSpiska.Count + " kola";
            if (!brojKolaGrupe.HasValue || kolaTeretnice.Count + kolaSpiska.Count > brojKolaGrupe.Value) return null;
            return "drugi spisak istog voza i grupe (pravilo #136): teretnica " + kolaTeretnice.Count + " + " + kolaSpiska.Count + " kola ≤ " + brojKolaGrupe + " kola grupe";
        }

        /// <summary>v3.3.9 (B1, #136): uputna sa spiska upisuje se na stavke tih kola i čuva (istorija „uputna sa spiska“ – StaniceTeretnice je ne prepisuje).</summary>
        private void UputnaPoKolima(int jobId, int tid, IEnumerable<string> brojeviKola, int uputna, int? dokId)
        {
            foreach (var k in brojeviKola.Distinct())
            {
                var staro = Skalar("SELECT TOP 1 Uputna FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND BrojKola = @k", "@t", tid, "@k", k);
                if (staro == null) continue;
                if (staro is int si && si == uputna && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Kolona = 'Uputna' AND Napomena = @n", "@t", tid, "@n", UputnaSaSpiska + k) != null) continue;
                // v3.7.0 (APP): ručno izmenjena uputna stavke ostaje
                if (RucnoIzmenjenaPoljaStavki(tid, jobId).Contains(BrojKolaUic.Cifre(k) + "|Uputna")) continue;
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET Uputna = @u, Uvozna = @u WHERE BrojTeretnice = @t AND BrojKola = @k", "@u", uputna, "@t", tid, "@k", k);
                Istorija(jobId, tid, "Uputna", staro is DBNull ? null : Convert.ToString(staro, CultureInfo.InvariantCulture), uputna.ToString(CultureInfo.InvariantCulture), dokId, "SPISAK_KOLA", UputnaSaSpiska + k);
            }
        }

        internal const string UputnaSaSpiska = "uputna sa spiska: ";

        /// <summary>
        /// v3.7.0 (N52): puna oznaka voza novog spiska (ime fajla, zaglavlje spiska, naslov maila) i postojeće teretnice (ime njenog dokumenta, referenca) su istog broja,
        /// a suprotnog smera („010BARNIS26“ / „010NISBAR26“) – razlog, inače null.
        /// </summary>
        private string SuprotanSmerSpiska(int tid, SpisakKola s, Dokument d, MailZaUpis m)
        {
            // code-review 3.7.0: naslov samo kada fajl i spisak nemaju oznaku; oznake oba smera u istom izvoru – ništa se ne zaključuje
            var nova = OznakeSpiska(System.IO.Path.GetFileNameWithoutExtension(d?.Fajl ?? ""), s?.BrojVoza);
            if (nova.Count == 0) nova = OznakeSpiska(m?.Naslov);
            if (nova.Count == 0 || SuprotanSmerOznaka(nova, nova) != null) return null;
            var t = Red("SELECT t.Referenca, d.ImeFajla FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", tid);
            if (t == null) return null;
            var stara = OznakeSpiska(System.IO.Path.GetFileNameWithoutExtension(t.TryGetValue("ImeFajla", out var f) ? f as string ?? "" : ""), t.TryGetValue("Referenca", out var r) ? r as string : null, null);
            return SuprotanSmerOznaka(nova, stara);
        }

        /// <summary>v3.7.0 (N51): naslov maila kaže da je prilog primer / uzorak lista („PRIMER ID 241940“, „sample CIM“, „Muster“) – reč koja je to rekla, inače null.</summary>
        internal static string PrimerMaila(string naslov)
        {
            var mm = Regex.Match(naslov ?? "", @"(?i)(?<![\p{L}\d])(primer|primjer|uzorak|sample|example|muster|beispiel|przyk[łl]ad|wz[óo]r)(?![\p{L}])");
            return mm.Success ? mm.Value : null;
        }

        /// <summary>v3.7.0 (N52): pune oznake voza iz teksta (bez praznih).</summary>
        internal static List<string> OznakeSpiska(params string[] tekstovi) =>
            tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)).Select(PosaoIzDokumenata.OznakaVozaIzTeksta).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

        /// <summary>v3.7.0 (N52): čista funkcija – ima li par oznaka istog broja i suprotnog smera (test V370B).</summary>
        internal static string SuprotanSmerOznaka(List<string> nova, List<string> stara)
        {
            foreach (var a in nova) foreach (var b in stara)
                if (SuprotanSmerOznake(a, b)) return "oznaka voza " + a + " je suprotnog smera od " + b;
            return null;
        }

        /// <summary>v3.7.0 (N54, R4): poruka posle poređenja spiska sa postojećom teretnicom – „nova verzija“ samo kada je bilo izmena (tada se i Verzija povećava).</summary>
        internal static string PorukaSpiskaTeretnice(string fajl, int tid, int kola, int izmena) =>
            izmena > 0 ? "spisak „" + fajl + "“ je nova verzija teretnice " + tid + " (" + kola + " kola, izmena " + izmena + ")"
                       : "spisak „" + fajl + "“: isti spisak – bez izmene (teretnica " + tid + ", " + kola + " kola; verzija se ne menja)";

        /// <summary>
        /// v3.7.0 (A7, odluka 21.12. – „teretnica treba da kaze koji vagon ide u koju stanicu“): voz sa listovima za više uputnih stanica – kola svakog lista dobijaju
        /// uputnu svog lista u aktivnoj teretnici grupe 1 posla (isti zapis kao „uputna sa spiska“, StaniceTeretnice je ne prepisuje).
        /// </summary>
        private void UputnePoListovima(VozListova voz, int jobId, IshodUpisa ishod)
        {
            var uputne = voz.Listovi.Where(l => l.Uputna.HasValue && l.P.Kola.Count > 0).GroupBy(l => l.Uputna.Value).ToList();
            if (uputne.Count < 2 || VecinskaStanica2(voz.Listovi).razlog == null) return;
            var t0 = Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Grupa, 1) = 1" + (ImaZamenjena() ? " AND ISNULL(Zamenjena, 0) = 0" : "") + " ORDER BY ID DESC", "@j", jobId);
            if (t0 == null) { ishod.Interno.Add("Posao " + jobId + ": voz za više stanica – teretnica grupe 1 nije upisana, uputna po kolima nije zapisana; proveriti."); return; }
            var tid = Convert.ToInt32(t0);
            var naStavci = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).GroupBy(BrojKolaUic.Cifre).ToDictionary(g => g.Key, g => g.First());
            var opis = new List<string>();
            foreach (var g in uputne)
            {
                var kola = g.SelectMany(l => l.P.Kola).Select(BrojKolaUic.Cifre).Distinct().Where(naStavci.ContainsKey).Select(k => naStavci[k]).ToList();
                if (kola.Count == 0) continue;
                UputnaPoKolima(jobId, tid, kola, g.Key, g.First().DokId);
                opis.Add(MestoStanice(g.Key) + " " + kola.Count + " kola");
            }
            if (opis.Count > 1) ishod.Napomene.Add("posao " + jobId + ": uputna po stavkama teretnice " + tid + " – " + string.Join(", ", opis));
        }

        /// <summary>v3.3.11 (X6): INTERNO za događaje maila koji nisu vezani ni za jedan posao (bez kandidata): broj voza, pozicija ili ETA/ETD; null kada ih nema.</summary>
        /// v3.4.0 (A10, N22 – UID 3855): <paramref name="kandidatiPovratka"/> – predlog posla povratka istog šatla („posao 5105 (HER-SAD93, grupa 2 još ne postoji)“).
        internal static string NapomenaBezPosla(IEnumerable<Radionica.Dogadjaj> dogadjaji, IEnumerable<string> kandidatiPovratka = null)
        {
            var l = (dogadjaji ?? Enumerable.Empty<Radionica.Dogadjaj>()).ToList();
            var vozovi = l.Where(d => d.Tip == "BROJ_VOZA" && !string.IsNullOrEmpty(d.Vrednost)).Select(d => d.Vrednost).Distinct().ToList();
            if (vozovi.Count == 0 && !l.Any(d => d.Tip == "POZICIJA" || d.Tip == "ETA" || d.Tip == "ETD")) return null;
            var mesta = l.Where(d => !string.IsNullOrEmpty(d.MestoTekst)).Select(d => d.MestoTekst).Distinct().Take(3).ToList();
            var kp = (kandidatiPovratka ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            return "nema posla za " + (vozovi.Count > 0 ? "voz " + string.Join(", ", vozovi) : "događaje maila") + (mesta.Count > 0 ? " (" + string.Join(", ", mesta) + ")" : "")
                   + " – događaji nisu vezani ni za jedan posao" + (kp.Count > 0 ? "; kandidat: " + string.Join("; ", kp) + "? Proveriti ručno." : "; proveriti ručno.");
        }

        /// <summary>v3.4.0 (P1): razlog zašto teretnica drugog posla NIJE ranija verzija spiska ovog maila (drugi obrt / drugi smer / druga Stanica2), ili null.</summary>
        private string RazlogDrugogObrtaTeretnice(int tid, int stariJob, int noviJob, MailZaUpis m)
        {
            var grupa = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) is byte g ? (int?)g : null;
            int? smer = smerMaila.TryGetValue(noviJob, out var sm) && sm > 0 ? sm : (int?)null;
            DateTime? Dt(object v) => v is DateTime dt ? dt : (DateTime?)null;
            var prim = Dt(Skalar("SELECT MIN(d.Primljeno) FROM planiranje.tmpDokument d JOIN planiranje.tmpTeretnica t ON t.ID = @t WHERE d.TeretnicaID = t.ID OR d.ID = t.DokumentID", "@t", tid));
            var s2s = Skalar("SELECT Stanica2ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", stariJob) is int a ? (int?)a : null;
            var s2n = Skalar("SELECT Stanica2ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", noviJob) is int b ? (int?)b : null;
            // v3.4.0 (code-review): „druga Stanica2“ važi samo kada teretnica nije dokazano posao maila (#144: listovi novog posla nose njena kola, a stari ne) –
            // spisak ranije vezan za pogrešan posao (v2.9.2) i dalje prelazi na posao svog CIM-a; grupa i raniji obrt važe uvek
            var pripadaNovom = TeretnicaPripadaNovom(stariJob, noviJob, tid) != null;
            return OdlukaDrugogObrtaTeretnice(grupa, smer, prim, m?.Primljeno ?? DateTime.Now, pripadaNovom ? null : s2s, s2n);
        }

        /// <summary>
        /// v3.4.0 (P1, čista odluka): teretnica sa drugog posla se ne premešta na posao maila kada je (a) druge grupe nego smer maila, (b) iz ranijeg obrta
        /// (spisak primljen više od 4 dana pre ovog maila – dolazak posle odlaska je sledeći obrt, 1.12. 12:50 / #11) ili (c) poslovi imaju različitu Stanica2
        /// (Bor 55 = Bor teretna 56). null = nema prepreke.
        /// </summary>
        internal static string OdlukaDrugogObrtaTeretnice(int? grupaTeretnice, int? smerMaila, DateTime? primljenSpisak, DateTime primljeno, int? stanica2Stari, int? stanica2Novi)
        {
            if (grupaTeretnice.HasValue && grupaTeretnice > 0 && smerMaila.HasValue && grupaTeretnice != smerMaila)
                return "teretnica je grupa " + grupaTeretnice + ", a listovi ovog maila su grupa " + smerMaila;
            if (SpisakRanijegObrta(primljenSpisak, primljeno))
                return "spisak je iz ranijeg obrta (primljen " + primljenSpisak.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ")";
            Func<int?, int?> cvor = x => x == 55 ? 56 : x;
            if (stanica2Stari.HasValue && stanica2Novi.HasValue && cvor(stanica2Stari) != cvor(stanica2Novi))
                return "druga Stanica2 (" + stanica2Stari + " ≠ " + stanica2Novi + ")";
            return null;
        }

        /// <summary>v3.3.9 (#144): razlog premeštanja teretnice sa starog na novi posao, ili null (ostaje).</summary>
        private string TeretnicaPripadaNovom(int stariJob, int noviJob, int tid)
        {
            var grupa = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) is byte g ? (int)g : 0;
            var kljucT = Skalar("SELECT KljucSpiska FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) as string ?? "";
            var kolaT = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
            var stari = ZapisiTl(stariJob).Values.Where(z => grupa == 0 || z.GrupaPosla == grupa).ToList();
            var novi = ZapisiTl(noviJob).Values.ToList();
            return OdlukaPremestanjaTeretnice(kolaT, kljucT, stari, novi, Skalar("SELECT Referenca FROM planiranje.tmpJobs WHERE ID = @j", "@j", noviJob) as string);
        }

        /// <summary>v3.3.9 (#144): čista odluka – vidi <see cref="TeretnicaPripadaNovom"/>.</summary>
        internal static string OdlukaPremestanjaTeretnice(List<string> kolaT, string kljucSpiska, List<ZapisTl> stari, List<ZapisTl> novi, string referencaNovog)
        {
            if (kolaT == null || kolaT.Count < 2) return null;
            var kolaStari = new HashSet<string>(stari.SelectMany(z => z.Kola));
            var bkStari = stari.Sum(z => Math.Max(z.BrojKola, z.Kola.Count));
            if (kolaT.Any(kolaStari.Contains) || bkStari >= 0.8 * kolaT.Count) return null;
            var kolaNovi = new HashSet<string>(novi.SelectMany(z => z.Kola));
            var bkNovi = novi.Count == 0 ? 0 : novi.Max(z => Math.Max(z.BrojKola, z.Kola.Count));
            if (kolaT.Count(kolaNovi.Contains) >= 0.8 * kolaT.Count) return "listovi posla " + "nose " + kolaT.Count(kolaNovi.Contains) + " od " + kolaT.Count + " kola teretnice, a listovi starog posla " + bkStari + " kola i nijedno od njih";
            // v3.4.0 (P1, 4934: CIM bez pročitanih brojeva kola = „0 kola“): nepoznat broj kola starog lista nije dokaz da teretnica nije njegova
            if (bkStari == 0) return null;
            if (bkNovi > 1 && Math.Abs(bkNovi - kolaT.Count) <= Math.Max(1, 0.1 * kolaT.Count)) return "list novog posla navodi " + bkNovi + " kola (teretnica " + kolaT.Count + "), a listovi starog posla " + bkStari + " kola i nijedno od kola teretnice";
            var vozT = kljucSpiska.StartsWith("voz:", StringComparison.Ordinal) ? NormOznaka(kljucSpiska.Substring(4).Split('#')[0]) : "";
            var vozN = NormOznaka(ExcelCitac.BrojVozaIzReference(referencaNovog ?? ""));
            if (vozT.Length > 0 && vozN.Length > 0 && (vozT == vozN || vozT.TrimEnd('E', 'F') == vozN.TrimEnd('E', 'F'))) return "spisak voza " + vozT + " = voz novog posla, a listovi starog posla nose " + bkStari + " kola i nijedno od kola teretnice";
            return null;
        }

        /// <summary>
        /// Teretnica za spisak (tačka 4.3): nova, ili nova verzija istog spiska (isti ključ ili ista kola u poslednjih 10 dana) – dodata kola
        /// se dodaju, uklonjena brišu, izmenjene vrednosti menjaju; sve u istoriju.
        /// </summary>
        private int UpisiTeretnicu(SpisakKola s, Dokument d, int? jobId, int? dokId, MailZaUpis m, IshodUpisa ishod)
        {
            // v3.3.13 (APP1): kola koja je korisnik ručno obrisao iz teretnice posla (istorija RUCNO „ručno obrisana kola X“) agent ne vraća – samo INTERNO
            if (jobId.HasValue && s.Kola.Count > 0)
            {
                var obrisana = new HashSet<string>(Kolona("SELECT Napomena FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'RUCNO' AND Napomena LIKE @n", "@j", jobId.Value, "@n", Saobracaj.Common.TmpTeretnicaRucno.OznakaObrisana + "%")
                    .Select(KoloRucnoObrisano).Where(x => x != null));
                // code-review 3.3.13: kolo koje je i dalje u aktivnoj teretnici posla nije obrisano (korisnik je obrisao samo dupli red) – ostaje na spisku
                if (obrisana.Count > 0)
                    obrisana.ExceptWith(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND s.BrojKola IS NOT NULL"
                                               + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : ""), "@j", jobId.Value).Select(BrojKolaUic.Cifre));
                var vracena = s.Kola.Where(k => obrisana.Contains(BrojKolaUic.Cifre(k.Broj))).ToList();
                if (vracena.Count > 0 && vracena.Count < s.Kola.Count)
                {
                    s.Kola.RemoveAll(k => vracena.Contains(k));
                    ishod.Interno.Add("Posao " + jobId + ": spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ ima kola " + string.Join(", ", vracena.Select(k => k.Broj))
                                      + " koja je korisnik ručno obrisao iz teretnice – nisu vraćena (ručna izmena ima prednost); proveriti.");
                }
            }
            var kljuc = KljucSpiska(s, d, m);
            var nhmPosla = jobId.HasValue ? NhmZaKola(jobId.Value, s.Kola.Select(k => k.Broj)) : "";
            // v3.3.2 (G2, 2452/2: 20,9 m iz istorije umesto 19,9 m): dužina istih kola sa spiska (tekst) druge teretnice istog posla ima prednost nad istorijom
            if (jobId.HasValue) DuzineIzTeretnicePosla(s, jobId.Value);
            DopuniDuzine(s);
            var nove = Stavke(s, nhmPosla, NhmIzExcela(s, d?.Izvor, nhmPosla) ?? (jobId.HasValue ? NhmPoKolima(jobId.Value, s.Kola.Select(k => k.Broj)) : null));
            // v3.3.2 (J3): invarijante pre upisa teretnice – RB jedinstven 1…N, svi brojevi kola sa ispravnom kontrolnom cifrom, osovine 2–12
            foreach (var x in InvarijanteTeretnice(nove).Where(x => s.KakoPise.Count == 0 || !x.StartsWith("broj kola bez", StringComparison.Ordinal))) ishod.Interno.Add("Teretnica (" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "): " + x + " – invarijanta, proveriti.");
            // v3.3.9 (R-L380, zlatni skup 11.12. GG058: teretnica 4649 voza 46960 bez stavki – kola premeštena spajanjem dva spiska (#136) – bila je „stara verzija“
            // spiska GG058): teretnica bez stavki nikad nije stara verzija po ključu
            var postoji = Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica t0 WHERE KljucSpiska LIKE @k + '#%' AND Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz()
                                 + " AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s0 WHERE s0.BrojTeretnice = t0.ID) ORDER BY ID DESC", "@k", kljuc, "@dana", DanaZaVezu);
            int? tid = postoji == null ? (int?)null : Convert.ToInt32(postoji);
            var tidPoKljucu = tid;
            // v3.3.0 (F6, UID 1631: „voz 46960“ na GG055 i GG057 – teretnica 1580 Lukavca (posao 1734, 25.11.) preuzeta i dvaput prepisana): isti ključ
            // spiska bez r62 (broj voza, kola) je nova verzija istog spiska samo kada su kola većinom ista – inače je to drugi spisak (nova teretnica)
            if (tid != null && !kljuc.StartsWith("r62:", StringComparison.Ordinal))
            {
                var stara = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid.Value).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
                var nova = s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12).Distinct().ToList();
                if (stara.Count > 0 && nova.Count > 0 && UdeoIstihKola(stara, nova) < 0.5)
                {
                    ishod.Napomene.Add("spisak „" + d.Fajl + "“ ima isti ključ (" + kljuc + ") kao teretnica " + tid + ", ali druga kola – nova teretnica (ne prepisuje se)");
                    tid = null;
                }
            }
            // v3.7.0 (N52, UID 4420 „CIT23 010BARNIS26.xlsx“ → nova verzija teretnice 7611 posla 6705 voza 010NISBAR26): ključ „voz:010“ ne razlikuje smer –
            // spisak čija je puna oznaka voza suprotnog smera (dolazak posle odlaska istih kola = sledeći obrt, #11) nije nova verzija, nego nova teretnica
            if (tid != null && SuprotanSmerSpiska(tid.Value, s, d, m) is string suprotan)
            {
                ishod.Interno.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ ima isti ključ (" + kljuc + ") kao teretnica " + tid + ", ali " + suprotan + " – nova teretnica (sledeći obrt), ne nova verzija (N52)");
                tid = null;
            }
            // v2.9.2: teretnica istog spiska vezana za drugi posao, a u ovom mailu je tovarni list tog voza – teretnica prelazi na posao maila
            if (tid != null && jobId.HasValue && (posloviMailaZaSpisak?.Contains(jobId.Value) ?? false)
                && Skalar("SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid.Value) is int stariJob0 && stariJob0 != jobId.Value
                && RazlogDrugogObrtaTeretnice(tid.Value, stariJob0, jobId.Value, m) is string drugiObrtT)
            {
                // v3.4.0 (P1, UID 3876 → 6705: teretnica 4918 voza 009NISBAR26 (odlazak iz Niša 11.12., posao 4934) prebačena kao grupa 2 na dolazak 009BARNIS26
                // 16.12.): dolazak istih kola posle odlaska je početak sledećeg obrta (1.12. 12:50, #11) – teretnica ranijeg obrta ostaje na svom poslu, spisak ovog
                // maila je nova teretnica
                ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“: teretnica " + tid + " istih kola pripada poslu " + stariJob0 + " – " + drugiObrtT + "; ne premešta se, nova teretnica");
                tid = null;
            }
            if (tid != null && jobId.HasValue && (posloviMailaZaSpisak?.Contains(jobId.Value) ?? false)
                && Skalar("SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid.Value) is int stariJob && stariJob != jobId.Value)
            {
              if (TeretnicaOstajeNaPoslu(stariJob, jobId.Value, tid.Value, ishod)) jobId = stariJob;   // v3.3.6 (L3.2): teretnica i dokumenti ostaju na svom poslu
              else
              {
                Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @j WHERE ID = @t", "@j", jobId.Value, "@t", tid.Value);
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @j WHERE TeretnicaID = @t AND JobID = @s", "@j", jobId.Value, "@t", tid.Value, "@s", stariJob);
                Istorija(jobId, tid, null, null, null, dokId, "SPISAK_KOLA", "teretnica prebačena sa posla " + stariJob + " (tovarni list voza je u ovom mailu)");
                ishod.Napomene.Add("teretnica " + tid + " prebačena sa posla " + stariJob + " na posao " + jobId);
              }
            }
            if (tid == null && TeretnicaIstihKola(s.Kola.Select(k => k.Broj).ToList(), false, StanjeSpiska(s)) is var tk && tk != null && (jobId == null || tk.Value.jobId == null || tk.Value.jobId == jobId)) tid = tk.Value.id;
            // v3.3.6 (E2 / R-L279, GG055 + GG057, UID 1112 → 1631: teretnica iz „ZAHTEV ZA OM BROJ I ODGOVOR NA ZAHTEV … .xlsx“ bez posla bila je „stara verzija“ za
            // GG057 – GG057 „nepotpun (15 od 29)“, zahtev vezan za posao, tara 321,95 umesto 644,39): teretnica zahteva za OM nikad nije osnova za pravi spisak –
            // pravi spisak je nova teretnica, a zahtev ostaje bez posla (samo dopuna kada pravi spisak već postoji – obrnuti smer, SamoDopunaSpiska)
            if (tid != null && !JeZahtevZaOm(m?.Naslov) && !JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(d?.Fajl ?? "")) && TeretnicaZahtevaZaOm(tid.Value))
            {
                ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“: teretnica " + tid + " istih kola je zahtev za OM broj – nije stara verzija spiska, nova teretnica (v3.3.6 E2)");
                tid = null;
            }
            // v3.3.4 (B5, UID 1764 → 1766: isti 10 kola u dolasku i odlasku): spisak iz maila čiji su listovi grupa 2 (odlazak), a postojeća teretnica istih kola je
            // grupa 1 istog posla (dolazak) – to je spisak odlaska (nova teretnica grupe 2), ne nova verzija spiska dolaska; isto i obrnuto
            if (tid != null && jobId.HasValue && smerMaila.TryGetValue(jobId.Value, out var smM) && smM > 0
                && Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t AND JobID = @j", "@t", tid.Value, "@j", jobId.Value) is byte gT && gT != smM)
            {
                ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ pripada grupi " + smM + " (listovi ovog maila), a teretnica " + tid + " istih kola je grupa " + gT + " – nova teretnica");
                tid = null;
            }
            // v3.8.2 (B16, UID 4847 → 4835): isto kada mail nema list, a smer je jasan sa samog spiska (Rimski Šančevi → Poggio Rusco nije nova verzija dolaska)
            if (tid != null && jobId.HasValue && !(smerMaila.TryGetValue(jobId.Value, out var smM2) && smM2 > 0) && SmerSpiska(s) is int smS && smS > 0
                && Skalar("SELECT t.Grupa FROM planiranje.tmpTeretnica t JOIN planiranje.tmpJobs j ON j.ID = t.JobID WHERE t.ID = @t AND t.JobID = @j AND (@o = 1 OR ISNULL(j.VrstaPosla, '') NOT IN ('TRANZIT', 'DOMACI'))", "@t", tid.Value, "@j", jobId.Value, "@o", OdlazakIzStanice2(jobId.Value, s) ? 1 : 0) is byte gT2 && gT2 != smS)
            {
                ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ je " + (smS == 2 ? "odlazak" : "dolazak") + " (stanice spiska), a teretnica " + tid + " istih kola je grupa " + gT2 + " – nova teretnica");
                tid = null;
            }
            var napomena = N(System.IO.Path.GetFileName(d?.Fajl ?? "") + (d?.Strane.Count > 0 ? ", str. " + (d.Strane.Count == 1 ? d.Strane[0].ToString() : d.Strane.Min() + "–" + d.Strane.Max()) : ""), 512);
            var brojTer = s.R62.Broj.Length > 0 ? N(string.Join(" ", new[] { s.R62.Zemlja, s.R62.Stanica, s.R62.Preduzece, s.R62.Broj }.Where(x => !string.IsNullOrEmpty(x))), 100) : (object)DBNull.Value;
            // v3.3.6 (K6.1, teretnica 3374 „RE: Status najave“): opšti naslov maila (bez cifre, „Status najave“, „Dokumentacija“…) nije referenca teretnice
            var referenca = BrojVozaSpiska(s, d, m) is var v && v.Length > 0 ? N("voz " + v, 100)
                : NaslovKaoReferenca(m.Naslov) is string nr ? N(nr, 100) : (object)DBNull.Value;
            // v3.3.9 (B1, #136, odluka 10.12. 09:02 i 13:27 – 3698 GG060 Sindos + GG061 Thriasio, 4540/4541 GG058 + GG059): drugi spisak (CIT 23) istog voza i iste
            // grupe posla, sa drugim kolima, dopunjuje jedinu aktivnu teretnicu grupe (jedna teretnica od 30 kola) – uputna se upisuje po kolima sa svog spiska
            if (tid == null && jobId.HasValue && !JeZahtevZaOm(m?.Naslov) && !JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(d?.Fajl ?? ""))
                && DrugiSpisakIstogVoza(jobId.Value, nove.Select(x => BrojKolaUic.Cifre(x.BrojKola)).ToList(), ishod) is var dsv && dsv.tid > 0)
            {
                var up0 = !string.IsNullOrWhiteSpace(s.UputnaTekst) && pk?.Stanica(s.UputnaTekst) is Pogodak upD && upD.Id.HasValue && upD.Pouzdanost >= 85 ? upD.Id : null;
                DopuniTeretnicuDelom(jobId.Value, dsv.grupa, dsv.tid, s, new List<int?> { dokId }, d?.Fajl, dsv.opis, ishod);
                if (up0.HasValue) UputnaPoKolima(jobId.Value, dsv.tid, nove.Select(x => x.BrojKola), up0.Value, dokId);
                StaniceTeretnice(jobId.Value, dsv.tid);
                return dsv.tid;
            }
            if (tid == null)
            {
                // v3.3.0 (F6): ključ spiska je jedinstven (UX_tmpTeretnica_KljucSpiska) – drugi spisak istog ključa istog dana (druga kola) dobija nastavak „#2“, „#3“…
                var ks = PodaciPosla.Skrati(kljuc, 180) + "#" + m.Primljeno.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                for (int n = 2; Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE KljucSpiska = @k" + Iz(), "@k", ks) != null && n < 50; n++)
                    ks = PodaciPosla.Skrati(kljuc, 180) + "#" + m.Primljeno.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "#" + n;
                tid = Convert.ToInt32(Skalar(@"INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, Prijemna, Predajna, Prevozna, Carinska, Korisnik, Napomena, rb, DokumentID, Verzija, KljucSpiska, KljucPosiljke, Referenca)
OUTPUT INSERTED.ID VALUES (@j, @b, 1, 0, 0, 0, @kor, @nap, 0, @d, 1, @ks, @kp, @ref)",
                    "@j", (object)jobId ?? DBNull.Value, "@b", brojTer, "@kor", Korisnik, "@nap", napomena, "@d", (object)dokId ?? DBNull.Value,
                    "@ks", N(ks, 200), "@kp", (object)R62Kljuc(s.R62) ?? DBNull.Value, "@ref", referenca));
                foreach (var st in nove) DodajStavku(tid.Value, st, dokId);
                Istorija(jobId, tid, null, null, nove.Count + " kola", dokId, "SPISAK_KOLA", "nova teretnica (" + napomena + ")" + OznakaPrioriteta(d));
                // v3.3.3 (A3): izostavljena kola (neispravna kontrolna cifra) – mesto i mase ostaju zapisani za ispravku iz kasnijeg izvora
                foreach (var iz in s.IzostavljenaKola) Istorija(jobId, tid, "BrojKola", iz.Broj, null, dokId, "SPISAK_KOLA", ZapisIzostavljenih(iz));
                ishod.Teretnica++; ishod.Stavki += nove.Count;
                if (jobId.HasValue)
                    ZabeleziPosleNajave(jobId.Value, smerMaila.TryGetValue(jobId.Value, out var smN) ? smN : 0,
                        "nova teretnica " + tid + " (" + nove.Count + " kola, „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“)");
            }
            else
            {
                var stare = new Dictionary<string, Dictionary<string, object>>();
                using (var cmd = Komanda("SELECT * FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid.Value))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) { var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < r.FieldCount; i++) red[r.GetName(i)] = r.GetValue(i); stare[(string)red["BrojKola"]] = red; }
                // v3.8.4 (K15): broj upisan „kako piše“ (neispravna kontrolna cifra) i ispravan broj istih kola sa drugog izvora su ista kola – važi ispravan, bez duplog reda
                foreach (var (los, dobar) in IstaKolaPoCifri(stare.Select(kv => (BrojKolaUic.Cifre(kv.Key), kv.Value["Tara"] as decimal?)), nove.Select(x => (BrojKolaUic.Cifre(x.BrojKola), (decimal?)x.Tara))))
                {
                    var kljucStari = stare.Keys.FirstOrDefault(x => BrojKolaUic.Cifre(x) == los);
                    if (kljucStari != null)
                    {
                        var red = stare[kljucStari];
                        var upisi = nove.First(x => BrojKolaUic.Cifre(x.BrojKola) == dobar).BrojKola;
                        Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET BrojKola = @b WHERE ID = @id", "@b", upisi, "@id", red["ID"]);
                        Istorija(jobId, tid, "BrojKola", kljucStari, upisi, dokId, "SPISAK_KOLA", "ispravan broj kola sa drugog spiska (kontrolna cifra)");
                        stare.Remove(kljucStari); red["BrojKola"] = upisi; stare[upisi] = red;
                    }
                    else
                    {
                        nove.First(x => BrojKolaUic.Cifre(x.BrojKola) == los).BrojKola = stare.Keys.First(x => BrojKolaUic.Cifre(x) == dobar);
                    }
                    ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ": " : "") + "broj kola " + BrojKolaUic.ZaTeretnicu(los) + " ne prolazi kontrolnu cifru, a drugi spisak istih kola ima " + BrojKolaUic.ZaTeretnicu(dobar) + " – važi taj broj.");
                }
                // v3.3.3 (A1, UID 1726 / teretnica 2154: 25 kola iz Excela zamenjena sa 14 kola iz OCR-a): postojeća teretnica se zamenjuje samo kada je nova
                // verzija bar jednako dobra – izvor istog ili višeg prioriteta, bar isto kola (osim nove verzije istog izvora i ključa) i zbir mase usklađen sa r25
                var prNovi = PrioritetSpiska(d);
                var (prStari, opisStarog) = PrioritetTeretnice(tid.Value, d);
                var istiIzvor = tidPoKljucu == tid && string.Equals(System.IO.Path.GetFileName(d?.Fajl ?? ""), opisStarog, StringComparison.OrdinalIgnoreCase);
                var (r25Nova, r25Stara) = SlaganjeSaR25(jobId, nove, stare.Values.ToList());
                var rucnoDodata = RucnoDodataKola(tid.Value);   // code-review 3.8.2: kola koja je dodao korisnik nova verzija spiska ne briše (granica 5)
                // v3.3.5 (C3, INDEKS 017/031 „ZAHTEV ZA OM BROJ ID 1741/1758“ → „nova verzija teretnice 1797, izmena 12“, tara obrisana): zahtev za OM broj
                // (RID zahtev infrastrukturi) i svaki spisak BEZ TARE, a postojeća teretnica ima taru, nisu nova verzija – samo popunjavaju prazna polja
                // istih kola (RID, neto…); tara, redosled i stavke ostaju
                var samoDopuna = SamoDopunaSpiska(m?.Naslov, d?.Fajl, nove.Select(x => x.Tara), stare.Values.Select(x => x.TryGetValue("Tara", out var tv) ? tv : null))
                                 // pregled koda 3.8.4: samo kada nov spisak nema kola kojih nema na teretnici – inače bi nova kola ostala neupisana (neto starih čuva NetoNijeProcitan)
                                 ?? (nove.Any(x => !stare.Keys.Any(k => BrojKolaUic.Cifre(k) == BrojKolaUic.Cifre(x.BrojKola))) ? null : BezNeta(s.Kola.Count > 0 && s.Kola.All(k => k.Prazna), nove.Select(x => x.Neto), stare.Values.Select(x => x.TryGetValue("Neto", out var nv0) ? nv0 : null)));   // v3.8.4 (A3)
                string zasto = samoDopuna;
                // v3.8.2 (B16, UID 3763 → 4818: isti fajl „Poggio Rusco-Odžaci from the train ex281“, 28 → 24 kola, zbir = Ukupno): kasniji potpun spisak sa manje kola
                // v3.8.4 (N110, 4835): kod praznih kola r25 ranijeg lista (28 kola) ne osporava kasniji, kraći spisak istog fajla čiji je zbir jednak redu Ukupno
                var skracen = samoDopuna == null && prNovi == prStari && (r25Nova != false || s.Kola.Count > 0 && s.Kola.All(k => k.Prazna)) && string.Equals(System.IO.Path.GetFileName(d?.Fajl ?? ""), opisStarog, StringComparison.OrdinalIgnoreCase)
                              && SkracenaNovaVerzija(s, nove.Select(x => BrojKolaUic.Cifre(x.BrojKola)), stare.Keys.Select(BrojKolaUic.Cifre).Where(x => !rucnoDodata.Contains(x)));
                if (skracen) skraceneTeretnice.Add(tid.Value);
                if (skracen)
                    ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ": " : "") + "nova verzija spiska „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ ima " + nove.Count + " umesto " + stare.Count
                                      + " kola (zbir odgovara redu Ukupno) – teretnica " + tid + " usklađena; kola kojih više nema: "
                                      + string.Join(", ", stare.Keys.Where(k => !nove.Any(n => BrojKolaUic.Cifre(n.BrojKola) == BrojKolaUic.Cifre(k))).Take(12)) + "; proveriti.");
                else if (samoDopuna != null || !NovaVerzijaBolja(prNovi, prStari, nove.Count, stare.Count, istiIzvor, r25Nova, r25Stara, out zasto))
                {
                    // v3.3.10 (B5, 3703: „reexport docs_11 wagons.pdf“ 599,90 t ↔ „OM 4608“ 492,55 t za ista 11 kola): razlika neta istih kola > 1 % → INTERNO sa obe vrednosti
                    var stariNeto = stare.GroupBy(kv => BrojKolaUic.Cifre(kv.Key)).ToDictionary(g => g.Key, g => g.First().Value.TryGetValue("Neto", out var nv) && nv is decimal dn ? dn : 0m);
                    if (RazlikaNetaSpiskova(nove.Select(x => (BrojKolaUic.Cifre(x.BrojKola), x.Neto)), stariNeto, System.IO.Path.GetFileName(d?.Fajl ?? ""), opisStarog) is string razNeto)
                        ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ": " : "") + razNeto);
                    var (dopunjeno, ispravljeno) = DopuniPostojecuTeretnicu(tid.Value, jobId, nove, stare, dokId, System.IO.Path.GetFileName(d?.Fajl ?? ""));
                    var ukupnoKola = stare.Count + ispravljeno;
                    if (jobId.HasValue && RedosledPoKpSpisku(jobId.Value, tid.Value, nove, d, dokId) is string redKp) ishod.Napomene.Add(redKp);
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ " + zasto + (nove.Count < ukupnoKola ? " (" + nove.Count + " od " + ukupnoKola + " kola)" : "")
                                      + " – zadržan spisak „" + opisStarog + "“ (teretnica " + tid + ", " + ukupnoKola + " kola); novi spisak je samo dopunio prazna polja (" + dopunjeno + ")"
                                      + (ispravljeno > 0 ? " i ispravio " + ispravljeno + " broj(a) kola po kontrolnoj cifri" : "") + ".");
                    Istorija(jobId, tid, null, null, null, dokId, "SPISAK_KOLA", PodaciPosla.Skrati("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ " + zasto + " – zadržane stavke spiska „" + opisStarog + "“; dopunjeno " + dopunjeno + ", ispravljeno " + ispravljeno, 400));
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = ISNULL(JobID, @j)" + (dopunjeno + ispravljeno > 0 ? ", Verzija = Verzija + 1, Izmenjeno = SYSDATETIME()" : "") + " WHERE ID = @t", "@j", (object)jobId ?? DBNull.Value, "@t", tid.Value);
                    zadrzaneTeretnice.Add(tid.Value);
                    // v3.6.0 (A17 N49/N41, UID 4184/4188 „Zahtev za OM“ → log „teretnica 1 (stavki 0)“ bez izmene): broji se samo stvarna izmena
                    if (dopunjeno + ispravljeno > 0) ishod.Teretnica++;
                    ishod.Stavki += dopunjeno + ispravljeno;
                    ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ nije zamenio teretnicu " + tid + " (" + zasto + ") – zadržan spisak „" + opisStarog + "“");
                    if (jobId.HasValue) { StaniceTeretnice(jobId.Value, tid.Value); DokumentiTeretniceNaPosao(tid.Value, jobId.Value); PoslednjiDokument(jobId.Value, dokId); }
                    // v3.3.6 (Q3, UID 2487 „Prijava RID-a Dimitrovgrad gr. – Prahovo“, ZAHTEV ZA OM BROJ): zahtev za OM popunjava prazne RIDBroj/OMBroj grupe posla
                    if (jobId.HasValue && (JeZahtevZaOm(m?.Naslov) || JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(d?.Fajl ?? ""))))
                        try { RidOmIzZahteva(jobId.Value, tid.Value, dokId, System.IO.Path.GetFileName(d?.Fajl ?? ""), ishod); }
                        catch (Exception ex) { ZabeleziIzuzetak(ex); ishod.Interno.Add("RID/OM iz zahteva za OM nije upisan na posao " + jobId + ": " + ex.Message); }
                    return tid.Value;
                }
                // v3.3.8 (B1.4): spisak (CIT 23) zamenjuje početnu teretnicu iz r18/r21 i potvrđuje je – razlike u kolima i masama u INTERNO
                if (prStari == PrioritetR18 && prNovi < PrioritetR18 && RazlikePocetne(stare, nove) is string razR18)
                    ishod.Interno.Add("Spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ zamenio je početnu teretnicu iz r18/r21 (teretnica " + tid + "): " + razR18 + " – proveriti.");
                else if (prStari == PrioritetR18 && prNovi < PrioritetR18)
                    ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ potvrdio početnu teretnicu iz r18/r21 (teretnica " + tid + ")");
                int izmena = 0;
                // prioritet izvora (odluka 14.11.): novija verzija spiska ima prednost nad starijom (dodata/uklonjena/izmenjena kola);
                // u istom mailu Excel ima prednost nad skenom (Spoji); OCR skena ne gazi popunjenu vrednost iz Excel-a
                bool Tabela(string f) => System.Text.RegularExpressions.Regex.IsMatch(f ?? "", @"(?i)\.(xlsx?|xlsm|xlsb|csv|docx?)$");
                var staraTabela = Tabela(Skalar("SELECT d.ImeFajla FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", tid.Value) as string);
                var ocr = d?.Izvor == "ocr";
                var zadrzano = 0;
                // v3.6.0 (A17 N48, UID 4156 – isti „CIT23 010NISBAR26.xlsx“ kao 4116 → „nova verzija teretnice 7611 (izmena 18)“, a samo je popunjen prazan VRNP):
                // ista kola, a izmene su samo popunjavanje praznih polja – primerak istog spiska, ne nova verzija (Verzija se ne povećava)
                var samoPrazno = true;
                // v3.7.0 (APP): polja stavki koja je korisnik ručno izmenio („Izmeni stavku“) nova verzija spiska ne prepisuje
                var rucnaPolja = RucnoIzmenjenaPoljaStavki(tid.Value, jobId);
                var rucnoZadrzano = 0;
                foreach (var st in nove)
                {
                    if (!stare.TryGetValue(st.BrojKola, out var red)) { DodajStavku(tid.Value, st, dokId); Istorija(jobId, tid, "BrojKola", null, st.BrojKola, dokId, "SPISAK_KOLA", "dodata kola"); izmena++; samoPrazno = false; continue; }
                    var kol = st.Kolone();
                    var raz = Uporedi(red, kol, kol.Keys);
                    if (rucnaPolja.Count > 0) { var pre0 = raz.Count; raz = raz.Where(k => !rucnaPolja.Contains(BrojKolaUic.Cifre(st.BrojKola) + "|" + k)).ToList(); rucnoZadrzano += pre0 - raz.Count; }
                    // v3.3.5 (C2/C3): prazna ili nulta vrednost novog spiska nikad ne briše popunjenu taru, dužinu, seriju, osovine, NHM ni RID postojeće stavke
                    raz = raz.Where(k => !(NeBriseSe.Contains(k) && PraznaVrednost(kol[k]) && !PraznaVrednost(red[k]))).ToList();
                    // v3.8.4 (A3, 5813 / UID 3919: 7 kola sa skena bez neta zamenilo pročitan neto istih kola): neto 0 natovarenih kola je nepročitana masa, ne nova vrednost
                    if (raz.Contains("Neto") && NetoNijeProcitan(st, red.TryGetValue("Neto", out var nStari) ? nStari : null)) raz.Remove("Neto");
                    // novija verzija ima prednost nad starijom; OCR skena ne gazi popunjenu vrednost iz Excel-a (izvor stavke = njen dokument)
                    if (ocr && Tabela(ImeDokumenta(red["DokumentID"]) ?? (staraTabela ? ".xlsx" : "")))
                    { var pre = raz.Count; raz = raz.Where(k => red[k] == null || red[k] is DBNull || (red[k] is decimal dv && dv == 0)).ToList(); zadrzano += pre - raz.Count; }
                    if (raz.Count == 0) continue;
                    // code-review 3.6.0: neto 0 uz poznatu taru je pravi neto praznih kola – promena u natovarena je nova verzija, ne primerak (N48)
                    if (raz.Any(k => !PraznaVrednost(red[k]) || k == "Neto" && red[k] is decimal n0 && n0 == 0 && red["Tara"] is decimal tr0 && tr0 > 0)) samoPrazno = false;
                    var arg = new List<object>();
                    foreach (var k in raz) { arg.Add("@" + k); arg.Add(Db(kol[k])); }
                    arg.AddRange(new object[] { "@id", Convert.ToInt32(red["ID"]), "@d", (object)dokId ?? DBNull.Value });
                    Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET " + string.Join(", ", raz.Select(k => k + " = @" + k)) + ", DokumentID = ISNULL(@d, DokumentID) WHERE ID = @id", arg.ToArray());
                    foreach (var k in raz) Istorija(jobId, tid, k, Tekst(red[k]), Tekst(kol[k]), dokId, "SPISAK_KOLA", st.BrojKola);
                    izmena++;
                }
                if (rucnoZadrzano > 0)
                    ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ": " : "") + "spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ – " + rucnoZadrzano
                                      + " vrednosti stavki nije menjano jer ih je korisnik ručno izmenio (teretnica " + tid + "); proveriti.");
                foreach (var kv in stare.Where(x => !nove.Any(n => n.BrojKola == x.Key)))
                {
                    // v3.7.0 (APP): ručno izmenjena stavka (npr. ispravljen broj kola) se ne briše novom verzijom spiska
                    var dodata = rucnoDodata.Contains(BrojKolaUic.Cifre(kv.Key));
                    if (dodata || rucnaPolja.Any(p => p.StartsWith(BrojKolaUic.Cifre(kv.Key) + "|", StringComparison.Ordinal)))
                    {
                        ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ": " : "") + "kola " + kv.Key + " (ručno " + (dodata ? "dodata" : "izmenjena") + " stavka) nisu na spisku „" + System.IO.Path.GetFileName(d?.Fajl ?? "")
                                          + "“ – stavka ostaje (ručna izmena ima prednost); proveriti.");
                        continue;
                    }
                    Izvrsi("DELETE FROM planiranje.tmpTeretnicaStavke WHERE ID = @id", "@id", Convert.ToInt32(kv.Value["ID"]));
                    Istorija(jobId, tid, "BrojKola", kv.Key, null, dokId, "SPISAK_KOLA", "uklonjena kola");
                    izmena++; samoPrazno = false;
                }
                var primerak = izmena > 0 && samoPrazno;
                if (zadrzano > 0)
                    Istorija(jobId, tid, null, null, null, dokId, "SPISAK_KOLA", PodaciPosla.Skrati("novi spisak (" + System.IO.Path.GetFileName(d?.Fajl ?? "") + (ocr ? ", OCR" : ", PDF")
                        + ") – " + zadrzano + " vrednosti nije menjano (ostaju vrednosti iz pouzdanijeg spiska)", 400));
                // izvorni dokument teretnice ostaje tabela kada nova verzija nije iz tabele
                var noviDok = ocr && staraTabela ? (object)DBNull.Value : (object)dokId ?? DBNull.Value;
                if (izmena > 0)
                    Izvrsi(@"UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + " + (primerak ? "0" : "1") + @", Izmenjeno = SYSDATETIME(), DokumentID = ISNULL(@d, DokumentID), Napomena = CASE WHEN @d IS NULL THEN Napomena ELSE @nap END,
    JobID = ISNULL(JobID, @j), BrojTeretnice = ISNULL(@b, BrojTeretnice) WHERE ID = @t",
                        "@d", noviDok, "@nap", napomena, "@j", (object)jobId ?? DBNull.Value, "@b", brojTer, "@t", tid.Value);
                else Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = ISNULL(JobID, @j) WHERE ID = @t", "@j", (object)jobId ?? DBNull.Value, "@t", tid.Value);
                if (izmena > 0) ishod.Teretnica++;   // v3.6.0 (N49/N41): isti spisak bez izmene nije upis teretnice
                ishod.Stavki += izmena;
                if (izmena > 0 && !primerak && jobId.HasValue)
                    ZabeleziPosleNajave(jobId.Value, Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid.Value) is byte gtn ? gtn : 0,
                        "teretnica " + tid + " – nova verzija spiska „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ (izmena " + izmena + ")");
                // v3.3.0 (F5, UID 1595 OM 4480 – „teretnica 1 (stavki 0)“): spisak istih kola kao postojeća teretnica nije prazna teretnica
                if (primerak) ishod.Napomene.Add("spisak „" + System.IO.Path.GetFileName(d?.Fajl ?? "") + "“ je primerak teretnice " + tid + " (" + stare.Count + " kola, ista kola) – dopunjeno " + izmena + " stavki sa praznim poljima, nije nova verzija (v3.6.0 N48)");
                // v3.7.0 (N54, R4 – UID 4331/4344/4363/4430: „nova verzija … ista kola i vrednosti – bez izmena“, a verzija se ne povećava): poruka po stvarnom upisu
                else ishod.Napomene.Add(PorukaSpiskaTeretnice(System.IO.Path.GetFileName(d?.Fajl ?? ""), tid.Value, stare.Count, izmena));
            }
            // v3.3.7 (K24, 3698 GG060 Sindos / GG061 Thriasio): uputna stanica teretnice je uputna sa baš tog spiska (Bestimmungsbahnhof / uputna stanica)
            int? uputnaOvog = null;
            if (!string.IsNullOrWhiteSpace(s.UputnaTekst) && pk?.Stanica(s.UputnaTekst) is Pogodak upSp && upSp.Id.HasValue && upSp.Pouzdanost >= 85) { uputnaSpiska[tid.Value] = upSp.Id.Value; uputnaOvog = upSp.Id.Value; }
            if (jobId.HasValue) { StaniceTeretnice(jobId.Value, tid.Value); DokumentiTeretniceNaPosao(tid.Value, jobId.Value); PoslednjiDokument(jobId.Value, dokId); }
            // v3.3.9 (B1, #136): uputna sa spiska ostaje na stavkama tih kola i kada kasniji mail ponovo računa stanice teretnice
            if (jobId.HasValue && uputnaOvog.HasValue) UputnaPoKolima(jobId.Value, tid.Value, nove.Select(x => x.BrojKola), uputnaOvog.Value, dokId);
            var izIst = s.Kola.Count(k => k.DuzinaIzvor == "istorija"); var bez = s.Kola.Count(k => !k.DuzinaM.HasValue);
            UpisiPoreklo(null, tid, new PoljePorekla { Kolona = "Duzina", Vrednost = bez == 0 ? (object)Math.Round((decimal)s.Kola.Sum(k => k.DuzinaM ?? 0), 2) : null, Rubrika = izIst > 0 ? "istorija" : "spisak",
                Tekst = (s.Kola.Count - izIst - bez) + " kola sa spiska, " + izIst + " iz istorije (poslednja dužina istih kola u dbo.TeretnicaStavke), " + bez + " bez dužine (NULL)", Pouzdanost = bez > 0 ? 0 : izIst > 0 ? 80 : 95 }, dokId);
            return tid.Value;
        }

        /// <summary>
        /// v3.3.7 (K18): dve oznake voza istog oblika „broj + stanica A + stanica B + godina“ sa zamenjenim stanicama – suprotan smer
        /// („006BARNIS26“ i „007NISBAR26“, „HERSAD89“ i „SADHER89“).
        /// </summary>
        internal static bool SuprotanSmerOznake(string a, string b)
        {
            var ma = Regex.Match(NormOznaka(a), @"^(\d*)([A-Z]{3})([A-Z]{3})(\d*)$");
            var mb = Regex.Match(NormOznaka(b), @"^(\d*)([A-Z]{3})([A-Z]{3})(\d*)$");
            if (!ma.Success || !mb.Success) return false;
            return ma.Groups[2].Value == mb.Groups[3].Value && ma.Groups[3].Value == mb.Groups[2].Value && ma.Groups[2].Value != ma.Groups[3].Value;
        }

        /// <summary>v3.3.7 (V4): grupa STIGLA bez masa i bez spiska kola.</summary>
        internal static string PorukaGrupaBezMasa(int jobId, int grupa) =>
            "Posao " + jobId.ToString(CultureInfo.InvariantCulture) + ", grupa " + grupa.ToString(CultureInfo.InvariantCulture) + ": grupa bez masa i spiska – čeka CIT 23 (proveriti).";

        /// <summary>v3.3.2 (J3): kršenja invarijanti stavki teretnice (prazno = ispravno).</summary>
        internal static List<string> InvarijanteTeretnice(List<StavkaVrednosti> st)
        {
            var l = new List<string>();
            if (!st.Select(x => x.Rb).SequenceEqual(Enumerable.Range(1, st.Count))) l.Add("RB nije 1…" + st.Count);
            var los = st.Where(x => !BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(x.BrojKola))).Select(x => x.BrojKola).ToList();
            if (los.Count > 0) l.Add("broj kola bez ispravne kontrolne cifre: " + string.Join(", ", los.Take(5)));
            var os = st.Where(x => x.Osovine != 0 && (x.Osovine < 2 || x.Osovine > 12)).Select(x => x.BrojKola).ToList();
            if (os.Count > 0) l.Add("broj osovina van 2–12: " + string.Join(", ", os.Take(5)));
            if (st.Select(x => BrojKolaUic.Cifre(x.BrojKola)).Distinct().Count() != st.Count) l.Add("ista kola dvaput");
            return l;
        }

        // ------------------------------------------------------------------------------------------- v3.3.3 (A): lošiji spisak ne prepisuje bolji

        /// <summary>
        /// v3.3.3 (A, UID 1557 „alro slatina iskaz 6.xlsx“): spisak iz ranijeg maila (teretnica bez posla) pripada poslu čim se teretnica veže za posao – dokumenti
        /// teretnice bez posla dobijaju JobID (postojeći JobID se ne menja).
        /// </summary>
        /// <summary>
        /// v3.3.14 (B2, odluka O4 15.12. „poslednji dokument uvek ažurira prethodne“; 4589: listovi 11.12., spisak drugog dela 13.12.): spisak koji je
        /// upisan na teretnicu posla postaje poslednji dokument posla kada je primljen posle dosadašnjeg poslednjeg (ranije samo tovarni list).
        /// </summary>
        private void PoslednjiDokument(int jobId, int? dokId)
        {
            if (!dokId.HasValue) return;
            Izvrsi(@"UPDATE j SET PoslednjiDokumentID = @d FROM planiranje.tmpJobs j JOIN planiranje.tmpDokument n ON n.ID = @d
LEFT JOIN planiranje.tmpDokument s ON s.ID = j.PoslednjiDokumentID
WHERE j.ID = @j AND n.Primljeno IS NOT NULL AND (s.ID IS NULL OR s.Primljeno IS NULL OR s.Primljeno <= n.Primljeno)", "@d", dokId.Value, "@j", jobId);
        }

        private void DokumentiTeretniceNaPosao(int tid, int jobId) =>
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @j WHERE TeretnicaID = @t AND JobID IS NULL" + Iz(), "@j", jobId, "@t", tid);

        /// <summary>v3.3.3 (A1): teretnice zadržane u ovom mailu (novi spisak nije bio bar jednako dobar) – posao se računa iz zadržanih stavki.</summary>
        private readonly HashSet<int> zadrzaneTeretnice = new HashSet<int>();

        /// <summary>v3.3.3 (A1): oznaka prioriteta izvora u istoriji teretnice („ – prioritet spiska 1 (excel)“).</summary>
        /// <summary>v3.3.8 (B1): izvor i prioritet početne teretnice iz r18/r21 tovarnih listova (niži od svakog spiska, viši od „nema teretnice“).</summary>
        internal const string IzvorR18 = "r18";
        internal const int PrioritetR18 = 7;
        internal const string OznakaR18 = "početna teretnica iz r18/r21";

        /// <summary>
        /// v3.3.8 (B1): kola početne teretnice iz zapisa tovarnih listova jedne grupe – redom listova, bez duplikata, samo brojevi sa ispravnom
        /// kontrolnom cifrom UIC; mase (kg) iz r25 kada list ima tačno jedna kola; prazna kola – neto 0; RID (Kemler/UN) iz lista. Čista funkcija (test V338).
        /// </summary>
        internal static SpisakKola KolaIzListova(IEnumerable<ZapisTl> zapisi)
        {
            var s = new SpisakKola();
            var vidjena = new HashSet<string>();
            foreach (var z in zapisi ?? Enumerable.Empty<ZapisTl>())
            {
                var kola = z.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12 && BrojKolaUic.KontrolnaIspravna(x)).Distinct().ToList();
                var jedna = kola.Count == 1 && (z.BrojKola <= 1);
                foreach (var b in kola)
                {
                    if (!vidjena.Add(b)) continue;
                    var k = new KolaNaSpisku { Broj = b, Prazna = z.Prazna, Nhm = z.Nhm4 ?? "", Rb = s.Kola.Count + 1, DokumentId = z.DokId };
                    if (jedna)
                    {
                        k.TaraKg = z.Tara; k.BrutoKg = z.Bruto; k.NetoKg = z.Prazna ? 0 : z.Neto;
                        if (k.NetoKg == null && k.BrutoKg.HasValue && k.TaraKg.HasValue) k.NetoKg = k.BrutoKg - k.TaraKg;
                    }
                    if (!string.IsNullOrEmpty(z.Rid) && System.Text.RegularExpressions.Regex.IsMatch(z.Rid, @"^(?:X?\d{2,3}X?/)?\d{4}$")) k.KemlerUn = z.Rid;
                    s.Kola.Add(k);
                }
            }
            return s;
        }

        /// <summary>v3.3.8 (B1.4): razlike početne teretnice (r18/r21) i spiska koji je zamenjuje – kola samo na jednoj strani, tara/neto različiti > 0,5 %. Čista funkcija.</summary>
        internal static string RazlikePocetne(Dictionary<string, Dictionary<string, object>> stare, List<StavkaVrednosti> nove)
        {
            var d = new List<string>();
            var noviBr = new HashSet<string>(nove.Select(x => x.BrojKola));
            var samoR18 = stare.Keys.Where(k => !noviBr.Contains(k)).ToList();
            var samoSp = nove.Where(x => !stare.ContainsKey(x.BrojKola)).Select(x => x.BrojKola).ToList();
            if (samoR18.Count > 0) d.Add("kola samo u r18/r21: " + string.Join(", ", samoR18));
            if (samoSp.Count > 0) d.Add("kola samo na spisku: " + string.Join(", ", samoSp));
            decimal D(object v) => v == null || v is DBNull ? 0 : Convert.ToDecimal(v);
            foreach (var n in nove)
            {
                if (!stare.TryGetValue(n.BrojKola, out var red)) continue;
                foreach (var (kol, nv) in new[] { ("Tara", n.Tara), ("Neto", n.Neto) })
                {
                    var sv = red.TryGetValue(kol, out var o) ? D(o) : 0;
                    if (sv > 0 && nv > 0 && Math.Abs(sv - nv) > 0.005m * Math.Max(sv, nv))
                        d.Add(n.BrojKola + " " + kol.ToLowerInvariant() + " r25 " + sv.ToString("0.###", CultureInfo.InvariantCulture) + " t / spisak " + nv.ToString("0.###", CultureInfo.InvariantCulture) + " t");
                }
            }
            return d.Count == 0 ? null : string.Join("; ", d);
        }

        /// <summary>
        /// v3.3.8 (B1, korisnik 2.12. u 11:26 i 9.12. u 14:04): grupa posla koja ima kola u r18/r21 svojih tovarnih listova, a nema aktivnu teretnicu –
        /// početna teretnica iz listova (sva kola svih listova i primeraka grupe, bez duplikata). Postojeća početna teretnica dobija kola novih listova.
        /// Upisuje se samo kada je broj kola grupe poznat i jednak broju pročitanih brojeva kola (invarijanta „broj kola = stavke“), inače INTERNO.
        /// Spisak (CIT 23) je kasnije zamenjuje kao nova verzija (prioritet 7) i potvrđuje je.
        /// </summary>
        private void PocetnaTeretnica(int jobId, MailZaUpis m, IshodUpisa ishod)
        {
            var j = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null) return;
            if (j.TryGetValue("StanjeGrupe1", out var sg) && sg as string == StanjePripojen) return;
            var tl = ZapisiTl(jobId).Values.ToList();
            for (int g = 1; g <= 2; g++)
            {
                var zap = tl.Where(z => z.GrupaPosla == g).ToList();
                if (zap.Count == 0) continue;
                var s = KolaIzListova(zap);
                if (s.Kola.Count == 0) continue;
                var bk = j.TryGetValue("BrojKola" + g, out var bko) && bko is int bki ? bki : (int?)null;
                var aktivne = Kolona("SELECT CAST(t.ID AS varchar(12)) + '|' + ISNULL(t.Napomena, '') FROM planiranje.tmpTeretnica t WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, @g) = @g", "@j", jobId, "@g", (byte)g);
                var pocetna = aktivne.Select(x => x.Split(new[] { '|' }, 2)).Where(x => x.Length == 2 && x[1].Contains(OznakaR18)).Select(x => int.Parse(x[0])).FirstOrDefault();
                if (aktivne.Count == 1 && pocetna == 0 && bk.HasValue && bk.Value == s.Kola.Count)
                {
                    // v3.6.0 (C1 „deo voza“ – 6704: spisak „reexport docs_1.pdf“ 12 kola, a dva lista grupe nose 24 kola u r18/r21): spisak je podskup kola listova –
                    // nedostajuća kola listova se dopisuju u istu teretnicu (dopuna, nikad zamena), jedna teretnica po grupi
                    var tSp = int.Parse(aktivne[0].Split('|')[0], CultureInfo.InvariantCulture);
                    var naSpisku = new HashSet<string>(Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND ISNULL(Otkacena, 0) = 0", "@t", tSp).Select(BrojKolaUic.Cifre));
                    var izListova = new HashSet<string>(s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)));
                    var dodati = DopunaDelaVoza(naSpisku, izListova, bk.Value);
                    if (dodati.Count > 0)
                    {
                        var dokD = Skalar("SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV', 'kopija_lista', 'K501') ORDER BY ID DESC", "@j", jobId) is int dd ? dd : (int?)null;
                        var noveSt = Stavke(s, NhmZaKola(jobId, s.Kola.Select(k => k.Broj)), NhmPoKolima(jobId, s.Kola.Select(k => k.Broj))).Where(x => dodati.Contains(BrojKolaUic.Cifre(x.BrojKola))).ToList();
                        var rbD = Convert.ToInt32(Skalar("SELECT ISNULL(MAX(RB), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tSp));
                        foreach (var st in noveSt) { st.Rb = ++rbD; DodajStavku(tSp, st, dokD); Istorija(jobId, tSp, "BrojKola", null, st.BrojKola, dokD, "SPISAK_KOLA", "deo voza: kola iz r18/r21 lista grupe, nema ih na spisku (v3.6.0 C1)"); }
                        Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @t", "@t", tSp);
                        ishod.Teretnica++; ishod.Stavki += noveSt.Count;
                        ishod.Interno.Add("Posao " + jobId + ", grupa " + g + ": spisak (teretnica " + tSp + ", " + naSpisku.Count + " kola) je deo voza – dopisano " + noveSt.Count
                                          + " kola iz r18/r21 tovarnih listova grupe (ukupno " + bk.Value + "), bez masa sa spiska; proveriti (v3.6.0 C1).");
                    }
                    continue;
                }
                if (aktivne.Count > 0 && pocetna == 0) continue;   // grupa ima spisak – on je merodavan (CIT 23 potvrđuje)
                if (!bk.HasValue || bk.Value != s.Kola.Count)
                {
                    if (aktivne.Count == 0)
                        ishod.Interno.Add("Posao " + jobId + ", grupa " + g + ": početna teretnica iz r18/r21 nije upisana – pročitano " + s.Kola.Count + " brojeva kola, a grupa ima "
                                          + (bk.HasValue ? bk.Value.ToString(CultureInfo.InvariantCulture) : "nepoznat broj") + " kola (čeka CIT 23).");
                    continue;
                }
                var dokId = Skalar("SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV', 'kopija_lista', 'K501') ORDER BY ID DESC", "@j", jobId) is int di ? di : (int?)null;
                var fajl = dokId.HasValue ? Skalar("SELECT ImeFajla FROM planiranje.tmpDokument WHERE ID = @d", "@d", dokId.Value) as string ?? "tovarni list" : "tovarni list";
                if (pocetna > 0)
                {
                    var stara = new HashSet<string>(Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", pocetna).Select(BrojKolaUic.Cifre));
                    var nova = Stavke(s, NhmZaKola(jobId, s.Kola.Select(k => k.Broj)), NhmPoKolima(jobId, s.Kola.Select(k => k.Broj))).Where(x => !stara.Contains(BrojKolaUic.Cifre(x.BrojKola))).ToList();
                    if (nova.Count == 0) continue;
                    var rb = Convert.ToInt32(Skalar("SELECT ISNULL(MAX(RB), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", pocetna));
                    foreach (var st in nova) { st.Rb = ++rb; DodajStavku(pocetna, st, dokId); Istorija(jobId, pocetna, "BrojKola", null, st.BrojKola, dokId, "SPISAK_KOLA", "dodata kola iz r18/r21 (" + OznakaR18 + ")"); }
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @t", "@t", pocetna);
                    ishod.Teretnica++; ishod.Stavki += nova.Count;
                    ishod.Napomene.Add("početna teretnica " + pocetna + " (r18/r21) dopunjena sa " + nova.Count + " kola – posao " + jobId + ", grupa " + g);
                    continue;
                }
                var tid = UpisiTeretnicu(s, new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Izvor = IzvorR18 }, jobId, dokId, m, ishod);
                // UpisiTeretnicu je mogla da nađe postojeći spisak istih kola (nepovezan) – tada je on merodavan, oznaka r18 se ne dodaje
                var napT = Skalar("SELECT ISNULL(Napomena, '') FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) as string ?? "";
                var nova0 = Skalar("SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Napomena LIKE N'nova teretnica%prioritet spiska " + PrioritetR18 + "%'", "@t", tid) is int ni && ni > 0;
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Grupa = @g" + (nova0 ? ", Napomena = LEFT(@n, " + duz.Max("tmpTeretnica", "Napomena") + ")" : "") + " WHERE ID = @t", "@g", (byte)g, "@n", (napT + " (" + OznakaR18 + ")").Trim(), "@t", tid);
                StaniceTeretnice(jobId, tid);
                ishod.Napomene.Add((nova0 ? "početna teretnica " + tid + " iz r18/r21 (" + s.Kola.Count + " kola)" : "teretnica " + tid + " istih kola vezana") + " – posao " + jobId + ", grupa " + g);
            }
        }

        /// <summary>v3.6.0 (C1 „deo voza“): kola listova grupe kojih nema na jedinom spisku grupe – samo kada su sva kola spiska među kolima listova,
        /// spisak ima manje kola od grupe, a spisak + dodata kola = BrojKola. Inače prazno (spisak je merodavan). Čista funkcija.</summary>
        internal static HashSet<string> DopunaDelaVoza(ICollection<string> naSpisku, ICollection<string> izListova, int brojKola)
        {
            var dodati = new HashSet<string>(izListova.Where(k => k.Length > 0 && !naSpisku.Contains(k)));
            if (naSpisku.Count == 0 || naSpisku.Count >= brojKola || dodati.Count == 0 || !naSpisku.All(izListova.Contains) || naSpisku.Count + dodati.Count != brojKola)
                return new HashSet<string>();
            return dodati;
        }

        private static string OznakaPrioriteta(Dokument d) => d == null ? "" : " – prioritet spiska " + PrioritetSpiska(d) + " (" + (d.Izvor ?? "") + ")";

        /// <summary>v3.3.3 (A3): zapis izostavljenih kola u istoriji teretnice (mesto i mase u kg) – čita ga <see cref="IzostavljenaIzIstorije"/>.</summary>
        internal static string ZapisIzostavljenih(KolaNaSpisku k) =>
            "nepročitan broj kola (kontrolna cifra UIC) – mesto RB " + k.Rb + "; tara " + Kg(k.TaraKg) + "; neto " + Kg(k.NetoKg) + "; bruto " + Kg(k.BrutoKg);

        private static string Kg(double? v) => v.HasValue ? Math.Round(v.Value).ToString(CultureInfo.InvariantCulture) : "-";

        /// <summary>v3.3.3 (A3): izostavljena kola iz zapisa istorije (<see cref="ZapisIzostavljenih"/>).</summary>
        internal static KolaNaSpisku IzZapisaIzostavljenih(string broj, string napomena)
        {
            var m = Regex.Match(napomena ?? "", @"mesto RB (\d+); tara ([\d-]+); neto ([\d-]+); bruto ([\d-]+)");
            if (!m.Success) return null;
            double? V(string x) => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
            return new KolaNaSpisku { Broj = broj ?? "", Rb = int.Parse(m.Groups[1].Value), TaraKg = V(m.Groups[2].Value), NetoKg = V(m.Groups[3].Value), BrutoKg = V(m.Groups[4].Value) };
        }

        private List<KolaNaSpisku> IzostavljenaIzIstorije(int tid)
        {
            var l = new List<KolaNaSpisku>();
            using (var cmd = Komanda("SELECT StaraVrednost, Napomena FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Kolona = 'BrojKola' AND NovaVrednost IS NULL AND Napomena LIKE N'nepročitan broj kola (kontrolna cifra UIC)%' ORDER BY ID", "@t", tid))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) if (IzZapisaIzostavljenih(r.IsDBNull(0) ? "" : r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1)) is KolaNaSpisku k) l.Add(k);
            return l;
        }

        /// <summary>v3.6.0 (N47): spisak je KP-ov izveštaj teretnice (K-200 / KOL-65) po imenu fajla.</summary>
        internal static bool KpIzlazSpisak(string fajl) =>
            Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(System.IO.Path.GetFileNameWithoutExtension(fajl ?? "")).Replace(" ", ""), @"(?<![a-z0-9])(k-?200|kol-?65)(?![0-9])");

        /// <summary>
        /// v3.3.3 (A1): prioritet izvora postojeće teretnice (kao <see cref="PrioritetSpiska"/>) i ime njenog izvornog spiska – iz zapisa istorije
        /// („prioritet spiska N“), pa po imenu izvornog dokumenta (Excel/Word/CSV 1, K-200/KOL-65 2, slika 5); nepoznat PDF = 3 (kao OCR).
        /// </summary>
        private (int prioritet, string ime) PrioritetTeretnice(int tid, Dokument novi)
        {
            var ime = Skalar("SELECT d.ImeFajla FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", tid) as string ?? "";
            var zapis = Skalar("SELECT TOP 1 Napomena FROM planiranje.tmpJobsIstorija WHERE TeretnicaID = @t AND Napomena LIKE N'% – prioritet spiska %' ORDER BY ID DESC", "@t", tid) as string;
            var pz = Regex.Match(zapis ?? "", @"prioritet spiska (\d)");
            if (pz.Success) return (int.Parse(pz.Groups[1].Value), ime);
            if (Regex.IsMatch(ime, @"(?i)\.(xlsx?|xlsm|xlsb|csv|docx?)$")) return (1, ime);
            if (Regex.IsMatch(ime, @"(?i)\.(jpe?g|png|heic|bmp|gif|tiff?|webp)$")) return (5, ime);
            if (novi != null && string.Equals(System.IO.Path.GetFileName(novi.Fajl ?? ""), ime, StringComparison.OrdinalIgnoreCase)) return (PrioritetSpiska(novi), ime);
            if (Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(System.IO.Path.GetFileNameWithoutExtension(ime)).Replace(" ", ""), @"k-?200|kol-?65")) return (2, ime);
            return (3, ime);
        }

        /// <summary>
        /// v3.3.3 (A1): da li se zbir neta (ili tare, ili bruta) spiska slaže sa r25 posla (± 1 %) – za novu i za postojeću verziju; null = posao nema r25.
        /// </summary>
        private (bool? nova, bool? stara) SlaganjeSaR25(int? jobId, List<StavkaVrednosti> nove, List<Dictionary<string, object>> stare)
        {
            if (!jobId.HasValue) return (null, null);
            var reference = new List<decimal>();
            foreach (var z in ZapisiTl(jobId.Value).Values) foreach (var r0 in z.R25 ?? new List<long>()) if (r0 > 1000) reference.Add(r0 / 1000m);
            // v3.8.3 (B10, UID 5187: K-200 i KOL-65 celog voza, 24 kola sa četiri lista): spisak celog voza se poredi sa zbirom listova grupe, ne sa r25 jednog
            foreach (var g in ZapisiTl(jobId.Value).Values.GroupBy(z => z.GrupaPosla).Where(g => g.Count() > 1))
                foreach (var zbir in new[] { g.Sum(z => z.Neto ?? 0), g.Sum(z => z.Tara ?? 0), g.Sum(z => z.Bruto ?? 0) }) if (zbir > 1000) reference.Add((decimal)zbir / 1000m);
            var j = Red("SELECT Neto1, Neto2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId.Value);
            if (j != null) foreach (var k in new[] { "Neto1", "Neto2" }) if (j.TryGetValue(k, out var v) && v != null && !(v is DBNull) && Convert.ToDecimal(v) > 0) reference.Add(Convert.ToDecimal(v));
            if (reference.Count == 0) return (null, null);
            decimal D(object v) => v == null || v is DBNull ? 0 : Convert.ToDecimal(v);
            return (Slaze(reference, nove.Sum(x => x.Neto), nove.Sum(x => x.Tara)), Slaze(reference, stare.Sum(x => D(x.TryGetValue("Neto", out var n) ? n : null)), stare.Sum(x => D(x.TryGetValue("Tara", out var t) ? t : null))));
        }

        internal static bool Slaze(IEnumerable<decimal> reference, decimal neto, decimal tara)
        {
            bool Isto(decimal a, decimal b) => a > 0 && b > 0 && Math.Abs(a - b) <= 0.01m * b;
            return reference.Any(r => Isto(neto, r) || Isto(tara, r) || Isto(neto + tara, r));
        }

        /// <summary>
        /// v3.3.5 (C3): spisak koji samo dopunjuje postojeću teretnicu (razlog) ili null. Zahtev za OM broj (RID zahtev infrastrukturi – naslov / ime fajla
        /// „ZAHTEV ZA OM“, „OM broj“) nikad nije nova verzija; spisak bez tare (sve 0) ne zamenjuje teretnicu koja ima taru.
        /// </summary>
        internal static string SamoDopunaSpiska(string naslov, string fajl, IEnumerable<decimal> taraNovih, IEnumerable<object> taraStarih)
        {
            if (JeZahtevZaOm(naslov) || JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(fajl ?? "")))
                return "je zahtev za OM broj (RID zahtev infrastrukturi), a ne nova verzija spiska";
            decimal D(object v) => v == null || v is DBNull ? 0 : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
            if (taraNovih.All(x => x <= 0) && taraStarih.Any(x => D(x) > 0)) return "nema tare (postojeća teretnica je ima)";
            return null;
        }

        /// <summary>
        /// v3.8.4 (A3, N114 – 5813, 26.12.: spisak odlaska bez masa zamenio teretnicu dolaska): natovaren spisak bez ijednog neta ne zamenjuje teretnicu koja neto
        /// ima – samo dopunjuje prazna polja, bez obzira na pravac i ime fajla. Spisak praznih kola (neto 0 je tačan) nije takav. Čista funkcija.
        /// </summary>
        internal static string BezNeta(bool praznaKola, IEnumerable<decimal> netoNovih, IEnumerable<object> netoStarih)
        {
            decimal D(object v) => v == null || v is DBNull ? 0 : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
            return !praznaKola && netoNovih.All(x => x <= 0) && netoStarih.Any(x => D(x) > 0) ? "nema neto mase (postojeća teretnica je ima)" : null;
        }

        /// <summary>
        /// v3.8.4 (A3): neto 0 na novom spisku za kola koja nisu prazna (NHM nije 9921/9922), a ranije pročitan neto postoji – masa nije pročitana. Čista funkcija.
        /// </summary>
        internal static bool NetoNijeProcitan(StavkaVrednosti st, object stariNeto) =>
            st.Neto == 0 && stariNeto is decimal n && n > 0 && !(st.Vrnp ?? "").StartsWith("992", StringComparison.Ordinal);

        /// <summary>
        /// v3.8.4 (A3): od dve teretnice istih kola iste grupe nova je lošija – nema taru ili neto (ni za jedna kola), a postojeća ih ima. Čista funkcija.
        /// </summary>
        internal static bool LosijiSpisak(IList<KolaNaSpisku> nova, IList<KolaNaSpisku> stara)
        {
            bool Ima(IList<KolaNaSpisku> l, Func<KolaNaSpisku, double?> v) => l.Any(k => v(k) > 0);
            if (nova.Count == 0 || stara.Count == 0) return false;
            var bezTare = !Ima(nova, k => k.TaraKg) && Ima(stara, k => k.TaraKg);
            var bezNeta = !nova.All(k => k.Prazna) && !Ima(nova, k => k.NetoKg) && Ima(stara, k => k.NetoKg);
            var boljaTara = Ima(nova, k => k.TaraKg) && !Ima(stara, k => k.TaraKg);
            var boljiNeto = Ima(nova, k => k.NetoKg) && !Ima(stara, k => k.NetoKg);
            return (bezTare || bezNeta) && !boljaTara && !boljiNeto;
        }

        /// <summary>v3.3.5 (B6): kola čija tara nije smislena (van 8–45 t) – tara se briše sa spiska (ne upisuje), vraća opis „broj (tara t)“.</summary>
        internal static List<string> TaraVanOpsega(SpisakKola s)
        {
            var l = new List<string>();
            foreach (var k in s.Kola.Where(k => k.TaraKg.HasValue && k.TaraKg.Value > 0 && (k.TaraKg.Value < 8000 || k.TaraKg.Value > 45000)))
            {
                l.Add(BrojKolaUic.ZaTeretnicu(k.Broj) + " (" + (k.TaraKg.Value / 1000).ToString("0.###", CultureInfo.InvariantCulture) + " t)");
                k.TaraKg = null;
            }
            return l;
        }

        /// <summary>v3.3.5 (C2/C3): kolone stavke koje prazna vrednost novog spiska ne briše.</summary>
        internal static readonly HashSet<string> NeBriseSe = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Tara", "Duzina", "Serija", "BrojOsovina", "VRNP", "RID" };

        /// <summary>
        /// v3.3.6 (Q3): RID i OM grupe iz „Kemler/UN“ po kolima („33/1203“): RIDBroj „33/1203;268/1005“ (v3.8.5 A4: svi različiti), drugi deo = svi
        /// različiti zapisi (≤ 100 znakova). Bez zapisa (null, null).
        /// </summary>
        internal static (string rid, string om) RidOmIzKemlerUn(IEnumerable<string> kemlerUn)
        {
            var l = (kemlerUn ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => System.Text.RegularExpressions.Regex.Replace(x.Trim(), @"\s*/\s*", "/"))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (l.Count == 0) return (null, null);
            string Rid(string ku)
            {
                var p = ku.Split('/');
                var un = System.Text.RegularExpressions.Regex.Replace(p[p.Length - 1], @"(?i)^UN\s*", "").Trim();
                var kem = p.Length > 1 ? p[0].Trim() : "";
                // v3.3.7 (1.1.6): oblik „Kemler/UN“ (85/2031)
                return kem.Length > 0 ? kem + "/" + un : "UN " + un;
            }
            var rid = SpojiRid(l.Select(Rid));   // v3.8.2 (B14): svi RID-ovi grupe, ne samo prvi
            return (rid, PodaciPosla.Skrati(string.Join(", ", l), 100));
        }

        /// <summary>v3.3.6 (Q3): prazni RIDBroj/OMBroj grupe teretnice popunjava zahtev za OM (Kemler/UN po kolima); ručna polja i popunjena vrednost se ne diraju.</summary>
        private void RidOmIzZahteva(int jobId, int tid, int? dokId, string fajl, IshodUpisa ishod)
        {
            var gr = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid);
            if (gr == null || gr is DBNull) return;
            var grupa = Convert.ToInt32(gr);
            var (rid, om) = RidOmIzKemlerUn(Kolona("SELECT DISTINCT RID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND RID IS NOT NULL AND LTRIM(RID) <> ''", "@t", tid));
            if (rid == null) return;
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            var p = new PodaciPosla();
            var promene = new List<string>();
            // v3.3.7 (1.1.6, K-RID): samo RIDBroj – OMBroj agent nikad ne piše (Kemler/UN po kolima ide u INTERNO)
            foreach (var (k, v) in new[] { ("RIDBroj" + grupa, rid) })
            {
                if (!stari.ContainsKey(k) || !PraznaVrednost(stari[k])) continue;
                p.Postavi(k, v, "zahtev za OM „" + fajl + "“: Kemler/UN " + om, "spisak", 90, "", fajl);
                promene.Add(k);
            }
            if (promene.Count == 0) return;
            izvorUpisa = new IzvorUpisa { Dokument = "zahtev za OM „" + fajl + "“", Grupe = { grupa } };   // v3.8.5: bez grupe pravilo kasnijeg dokumenta odbija i prazno polje
            try { PrimeniPromene(jobId, stari, p, promene, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), dokId, "SPISAK_KOLA", null); }
            finally { izvorUpisa = null; }
            ishod.Interno.Add("Posao " + jobId + ", grupa " + grupa + ": iz zahteva za OM „" + fajl + "“ upisano " + string.Join(", ", promene.Select(k => k + " = " + p.V[k])) + "; Kemler/UN po kolima: " + om + " (OM broj se unosi ručno) – proveriti.");
        }

        internal static bool PraznaVrednost(object v) => v == null || v is DBNull || (v is decimal dv && dv == 0) || (v is double dd && dd == 0) || (v is string sv && sv.Trim().Length == 0);

        /// <summary>v3.3.5 (C3): „ZAHTEV ZA OM BROJ ID 1741“, „Zahtev za OM broj“, „OM broj – zahtev“.</summary>
        /// <summary>v3.3.6 (E2 / R-L279): teretnica nastala iz zahteva za OM broj (referenca ili ime dokumenta).</summary>
        private bool TeretnicaZahtevaZaOm(int tid)
        {
            var r = Red("SELECT ISNULL(t.Referenca, '') AS Referenca, ISNULL(d.ImeFajla, '') AS ImeFajla FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", tid);
            return r.Count > 0 && (JeZahtevZaOm(r["Referenca"] as string) || JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(r["ImeFajla"] as string ?? "")));
        }

        internal static bool JeZahtevZaOm(string t) =>
            Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(t ?? ""), @"(?<![a-z])zahtev\w*\s+za\s+om(?![a-z])|(?<![a-z])om\s+broj\w*\s+zahtev|(?<![a-z])zahtev\w*\s+om\s+broj");

        /// <summary>
        /// v3.3.3 (A1): nova verzija spiska zamenjuje postojeću teretnicu samo kada je bar jednako dobra: izvor istog ili višeg prioriteta (manji broj),
        /// bar isto kola (osim nove verzije istog izvora i ključa – ispravljen spisak sa manje kola) i zbir mase usklađen sa r25 kada je postojeća usklađena.
        /// </summary>
        internal static bool NovaVerzijaBolja(int prNovi, int prStari, int novih, int starih, bool istiIzvor, bool? r25Nova, bool? r25Stara, out string zasto)
        {
            zasto = null;
            if (istiIzvor) return true;
            if (prNovi > prStari) { zasto = "je izvor nižeg prioriteta (" + prNovi + " > " + prStari + ")" + (novih < starih ? " i nije potpun" : ""); return false; }
            if (novih < starih) { zasto = "nije potpun"; return false; }
            if (r25Stara == true && r25Nova == false) { zasto = "nije usklađen sa r25 (zbir mase)"; return false; }
            return true;
        }

        /// <summary>
        /// v3.8.2 (B16): kasniji spisak je potpun i skraćen – njegova kola su pravi podskup postojećih (bar polovina), a zbir kola odgovara redu „Ukupno“ spiska
        /// (tara, neto ili bruto ± 0,1 %). Spisak bez reda „Ukupno“ ili označen kao nepotpun ne zamenjuje duži. Čista funkcija.
        /// </summary>
        internal static bool SkracenaNovaVerzija(SpisakKola s, IEnumerable<string> nova, IEnumerable<string> stara)
        {
            var n = new HashSet<string>(nova); var st = new HashSet<string>(stara);
            if (s == null || s.Nepotpun || n.Count == 0 || n.Count >= st.Count || 2 * n.Count < st.Count || !n.IsSubsetOf(st)) return false;
            return ZbirOdgovaraUkupno(s);
        }

        /// <summary>v3.8.2: broj kola spiska odgovara očekivanom, a zbir tare, neta i bruta (šta god je dato) redu „Ukupno“ ± 0,1 %; bez reda „Ukupno“ nije potvrđeno.</summary>
        internal static bool ZbirOdgovaraUkupno(SpisakKola s)
        {
            if (s.OcekivanoKola > 0 && s.OcekivanoKola != s.Kola.Count) return false;
            bool? Zbir(double? ukupno, Func<KolaNaSpisku, double?> v) => !(ukupno > 0) ? (bool?)null
                : s.Kola.All(k => v(k).HasValue) && Math.Abs(s.Kola.Sum(k => v(k).Value) - ukupno.Value) <= 0.001 * ukupno.Value;
            var z = new[] { Zbir(s.UkupnoTaraKg, k => k.TaraKg), Zbir(s.UkupnoNetoKg, k => k.NetoKg), Zbir(s.UkupnoBrutoKg, k => k.BrutoKg) }.Where(x => x.HasValue).ToList();
            return z.Count > 0 && z.All(x => x.Value);
        }

        /// <summary>
        /// v3.3.10 (B5, 3703): neto istih kola (oba spiska imaju neto) se razlikuje za više od 1 % – poruka sa obe vrednosti (upisan ostaje zadržani spisak); null kada
        /// nema zajedničkih kola sa netom ili je razlika ≤ 1 %. Zahtev za OM nije izvor masa (#67) – zato se samo javlja. Čista funkcija (test V3310 B5).
        /// </summary>
        internal static string RazlikaNetaSpiskova(IEnumerable<(string kola, decimal neto)> novi, IDictionary<string, decimal> stari, string imeNovog, string imeStarog)
        {
            var zaj = novi.Where(n => n.neto > 0 && !string.IsNullOrEmpty(n.kola) && stari.TryGetValue(n.kola, out var sn) && sn > 0).GroupBy(n => n.kola).Select(g => g.First()).ToList();
            if (zaj.Count == 0) return null;
            var a = zaj.Sum(n => n.neto);
            var b = zaj.Sum(n => stari[n.kola]);
            if (Math.Abs(a - b) <= 0.01m * Math.Max(a, b)) return null;
            return "neto istih " + zaj.Count + " kola se razlikuje između spiskova: „" + imeStarog + "“ " + b.ToString("0.###", CultureInfo.InvariantCulture) + " t, „" + imeNovog + "“ "
                   + a.ToString("0.###", CultureInfo.InvariantCulture) + " t (razlika " + (Math.Abs(a - b) / Math.Max(a, b) * 100m).ToString("0.0", CultureInfo.InvariantCulture)
                   + " % > 1 %) – upisan ostaje „" + imeStarog + "“; proveriti ručno.";
        }

        /// <summary>
        /// v3.3.3 (A2, A3): nova verzija nije bar jednako dobra – postojeće stavke ostaju; novi spisak popunjava samo prazna polja po broju kola, a broj kola
        /// koji postojeći izvor nije mogao da upiše (neispravna kontrolna cifra, zapis u istoriji) dobija ispravan broj iz novog spiska na istom mestu.
        /// </summary>
        private (int dopunjeno, int ispravljeno) DopuniPostojecuTeretnicu(int tid, int? jobId, List<StavkaVrednosti> nove, Dictionary<string, Dictionary<string, object>> stare, int? dokId, string izvor)
        {
            int dopunjeno = 0, ispravljeno = 0;
            bool Prazno(object v) => v == null || v is DBNull || (v is decimal dv && dv == 0) || (v is string sv && sv.Length == 0);
            // v3.7.0 (APP): polje koje je korisnik ručno ispraznio/izmenio se ne dopunjuje
            var rucnaPolja = RucnoIzmenjenaPoljaStavki(tid, jobId);
            foreach (var st in nove)
            {
                if (!stare.TryGetValue(st.BrojKola, out var red)) continue;
                var kol = st.Kolone();
                var raz = new[] { "Serija", "BrojOsovina", "Duzina", "Tara", "Neto", "VRNP", "RID" }.Where(k => red.ContainsKey(k) && Prazno(red[k]) && !Prazno(kol[k])
                                                                                                              && !rucnaPolja.Contains(BrojKolaUic.Cifre(st.BrojKola) + "|" + k)).ToList();
                if (raz.Count == 0) continue;
                var arg = new List<object>();
                foreach (var k in raz) { arg.Add("@" + k); arg.Add(Db(kol[k])); }
                arg.AddRange(new object[] { "@id", Convert.ToInt32(red["ID"]) });
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET " + string.Join(", ", raz.Select(k => k + " = @" + k)) + " WHERE ID = @id", arg.ToArray());
                foreach (var k in raz) Istorija(jobId, tid, k, Tekst(red[k]), Tekst(kol[k]), dokId, "SPISAK_KOLA", st.BrojKola + " – dopuna praznog polja (" + izvor + ")");
                dopunjeno++;
            }
            // A3: kontrolna cifra je sudija – izostavljeni broj (neispravna kontrolna cifra) zamenjuje broj iz novog spiska koji je prolazi (≤ 2 cifre razlike)
            var postojeci = new HashSet<string>(stare.Keys.Select(BrojKolaUic.Cifre));
            foreach (var iz in IzostavljenaIzIstorije(tid).OrderBy(x => x.Rb))
            {
                var ci = BrojKolaUic.Cifre(iz.Broj);
                var kand = nove.Where(n => !postojeci.Contains(BrojKolaUic.Cifre(n.BrojKola)) && BrojKolaUic.Cifre(n.BrojKola).Length == ci.Length && Saobracaj.Common.Text.TekstUtil.Rastojanje(BrojKolaUic.Cifre(n.BrojKola), ci) <= 2).ToList();
                if (kand.Count != 1) continue;
                var k0 = kand[0];
                var n0 = Convert.ToInt32(Skalar("SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid));
                var rb = Math.Max(1, Math.Min(iz.Rb > 0 ? iz.Rb : n0 + 1, n0 + 1));
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RB = RB + 1 WHERE BrojTeretnice = @t AND RB >= @rb", "@t", tid, "@rb", rb);
                // mase sa mesta iz postojećeg (višeg) izvora, osim kada ih nema – tada iz novog spiska
                var st = new StavkaVrednosti
                {
                    Rb = rb, BrojKola = k0.BrojKola, Serija = k0.Serija, Osovine = k0.Osovine, Duzina = k0.Duzina, Vrnp = k0.Vrnp, Rid = k0.Rid, Primedba = k0.Primedba,
                    Tara = iz.TaraKg.HasValue ? Math.Round((decimal)iz.TaraKg.Value / 1000m, 3) : k0.Tara,
                    Neto = iz.NetoKg.HasValue ? Math.Round((decimal)iz.NetoKg.Value / 1000m, 3) : k0.Neto,
                };
                if (st.Neto == 0 && !iz.NetoKg.HasValue && iz.BrutoKg.HasValue && iz.TaraKg.HasValue) st.Neto = Math.Round((decimal)(iz.BrutoKg.Value - iz.TaraKg.Value) / 1000m, 3);
                DodajStavku(tid, st, dokId);
                postojeci.Add(BrojKolaUic.Cifre(k0.BrojKola));
                Istorija(jobId, tid, "BrojKola", iz.Broj, k0.BrojKola, dokId, "SPISAK_KOLA", "ispravka broja kola po kontrolnoj cifri UIC (" + izvor + ") – mesto RB " + rb);
                ispravljeno++;
            }
            return (dopunjeno, ispravljeno);
        }

        /// <summary>Ime fajla dokumenta (tmpDokument.ID), null ako nema.</summary>
        private string ImeDokumenta(object id) => id == null || id is DBNull ? null : Skalar("SELECT ImeFajla FROM planiranje.tmpDokument WHERE ID = @d", "@d", Convert.ToInt32(id)) as string;

        /// <summary>
        /// Poslednja dužina (m) istih kola iz dbo.TeretnicaStavke, po broju kola („33839338201-9“). Jedan upit po spisku (tabela nema indekse).
        /// Može se zameniti u testovima.
        /// </summary>
        public Func<IList<string>, Dictionary<string, double>> DuzineIzIstorije;

        private Dictionary<string, double> DuzineIzBaze(IList<string> brojevi)
        {
            var rez = new Dictionary<string, double>(StringComparer.Ordinal);
            if (brojevi.Count == 0) return rez;
            var imena = new List<string>(); var arg = new List<object>();
            for (int i = 0; i < brojevi.Count && i < 200; i++) { imena.Add("@k" + i); arg.Add("@k" + i); arg.Add(brojevi[i]); }
            using (var cmd = Komanda("SELECT BrojKola, Duzina FROM dbo.TeretnicaStavke WHERE BrojKola IN (" + string.Join(", ", imena) + ") AND Duzina > 0 ORDER BY ID DESC", arg.ToArray()))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) { var b = r.GetString(0).Trim(); if (!rez.ContainsKey(b)) rez[b] = Convert.ToDouble(r.GetValue(1)); }
            return rez;
        }

        /// <summary>
        /// v3.3.2 (G2): kola bez dužine sa ovog spiska dobijaju dužinu istih kola iz druge teretnice ISTOG posla čija je dužina sa spiska (poreklo „spisak“,
        /// npr. HŽ teretnica grupe 1 za CUV grupe 2) – pre istorije iz dbo.TeretnicaStavke.
        /// </summary>
        private void DuzineIzTeretnicePosla(SpisakKola s, int jobId)
        {
            var bez = s.Kola.Where(k => !k.DuzinaM.HasValue || k.DuzinaIzvor == "istorija").ToList();
            if (bez.Count == 0) return;
            var duz = new Dictionary<string, double>(StringComparer.Ordinal);
            using (var cmd = Komanda(@"SELECT s.BrojKola, s.Duzina FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice
JOIN planiranje.tmpJobsPolje p ON p.TeretnicaID = t.ID AND p.Kolona = 'Duzina' AND p.Rubrika = 'spisak'
WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND s.Duzina > 0", "@j", jobId))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) { var b = BrojKolaUic.Cifre(r.GetString(0)); if (!duz.ContainsKey(b)) duz[b] = Convert.ToDouble(r.GetValue(1)); }
            foreach (var k in bez)
                if (duz.TryGetValue(BrojKolaUic.Cifre(k.Broj), out var m) && m >= 5 && m <= 50) { k.DuzinaM = Math.Round(m, 3); k.DuzinaIzvor = "spisak"; }
        }

        /// <summary>
        /// v3.3.2 (B, 2452/1: r25 „Gross (kg): 1139409“ pročitano 139 409 → bruto 139,409 &lt; neto 702,289): bruto manji od neta, bez tare – OCR je izgubio vodeću
        /// cifru; kandidat d·10^n + bruto koji se slaže sa neto + tara teretnice (± 1 %) postaje bruto, tara = bruto − neto (IZRACUNATO, INTERNO).
        /// </summary>
        private void BrutoBezVodeceCifre(int jobId, int tid, IshodUpisa ishod)
        {
            var g0 = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid);
            if (g0 == null || g0 is DBNull) return;
            var g = Convert.ToInt32(g0);
            var st = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            decimal? D(string k) => st != null && st.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : (decimal?)null;
            var n = D("Neto" + g); var b = D("Bruto" + g); var t = D("Tara" + g);
            var rubB = Skalar("SELECT CASE WHEN Rubrika = N'izračunato' OR TekstIzDokumenta LIKE N'izra_unato%' THEN N'izračunato' ELSE ISNULL(Rubrika, N'') END FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 0", "@j", jobId, "@k", "Bruto" + g) as string ?? "";
            var rucnoM = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona IN (@b, @t) AND RucnoIzmenjeno = 1", "@j", jobId, "@b", "Bruto" + g, "@t", "Tara" + g) != null;
            // bruto koji treba proveriti: manji od neta (OCR) ili izračunat (neto + tara sa spiska) – pročitan bruto iz r25 se ne menja
            if (!(n > 0) || rucnoM || (b > 0 && b >= n && rubB != "izračunato")) return;
            var tTer = Skalar("SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid);
            if (tTer == null || tTer is DBNull || Convert.ToDecimal(tTer) <= 0) return;
            var ocekivano = n.Value + Convert.ToDecimal(tTer);
            var kandidati = new List<(decimal v, string opis)>();
            // (1) broj iz teksta r25 lista grupe (npr. „Gross (kg): 1139409“ koji OCR nije pripisao brutu)
            foreach (var z in ZapisiTl(jobId).Values.Where(x => x.GrupaPosla == g))
                foreach (var r0 in z.R25 ?? new List<long>()) kandidati.Add((r0 / 1000m, "broj iz r25 („" + r0 + "“)"));
            // (2) bruto kome je OCR izgubio vodeću cifru (139 409 → 1 139 409)
            if (b > 0 && b < n)
            {
                var cel = Math.Floor(b.Value).ToString(CultureInfo.InvariantCulture).Length;
                for (int d = 1; d <= 9; d++) kandidati.Add((d * (decimal)Math.Pow(10, cel) + b.Value, "r25 bruto " + b.Value.ToString("0.###", CultureInfo.InvariantCulture) + " t – OCR izgubio vodeću cifru"));
            }
            var izbor = kandidati.Where(x => x.v > n.Value && Math.Abs(x.v - ocekivano) <= 0.01m * ocekivano).OrderBy(x => Math.Abs(x.v - ocekivano)).Select(x => ((decimal v, string opis)?)x).FirstOrDefault();
            if (izbor == null || (b.HasValue && Math.Abs(izbor.Value.v - b.Value) < 0.0005m)) return;
            decimal? nov = izbor.Value.v;
            var p = new PodaciPosla();
            p.Postavi("Bruto" + g, nov.Value, izbor.Value.opis + " (neto + tara teretnice " + ocekivano.ToString("0.###", CultureInfo.InvariantCulture) + " t, ± 1 %)", "r25", 80);
            p.Postavi("Tara" + g, nov.Value - n.Value, "tara = bruto − neto (bruto ispravljen)", "izračunato", 80);
            izvorUpisa = new IzvorUpisa { Dokument = "ispravka bruta iz r25 (OCR – vodeća cifra)", Grupe = { g } };
            try { PrimeniPromene(jobId, st, p, new List<string> { "Bruto" + g, "Tara" + g }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"), null); }
            finally { izvorUpisa = null; }
            ishod.Interno.Add("Posao " + jobId + ", grupa " + g + ": bruto " + (b.HasValue ? b.Value.ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t" : "nije pročitan") + " → " + izbor.Value.opis + "; upisano bruto "
                              + nov.Value.ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t i tara = bruto − neto (slaže se sa teretnicom ± 1 %); proveriti.");
        }

        /// <summary>Kola bez dužine na spisku dobijaju poslednju dužinu istih kola iz dbo.TeretnicaStavke (poreklo „istorija“); inače ostaje NULL.</summary>
        private void DopuniDuzine(SpisakKola s)
        {
            var bez = s.Kola.Where(k => !k.DuzinaM.HasValue).ToList();
            if (bez.Count == 0) return;
            var duz = (DuzineIzIstorije ?? DuzineIzBaze)(bez.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)).Distinct().ToList());
            foreach (var k in bez)
                if (duz.TryGetValue(BrojKolaUic.ZaTeretnicu(k.Broj), out var m) && m >= 5 && m <= 50) { k.DuzinaM = Math.Round(m, 3); k.DuzinaIzvor = "istorija"; }
        }

        /// <summary>
        /// v3.3.13 (C12, O13 – konzervativno): spisak bez posla sa brojem voza (spisak, naslov, ime fajla) – posao poslednjih dana čija je referenca isti voz bez
        /// sufiksa E/F (287 = 287F) i iste stanice spiska kada su pročitane; tačno jedan kandidat → samo predlog („verovatno posao X – nedostaje: kola/r62“), ne vezuje se.
        /// </summary>
        private (int id, string tekst)? VerovatanPosaoSpiska(SpisakKola s, string naslov, string fajl)
        {
            var voz = BrojVozaBezSufiksa(new[] { s.BrojVoza, ExcelCitac.BrojVoza(naslov), ExcelCitac.BrojVoza(System.IO.Path.GetFileNameWithoutExtension(fajl ?? "")) }.FirstOrDefault(x => !string.IsNullOrEmpty(x)));
            if (voz == null) return null;
            var kand = NedavniPoslovi().Where(j => BrojVozaBezSufiksa(ExcelCitac.BrojVozaIzReference(j.Referenca)) == voz).ToList();
            // v3.4.0 (A15, odluka 16.12. t. 11): „287“ (bez oznake = prazan) i „287F“ (pun) su različiti statusi – predlog samo kada spisak kaže pun voz
            var oznS = OznakaVozaIzTeksta(new[] { s.BrojVoza, naslov, System.IO.Path.GetFileNameWithoutExtension(fajl ?? "") });
            bool? spisakPun = s.Kola.Count == 0 ? (bool?)null : s.Kola.All(k => k.Prazna) ? false : s.Kola.All(k => !k.Prazna) && s.Kola.Any(k => k.NetoKg > 0) ? true : (bool?)null;
            kand = kand.Where(j => PredlogPoOznaciDozvoljen(oznS, OznakaVozaIzTeksta(new[] { j.Referenca }), spisakPun)).ToList();
            var otp = (s.OtpravnaTekst ?? "").Length > 0 && pk?.Stanica(s.OtpravnaTekst) is Pogodak po0 && po0.Pouzdanost >= 85 ? po0.Id : null;
            var up = (s.UputnaTekst ?? "").Length > 0 && pk?.Stanica(s.UputnaTekst) is Pogodak pu0 && pu0.Pouzdanost >= 85 ? pu0.Id : null;
            if (otp.HasValue) kand = kand.Where(j => j.Otpravna == otp.Value || j.Otpravna == 0).ToList();
            if (up.HasValue) kand = kand.Where(j => j.Uputna == up.Value || j.Uputna == 0).ToList();
            if (kand.Count != 1) return null;
            return (kand[0].Id, "Verovatno posao " + kand[0].Id + " (voz " + voz + ", referenca „" + kand[0].Referenca + "“) – nedostaje: kola/r62; nije vezano automatski (C12), dodeliti ručno („Dodeli posao“).");
        }

        /// <summary>v3.3.13 (C12): broj voza bez sufiksa E/F („287F“ → „287“); null ako nije broj voza.</summary>
        internal static string BrojVozaBezSufiksa(string voz)
        {
            var mm = System.Text.RegularExpressions.Regex.Match(voz ?? "", @"^\s*(\d{2,6})\s*[EFef]?\s*$");
            return mm.Success ? mm.Groups[1].Value.TrimStart('0') : null;
        }

        /// <summary>v3.3.13 (APP1): broj kola (12 cifara) iz napomene istorije „ručno obrisana kola 37807819979-1 (RB 3) – korisnik“; null ako nije takva napomena.</summary>
        /// <summary>
        /// v3.7.0 (APP „Izmeni stavku“): polja stavki koja je korisnik ručno izmenio (istorija RUCNO „ručno izmenjena stavka X: Kolona“) u ovoj teretnici ili teretnici
        /// istog posla – ključ „cifre kola|Kolona“. Agent ta polja ne prepisuje (granica 5).
        /// </summary>
        private HashSet<string> RucnoIzmenjenaPoljaStavki(int tid, int? jobId)
        {
            var nap = Kolona("SELECT Napomena FROM planiranje.tmpJobsIstorija WHERE Razlog = 'RUCNO' AND Napomena LIKE @n AND (TeretnicaID = @t OR JobID = @j)",
                "@n", Saobracaj.Common.TmpTeretnicaRucno.OznakaIzmenjena + "%", "@t", tid, "@j", (object)jobId ?? -1);
            return KljuceviRucnihPolja(nap);
        }

        /// <summary>v3.8.2 (code-review): kola koja je korisnik ručno dodao („Dodaj stavku“) na ovu teretnicu – cifre broja kola.</summary>
        private HashSet<string> RucnoDodataKola(int tid) => new HashSet<string>(
            Kolona("SELECT NovaVrednost FROM planiranje.tmpJobsIstorija WHERE Razlog = 'RUCNO' AND TeretnicaID = @t AND Napomena LIKE N'ručno dodata kola %'", "@t", tid)
                .Select(BrojKolaUic.Cifre).Where(x => x.Length == 12), StringComparer.Ordinal);

        /// <summary>v3.7.0 (APP): čista funkcija – ključevi „cifre kola|Kolona“ iz napomena istorije (test V370App).</summary>
        internal static HashSet<string> KljuceviRucnihPolja(IEnumerable<string> napomene) =>
            new HashSet<string>((napomene ?? Enumerable.Empty<string>())
                .Select(n => Saobracaj.Common.TmpTeretnicaRucno.RucnoIzmenjenoPolje(n, out var kola, out var kolona) ? kola + "|" + kolona : null).Where(x => x != null), StringComparer.OrdinalIgnoreCase);

        internal static string KoloRucnoObrisano(string napomena)
        {
            var mm = System.Text.RegularExpressions.Regex.Match(napomena ?? "", "^" + System.Text.RegularExpressions.Regex.Escape(Saobracaj.Common.TmpTeretnicaRucno.OznakaObrisana) + @"([\d\s\-]{12,20})");
            if (!mm.Success) return null;
            var c = BrojKolaUic.Cifre(mm.Groups[1].Value);
            return c.Length == 12 ? c : null;
        }

        private void DodajStavku(int tid, StavkaVrednosti st, int? dokId)
        {
            Izvrsi(@"INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, RucKoc, VRNP, RID, Primedba, NamernaGreska, Popisana, DokumentID)
VALUES (@rb, @t, @bk, @s, @o, @du, @ta, @ne, 0, 0, 0, 0, 0, @v, @rid, @pr, 0, 0, @d)",
                "@rb", st.Rb, "@t", tid, "@bk", st.BrojKola, "@s", (object)st.Serija ?? DBNull.Value, "@o", st.Osovine, "@du", (object)st.Duzina ?? DBNull.Value, "@ta", st.Tara, "@ne", st.Neto,
                "@v", (object)st.Vrnp ?? DBNull.Value, "@rid", (object)st.Rid ?? DBNull.Value, "@pr", (object)st.Primedba ?? DBNull.Value, "@d", (object)st.DokumentId ?? (object)dokId ?? DBNull.Value);   // v3.3.11 (D1): stavka nosi svoj list
        }

        private string NhmPosla(int jobId)
        {
            var id = Skalar("SELECT NHM1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            return id == null || id is DBNull ? "" : sif.Nhm.FirstOrDefault(z => z.Id == Convert.ToInt32(id))?.Kod8 ?? "";
        }

        /// <summary>
        /// Stanice teretnice i stavki iz posla (kao u postojećim podacima): StanicaOd/Do i Otpravna/Uputna = deonica KP (Stanica1/Stanica3),
        /// Izvozna = otpravna, Uvozna = krajnja uputna; Dokument = broj otpravljanja iz r62 posla; VRNP iz NHM posla kada ga spisak nema.
        /// </summary>
        /// <summary>v3.3.7 (K24): uputna stanica pročitana sa spiska teretnice (ID teretnice → ID stanice) – ima prednost nad uputnom posla za stavke te teretnice.</summary>
        private readonly Dictionary<int, int> uputnaSpiska = new Dictionary<int, int>();

        /// <summary>v3.3.10 (C1, code-review): stavke teretnice grupe 2 tranzita su povratak (suprotan smer) – stanice lista povratka se ne prepisuju stanicama posla.</summary>
        internal static bool PovratakTranzitaStavke(int? grupa, string vrsta) => grupa == 2 && vrsta == "TRANZIT";

        /// <summary>v3.8.4 (K3): uputna posla (CIT 7) važi za teretnicu grupe 2, a za grupu 1 samo dok odlazak ne postoji. Čista funkcija.</summary>
        internal static bool UputnuMenjaCit7(int grupa, string stanje1, string stanje2) => grupa == 2 || grupa == 1 && stanje2 != "STIGLA" && stanje2 != StanjePripojen;

        private void StaniceTeretnice(int jobId, int tid)
        {
            var kljuc = Skalar("SELECT KljucPosiljke FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) as string ?? "";
            var otp = Regex.Match(kljuc, @"^r62:\d+-\d+-\d+-(\d+)$");
            var nhm = Poklapanje.Nhm4(NhmZaKola(jobId, Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).Select(Convert.ToString)));
            // v3.3.2 (A6): stanica od / do i otpravna stavke = deo puta koji vozi KP za grupu teretnice (dolazak: Stanica1 → Stanica2, odlazak: Stanica2 → Stanica3,
            // tranzit i domaći: Stanica1 → Stanica3); uputna stavke = uputna tovarnog lista; izvozna / uvozna = otpravna / uputna lista
            var j = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null) return;
            int? I(string k) => j.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var g0 = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid);
            var (od, @do) = DeoPutaTeretnice(g0 == null || g0 is DBNull ? (int?)null : Convert.ToInt32(g0), j.TryGetValue("VrstaPosla", out var vp) ? vp as string : null,
                j.TryGetValue("StanjeGrupe1", out var sg1) ? sg1 as string : null, j.TryGetValue("StanjeGrupe2", out var sg2) ? sg2 as string : null, I("Stanica1ID"), I("Stanica2ID"), I("Stanica3ID"));
            // code-review 3.3.10 (C1): grupa 2 spojenog tranzita je povratak – izvozna/uputna/uvozna stavki su stanice lista povratka (upisane pre spajanja);
            // prazne se popunjavaju obrnuto od posla (otpravna povratka = uputna prvog prolaza)
            // v3.7.0 (APP): polje stavke koje je korisnik ručno izmenio („Izmeni stavku“) se ne prepisuje stanicama posla
            string R(string kolona) => Saobracaj.Common.TmpTeretnicaRucno.SqlRucnoPolje(kolona);
            // v3.8.4 (K3, odluka korisnika „CIT-7 … treba da menja I informaciju na cit-23“): uputnu koju je na poslu promenio CIT 7 dobijaju i stavke, ispred uputne
            // sa spiska – i kada spisak stigne posle CIT 7. Uputna posla sa obe grupe pripada grupi 2; ručno menjana polja stavki ostaju.
            var grT = g0 == null || g0 is DBNull ? 0 : Convert.ToInt32(g0);
            var cit7 = I("UputnaID").HasValue && UputnuMenjaCit7(grT, sg1 as string, sg2 as string)
                       && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = 'UputnaID' AND Razlog = 'CIT7' AND ISNULL(NovaVrednost, '') = @u AND ISNULL(Napomena, N'') NOT LIKE N'%nije menjano%'",
                                 "@j", jobId, "@u", Tekst(I("UputnaID"))) != null;
            if (cit7) uputnaSpiska.Remove(tid);
            var povratakTranzita = PovratakTranzitaStavke(g0 == null || g0 is DBNull ? (int?)null : Convert.ToInt32(g0), j.TryGetValue("VrstaPosla", out var vp2) ? vp2 as string : null);
            if (povratakTranzita)
            {
                Izvrsi(@"UPDATE planiranje.tmpTeretnica SET StanicaOd = @od, StanicaDo = @do WHERE ID = @t;
UPDATE s SET Otpravna = CASE WHEN " + R("Otpravna") + @" THEN s.Otpravna ELSE @od END, Izvozna = ISNULL(s.Izvozna, j.UputnaID), Uputna = ISNULL(s.Uputna, COALESCE(j.OtpravnaID, @do)), Uvozna = ISNULL(s.Uvozna, j.OtpravnaID),
    Dokument = ISNULL(s.Dokument, @dok), VRNP = ISNULL(s.VRNP, @nhm)
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpJobs j ON j.ID = t.JobID
WHERE t.ID = @t;", "@ozRucno", Saobracaj.Common.TmpTeretnicaRucno.OznakaIzmenjena, "@t", tid, "@od", (object)od ?? DBNull.Value, "@do", (object)@do ?? DBNull.Value, "@dok", otp.Success ? (object)otp.Groups[1].Value : DBNull.Value, "@nhm", nhm.Length > 0 ? (object)nhm : DBNull.Value);
            }
            else
            Izvrsi(@"UPDATE planiranje.tmpTeretnica SET StanicaOd = @od, StanicaDo = @do WHERE ID = @t;
UPDATE s SET Otpravna = CASE WHEN " + R("Otpravna") + @" THEN s.Otpravna ELSE @od END,
    Uputna = CASE WHEN " + R("Uputna") + @" THEN s.Uputna WHEN @cit7 = 0 AND up.BrojKola IS NOT NULL AND s.Uputna IS NOT NULL THEN s.Uputna ELSE COALESCE(@upSp, j.UputnaID, @do) END,
    Izvozna = CASE WHEN " + R("Izvozna") + @" THEN s.Izvozna ELSE j.OtpravnaID END,
    Uvozna = CASE WHEN " + R("Uvozna") + @" THEN s.Uvozna WHEN @cit7 = 0 AND up.BrojKola IS NOT NULL AND s.Uputna IS NOT NULL THEN s.Uputna ELSE COALESCE(@upSp, j.UputnaID) END, Dokument = ISNULL(s.Dokument, @dok), VRNP = ISNULL(s.VRNP, @nhm)
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpJobs j ON j.ID = t.JobID
OUTER APPLY (SELECT TOP 1 s.BrojKola AS BrojKola FROM planiranje.tmpJobsIstorija i WHERE i.TeretnicaID = t.ID AND i.Kolona = 'Uputna' AND i.Napomena = @usp + s.BrojKola) up
WHERE t.ID = @t;",
                "@cit7", cit7 ? 1 : 0, "@usp", UputnaSaSpiska, "@ozRucno", Saobracaj.Common.TmpTeretnicaRucno.OznakaIzmenjena,
                "@t", tid, "@upSp", uputnaSpiska.TryGetValue(tid, out var upSpisak) ? (object)upSpisak : DBNull.Value, "@od", (object)od ?? DBNull.Value, "@do", (object)@do ?? DBNull.Value, "@dok", otp.Success ? (object)otp.Groups[1].Value : DBNull.Value, "@nhm", nhm.Length > 0 ? (object)nhm : DBNull.Value);
            DokumentPoKolima(jobId, tid, otp.Success ? otp.Groups[1].Value : null);
            RidPoKolima(jobId, tid, j, g0 == null || g0 is DBNull ? (int?)null : Convert.ToInt32(g0));
        }

        /// <summary>
        /// v3.3.9 (V3, 4048 X886/1831, 3698 85/2031, 4540/4541): RID na stavkama teretnice za sve RID prevoze – RID iz r21 svakog lista na kola tog lista;
        /// jedan RID grupe (RIDBroj grupe, svi listovi grupe isti RID ili bez njega) na sva kola grupe (APP pitanje 7). Oblik kao RIDBroj („Kemler/UN“ – ručna praksa
        /// 80/1824). Popunjava se samo prazno polje.
        /// </summary>
        private void RidPoKolima(int jobId, int tid, IDictionary<string, object> j, int? grupa)
        {
            var zapisi = ZapisiTl(jobId).Values.ToList();
            foreach (var (kola, rid) in RidPoKolima(zapisi))
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RID = @r WHERE BrojTeretnice = @t AND BrojKola = @k AND (RID IS NULL OR LTRIM(RID) = '')", "@r", PodaciPosla.Skrati(rid, 60), "@t", tid, "@k", kola);
            if (!grupa.HasValue) return;
            var ridGrupe = j.TryGetValue("RIDBroj" + grupa, out var rg) ? rg as string : null;
            if (RidCeleGrupe(zapisi.Where(z => z.GrupaPosla == grupa.Value), ridGrupe) is string r1)
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RID = @r WHERE BrojTeretnice = @t AND (RID IS NULL OR LTRIM(RID) = '')", "@r", PodaciPosla.Skrati(r1, 60), "@t", tid);
        }

        /// <summary>v3.3.9 (V3): (broj kola, RID) iz zapisa TL koji imaju i RID i kola.</summary>
        internal static List<(string kola, string rid)> RidPoKolima(IEnumerable<ZapisTl> zapisi) =>
            zapisi.Where(z => Common.RidSpisak.Razdvoji(z.Rid).Count == 1)   // v3.8.5 (A4): list sa više RID brojeva – ne zna se čiji je koji, stavka dobija samo svoj
                  .SelectMany(z => z.Kola.Where(k => !string.IsNullOrEmpty(k)).Select(k => (k, z.Rid.Trim())))
                  .GroupBy(x => x.Item1).Where(g => g.Select(x => x.Item2).Distinct().Count() == 1).Select(g => g.First()).ToList();

        /// <summary>v3.3.9 (V3): RID za sva kola grupe – RIDBroj grupe, kada nijedan list grupe nema drugi RID (jedan NHM/RID za ceo posao).</summary>
        internal static string RidCeleGrupe(IEnumerable<ZapisTl> zapisiGrupe, string ridGrupe)
        {
            if (Common.RidSpisak.Razdvoji(ridGrupe).Count != 1) return null;   // v3.8.5 (A4): spisak brojeva nikad ne ide na jedna kola
            var drugi = zapisiGrupe.Select(z => (z.Rid ?? "").Trim()).Where(x => x.Length > 0).Distinct().ToList();
            if (drugi.Count > 1 || (drugi.Count == 1 && !Common.RidSpisak.Isti(drugi[0], ridGrupe))) return null;
            var nhm = zapisiGrupe.Select(z => z.Nhm4 ?? "").Where(x => x.Length > 0).Distinct().Count();
            return nhm > 1 ? null : ridGrupe.Trim();
        }

        /// <summary>
        /// v3.3.9 (V2, korisnik 10.12. u 13:27, primer 4048 – 4 CIM-a po jedna cisterna): broj otpravljanja iz r62 SVAKOG tovarnog lista (kao r18) ide u polje
        /// Dokument stavki kola sa tog lista (oblik kao u ručnim teretnicama – 6 cifara, „091201“). Menja se samo prazno polje ili broj koji je agent upisao
        /// za ceo posao; CIT 23 (CIM Number) i ručni unos imaju prednost.
        /// </summary>
        private void DokumentPoKolima(int jobId, int tid, string dokPosla)
        {
            foreach (var (kola, broj) in DokumentiPoKolima(ZapisiTl(jobId).Values))
                Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET Dokument = @d WHERE BrojTeretnice = @t AND BrojKola = @k AND (Dokument IS NULL OR LTRIM(Dokument) = '' OR Dokument = @dp) AND ISNULL(Dokument, '') <> @d",
                    "@d", broj, "@t", tid, "@k", kola, "@dp", (object)dokPosla ?? DBNull.Value);
        }

        /// <summary>v3.3.9 (V2): (broj kola, broj otpravljanja) iz zapisa TL sa pouzdanom r62 – čista funkcija za test.</summary>
        internal static List<(string kola, string broj)> DokumentiPoKolima(IEnumerable<ZapisTl> zapisi)
        {
            var rez = new Dictionary<string, string>(StringComparer.Ordinal);
            var dvostruka = new HashSet<string>(StringComparer.Ordinal);
            foreach (var z in zapisi)
            {
                var mo = Regex.Match(z.Kljuc ?? "", @"^r62:\d+-\d+-\d+-(\d+)$");
                if (!mo.Success) continue;
                foreach (var k in z.Kola.Where(x => !string.IsNullOrEmpty(x)))
                {
                    if (rez.TryGetValue(k, out var b) && b != mo.Groups[1].Value) dvostruka.Add(k);   // ista kola na dva lista – ne zna se koji
                    rez[k] = mo.Groups[1].Value;
                }
            }
            return rez.Where(kv => !dvostruka.Contains(kv.Key)).Select(kv => (kv.Key, kv.Value)).ToList();
        }

        /// <summary>
        /// v3.3.2 (A6): deo puta koji vozi KP za grupu teretnice – grupa 2 (odlazak): Stanica2 → Stanica3; grupa 1 posla sa Stanicom2 (dolazak): Stanica1 →
        /// Stanica2; tranzit, domaći i posao bez Stanice2: Stanica1 → Stanica3. Grupa nepoznata: grupa koja je stigla (samo grupa 2 → 2).
        /// </summary>
        internal static (int? od, int? @do) DeoPutaTeretnice(int? grupa, string vrsta, string stanje1, string stanje2, int? s1, int? s2, int? s3)
        {
            var g = grupa ?? (stanje2 == "STIGLA" && stanje1 != "STIGLA" ? 2 : 1);
            var tranzit = vrsta == "TRANZIT" || vrsta == "DOMACI";
            // v3.3.10 (C1): povratak spojenog tranzita (grupa 2) ide u suprotnom smeru – Stanica3 → Stanica1
            if (g == 2 && tranzit && !s2.HasValue && grupa.HasValue) return (s3, s1);
            if (g == 2) return (s2 ?? s1, s3);
            if (!tranzit && s2.HasValue) return (s1, s2);
            return (s1, s3);
        }

        /// <summary>Stanica2 (utovarno mesto, „u.m. Pančevo Varoš“) iz zaglavlja spiska, imena fajla i naslova maila – kada posao još nema Stanica2.</summary>
        private void Stanica2IzSpiska(int jobId, List<string> tekstovi, int? dokId)
        {
            // v3.3.14.1 (B2, 16.12.): „X (u.m. Y)“ iz spiska / maila – Y ide u utovarno mesto pravca, Stanica2 se ne menja
            UpisiUtovarnoMesto(jobId, PosaoIzDokumenata.UtovarnoMestoPravca(pk, tekstovi.Select(x => ("spisak / mail", x)).ToArray()), dokId, "SPISAK_KOLA", null);
        }

        /// <summary>
        /// v3.3.14.1 (B2, OP_932): utovarno mesto u postojeći posao – pravac 2 kada je otpravna u Srbiji, a uputna nije (odlazak), inače pravac 1; samo kada je polje pravca
        /// prazno i nije ručno menjano (kasniji dokument popunjava prazno). Vraća true kada je upisano.
        /// </summary>
        private bool UpisiUtovarnoMesto(int jobId, PosaoIzDokumenata.UtovarnoMestoNalaz um, int? dokId, string razlog, IshodUpisa ishod)
        {
            if (um == null || !ImaKolonu("tmpJobs", "UtovarnoMesto1ID")) return false;
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (stari == null) return false;
            var otp = stari["OtpravnaID"] as int?; var up = stari["UputnaID"] as int?;
            // stanica X ispred „u.m.“ mora biti stanica ovog posla (spisak / mail drugog voza ne daje utovarno mesto)
            if (um.XId.HasValue && !new[] { otp, up, stari["Stanica1ID"] as int?, stari["Stanica2ID"] as int?, stari["Stanica3ID"] as int? }.Contains(um.XId)) return false;
            // v3.4.0 (A14, odluka 16.12. t. 9, R-L541): samo „u.m. Y“ bez stanice ispred – Y je stanica pravca, utovarno mesto se ne upisuje. Postojeći posao:
            // Stanica2 se popunjava samo kada je prazna (i nije ručno menjana); druga Stanica2 → samo INTERNO (kasniji dokument ne menja stanicu posla).
            if (um.BezStanice)
            {
                var s2 = stari["Stanica2ID"] as int?;
                var yId = um.Mesto?.Id;
                if (yId.HasValue && s2.HasValue && (GlavnaStanica(s2) == GlavnaStanica(yId))) return false;
                var rucnoS2 = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId);
                // v3.4.0 (code-review): tranzit nema Stanica2, a ponovljen mail / nova verzija (NOVA_VERZIJA_CIM) nikad ne menja stanice posla – tada samo INTERNO
                var tranzitUm = string.Equals((stari["VrstaPosla"] as string ?? "").Trim(), "TRANZIT", StringComparison.OrdinalIgnoreCase);
                if (yId.HasValue && !s2.HasValue && !tranzitUm && razlog != "NOVA_VERZIJA_CIM" && !rucnoS2.Any(x => string.Equals(x, "Stanica2ID", StringComparison.OrdinalIgnoreCase)))
                {
                    var p2 = new PodaciPosla();
                    p2.Postavi("Stanica2ID", um.Mesto, um.Rubrika + " – samo „u.m. " + um.Y + "“ = stanica pravca (odluka 16.12. t. 9)", "");
                    PrimeniPromene(jobId, stari, p2, new List<string> { "Stanica2ID" }, rucnoS2, dokId, razlog, null);
                    ishod?.Promene.Add("posao " + jobId + ": Stanica2 = " + yId + " (samo „u.m. " + um.Y + "“, " + um.Rubrika + ")");
                    return true;
                }
                ishod?.Interno.Add("Posao " + jobId + ": samo „u.m. " + um.Y + "“ bez stanice ispred (" + um.Rubrika + ") – po odluci 16.12. Y je stanica pravca, "
                    + (!yId.HasValue ? "ali „" + um.Y + "“ nije u šifarniku OP_Stanice" : s2.HasValue ? "a posao ima Stanica2 " + s2 + "; stanica nije menjana"
                        : tranzitUm ? "a posao je tranzit (bez Stanica2); stanica nije menjana" : "a stanica posla se ne menja iz ponovljenog maila / ručno menjane Stanica2")
                    + ", utovarno mesto nije upisano; proveriti.");
                return false;
            }
            var g = otp.HasValue && pk.DrzavaStanice(otp.Value) == "SRB" && !(up.HasValue && pk.DrzavaStanice(up.Value) == "SRB") ? 2 : 1;
            string kId = "UtovarnoMesto" + g + "ID", kT = "UtovarnoMesto" + g + "Tekst";
            if (stari[kId] is int || (stari[kT] is string s0 && s0.Trim().Length > 0)) return false;
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId);
            if (rucno.Any(x => string.Equals(x, kId, StringComparison.OrdinalIgnoreCase) || string.Equals(x, kT, StringComparison.OrdinalIgnoreCase))) return false;
            var p = new PodaciPosla();
            string kol;
            if (um.Mesto != null) { p.Postavi(kId, um.Mesto, um.Rubrika, ""); kol = kId; }
            else { p.Postavi(kT, um.Y, "utovarno mesto „" + um.Y + "“ (nije u šifarniku) iz: " + um.Izvorni, um.Rubrika, 70, "", ""); kol = kT; }
            PrimeniPromene(jobId, stari, p, new List<string> { kol }, rucno, dokId, razlog, null);
            ishod?.Promene.Add("posao " + jobId + ": utovarno mesto " + g + " = " + (um.Mesto?.Id?.ToString() ?? um.Y) + " (" + um.Rubrika + ")");
            return true;
        }

        /// <summary>
        /// v3.3.5 (C1/C2): oznaka voza iz reference teretnice („voz 280“, „Odjava natovarenih vagona - voz br. 26G742 …“) je isti voz kao broj voza / referenca lista
        /// („280F“, „280 F“, „26G742“): cela oznaka u tekstu, ili isti broj voza (cifre) kada se oznake razlikuju samo slovom E/F i razmakom.
        /// </summary>
        /// <summary>v3.3.11 (D2, UID 2676 „7.xls“, R-L363): referenca koja je broj ugovora / ponude („KP 42/26“, „RC 10/2026“, normalizovano „KP4226“) –
        /// nije oznaka voza; spisak se po njoj nikad ne vezuje sam.</summary>
        internal static bool ReferencaUgovora(string referenca)
        {
            var r = (referenca ?? "").Trim();
            if (r.Length == 0) return false;
            if (Regex.IsMatch(r, @"^(?:\p{L}{1,5}\s*)?\d{1,5}\s*/\s*(?:\d{2}|\d{4})$")) return true;
            return Regex.IsMatch(NormOznaka(r), @"^KP\d{3,8}$");
        }

        /// <summary>v3.3.11 (D2): razlog veze teretnice po oznaci voza (broj voza posla, referenca posla koja nije ugovor) ili null.</summary>
        internal static string RazlogVezePoOznaci(string refTeretnice, string brojVoza, string ref8)
        {
            if (IstiVozOznake(refTeretnice, brojVoza)) return "broj voza " + brojVoza;
            if (!ReferencaUgovora(ref8) && IstiVozOznake(refTeretnice, ref8)) return "broj voza " + ((brojVoza ?? "").Length > 0 ? brojVoza : ref8);
            return null;
        }

        internal static bool IstiVozOznake(string tekstTeretnice, string voz)
        {
            var v = NormOznaka(voz ?? "");
            if (v.Length < 3 || !Regex.IsMatch(v, @"\d")) return false;
            var cele = CeleOznake(tekstTeretnice ?? "");
            if (cele.Contains(v)) return true;
            var mv = Regex.Match(v, @"^(\d{2,5})[EF]?$");
            if (!mv.Success) return false;
            var b = mv.Groups[1].Value.TrimStart('0');
            return cele.Any(x => Regex.Match(x, @"^(\d{2,5})[EF]?$") is var mx && mx.Success && mx.Groups[1].Value.TrimStart('0') == b);
        }

        /// <summary>
        /// v3.3.7 (V1, voz 288 / posao 3709: teretnica 2021 „CIT23 za voz br. 279“ pripojena po istim kolima šatla): broj voza koji spisak izričito navodi
        /// („voz br. 279“, „Vlak 288“, „train no. 51“, „CIT23 voz 280F“) – samo cifre, bez E/F; "" kada ga nema.
        /// </summary>
        /// <summary>
        /// v3.3.14 (A3, UID 3735): vozila na spisku su predmet prevoza – NHM 8601–8606 (vozila na sopstvenim točkovima) u r24 tovarnog lista maila ili na
        /// spisku, ili su brojevi vozila sa spiska navedeni u r21 lista („EMU 04, 05 … -9472 441 1507-9“).
        /// </summary>
        internal static bool VozilaKaoRoba(SpisakKola spisak, IEnumerable<Dokument> dokumenti)
        {
            if (spisak == null) return false;
            bool Nhm860(string x) => System.Text.RegularExpressions.Regex.IsMatch(x ?? "", @"(?<!\d)860[1-6]");
            if (spisak.Kola.Any(k => Nhm860(k.Nhm))) return true;
            var cim = (dokumenti ?? Enumerable.Empty<Dokument>()).Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim).ToList();
            if (cim.Any(c => Nhm860(c.R24?.Tekst) || (c.R24?.Stavke ?? new List<SifraTekst>()).Any(s => Nhm860(s.Sifra)))) return true;
            var r21 = string.Join(" ", cim.Select(c => BrojKolaUic.Cifre(c.R21?.Tekst ?? "")));
            var vozila = spisak.Kola.Where(k => JeVucnoVozilo(k.Broj)).Select(k => BrojKolaUic.Cifre(k.Broj)).Where(b => b.Length >= 11).ToList();
            return vozila.Count > 0 && r21.Length > 0 && vozila.Any(b => r21.Contains(b.Substring(0, 11)));
        }

        /// <summary>v3.3.7 (K21): UIC broj vučnog vozila (12 cifara, prva cifra 9 – lokomotiva, „91 56 6383 220-1“) nije broj kola.</summary>
        internal static bool JeVucnoVozilo(string broj)
        {
            var c = BrojKolaUic.Cifre(broj ?? "");
            return c.Length == 12 && c[0] == '9';
        }

        /// <summary>v3.3.7 (V3): ime fajla tranzitne / izvozne deklaracije (T1, T2, TAD, MRN, NCTS, EAD) koje nije spisak ni tovarni list.</summary>
        internal static bool FajlDeklaracije(string fajl)
        {
            var ime = System.IO.Path.GetFileNameWithoutExtension(fajl ?? "").ToLowerInvariant();
            if (Regex.IsMatch(ime, @"cit|spisak|wagon|wagen|vagon|vykaz|wykaz|teretnica|k-?200|kol-?65|cim|cuv|tovarni")) return false;
            return Regex.IsMatch(ime, @"(^|[^a-z0-9])(t-?1|t-?2|tad|ncts|mrn|ead)([^a-z]|$)");
        }

        internal static string VozSpiska(string tekst)
        {
            var mv = Regex.Match(tekst ?? "", @"(?i)(?<![\p{L}])(?:voz[a]?|vlak[a]?|train|zug|tren|treno|poci[aą]g)[\s_.\-]*(?:br\.?|broj|no\.?|nr\.?|number|n°)?[\s_.:\-]*0*(\d{2,5})\s?[EF]?(?!\d)");
            return mv.Success ? mv.Groups[1].Value : "";
        }

        /// <summary>
        /// v3.3.7 (V1): oznaka voza iz imena fajla / naslova spiska presuđuje između spiskova (izuzetak od 1.1.1) – spisak drugog broja voza nije spisak posla,
        /// i kada ima ista kola (šatl istih kola vozi pod više brojeva). true samo kada su oba broja poznata i različita.
        /// </summary>
        internal static bool DrugiVozSpiska(string tekstSpiska, string vozPosla)
        {
            var a = VozSpiska(tekstSpiska);
            var b = Regex.Match(NormOznaka(vozPosla ?? ""), @"^0*(\d{2,5})[EF]?$");
            return a.Length > 0 && b.Success && a != b.Groups[1].Value;
        }

        /// <summary>v3.3.7 (V1): spisak iz ranijeg obrta šatla – primljen više od ObrtDrugiDana (4) dana pre dokumenta posla.</summary>
        internal static bool SpisakRanijegObrta(DateTime? primljenSpisak, DateTime primljenDokument) =>
            primljenSpisak.HasValue && (primljenDokument - primljenSpisak.Value).TotalDays > ObrtDrugiDana;

        /// <summary>Nepovezane teretnice (spisak pre tovarnog lista) za posao: isti voz, ista kola, r62 ili isti dosije. Vraća broj povezanih.</summary>
        /// <summary>
        /// v3.3.7 (K14, UID 2279 – CUV jednih kola i spisak voza 293 od 27 kola): spisak bar 3 puta većeg broja kola od posla, čija većina kola nije u poslu,
        /// nije spisak tog posla (čista funkcija, test V337).
        /// </summary>
        internal static bool SpisakNijePosla(int kolaSpiska, int istihKola, int kolaPosla) =>
            kolaPosla > 0 && kolaSpiska >= 3 * kolaPosla && istihKola < 0.5 * kolaSpiska;

        private int PoveziNepovezane(int jobId, PodaciPosla p, MailZaUpis m, IshodUpisa ishod)
        {
            var nepovezane = new List<(int id, string ref_, string kp, string kljuc, string ime, DateTime? prim)>();
            using (var cmd = Komanda(@"SELECT t.ID, ISNULL(t.Referenca, ''), ISNULL(t.KljucPosiljke, ''), ISNULL(t.KljucSpiska, ''),
ISNULL((SELECT TOP 1 d.ImeFajla FROM planiranje.tmpDokument d WHERE d.ID = t.DokumentID), '') + N' ' + ISNULL((SELECT TOP 1 d.Naslov FROM planiranje.tmpDokument d WHERE d.ID = t.DokumentID), ''),
(SELECT MIN(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.TeretnicaID = t.ID OR d.ID = t.DokumentID)
FROM planiranje.tmpTeretnica t WHERE t.JobID IS NULL AND t.Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz("t"), "@dana", DanaZaVezu))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) nepovezane.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? "" : r.GetString(4), r.IsDBNull(5) ? (DateTime?)null : r.GetDateTime(5)));
            if (nepovezane.Count == 0) return 0;
            var dosijeUid = new HashSet<long>((m.Dosije?.Mailovi ?? new List<string>()).Select(x => Regex.Match(x ?? "", @"^UID (\d+)$")).Where(x => x.Success).Select(x => long.Parse(x.Groups[1].Value)));
            // v3.3.7 (K14, UID 2279): broj kola posla – kola listova ili broj kola grupe (r21) – spisak voza od 27 kola nije spisak CUV-a jednih kola
            int BrojKolaV(string k) => p.V.TryGetValue(k, out var bv) && bv != null && !(bv is DBNull) && double.TryParse(Convert.ToString(bv, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var bd) ? (int)bd : 0;
            var brojKolaPosla = Math.Max(p.Kola.Count, Math.Max(BrojKolaV("BrojKola1"), BrojKolaV("BrojKola2")));
            int n = 0;
            foreach (var t in nepovezane)
            {
                var razlog = "";
                List<string> KolaT() => Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t.id).Select(BrojKolaUic.Cifre).ToList();
                // v3.3.5 (C3, arhiva UID 732 – GG055+GG057): zahtev za OM broj nije spisak posla – ne vezuje se naknadno (ušao bi u zbir masa i zamene teretnica)
                var imeZ = Skalar("SELECT d.ImeFajla FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", t.id) as string;
                if (JeZahtevZaOm(t.ref_) || JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(imeZ ?? ""))) continue;
                var ref8 = p.V.TryGetValue("Referenca", out var rv) ? rv as string ?? "" : "";
                if (t.kp.Length > 0 && t.kp == p.KljucPosiljke) razlog = "r62";
                else if (p.BrojVoza.Length > 0 && (ExcelCitac.BrojVoza(t.ref_) == p.BrojVoza || t.kljuc.StartsWith("voz:" + p.BrojVoza + "#"))) razlog = "broj voza " + p.BrojVoza;
                // v3.3.5 (C1/C2: „voz 280“ ↔ CIM 280F, „Odjava … voz br. 26G742“ ↔ CIM 26G742): isti voz i kada se oznaka piše drugačije (280 = 280F = „280 F“)
                else if (RazlogVezePoOznaci(t.ref_, p.BrojVoza, ref8) is string rzV) razlog = rzV;   // v3.3.11 (D2): referenca ugovora nije oznaka voza
                else if (p.Kola.Count > 0)
                {
                    var kola = KolaT();
                    if (kola.Count > 0 && kola.Intersect(p.Kola).Count() >= 0.6 * Math.Min(kola.Count, p.Kola.Count) && SpisakNijePosla(kola.Count, kola.Intersect(p.Kola).Count(), brojKolaPosla))
                        ishod.Napomene.Add("Teretnica " + t.id + " (" + kola.Count + " kola) nije vezana za posao " + jobId + " – posao ima " + brojKolaPosla + " kola, a samo " + kola.Intersect(p.Kola).Count() + " kola spiska su kola posla (v3.3.7 K14)");
                    else if (kola.Count > 0 && kola.Intersect(p.Kola).Count() >= 0.6 * Math.Min(kola.Count, p.Kola.Count))
                    {
                        // v3.3.7 (V1, voz 288 / 3709 ← teretnica 2021 voza 279): ista kola šatla nisu dovoljna – spisak drugog broja voza ili iz ranijeg obrta se ne vezuje
                        var vozP = p.BrojVoza.Length > 0 ? p.BrojVoza : ReferencaUgovora(ref8) ? "" : ref8;   // v3.3.11 (D2)
                        if (DrugiVozSpiska(t.ref_ + " " + t.ime, vozP))
                            ishod.Napomene.Add("Teretnica " + t.id + " (ista kola) nije vezana za posao " + jobId + " – spisak voza " + VozSpiska(t.ref_ + " " + t.ime) + ", posao voza " + vozP + " (v3.3.7 V1)");
                        else if (SpisakRanijegObrta(t.prim, m.Primljeno))
                            ishod.Napomene.Add("Teretnica " + t.id + " (ista kola) nije vezana za posao " + jobId + " – spisak iz ranijeg obrta (" + t.prim.Value.ToString("dd.MM.yyyy") + ") (v3.3.7 V1)");
                        else razlog = "ista kola";
                    }
                }
                // v3.3.7 (V1): isti broj voza šatla se ponavlja svake nedelje – spisak istog broja voza iz ranijeg obrta (> 4 dana) nije spisak ovog posla
                if (razlog.StartsWith("broj voza", StringComparison.Ordinal) && SpisakRanijegObrta(t.prim, m.Primljeno))
                {
                    ishod.Napomene.Add("Teretnica " + t.id + " (" + razlog + ") nije vezana za posao " + jobId + " – spisak iz ranijeg obrta (" + t.prim.Value.ToString("dd.MM.yyyy") + ") (v3.3.7 V1)");
                    continue;
                }
                // v3.8.5 (B9, N157 – UID 5817 spisak 22 kola, UID 5886 CUV „22"P" Leere kesselwagen“, r18 „Lt. Wagenliste“ → 10966): list bez brojeva kola i spisak iz iste
                // niti (odgovor na mail spiska ili isti naslov), isti broj kola, najviše 10 dana ranije
                if (razlog.Length == 0 && p.Kola.Count == 0 && brojKolaPosla >= 2 && t.prim.HasValue && Math.Abs((m.Primljeno - t.prim.Value).TotalDays) <= 10 && KolaT().Count == brojKolaPosla
                    && Red("SELECT TOP 1 d.MessageID, d.Naslov FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", t.id) is Dictionary<string, object> dn
                    && (dn["MessageID"] is string mid && mid.Length > 0 && m.Prethodni.Contains(mid) || dn["Naslov"] is string nas && NaslovNiti(nas).Length >= 12 && NaslovNiti(nas) == NaslovNiti(m.Naslov)))
                    razlog = "spisak iz iste niti, " + brojKolaPosla + " kola";
                if (razlog.Length == 0 && dosijeUid.Count > 0)
                {
                    var uid = Skalar("SELECT TOP 1 d.UID FROM planiranje.tmpDokument d WHERE d.TeretnicaID = @t AND d.Sanduce = @s", "@t", t.id, "@s", N(m.Sanduce, 200));
                    if (uid != null && !(uid is DBNull) && dosijeUid.Contains(Convert.ToInt64(uid))) razlog = "dosije pošiljke";
                    // v3.3.7 (K14): ni dosije ne vezuje spisak mnogo većeg broja kola čija kola nisu kola posla
                    if (razlog.Length > 0 && p.Kola.Count > 0 && KolaT() is List<string> kd && kd.Count > 0 && SpisakNijePosla(kd.Count, kd.Intersect(p.Kola).Count(), brojKolaPosla))
                    {
                        ishod.Napomene.Add("Teretnica " + t.id + " (" + kd.Count + " kola, dosije pošiljke) nije vezana za posao " + jobId + " – posao ima " + brojKolaPosla + " kola (v3.3.7 K14)");
                        razlog = "";
                    }
                }
                if (razlog.Length == 0) continue;
                Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @j, Izmenjeno = SYSDATETIME() WHERE ID = @t AND JobID IS NULL", "@j", jobId, "@t", t.id);
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @j WHERE TeretnicaID = @t AND JobID IS NULL", "@j", jobId, "@t", t.id);
                Istorija(jobId, t.id, "JobID", null, jobId.ToString(), null, "SPISAK_KOLA", "naknadno povezan spisak (" + razlog + ")");
                // v3.1 (3.0.6 tačka 5.6, UID 008 → 009): događaji iz maila tog spiska (BROJ_VOZA 264…) se vezuju za isti posao
                if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null)
                {
                    var vezano = IzvrsiBroj(@"UPDATE e SET JobID = @j FROM planiranje.tmpJobsDogadjaj e
WHERE e.JobID IS NULL AND e.DokumentID IN (SELECT d2.ID FROM planiranje.tmpDokument d1 JOIN planiranje.tmpDokument d2 ON d2.UID = d1.UID AND d2.Sanduce = d1.Sanduce WHERE d1.TeretnicaID = @t)" + Iz("e"), "@j", jobId, "@t", t.id);
                    if (vezano > 0) ishod.Napomene.Add("naknadno vezano " + vezano + " događaja iz maila spiska (" + razlog + ") za posao " + jobId);
                }
                StaniceTeretnice(jobId, t.id);
                PosaoIzTeretnice(jobId, t.id, Skalar("SELECT DokumentID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", t.id) is int d ? d : (int?)null, "SPISAK_KOLA", ishod);
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------------------------------------- SQL pomoćne

        /// <summary>DBNull → "" (poređenje sa ISNULL(kolona, '')).</summary>
        private static object Prazno(object v) => v is DBNull ? "" : v;

        private static object N(string s, int max) => string.IsNullOrEmpty(s) ? (object)DBNull.Value : s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        private static object Db(object v)
        {
            if (v == null) return DBNull.Value;
            if (v is string s) return s.Length == 0 ? (object)DBNull.Value : s;
            return v;
        }

        /// <summary>v3.3.5 (A2): prva SQL greška u tekućoj transakciji (deadlock 1205 i sl.) – pravi uzrok kada kasnije padne „SqlTransaction has completed“.</summary>
        internal SqlException PrvaSqlGreska;

        /// <summary>v3.4.0 (code-review): SQL greška koju kod svesno guta (predlozi, kandidati) ostaje zabeležena kao prva greška transakcije – kasniji prekid
        /// („SqlTransaction has completed“) tada nije „bez uzroka“ i ne ponavlja se kao privremen (F0.6), osim kada je sama greška privremena (deadlock).</summary>
        internal void ZabeleziSqlGresku(SqlException ex) { if (ex != null && PrvaSqlGreska == null) PrvaSqlGreska = ex; }

        private T Sql<T>(Func<T> f)
        {
            try { return f(); }
            catch (SqlException ex) { if (PrvaSqlGreska == null) PrvaSqlGreska = ex; throw; }
        }

        private SqlCommand Komanda(string sql, params object[] arg)
        {
            // v3.3.5 (A2): transakcija koju je server već vratio (deadlock, XACT_ABORT) se nikad više ne koristi
            if (tx != null && tx.Connection == null)
                throw new UpisPrekinutException(PrvaSqlGreska);
            var cmd = new SqlCommand(Sifarnici.Tmp(sql, Prefiks), c, tx) { CommandTimeout = 120 };
            for (int i = 0; i + 1 < arg.Length; i += 2)
            {
                var v = arg[i + 1] ?? DBNull.Value;
                var p = cmd.Parameters.AddWithValue((string)arg[i], v);
                if (v is string || v is DBNull) { p.SqlDbType = SqlDbType.NVarChar; p.Size = -1; }
                if (v is DateTime) p.SqlDbType = SqlDbType.DateTime2;
            }
            duz.Prilagodi(cmd);   // v3.6.0 (T1): tekst duži od kolone se skraćuje – dužina nikad ne poništava upis maila
            return cmd;
        }

        private void Izvrsi(string sql, params object[] arg) { using (var cmd = Komanda(sql, arg)) Sql(() => cmd.ExecuteNonQuery()); }
        private int IzvrsiBroj(string sql, params object[] arg) { using (var cmd = Komanda(sql, arg)) return Sql(() => cmd.ExecuteNonQuery()); }

        private object Skalar(string sql, params object[] arg)
        {
            using (var cmd = Komanda(sql, arg))
            {
                var v = Sql(() => cmd.ExecuteScalar());
                return v is DBNull ? null : v;
            }
        }

        private Dictionary<string, object> Red(string sql, params object[] arg)
        {
            var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = Komanda(sql, arg))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        if (r.Read()) for (int i = 0; i < r.FieldCount; i++) red[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                    return 0;
                });
            return red;
        }

        private List<string> Kolona(string sql, params object[] arg)
        {
            var l = new List<string>();
            using (var cmd = Komanda(sql, arg))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) if (!r.IsDBNull(0)) l.Add(Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture));
                    return 0;
                });
            return l;
        }
    }
}
