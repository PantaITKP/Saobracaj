using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.3.11 (K1 #154, T1–T3 #155–#157): pragovi sigurnosti i liste reči na jednom mestu. Vrednosti se mogu promeniti u exe.config (appSettings)
    /// bez nove verzije – ključevi su imena polja. Podrazumevane vrednosti su odluke korisnika 12.12.2026. (11:12 razmak tranzita, 12:28 pragovi).
    /// </summary>
    public static class PragoviSigurnosti
    {
        /// <summary>#154 (12.12. 11:12, 60 dana; odluka korisnika 14.12. (O3): 45 dana): tranzit sa razmakom većim od ovoga se ne spaja automatski –
        /// samo predlog + INTERNO. Važi samo za tranzit.</summary>
        public static int MaxRazmakTranzitaDana = 45;

        /// <summary>
        /// v3.3.13 (C3, O3 14.12.: „U ovom slucaju ostaviti dva posla“): parovi poslova koje je korisnik odbio – ne spajaju se i ne predlažu ponovo
        /// (ni pri upisu ni u noćnoj proveri). appSettings „OdbijeniParovi“: „2450-2451;1234-5678“.
        /// </summary>
        public static HashSet<string> OdbijeniParovi = Parovi("2450-2451");

        /// <summary>v3.3.13 (C3): par je odbijen odlukom korisnika (redosled ID-jeva nije bitan).</summary>
        public static bool OdbijenPar(int a, int b) => OdbijeniParovi.Contains(Math.Min(a, b) + "-" + Math.Max(a, b));

        private static HashSet<string> Parovi(string t) =>
            new HashSet<string>((t ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('-', '+'))
                .Where(x => x.Length == 2 && int.TryParse(x[0].Trim(), out _) && int.TryParse(x[1].Trim(), out _))
                .Select(x => { var p = int.Parse(x[0].Trim()); var q = int.Parse(x[1].Trim()); return Math.Min(p, q) + "-" + Math.Max(p, q); }), StringComparer.Ordinal);

        /// <summary>#155 (T1): partner – ocena od koje se upisuje bez dodatnih uslova.</summary>
        public static double PartnerSiguran = 0.85;
        /// <summary>#155 (T1): partner – donja granica uz proveru reči (zamenjuje 0,70–0,85 iz #81).</summary>
        public static double PartnerDonji = 0.80;
        /// <summary>#156 (T2): stanica – opšti prag (bez promene).</summary>
        public static double StanicaSigurna = 0.88;
        /// <summary>#156 (T2): stanica – donja granica uz reči i istu državu.</summary>
        public static double StanicaDonji = 0.80;
        /// <summary>#157 (T3): mase r25 sa API-ja – donja granica pouzdanosti uz tačnu invarijantu.</summary>
        public static double MaseApiDonji = 0.60;
        /// <summary>#157 (T3): dozvoljena razlika bruto − (neto + tara) u kg.</summary>
        public static double MaseInvarijantaKg = 1.0;
        /// <summary>#157 (T3): granice mase po kolima (t).</summary>
        public static double MaxNetoPoKolimaT = 92, MinTaraPoKolimaT = 8, MaxTaraPoKolimaT = 45;
        /// <summary>T1/T2: jedna slovna greška dozvoljena u reči od najmanje ovoliko slova.</summary>
        public static int SlovnaGreskaOdSlova = 6;

        /// <summary>T1: pravne forme (bez tačaka i razmaka, velika slova) – nisu razlikovne reči.</summary>
        public static HashSet<string> PravneForme = Skup(
            "DOO,DD,AD,OD,JP,PD,SZR,STR,KFT,ZRT,RT,BT,NYRT,GMBH,MBH,AG,KG,OHG,SPA,SRL,SA,SAS,SARL,NV,BV,LTD,LIMITED,LLC,PLC,INC,CORP,CO,SRO,AS,SPZOO,ZOO,SP,OOO,ZAO,PAO,TOV,EOOD,OOD,AE,DOOEL,DOOL,KD,SNC,SPOL,TIC,STI,AS,PJSC,JSC,KER,ES,TERM,ZRT,SDN,BHD,GROUPE");

        /// <summary>T1: opšte reči (delatnost, države, gradovi) – nisu razlikovne reči.</summary>
        public static HashSet<string> OpsteReci = Skup(
            "CARGO,RAIL,RAILWAY,RAILWAYS,LOGISTIC,LOGISTICS,LOGISTIK,LOGISTIKA,GROUP,GRUPA,GRUPPE,TERMINAL,TERMINALS,TERMINALI,TRANSPORT,TRANSPORTS,TRANS,SPEDITION,SPEDICIJA,"
            + "HOLDING,TRADE,TRADING,SERVICE,SERVICES,INTERNATIONAL,INT,COMPANY,EXPRESS,SHIPPING,FORWARDING,SHPK,"
            + "SERBIA,SRBIJA,SRBIJE,SERBIEN,REPUBLIKA,RS,SRB,ITALY,ITALIA,ITALIEN,ROMANIA,ROMANIEN,RUMUNIJA,HUNGARY,MAGYARORSZAG,UNGARN,MADJARSKA,AUSTRIA,OSTERREICH,AUSTRIJA,"
            + "GERMANY,DEUTSCHLAND,NEMACKA,CROATIA,HRVATSKA,SLOVENIA,SLOVENIJA,BULGARIA,BUGARSKA,TURKEY,TURKIYE,TURSKA,POLAND,POLSKA,POLJSKA,SLOVAKIA,SLOVENSKO,CZECH,CESKO,"
            + "BOSNIA,BIH,MONTENEGRO,CRNA,GORA,MACEDONIA,MAKEDONIJA,GREECE,GRCKA,UKRAINE,UKRAJINA,RUSSIA,RUSIJA,SWITZERLAND,SCHWEIZ,SVAJCARSKA,"
            + "BEOGRAD,BELGRADE,NOVI,SAD,THE,AND,OF,FOR,DER,DIE,UND,ZA,I");

        /// <summary>T1: „c/o“, „obo“, „on behalf of“, „in care of“ – partner se ne upisuje (prazno + INTERNO). Poređenje na normalizovanom tekstu.</summary>
        public static List<string> PosredniciOznake = new List<string> { "C/O", "C O", "OBO", "ON BEHALF OF", "IN CARE OF", "PER CONTO DI", "IM AUFTRAG", "ZA RACUN" };

        private static HashSet<string> Skup(string csv) =>
            new HashSet<string>(csv.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);

        /// <summary>Učitavanje iz appSettings (ključevi = imena polja; liste odvojene zarezom). Nepoznata ili prazna vrednost ostavlja podrazumevanu.</summary>
        public static void Ucitaj(NameValueCollection a)
        {
            if (a == null) return;
            int I(string k, int d) => int.TryParse(a[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : d;
            double D(string k, double d) => double.TryParse(a[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : d;
            MaxRazmakTranzitaDana = I(nameof(MaxRazmakTranzitaDana), MaxRazmakTranzitaDana);
            if (!string.IsNullOrWhiteSpace(a[nameof(OdbijeniParovi)])) OdbijeniParovi = Parovi(a[nameof(OdbijeniParovi)]);
            PartnerSiguran = D(nameof(PartnerSiguran), PartnerSiguran);
            PartnerDonji = D(nameof(PartnerDonji), PartnerDonji);
            StanicaSigurna = D(nameof(StanicaSigurna), StanicaSigurna);
            StanicaDonji = D(nameof(StanicaDonji), StanicaDonji);
            MaseApiDonji = D(nameof(MaseApiDonji), MaseApiDonji);
            MaseInvarijantaKg = D(nameof(MaseInvarijantaKg), MaseInvarijantaKg);
            MaxNetoPoKolimaT = D(nameof(MaxNetoPoKolimaT), MaxNetoPoKolimaT);
            MinTaraPoKolimaT = D(nameof(MinTaraPoKolimaT), MinTaraPoKolimaT);
            MaxTaraPoKolimaT = D(nameof(MaxTaraPoKolimaT), MaxTaraPoKolimaT);
            SlovnaGreskaOdSlova = I(nameof(SlovnaGreskaOdSlova), SlovnaGreskaOdSlova);
            if (!string.IsNullOrWhiteSpace(a[nameof(PravneForme)])) PravneForme = Skup(a[nameof(PravneForme)]);
            if (!string.IsNullOrWhiteSpace(a[nameof(OpsteReci)])) OpsteReci = Skup(a[nameof(OpsteReci)]);
            if (!string.IsNullOrWhiteSpace(a[nameof(PosredniciOznake)]))
                PosredniciOznake = a[nameof(PosredniciOznake)].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).ToList();
        }
    }
}
