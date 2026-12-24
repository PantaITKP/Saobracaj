using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Common.NT
{
    /// <summary>NT1 (22.12.2026): vrste dokumenata pošiljke za NT (iste vrednosti kao CHECK u planiranje.tmpNTDokument.Vrsta).</summary>
    public static class NtVrsta
    {
        public const string EX = "EX", Faktura = "FAKTURA", NT = "NT", TCD = "TCD", Ladeliste = "LADELISTE", CMR = "CMR", Otpremnica = "OTPREMNICA", T1 = "T1", Mail = "MAIL";
    }

    /// <summary>Ocena reda poređenja (planiranje.tmpNTPoredjenje.Ocena). Boja nikad nije jedini znak – forma uvek ispisuje i reč.</summary>
    public enum NtOcena { CRVENO = 0, ZUTO = 1, SIVO = 2, ZELENO = 3 }

    /// <summary>Stavka dokumenta: naimenovanje EX-a ili red fakture.</summary>
    public sealed class NtStavka
    {
        public int RB;
        public string Tarifa;          // 8 cifara (EX, faktura), 6 cifara (NT)
        public string Poreklo;         // ISO 2 slova; "EU" za CE/EU; prazno = nije upisano (i „.“)
        public decimal? Neto;          // kg
        public decimal? Bruto;         // kg
        public decimal? Iznos;
        public string Opis;
        public string BrojFakture;     // EX: [N380] uz naimenovanje
        public int Strana;
        public int? Koleta;            // EX: broj paketa naimenovanja [18 06] („PK 29“, „PK 0“); null = nije pročitano (NT1 deo 2, odluka 2)
    }

    /// <summary>Pročitan dokument pošiljke. Mase su u kg. Nacin: TEKST | OCR | API.</summary>
    public sealed class NtDokument
    {
        public int ID;                  // tmpNTDokument.ID (0 dok nije upisan)
        public string Vrsta;
        public string Izgled;           // SIEMENS | BILSTEIN | OBO | OPSTA | ...
        public string ImeFajla;
        public string HashFajla;
        public int StranaOd, StranaDo;
        public long? UID;
        public string MessageID;
        public string NaslovMaila;
        public DateTime? Primljeno;

        public string Broj, MRN, LRN, UCR, Otpremnica;
        public bool MrnIspravljenOcr;
        public bool MrnIspravan = true;
        public DateTime? Datum;
        public decimal? Bruto, Neto;
        public int? Koleta;
        public decimal? Iznos;
        public string Valuta;
        public int? BrojNaimenovanja;
        public string Posiljalac, Primalac;
        public string Jedinica, Tablica, Pozicija, OznakaVoza;
        /// <summary>v3.8.2 (BN2): broj u obliku tovarne jedinice koji ne prolazi kontrolnu cifru (NT „LKWA0512147“) – čuva se i prikazuje, nikad „nema“.
        /// Nije ključ pošiljke ni veze sa poslom.</summary>
        public string JedinicaNeispravna;
        public int? IDNajave;
        public string PolaznaIspostava, OdredisnaIspostava, IzlaznaIspostava;
        public List<string> Fakture = new List<string>();     // NT 12 03 N380; EX [N380] (svi brojevi)
        public List<string> MrnSpisak = new List<string>();   // Ladeliste: MRN-ovi pošiljki; mail: nema
        public List<string> UcrSpisak = new List<string>();   // Ladeliste: SIF brojevi
        public string Tarifa;                                 // NT 18 09
        public bool? StavkePotpune;                           // zbir stavki = ukupno na istom dokumentu (null = nema ukupnog)
        public string Nacin = "TEKST";
        public double Pouzdanost = 0.98;
        public string Napomena = "";
        public List<NtStavka> Stavke = new List<NtStavka>();
        /// <summary>Strana na kojoj je polje pročitano (Bruto, Neto, Koleta, Iznos, MRN …).</summary>
        public Dictionary<string, int> StranaPolja = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>TCD: kurs, osnovica (RSD) – za proveru računa.</summary>
        public decimal? Kurs, Osnovica;
        /// <summary>Šifre ispostava pročitane iz dokumenta (za šifarnik OP_CarinskeIspostave): šifra → naziv (može prazno).</summary>
        public Dictionary<string, string> Ispostave = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Vrednost sme da bude osnov za CRVENO: tekst PDF-a ili API ≥ 0,95. Faktura nepodržanog izgleda (B3, zbirno) nikad nije osnov za crveno.</summary>
        public bool Pouzdan => !(Vrsta == NtVrsta.Faktura && Izgled == "OPSTA") && (Nacin == "TEKST" || (Nacin == "API" && Pouzdanost >= 0.95));
        public int StranaZa(string polje) { int s; return StranaPolja.TryGetValue(polje, out s) ? s : StranaOd; }
        public override string ToString() => Vrsta + " " + (Broj ?? MRN ?? LRN ?? ImeFajla);
    }

    /// <summary>Red poređenja (planiranje.tmpNTPoredjenje).</summary>
    public sealed class NtRed
    {
        public int RB;
        public string Grupa;
        public string Podatak;
        public string Faktura, EX, NT;
        public string Razlika;
        public NtOcena Ocena;
        public string Razlog;
        public NtDokument DokFaktura, DokEX, DokNT;
        public int? StranaFaktura, StranaEX, StranaNT;
        /// <summary>Zbirni zeleni red („52 tarife se slažu“) – forma ga prikazuje skupljeno.</summary>
        public bool Zbirni;
        public override string ToString() => Ocena + " | " + Grupa + " | " + Podatak + " | F=" + Faktura + " | EX=" + EX + " | NT=" + NT + " | " + Razlika + " | " + Razlog;
    }

    /// <summary>Pragovi poređenja (appSettings „NT.*“; podrazumevano po PROMPT_NT1, odeljak C).</summary>
    public sealed class NtPragovi
    {
        public decimal MasaZelenoKg = 0.05m;
        public decimal MasaZutoKg = 1m;
        public decimal MasaZutoProcenat = 0.1m;
        public decimal IznosZeleno = 0.01m;
        public double PragNaziva = 0.5;
        public decimal AmbalazaKg = 0.05m;   // odluka 2 (23.12.): razlika NT ↔ EX = neto ambalaže na EX-u (± 0,05 kg)

        public static NtPragovi IzPodesavanja(Func<string, string> citaj)
        {
            var p = new NtPragovi();
            if (citaj == null) return p;
            decimal d; double x;
            if (decimal.TryParse(citaj("NT.MasaZelenoKg"), NumberStyles.Number, CultureInfo.InvariantCulture, out d)) p.MasaZelenoKg = d;
            if (decimal.TryParse(citaj("NT.MasaZutoKg"), NumberStyles.Number, CultureInfo.InvariantCulture, out d)) p.MasaZutoKg = d;
            if (decimal.TryParse(citaj("NT.MasaZutoProcenat"), NumberStyles.Number, CultureInfo.InvariantCulture, out d)) p.MasaZutoProcenat = d;
            if (decimal.TryParse(citaj("NT.IznosZeleno"), NumberStyles.Number, CultureInfo.InvariantCulture, out d)) p.IznosZeleno = d;
            if (double.TryParse(citaj("NT.PragNaziva"), NumberStyles.Number, CultureInfo.InvariantCulture, out x)) p.PragNaziva = x;
            if (decimal.TryParse(citaj("NT.AmbalazaKg"), NumberStyles.Number, CultureInfo.InvariantCulture, out d)) p.AmbalazaKg = d;
            return p;
        }
    }

    /// <summary>Rezultat poređenja jedne pošiljke.</summary>
    public sealed class NtRezultat
    {
        public List<NtRed> Redovi = new List<NtRed>();
        public string Status = "CEKA_DOKUMENTA";
        public string StanjeNT = "CEKA_NT";
        public int Crvenih => Redovi.Count(r => r.Ocena == NtOcena.CRVENO);
        public int Zutih => Redovi.Count(r => r.Ocena == NtOcena.ZUTO);
        public List<string> NeupareneFakture = new List<string>();
        /// <summary>Parovi faktura → EX (broj fakture → MRN).</summary>
        public List<KeyValuePair<string, string>> Parovi = new List<KeyValuePair<string, string>>();
        /// <summary>Heš skupa crvenih redova (INTERNO „Razlika“ ponovo samo kada se skup promeni).</summary>
        public string OtisakCrvenih
        {
            get
            {
                var t = string.Join("\n", Redovi.Where(r => r.Ocena == NtOcena.CRVENO).Select(r => r.Grupa + "|" + r.Podatak + "|" + r.Faktura + "|" + r.EX + "|" + r.NT).OrderBy(x => x, StringComparer.Ordinal));
                if (t.Length == 0) return null;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return string.Concat(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(t)).Take(16).Select(b => b.ToString("x2")));
            }
        }
    }

    /// <summary>Prikaz brojeva u srpskom formatu (tačka = hiljade, zarez = decimale).</summary>
    public static class NtFormat
    {
        private static readonly NumberFormatInfo Sr = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
        public static string Kg(decimal? v) => v.HasValue ? v.Value.ToString("#,##0.000", Sr) : "";
        public static string Iznos(decimal? v, string valuta = null) => v.HasValue ? v.Value.ToString("#,##0.00", Sr) + (string.IsNullOrEmpty(valuta) ? "" : " " + valuta) : "";
        public static string Ceo(int? v) => v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "";
    }
}
