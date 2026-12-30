using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Operativni plan za 24 h iz planiranje.tmpJobs (forma „tmpJOBS“). U ovom folderu nema baze ni ekrana: ulaz puni TmpPlanUlazRepo.
    internal static class VrstaZadatka
    {
        internal const string Prevoz = "PREVOZ", Rezi = "REZI", Manevra = "MANEVRA", Rasprema = "RASPREMA", Cekanje = "CEKANJE", Pauza = "PAUZA";

        internal static string Naziv(string v)
        {
            switch (v)
            {
                case Prevoz: return "Prevoz";
                case Rezi: return "Reži";
                case Manevra: return "Manevra";
                case Rasprema: return "Raspremljena";
                case Cekanje: return "Čekanje";
                default: return "Pauza";
            }
        }
    }

    // Odakle su poslovi plana. Planovi raznih izvora su nezavisni, a isti broj posla u dva izvora nije isti posao.
    internal static class IzvorPlana
    {
        internal const string Cim = "CIM", Najava = "NAJAVA", Operatika = "OPERATIKA";
        internal static readonly string[] Svi = { Cim, Najava, Operatika };

        internal static string Naziv(string i) { return i == Najava ? "Plan iz najave" : i == Operatika ? "Plan-Operatika" : "Plan"; }
        // Voz iz nalepljenog teksta koji nema najavu nosi negativan broj, a prikazuje se ono što u tekstu piše.
        internal static string Broj(int id, string oznaka) { return id > 0 ? id.ToString() : string.IsNullOrEmpty(oznaka) ? "bez broja" : oznaka; }
        // Ključ posla iz tmpJobs ostaje „ID/grupa“, kao u ranijim verzijama; ostali nose i izvor.
        internal static string Posao(string izvor, int id) { return izvor == null || izvor == Cim ? id.ToString() : izvor + ":" + id; }
        internal static string Kljuc(string izvor, int id, int grupa) { return Posao(izvor, id) + "/" + grupa; }
    }

    internal static class UlogaLok
    {
        internal const string Vucna = "VUCNA", Druga = "DRUGA", PreveziSe = "PREVOZI_SE";
    }

    internal static class IzvorOsobe
    {
        internal const string Turnus = "TURNUS", NaPoziv = "NA_POZIV", Dezurstvo = "DEZURSTVO", Rucno = "RUCNO", Nedostaje = "NEDOSTAJE";

        internal static string Naziv(string i)
        {
            switch (i)
            {
                case NaPoziv: return "na poziv";
                case Dezurstvo: return "dežurstvo";
                case Rucno: return "ručno";
                case Nedostaje: return "NEDOSTAJE";
                default: return "turnus";
            }
        }
    }

    // Parametri iz planiranje.tmpPlanParametar; podrazumevane vrednosti su iste kao u OP_950.
    internal sealed class TmpParametri
    {
        internal readonly Dictionary<string, decimal> Vrednosti = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        private decimal V(string kljuc, decimal podrazumevano)
        {
            decimal v;
            return Vrednosti.TryGetValue(kljuc, out v) ? v : podrazumevano;
        }

        internal int PeriodDana { get { return (int)V("PERIOD_DANA", 15); } }
        internal double HorizontH { get { return (double)V("HORIZONT_H", 24); } }
        internal int PauzaMin { get { return (int)V("PAUZA_MIN", 180); } }
        internal decimal[] Krugovi { get { return new[] { V("KRUG_1_KM", 20), V("KRUG_2_KM", 50), V("KRUG_3_KM", 100) }; } }
        internal int BrojPrevoza { get { return (int)V("BROJ_PREVOZA", 10); } }
        internal int RacunMaxS { get { return (int)V("RACUN_MAX_S", 60); } }
        internal decimal MaxReziKm { get { return V("MAX_REZI_KM_PO_POSLU", 250); } }
        internal decimal BrzinaBezVmax { get { return V("BRZINA_TABLICE_BEZ_VMAX_KMH", 30); } }
        internal decimal GpsStanicaKm { get { return V("GPS_STANICA_KM", 2); } }
        internal decimal FaktorDveLok { get { return V("FAKTOR_DVE_LOK", 0.9m); } }
        internal decimal EkstremPct { get { return V("EKSTREM_PCT", 40); } }
        internal int MinPrevoza { get { return (int)V("MIN_PREVOZA", 3); } }
        internal decimal BrzinaVoz { get { return V("BRZINA_VOZ_KMH", 40); } }
        internal decimal BrzinaRezi { get { return V("BRZINA_REZI_KMH", 50); } }
        internal double RucnaPozicijaH { get { return (double)V("RUCNA_POZICIJA_H", 24); } }
        internal double MaxCekanjeH { get { return (double)V("MAX_CEKANJE_H", 6); } }
        internal decimal UsponBezPodatka { get { return V("USPON_BEZ_PODATKA_PROMIL", 5); } }
        internal decimal MinDeoPutaKm { get { return V("MIN_DEO_PUTA_KM", 30); } }
        internal int ManevraMin { get { return (int)V("MANEVRA_MIN", 120); } }
        internal decimal ManevraKrugKm { get { return V("MANEVRA_KRUG_KM", 30); } }
        internal double RaspremaOdH { get { return (double)V("RASPREMA_OD_H", 4); } }
        internal decimal BrzinaPutaOsoblja { get { return V("BRZINA_PUTA_OSOBLJA_KMH", 50); } }
        internal double MaxRadPozivH { get { return (double)V("MAX_RAD_POZIV_H", 12); } }
        internal double TezinaRezi { get { return (double)V("TEZINA_REZI", 1); } }
        internal double TezinaKasnjenje { get { return (double)V("TEZINA_KASNJENJE", 3); } }
        internal double TezinaStajanje { get { return (double)V("TEZINA_STAJANJE", 0.2m); } }
        internal double TezinaNeprevezen { get { return (double)V("TEZINA_NEPREVEZEN", 1000); } }
        internal double TezinaBezMasinovodje { get { return (double)V("TEZINA_BEZ_MASINOVODJE", 120); } }
        // Dorada v2 (OP_951): novi ključevi; stari zadržavaju značenje zbog ranije verzije aplikacije.
        internal double ProduzenjeSmeneMin { get { return (double)V("PRODUZENJE_SMENE_MAX_MIN", 60); } }
        internal double SmenaCekanjeMin { get { return (double)V("SMENA_CEKANJE_MAX_MIN", 120); } }
        internal int PripremaNaPocetkuMin { get { return (int)V("PRIPREMA_NA_POCETKU_MIN", 60); } }
        internal decimal VmaxTeretnog { get { return V("VMAX_TERETNOG_VOZA_KMH", 100); } }
        internal decimal MinBrzinaUpozorenje { get { return V("MIN_BRZINA_UPOZORENJE_KMH", 25); } }
        internal double DodatakPolazakMin { get { return (double)V("DODATAK_POLAZAK_STAJANJE_MIN", 5); } }
        internal double MaxOdnosVoz { get { return (double)V("MAX_ODNOS_VOZ", 3); } }
        internal double MaxOdnosRezi { get { return (double)V("MAX_ODNOS_REZI", 2.5m); } }
        internal double TezinaSatVoznje { get { return (double)V("TEZINA_SAT_VOZNJE", 1); } }
        internal decimal ObilazakUmestoReziKm { get { return V("OBILAZAK_UMESTO_REZI_KM", 30); } }
        internal int PrimopredajaMin { get { return (int)V("PRIMOPREDAJA_MIN", 10); } }
        internal double TezinaSatBezMasinovodje { get { return (double)V("TEZINA_SAT_BEZ_MASINOVODJE", 30); } }
        // Dorada v3 (OP_952).
        internal bool DesniKolosekRast { get { return V("DESNI_KOLOSEK_RAST_STACIONAZE", 1) != 0; } }
        internal int ZatvorKolosekaMin { get { return (int)V("ZATVOR_KOLOSEKA_DODATAK_MIN", 15); } }
        internal decimal SpojBezZnanjaKm { get { return V("SPOJ_BEZ_ZNANJA_KM", 25); } }
        // Zamenjuje SPREMNOST_BEZ_ETD_MIN: ukupno stajanje kola od dolaska do odlaska, sa pregledom i manevrom.
        internal int StajanjeKolaMin { get { return (int)V("STAJANJE_KOLA_BEZ_ETD_MIN", 180); } }
        internal double TezinaDizelPodMrezom { get { return (double)V("TEZINA_DIZEL_POD_MREZOM_KM", 0.5m); } }
        internal double TezinaSmenjivanje { get { return (double)V("TEZINA_SMENJIVANJE", 5); } }
        internal double MinVoznjaPrelazH { get { return (double)V("MIN_VOZNJA_PRELAZ_H", 2); } }
        internal double TezinaPrelazSmene { get { return (double)V("TEZINA_PRELAZ_SMENE", 20); } }
        // Dorada v4 (OP_953): prvo redovni, prevoz osoblja automobilima i mesto smene.
        internal double CekanjeRedovnogH { get { return (double)V("CEKANJE_REDOVNOG_H", 2); } }
        internal int AutoMesta { get { return (int)V("AUTO_MESTA", 5); } }
        internal double AutoFaktorBrzine { get { return (double)V("AUTO_FAKTOR_BRZINE", 0.85m); } }
        internal double AutoGuzvaPct { get { return (double)V("AUTO_GUZVA_PCT", 10); } }
        internal double AutoGuzvaSpicPct { get { return (double)V("AUTO_GUZVA_SPIC_PCT", 30); } }
        internal double AutoSkretanjeMin { get { return (double)V("AUTO_SKRETANJE_MAX_MIN", 30); } }
        internal double AutoStaniceKm { get { return (double)V("AUTO_STANICA_KM", 5); } }
        internal double AutoGpsH { get { return (double)V("AUTO_GPS_MAX_H", 24); } }
        internal double PovratakCekanjeMin { get { return (double)V("POVRATAK_CEKANJE_MIN", 60); } }
        internal int LokPutnikaMax { get { return (int)V("LOK_PUTNIKA_MAX", 2); } }
        internal double SmenaNajranijeMin { get { return (double)V("SMENA_NAJRANIJE_MIN", 120); } }
        // Dorada v6: redovni dolazi najviše toliko pre preuzimanja.
        internal double DolazakPreH { get { return (double)V("DOLAZAK_PRE_PREUZIMANJA_MAX_H", 2); } }
        // Dorada v7: presedanje u povratku i dolasku, čekanje kolege koji vozi i način izbora smena.
        internal double PresedanjeCekaMin { get { return (double)V("PRESEDANJE_CEKANJE_MAX_MIN", 60); } }
        internal double PresedanjeRezervaMin { get { return (double)V("PRESEDANJE_REZERVA_MIN", 30); } }
        internal double KolegaCekaMin { get { return (double)V("KOLEGA_CEKA_MAX_MIN", 120); } }
        internal bool NovIzborSmena { get { return V("IZBOR_SMENA", 0) == 1; } }
        internal double SmenaCekaPosaduMin { get { return (double)V("SMENA_CEKA_POSADU_MIN", 60); } }
        // Dorada v5 (OP_954): najave i nalepljen plan.
        internal decimal NajavaMinPoKolima { get { return V("NAJAVA_MIN_T_PO_KOLIMA", 8); } }
        internal decimal NajavaMaxPoKolima { get { return V("NAJAVA_MAX_T_PO_KOLIMA", 125); } }
        internal double OperatikaVeceH { get { return (double)V("OPERATIKA_VECE_H", 19); } }
        internal double OperatikaSutraH { get { return (double)V("OPERATIKA_SUTRA_H", 7); } }
    }

    // Parametri pročitani jednom: pretraga ih traži milionima puta, a čitanje iz rečnika po nazivu se tada oseti.
    internal sealed class TmpBrziParametri
    {
        internal readonly decimal BrzinaPutaOsoblja, BrzinaRezi, BrzinaVoz, GpsStanicaKm, MaxReziKm, MinDeoPutaKm, ObilazakUmestoReziKm, SpojBezZnanjaKm;
        internal readonly decimal[] Krugovi;
        internal readonly double HorizontH, MaxCekanjeH, MaxRadPozivH, MinVoznjaPrelazH, ProduzenjeSmeneMin, RaspremaOdH, SmenaCekanjeMin, TezinaBezMasinovodje, TezinaDizelPodMrezom, TezinaKasnjenje, TezinaNeprevezen, TezinaRezi, TezinaSatVoznje, TezinaSmenjivanje, TezinaStajanje;
        internal readonly int PauzaMin, PeriodDana, PrimopredajaMin, PripremaNaPocetkuMin, RacunMaxS;
        internal readonly double CekanjeRedovnogH, SmenaNajranijeMin, SmenaCekaPosaduMin;

        internal TmpBrziParametri(TmpParametri p)
        {
            BrzinaPutaOsoblja = p.BrzinaPutaOsoblja; BrzinaRezi = p.BrzinaRezi; BrzinaVoz = p.BrzinaVoz; GpsStanicaKm = p.GpsStanicaKm;
            MaxReziKm = p.MaxReziKm; MinDeoPutaKm = p.MinDeoPutaKm; ObilazakUmestoReziKm = p.ObilazakUmestoReziKm; SpojBezZnanjaKm = p.SpojBezZnanjaKm;
            Krugovi = p.Krugovi;
            HorizontH = p.HorizontH; MaxCekanjeH = p.MaxCekanjeH; MaxRadPozivH = p.MaxRadPozivH; MinVoznjaPrelazH = p.MinVoznjaPrelazH;
            ProduzenjeSmeneMin = p.ProduzenjeSmeneMin; RaspremaOdH = p.RaspremaOdH; SmenaCekanjeMin = p.SmenaCekanjeMin; TezinaBezMasinovodje = p.TezinaBezMasinovodje;
            TezinaDizelPodMrezom = p.TezinaDizelPodMrezom; TezinaKasnjenje = p.TezinaKasnjenje; TezinaNeprevezen = p.TezinaNeprevezen; TezinaRezi = p.TezinaRezi;
            TezinaSatVoznje = p.TezinaSatVoznje; TezinaSmenjivanje = p.TezinaSmenjivanje; TezinaStajanje = p.TezinaStajanje;
            PauzaMin = p.PauzaMin; PeriodDana = p.PeriodDana; PrimopredajaMin = p.PrimopredajaMin; PripremaNaPocetkuMin = p.PripremaNaPocetkuMin;
            RacunMaxS = p.RacunMaxS;
            CekanjeRedovnogH = p.CekanjeRedovnogH; SmenaNajranijeMin = p.SmenaNajranijeMin; SmenaCekaPosaduMin = p.SmenaCekaPosaduMin;
        }
    }

    internal sealed class SerijaLok
    {
        internal int ID;
        internal string Oznaka;
        internal bool Elektro;
        internal decimal? MasaT;
        internal decimal? MasaPoOsovini;
        internal decimal? VmaxKmh;
        internal decimal? DuzinaM;
        internal List<TackaTablice> Tablica = new List<TackaTablice>();
        // Najgori status tablice (Original, Kopija, Procena, Privremeno); null = serija bez tablice.
        internal string StatusTablice;
        // Nijedan aktivni mašinovođa ne zna seriju.
        internal bool BezMasinovodje;
        internal bool ImaTablicu { get { return Tablica.Count > 0; } }

        internal List<string> Nedostaje()
        {
            var l = new List<string>();
            if (!MasaT.HasValue) l.Add("masa");
            if (!MasaPoOsovini.HasValue) l.Add("masa po osovini");
            if (!VmaxKmh.HasValue) l.Add("Vmax");
            if (!DuzinaM.HasValue) l.Add("dužina");
            if (!ImaTablicu) l.Add("tablica opterećenja");
            return l;
        }
    }

    internal sealed class Interval
    {
        internal DateTime Od;
        internal DateTime Do;
        internal string Opis;
    }

    internal sealed class LokomotivaPlana
    {
        internal int ID;
        internal string Broj;
        internal SerijaLok Serija;
        internal int? StanicaID;
        internal string IzvorPozicije;      // GPS, RUCNO, TRENUTNA, MATICNA
        internal DateTime? VremePozicije;
        internal decimal? KmDoStanice;
        internal bool UPlanu = true;
        internal string Razlog;             // zašto ne ulazi u plan
        internal bool ZauzetaCeoPeriod;     // servis ili namenska zauzetost duža od izabranog perioda
        internal bool Iskljucena;           // korisnik ju je isključio iz plana, dok je neko ne vrati
        internal string Upozorenje;
        internal string Napomena;           // napomena korisnika na kraju pasusa
        internal List<Interval> Zauzece = new List<Interval>();

        internal LokomotivaPlana Kopija() { return (LokomotivaPlana)MemberwiseClone(); }

        // U sačuvanom planu se isključenje prepoznaje po ovom početku razloga.
        internal const string OznakaIskljucene = "isključena – ";

        internal void Iskljuci(string ko, DateTime kada, string razlog)
        {
            UPlanu = false;
            Iskljucena = true;
            Razlog = OznakaIskljucene + ko + ", " + kada.ToString("dd.MM. HH:mm") + (string.IsNullOrWhiteSpace(razlog) ? "" : ", " + razlog.Trim());
        }

        // 185681, „185 681“, 6460010 (sa kontrolnom cifrom) → „185.681“; u rečenici sa crticom.
        internal string Oznaka { get { return Zapis("."); } }
        internal string OznakaTekst { get { return Zapis("-"); } }

        private string Zapis(string znak)
        {
            string c = new string((Broj ?? "").Where(char.IsDigit).ToArray());
            return c.Length == 6 || c.Length == 7 ? c.Substring(0, 3) + znak + c.Substring(3, 3) : (Broj ?? "").Trim();
        }

        internal string OpisPozicije()
        {
            switch (IzvorPozicije)
            {
                case "GPS": return "GPS" + (VremePozicije.HasValue ? " " + VremePozicije.Value.ToString("dd.MM. HH:mm") : "")
                    + (KmDoStanice.HasValue ? " (" + KmDoStanice.Value.ToString("0.#", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " km od stanice)" : "");
                case "RUCNO": return "ručno" + (VremePozicije.HasValue ? " " + VremePozicije.Value.ToString("dd.MM. HH:mm") : "");
                case "TRENUTNA": return "trenutna stanica iz šifarnika";
                case "MATICNA": return "matična stanica";
                default: return "nepoznata";
            }
        }
    }

    internal sealed class KolaTeretnice
    {
        internal int RB;
        internal string Broj;
        internal string Serija;
        internal decimal? Tara;
        internal decimal? Neto;
        internal decimal? Duzina;
        internal int? Osovina;
        internal decimal Bruto { get { return (Tara ?? 0) + (Neto ?? 0); } }
    }

    // Jedan prevoz posla: grupa 1 (dolazak), grupa 2 (odlazak), tranzit ili domaći.
    internal sealed class PrevozPosla
    {
        internal string Izvor = IzvorPlana.Cim;
        internal string Oznaka;             // broj u tekstu plana kad nije JobID (poslednje četiri cifre najave)
        internal int JobID;
        internal int Grupa = 1;
        internal int? OdID;
        internal int? DoID;
        internal int? BrojKola;
        internal string Serija;
        internal bool? Tovareno;
        internal decimal? BrutoT;
        internal decimal? DuzinaM;
        internal List<KolaTeretnice> Kola = new List<KolaTeretnice>();
        // Merodavno vreme: dolazak (ETA) za grupu 1, odlazak (ETD) za grupu 2; null = posao bez vremena.
        internal DateTime? Merodavno;
        // Kola su u stanici od ovog vremena; null = već su tu.
        internal DateTime? RaspolozivOd;
        // Grupa 2 čija grupa 1 tek treba da stigne u ovom planu.
        internal bool CekaGrupu1;
        internal DateTime? ETD;
        internal DateTime Kreirano;
        internal string UtovarnoMesto;
        // Posao ima utovarno mesto na dolasku ili odlasku: pre odlaska treba postavka i izvlačenje.
        internal bool Utovar;
        internal string VrstaPosla;
        internal string Stanje;
        internal string BrojNajave;
        internal DateTime? Rok;             // predviđena predaja: prikaz i upozorenje, ne menja raspored
        internal string Provera;            // podatak postoji, ali nije verovatan: ne ulazi u plan dok se ne proveri
        internal string VanPlana;           // samo prikaz u „Nije u planu“, sa razlogom
        internal bool Spreman { get { return Nedostaje.Count == 0 && Provera == null; } }
        internal bool RucnoUnet;
        internal List<string> Nedostaje = new List<string>();
        internal List<string> Napomene = new List<string>();
        private string kljuc;
        internal string Kljuc { get { return kljuc ?? (kljuc = IzvorPlana.Kljuc(Izvor, JobID, Grupa)); } }
        internal string Posao { get { return IzvorPlana.Posao(Izvor, JobID); } }
        // Broj posla u tabelama: „9431/2“ za tmpJobs, ceo broj najave, a za voz iz teksta bez najave ono što u tekstu piše.
        internal string Broj { get { return IzvorPlana.Broj(JobID, Oznaka); } }
        internal string Prikaz { get { return Izvor == IzvorPlana.Cim ? Kljuc : Broj; } }

        // Kratak prepis podataka posla: razlika prema sačuvanom planu znači „posao izmenjen“.
        internal string Otisak()
        {
            CultureInfo n = CultureInfo.InvariantCulture;
            return string.Join("|", OdID, DoID, BrojKola, Serija, BrutoT.HasValue ? BrutoT.Value.ToString("0.0", n) : "", Merodavno.HasValue ? Merodavno.Value.ToString("yyyyMMddHHmm", n) : "", Stanje);
        }

        internal TimeSpan? Stoji(DateTime sada) { return Merodavno.HasValue ? sada - Merodavno.Value : (TimeSpan?)null; }
    }

    internal sealed class TrajanjeVoznje
    {
        internal int Minuta;
        internal int Nivo;
        internal int Uzoraka;
        internal int Izbaceno;
        internal string Opis;
        internal int Racunato;              // najkraće tehničko vreme iz brzine, dužine i mase
    }

    // Deo trajanja koji ne zavisi od mase: zbir istorije i deonice bez nje (sa koeficijentom ili brzinom na pruzi).
    internal sealed class OsnovaTrajanja
    {
        internal double IstorijaMin;
        internal int Nivo = 5;
        internal int Uzoraka;
        internal int Izbaceno;
        internal string Opis;
        internal bool Rezi;
        internal bool Koeficijent;
        // Redni broj deonice, koeficijent na računato vreme (0 = stalan broj minuta).
        internal List<Tuple<int, double, double>> Bez = new List<Tuple<int, double, double>>();
    }

    // Deo puta sa trasom; TrasaBroj == null znači da trasa nedostaje (ad hoc zahtev).
    internal sealed class DeoPuta
    {
        internal int OdID;
        internal int DoID;
        internal int? TrasaID;
        internal string TrasaBroj;
        internal decimal Km;
        internal DateTime? ZeljeniPolazak;
        internal bool BezTrase { get { return TrasaBroj == null; } }
    }

    internal sealed class PutVoza
    {
        internal int OdID;
        internal int DoID;
        internal List<DeonicaRute> Deonice = new List<DeonicaRute>();
        internal decimal Km;
        internal decimal KmNajkrace;
        internal int? ViaID;
        internal List<DeoPuta> Delovi = new List<DeoPuta>();
        internal TrajanjeVoznje Trajanje;
        internal OsnovaTrajanja Osnova;
        internal UticajZatvora Zatvor;      // samo na putu koji je zbog telegrama promenjen, pomeren ili produžen

        internal IEnumerable<int> Mesta { get { return new[] { OdID }.Concat(Deonice.Select(d => d.DoID)); } }
        internal PutVoza SaTrajanjem(TrajanjeVoznje t) { var p = (PutVoza)MemberwiseClone(); p.Trajanje = t; return p; }
    }

    // Šta su telegrami o zatvoru promenili na jednoj vožnji.
    internal sealed class UticajZatvora
    {
        internal int DodatakMin;            // uračunat u trajanje, jednom po telegramu
        internal string Opis = "";          // delovi odvojeni sa „; “
        internal HashSet<int> Telegrami = new HashSet<int>();   // za koje je dodatak uračunat na ovoj vožnji ili ranijem delu istog voza
    }

    internal sealed class LokNaZadatku
    {
        internal int LokomotivaID;
        internal string Uloga;
        internal int? Vozac;                // mašinovođa ove lokomotive dok se plan pravi; u planu su to redovi osoblja
    }

    internal sealed class JobNaZadatku
    {
        internal string Izvor = IzvorPlana.Cim;
        internal string Oznaka;
        internal int JobID;
        internal int Grupa;
        internal int Deo = 1;
        internal int Delova = 1;
        internal int? BrojKola;
        internal string Serija;
        internal bool? Tovareno;
        internal decimal? BrutoT;
        internal string Otisak;
        internal string Kljuc { get { return IzvorPlana.Kljuc(Izvor, JobID, Grupa); } }
        internal string Posao { get { return IzvorPlana.Posao(Izvor, JobID); } }
        internal string Naziv { get { return string.IsNullOrEmpty(Oznaka) ? Broj : Oznaka; } }
        internal string Broj { get { return IzvorPlana.Broj(JobID, Oznaka); } }
        internal string Prikaz { get { return Izvor == IzvorPlana.Cim ? Kljuc : Broj; } }
    }

    internal sealed class ZadatakPlana
    {
        internal int RB;
        internal string Vrsta;
        internal int OdID;
        internal int DoID;
        internal DateTime Polazak;
        internal DateTime Dolazak;
        internal int PauzaMin;
        internal decimal Km;
        internal decimal? KmNajkrace;
        internal int? ViaID;
        internal decimal? MasaT;
        internal decimal? DozvoljenaT;
        internal string MasaOpis;
        internal decimal? DuzinaM;
        internal List<DeonicaRute> Deonice = new List<DeonicaRute>();
        internal List<DeoPuta> Delovi = new List<DeoPuta>();
        internal TrajanjeVoznje Trajanje;
        // Zadatak završava u krajnjoj stanici prevoza (posle njega ide pauza).
        internal bool Krajnji;
        internal bool Rucno;
        internal bool Zakljucan;
        internal bool Predlog;
        // Plan-Operatika: rečenica iz koje je zadatak (red u pregledu teksta), vreme pre kog po tekstu ne kreće i „na poziv“ bez sata.
        internal int? TekstRB;
        internal DateTime? Najranije;
        internal bool NaPoziv;
        internal bool Zadrzan;               // samo dok traje preračun (TmpZadrzavanje)
        internal string ManevraOpis;
        // Ručno izabrana posada zaključanog zadatka na putu u novu verziju plana; TmpOsoblje je preuzima.
        internal List<MestoOsoblja> RucnoOsoblje;
        // Nastavak vožnje posle primopredaje: kola i lokomotiva su isti, samo je nova posada (važi dok se plan pravi).
        internal bool Nastavak;
        // Kola nisu spremna pre ovog vremena.
        internal DateTime? KolaOd;
        // Dodatak zbog zatvorenog koloseka (uračunat u trajanje) i opis obilaska, pomeranja ili dodatka.
        internal int ZatvorMin;
        internal string ZatvorOpis;
        internal HashSet<int> ZatvorTelegrami;
        internal void Zatvor(UticajZatvora z) { ZatvorMin = z == null ? 0 : z.DodatakMin; ZatvorOpis = z == null || z.Opis.Length == 0 ? null : z.Opis; ZatvorTelegrami = z == null ? null : z.Telegrami; }
        internal List<string> Upozorenja = new List<string>();
        internal List<LokNaZadatku> Lokomotive = new List<LokNaZadatku>();
        internal List<JobNaZadatku> Poslovi = new List<JobNaZadatku>();

        internal DateTime Kraj { get { return Dolazak.AddMinutes(PauzaMin); } }
        // Kad je lokomotiva slobodna: pauza važi za vučne, a ne za lokomotivu koja se samo prevozi.
        internal DateTime SlobodnaOd(int lok) { return Uloga(lok) == UlogaLok.PreveziSe ? Dolazak : Kraj; }
        internal int TrajanjeMin { get { return (int)Math.Round((Dolazak - Polazak).TotalMinutes); } }
        internal bool Voznja { get { return Vrsta == VrstaZadatka.Prevoz || Vrsta == VrstaZadatka.Rezi; } }
        internal bool Stajanje { get { return Vrsta == VrstaZadatka.Rasprema || Vrsta == VrstaZadatka.Cekanje || Vrsta == VrstaZadatka.Pauza; } }
        internal bool Fiksan { get { return Rucno || Zakljucan; } }
        internal string Uloga(int lok) { return Lokomotive.Where(l => l.LokomotivaID == lok).Select(l => l.Uloga).FirstOrDefault(); }
        internal IEnumerable<int> Vucne { get { return Lokomotive.Where(l => l.Uloga != UlogaLok.PreveziSe).Select(l => l.LokomotivaID); } }
        internal int? Vucna { get { LokNaZadatku l = Lokomotive.FirstOrDefault(x => x.Uloga == UlogaLok.Vucna); return l == null ? (int?)null : l.LokomotivaID; } }

        // Stanice puta sa vremenom prolaska, srazmerno km.
        internal List<KeyValuePair<int, DateTime>> Prolasci()
        {
            // Pretraga pita isti zadatak mnogo puta: račun se ponavlja samo kad se promene vreme ili put. Lista se ne menja kod pozivaoca.
            if (prolasci != null && prolasciPut == Deonice && prolasciOd == Polazak && prolasciDo == Dolazak && prolasci[0].Key == OdID) return prolasci;
            var l = new List<KeyValuePair<int, DateTime>>(Deonice.Count + 1) { new KeyValuePair<int, DateTime>(OdID, Polazak) };
            decimal ukupno = Deonice.Sum(d => d.Km), km = 0;
            double min = (Dolazak - Polazak).TotalMinutes;
            foreach (DeonicaRute d in Deonice)
            {
                km += d.Km;
                l.Add(new KeyValuePair<int, DateTime>(d.DoID, ukupno > 0 ? Polazak.AddMinutes(min * (double)(km / ukupno)) : Dolazak));
            }
            prolasciPut = Deonice;
            prolasciOd = Polazak;
            prolasciDo = Dolazak;
            return prolasci = l;
        }

        private List<KeyValuePair<int, DateTime>> prolasci;
        private List<DeonicaRute> prolasciPut;
        private DateTime prolasciOd, prolasciDo;

        // Kopija za pretragu: menjaju se vreme i lokomotive, a poslovi i delovi puta su zajednički.
        internal ZadatakPlana Plitka()
        {
            var z = (ZadatakPlana)MemberwiseClone();
            z.Lokomotive = Lokomotive.Select(l => new LokNaZadatku { LokomotivaID = l.LokomotivaID, Uloga = l.Uloga, Vozac = l.Vozac }).ToList();
            return z;
        }

        internal ZadatakPlana Kopija()
        {
            var z = (ZadatakPlana)MemberwiseClone();
            z.Upozorenja = new List<string>(Upozorenja);
            z.Lokomotive = Lokomotive.Select(l => new LokNaZadatku { LokomotivaID = l.LokomotivaID, Uloga = l.Uloga, Vozac = l.Vozac }).ToList();
            z.Poslovi = new List<JobNaZadatku>(Poslovi);
            z.Delovi = Delovi.Select(d => new DeoPuta { OdID = d.OdID, DoID = d.DoID, TrasaID = d.TrasaID, TrasaBroj = d.TrasaBroj, Km = d.Km, ZeljeniPolazak = d.ZeljeniPolazak }).ToList();
            return z;
        }
    }

    internal sealed class MestoOsoblja
    {
        internal int RB;
        internal int ZadatakRB;
        internal int? LokomotivaID;
        internal string Uloga;
        internal int? DeSifra;
        internal string Osoba;
        internal int? OJStanicaID;
        internal decimal? UdaljenostKm;
        internal int? Korak;
        internal int? KrugKm;
        internal DateTime Od;
        internal DateTime Do;
        internal DateTime? SmenaOd;
        internal DateTime? SmenaDo;
        internal int StanicaOdID;
        internal int StanicaDoID;
        internal int? MenjaRB;
        internal string Izvor;
        internal string Razlog;
        internal string ZastoPoziv;         // uz dežurnog i na poziv: zašto nijedan redovni nije mogao
        internal bool Zadrzan;              // samo dok traje preračun (TmpZadrzavanje)
        internal MestoOsoblja Kopija() { return (MestoOsoblja)MemberwiseClone(); }
        internal bool Nedostaje { get { return Izvor == IzvorOsobe.Nedostaje; } }
        // Minuta posle kraja smene koje je posada odradila da bi završila započetu vožnju.
        internal int ProduzenoMin { get { return SmenaDo.HasValue && Do > SmenaDo.Value ? (int)Math.Round((Do - SmenaDo.Value).TotalMinutes) : 0; } }
        internal bool Predlog { get { return Izvor == IzvorOsobe.NaPoziv || Izvor == IzvorOsobe.Dezurstvo || (Korak ?? 1) > 1; } }

        internal static string NazivUloge(string u)
        {
            switch (u)
            {
                case PonudaOsoblja.UlogaMasinovodja: return "mašinovođa";
                case PonudaOsoblja.UlogaPomocnik: return "pomoćnik mašinovođe";
                case PonudaOsoblja.UlogaVozovodja: return "vozovođa";
                case PonudaOsoblja.UlogaPrijem: return "pregledač kola (prijem)";
                case PonudaOsoblja.UlogaPredaja: return "pregledač kola (predaja)";
                case PonudaOsoblja.UlogaManevrista: return "manevrista";
                case PonudaOsoblja.UlogaMasinovodjaManevra: return "mašinovođa manevre";
                default: return u;
            }
        }
    }

    internal static class VrstaProblema
    {
        internal const string Neisplaniran = "NEISPLANIRAN", Podaci = "PODACI", Krsenje = "KRSENJE", Osoblje = "OSOBLJE", Upozorenje = "UPOZORENJE";
    }

    internal static class RazlogNeisplaniranog
    {
        internal const string Lokomotiva = "nema slobodne lokomotive", Rezi = "prevelik reži", Masa = "masa", Mreza = "nema puta pod mrežom",
            Put = "nema puta", Podaci = "nedostaju podaci", ProveritiMasu = "proveriti masu", Van24 = "van 24 h", Izostavljen = "izostavio korisnik", Masinovodja = "nema mašinovođe", Zatvor = "zatvorena pruga", CekaMasinovodju = "čeka mašinovođu";
    }

    internal sealed class ProblemPlana
    {
        internal string Vrsta;
        internal string Razlog;
        internal string Izvor = IzvorPlana.Cim;
        internal int? JobID;
        internal int? Grupa;
        internal string Kljuc { get { return JobID.HasValue ? IzvorPlana.Kljuc(Izvor, JobID.Value, Grupa ?? 1) : null; } }
        internal int? ZadatakRB;
        internal int? LokomotivaID;
        internal string Opis;
    }

    internal sealed class MerePlana
    {
        internal int Prevoza;
        internal int Isplanirano;
        internal decimal ReziKm;
        internal decimal VozKm;
        internal double KasnjenjeH;
        internal int Lokomotiva;
        internal int Nepopunjeno;
        internal int BezMasinovodje;
        internal int CekaMasinovodju;       // voz ima lokomotivu, a nema ko da ga vozi na celom putu
        internal int Smenjivanja;           // koliko puta mašinovođa preuzima lokomotivu od drugog
        internal int NaPoziv;               // dežurni i na poziv na lokomotivi koju je mogao da preuzme redovni
        internal int BezDolaska;            // mašinovođa koji nema čime da stigne na posao ili na drugu lokomotivu
        internal int BezPovratka;           // ostaje u stanici bez prevoza do OJ
        internal int Automobila;
        internal double AutoKm;
        internal int SvojAuto;              // predlozi da se ide svojim automobilom
        internal double RacunS;
        internal int Iteracija;
        internal double Ocena;

        internal void Prevoz(ResenjePrevoza r) { BezDolaska = r.BezDolaska; BezPovratka = r.BezPovratka; Automobila = r.Automobila; AutoKm = r.Km; SvojAuto = r.SvojAuto; }
        internal MerePlana Kopija() { return (MerePlana)MemberwiseClone(); }
    }

    // Deo puta (najviše SPOJ_BEZ_ZNANJA_KM) koji mašinovođa vozi bez položenog znanja pruge.
    internal sealed class SpojPlana
    {
        internal int ZadatakRB;
        internal int? LokomotivaID;
        internal int DeSifra;
        internal string Osoba;
        internal int? PrugaID;
        internal int OdID, DoID;
        internal decimal Km;
        internal SpojPlana Kopija() { return (SpojPlana)MemberwiseClone(); }
    }

    // Jedna verzija plana u memoriji (nova ili pročitana iz baze).
    internal sealed class PlanTmp
    {
        internal int ID;
        internal int Verzija;
        internal DateTime Od;
        internal DateTime Do;
        internal int DanaUnazad = 15;
        internal string Izvor = IzvorPlana.Cim;
        internal TekstPlana Operatika;      // nalepljen tekst i ispravke (samo Plan-Operatika)
        internal double PeriodH { get { return (Do - Od).TotalHours; } }
        internal string Status = "NACRT";
        internal string Kreirao;
        internal DateTime Kreirano;
        internal string Potvrdio;
        internal DateTime? Potvrdjeno;
        internal byte[] RowVer;
        internal List<LokomotivaPlana> Lokomotive = new List<LokomotivaPlana>();
        internal List<AutoPlana> Automobili = new List<AutoPlana>();
        internal List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
        internal List<MestoOsoblja> Osoblje = new List<MestoOsoblja>();
        internal List<ProblemPlana> Problemi = new List<ProblemPlana>();
        internal List<SpojPlana> Spojevi = new List<SpojPlana>();
        internal List<VoznjaAuta> Voznje = new List<VoznjaAuta>();
        internal List<PutovanjeOsobe> Putovanja = new List<PutovanjeOsobe>();
        internal List<string> OdbaceneVoznje = new List<string>();      // iz poslednjeg računa, za spisak problema
        internal MerePlana Mere = new MerePlana();
        internal bool Potvrdjen { get { return Status == "POTVRDJEN"; } }

        internal IEnumerable<ZadatakPlana> ZaLok(int lok)
        {
            return Zadaci.Where(z => z.Uloga(lok) != null).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.RB);
        }

        // Potpuna kopija: izmena se radi na njoj, a prethodni plan ostaje za „Poništi izmenu“.
        internal PlanTmp Kopija()
        {
            var p = (PlanTmp)MemberwiseClone();
            p.Lokomotive = Lokomotive.Select(l => l.Kopija()).ToList();
            p.Automobili = Automobili.Select(a => a.Kopija()).ToList();
            p.Zadaci = Zadaci.Select(z => z.Kopija()).ToList();
            p.Osoblje = Osoblje.Select(o => o.Kopija()).ToList();
            p.Problemi = new List<ProblemPlana>(Problemi);
            p.Spojevi = Spojevi.Select(x => x.Kopija()).ToList();
            p.Voznje = Voznje.Select(v => v.Kopija()).ToList();
            p.Putovanja = Putovanja.Select(x => x.Kopija()).ToList();
            p.Mere = Mere.Kopija();
            return p;
        }

        internal ZadatakPlana Zadatak(int? rb) { return rb.HasValue ? Zadaci.FirstOrDefault(z => z.RB == rb.Value) : null; }

        internal LokomotivaPlana Lok(int id) { return Lokomotive.FirstOrDefault(l => l.ID == id); }

        internal void Numerisi()
        {
            // RB je stabilan ključ zadatka u planu; novi zadaci dobijaju sledeći broj.
            int n = Zadaci.Count == 0 ? 0 : Zadaci.Max(z => z.RB);
            foreach (ZadatakPlana z in Zadaci.Where(x => x.RB == 0).OrderBy(x => x.Polazak)) z.RB = ++n;
        }
    }

    internal sealed class IzuzetakPlana
    {
        internal string Vrsta;      // POSAO, ZADATAK, MANEVRA
        internal string Izvor = IzvorPlana.Cim;
        internal int JobID;
        internal int Grupa;
    }

    // Sve što račun traži, već pročitano iz baze.
    internal sealed class UlazPlana
    {
        internal string Izvor = IzvorPlana.Cim;
        internal DateTime Sada;
        internal TmpParametri Parametri = new TmpParametri();
        internal PlanKontekst Kontekst;
        internal List<LokomotivaPlana> Lokomotive = new List<LokomotivaPlana>();
        internal List<PrevozPosla> Prevozi = new List<PrevozPosla>();
        internal List<TrasaZaRutu> Trase = new List<TrasaZaRutu>();
        internal List<VremeVoznje> Vremena = new List<VremeVoznje>();
        internal List<IzuzetakPlana> Izuzeci = new List<IzuzetakPlana>();
        internal List<ZadatakPlana> Fiksni = new List<ZadatakPlana>();
        internal List<VoznjaAuta> FiksneVoznje = new List<VoznjaAuta>();    // zaključane i ručne vožnje osoblja iz prethodne verzije
        // Mesta gde voz može da stane (stanica, ukrsnica), bez stajališta, rasputnica i granice; prazno = sva.
        internal HashSet<int> MestaZaStajanje = new HashSet<int>();
        // Mesta gde sme da se smeni posada (VrstaMesta = 'stanica'); prazno = sva.
        internal HashSet<int> MestaSmene = new HashSet<int>();
        internal OsobljeUlaz Osoblje;
        // Put automobilom i službeni automobili (dorada v4); bez matrice se put osoblja računa po dužini pruge, a prevoz se ne planira.
        internal PuteviAuta Putevi;
        internal List<AutoPlana> Automobili = new List<AutoPlana>();
        internal List<string> Napomene = new List<string>();
        // Pročitani poslovi za najduži period; Prevozi su samo oni koji pripadaju izabranom periodu.
        internal List<PosaoTmp> Poslovi = new List<PosaoTmp>();
        // Najave za „Plan iz najave“; VanPlana su one koje se samo prikazuju (u putu, predaja u toku, čeka povratak).
        internal List<NajavaTmp> Najave = new List<NajavaTmp>();
        internal Dictionary<int, StanicaNajave> StaniceNajava = new Dictionary<int, StanicaNajave>();
        internal List<PrevozPosla> VanPlana = new List<PrevozPosla>();
        internal ZbirNajava Zbir;
        internal int PoslednjihDana = 15;
        internal const double NajkraciPeriodH = 1, NajduziPeriodH = 48;
        internal DateTime Kraj { get { return Sada.AddHours(Parametri.HorizontH); } }

        // Ko je po ranijem planu već krenuo iz OJ: pri preračunu svi (od početka tog plana), a u novom planu mašinovođe zaključanih i ručnih
        // zadataka. Bez toga čovek koji je jedva stizao posle nekoliko minuta više „ne stiže“ na vreme koje je plan sam odredio.
        internal DateTime? SviKrenuli;
        internal readonly Dictionary<int, DateTime> Krenuli = new Dictionary<int, DateTime>();

        // Iz ranijeg plana: kada je mašinovođa morao da krene iz OJ da bi stigao na svoj prvi zadatak. Ručno upisani se ne računaju.
        internal void VecKrenuli(PlanTmp plan, Func<int, bool> lok)
        {
            Krenuli.Clear();
            foreach (var g in plan.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue).GroupBy(m => m.DeSifra.Value))
            {
                MestoOsoblja prvo = g.OrderBy(m => m.Od).First();
                if (prvo.Izvor == IzvorOsobe.Rucno || !prvo.OJStanicaID.HasValue || !g.Any(m => m.LokomotivaID.HasValue && lok(m.LokomotivaID.Value))) continue;
                if (Putevi != null)
                {
                    if (prvo.OJStanicaID.Value != prvo.StanicaOdID) Krenuli[g.Key] = Putevi.Krece(prvo.OJStanicaID.Value, prvo.StanicaOdID, prvo.Od.AddMinutes(-Parametri.PrimopredajaMin));
                    continue;
                }
                decimal km = 0;
                if (prvo.OJStanicaID.Value != prvo.StanicaOdID && (Kontekst.Graf == null || !Kontekst.Graf.Rastojanja(prvo.OJStanicaID.Value).TryGetValue(prvo.StanicaOdID, out km))) continue;
                Krenuli[g.Key] = prvo.Od.AddHours(-(double)(km / Parametri.BrzinaPutaOsoblja));
            }
        }

        internal DateTime KreceIzOJ(RadnikTmp r, bool ranije = false)
        {
            DateTime t = Sada, k;
            if (SviKrenuli < t) t = SviKrenuli.Value;
            if (Krenuli.Count > 0 && Krenuli.TryGetValue(r.Osoba.DeSifra, out k) && k < t) t = k;
            return r.Od > t && !ranije ? r.Od : t;
        }

        // Smena redovnog redovnim: naredna smena sme da preuzme do SMENA_NAJRANIJE_MIN pre kraja prethodne, pa iz OJ kreće pre početka svog turnusa.
        internal static bool NarednaSmena(RadnikTmp r, DateTime? krajPrethodne) { return r.Redovni && krajPrethodne.HasValue && Math.Abs((r.Od - krajPrethodne.Value).TotalMinutes) <= 60; }

        // Plan-Operatika: poslovi su vozovi koje neka rečenica vozi; voz pomenut samo uz manevru nije prevoz.
        internal void PostaviTekst(PregledOperatike r)
        {
            Prevozi = r.Vozovi.Where(v => r.Zadaci.Any(z => z.Vrsta == VrstaZadatka.Prevoz && z.Vozovi.Contains(v))).Select(v => v.Prevoz).ToList();
        }

        // Isti pročitani podaci za drugi račun: spiskovi, parametri i lokomotive su svoji, pa izmena ne prelazi na ovaj ulaz.
        internal UlazPlana Kopija()
        {
            var n = new UlazPlana
            {
                Izvor = Izvor, Sada = Sada, Kontekst = Kontekst, Osoblje = Osoblje, Putevi = Putevi, Zbir = Zbir, PoslednjihDana = PoslednjihDana,
                Lokomotive = Lokomotive.Select(l => l.Kopija()).ToList(), Prevozi = new List<PrevozPosla>(Prevozi), Trase = Trase, Vremena = Vremena, Izuzeci = new List<IzuzetakPlana>(Izuzeci),
                Fiksni = new List<ZadatakPlana>(Fiksni), FiksneVoznje = new List<VoznjaAuta>(FiksneVoznje), MestaZaStajanje = MestaZaStajanje, MestaSmene = MestaSmene, Automobili = Automobili.Select(a => a.Kopija()).ToList(),
                Napomene = new List<string>(Napomene), Poslovi = Poslovi, Najave = Najave, StaniceNajava = StaniceNajava, VanPlana = new List<PrevozPosla>(VanPlana)
            };
            foreach (KeyValuePair<string, decimal> x in Parametri.Vrednosti) n.Parametri.Vrednosti[x.Key] = x.Value;
            return n;
        }

        // „Planiraj za“: u plan ulaze poslovi sa polaskom u periodu; ostalo je već pročitano za najduži period.
        internal void PostaviPeriod(double sati)
        {
            Parametri.Vrednosti["HORIZONT_H"] = (decimal)Math.Max(NajkraciPeriodH, Math.Min(NajduziPeriodH, sati));
            if (Izvor == IzvorPlana.Najava) Prevozi = TmpNajave.Prevozi(Najave, StaniceNajava, Sada, Sada.AddDays(-PoslednjihDana), Kraj, Parametri, out VanPlana, out Zbir);
            else if (Izvor == IzvorPlana.Cim) Prevozi = TmpPoslovi.Prevozi(Poslovi.Where(j => TmpPoslovi.UPeriodu(j, Sada.AddDays(-PoslednjihDana), Kraj)), Sada);
            foreach (LokomotivaPlana l in Lokomotive)
            {
                if (l.ZauzetaCeoPeriod) { l.UPlanu = true; l.Razlog = null; l.ZauzetaCeoPeriod = false; }
                Interval z = l.UPlanu ? l.Zauzece.FirstOrDefault(q => q.Od <= Sada && q.Do >= Kraj) : null;
                if (z == null) continue;
                l.UPlanu = false;
                l.ZauzetaCeoPeriod = true;
                l.Razlog = "zauzeta ceo period: " + z.Opis;
            }
        }

        internal bool Izuzet(PrevozPosla p, string vrsta = null)
        {
            return Izuzeci.Any(x => x.JobID == p.JobID && x.Izvor == p.Izvor && (x.Grupa == 0 || x.Grupa == p.Grupa) && (vrsta != null ? x.Vrsta == vrsta : x.Vrsta != "MANEVRA"));
        }
    }

    internal enum GrupaSpiska { UPlanu, CekaMasinovodju, NijeUPlanu }

    internal static class TmpSpisak
    {
        internal static string Naziv(GrupaSpiska g) { return g == GrupaSpiska.UPlanu ? "U planu" : g == GrupaSpiska.CekaMasinovodju ? "Čeka mašinovođu" : "Nije u planu"; }

        // Posao bez mašinovođe na celom putu nije isplaniran, ni kad njegov task ostane u planu posle ručne izmene.
        internal static GrupaSpiska Grupa(PlanTmp plan, PrevozPosla x)
        {
            if (plan == null) return GrupaSpiska.NijeUPlanu;
            if (plan.Problemi.Any(p => p.Vrsta == VrstaProblema.Neisplaniran && p.Razlog == RazlogNeisplaniranog.CekaMasinovodju && p.JobID == x.JobID && p.Izvor == x.Izvor && (p.Grupa ?? 1) == x.Grupa)) return GrupaSpiska.CekaMasinovodju;
            return plan.Zadaci.Any(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)) ? GrupaSpiska.UPlanu : GrupaSpiska.NijeUPlanu;
        }

        // Spisak desno: poslovi u planu po prvom polasku, pa oni koji čekaju mašinovođu, pa ostali po starom redosledu.
        internal static List<KeyValuePair<GrupaSpiska, List<PrevozPosla>>> Grupe(PlanTmp plan, IEnumerable<PrevozPosla> prevozi)
        {
            ILookup<GrupaSpiska, PrevozPosla> po = Poredak(prevozi).ToLookup(x => Grupa(plan, x));
            Func<PrevozPosla, DateTime> prvi = x => plan.Zadaci.Where(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).Min(z => z.Polazak);
            return new[] { GrupaSpiska.UPlanu, GrupaSpiska.CekaMasinovodju, GrupaSpiska.NijeUPlanu }
                .Select(g => new KeyValuePair<GrupaSpiska, List<PrevozPosla>>(g, g == GrupaSpiska.UPlanu ? po[g].OrderBy(prvi).ToList() : po[g].ToList())).ToList();
        }

        // Redosled u spisku: poslovi sa vremenom rastuće (najduže stoje prvi), pa poslovi bez vremena od najstarijeg upisa.
        internal static List<PrevozPosla> Poredak(IEnumerable<PrevozPosla> prevozi)
        {
            return prevozi.OrderBy(p => p.Merodavno.HasValue ? 0 : 1).ThenBy(p => p.Merodavno ?? p.Kreirano).ThenBy(p => p.JobID).ThenBy(p => p.Grupa).ToList();
        }
    }
}
