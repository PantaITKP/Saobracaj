using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1 (B2/B3): čitač jednog izgleda fakture. Prepoznavanje po sadržaju strane, ne po imenu fajla.</summary>
    internal interface IFakturaCitac
    {
        string Izgled { get; }
        /// <summary>Prva strana fakture ovog izgleda (ključ strane: bez razmaka, mala slova, bez kvačica).</summary>
        bool Prepoznaje(string kljucStrane);
        /// <summary>Strana je nastavak fakture ovog izgleda.</summary>
        bool Nastavak(string kljucStrane);
        NtDokument Citaj(List<NtStrana> strane);
    }

    internal static class NtFakture
    {
        public static readonly IFakturaCitac[] Citaci = { new FakturaSiemens(), new FakturaBilstein(), new FakturaObo() };
        public static readonly IFakturaCitac Opsta = new FakturaOpsta();

        internal static NtDokument Nova(List<NtStrana> strane, string izgled)
        {
            var d = new NtDokument { Vrsta = NtVrsta.Faktura, Izgled = izgled, StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            return d;
        }

        /// <summary>Zbir stavki = ukupno (± 0,01 po stavci, najviše 1,00).</summary>
        internal static void Proveri(NtDokument d, decimal? ukupno)
        {
            if (!ukupno.HasValue || d.Stavke.Count == 0) { d.StavkePotpune = d.Stavke.Count == 0 ? (bool?)null : false; if (d.Stavke.Count > 0) d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "ukupno za proveru stavki nije pročitano"; return; }
            var zbir = d.Stavke.Sum(s => s.Iznos ?? 0);
            d.StavkePotpune = d.Stavke.All(s => s.Iznos.HasValue && !string.IsNullOrEmpty(s.Tarifa)) && Math.Abs(zbir - ukupno.Value) <= 0.011m;
            if (d.StavkePotpune == false)
                d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "zbir stavki " + NtFormat.Iznos(zbir) + " ≠ ukupno " + NtFormat.Iznos(ukupno) + " (" + d.Stavke.Count + " redova, bez tarife " + d.Stavke.Count(s => string.IsNullOrEmpty(s.Tarifa)) + ")";
        }

        internal static decimal? Iznos2(string s) { var m = Regex.Match(s ?? "", @"(\d{1,3}(?:[.]\d{3})*,\d{2})(?!\d)"); return m.Success ? NtTekst.Broj(m.Groups[1].Value) : null; }
        internal static string Zadnji2(string s) { var m = Regex.Matches(s ?? "", @"(\d{1,3}(?:[.]\d{3})*,\d{2})(?!\d)"); return m.Count > 0 ? m[m.Count - 1].Groups[1].Value : null; }
    }

    /// <summary>Siemens „Invoice accompanying the goods“: broj, datum, UCR, koleta, bruto, neto, stavke (tarifa, LKZ/CoC, iznos), ukupno.</summary>
    internal sealed class FakturaSiemens : IFakturaCitac
    {
        public string Izgled => "SIEMENS";
        public bool Prepoznaje(string k) => k.Contains("invoiceaccompanying") && (k.Contains("customstariffno") || k.Contains("ucr-no") || k.Contains("lkz/coc"));
        public bool Nastavak(string k) => k.Contains("invoiceaccompanying");
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            var bez = Regex.Replace(t, @"[ \t]+", "");
            var m = Regex.Match(bez, @"(\d{3}[A-Z]\d{10})(\d{2}\.\d{2}\.\d{4})");
            if (!m.Success) m = Regex.Match(bez, @"InvoiceNo\.?Invoicedate[^\n]*\n[^\n]*?(?<![A-Za-z0-9])([A-Z0-9]{8,16})(\d{2}\.\d{2}\.\d{4})");
            if (m.Success) { d.Broj = m.Groups[1].Value; d.Datum = NtTekst.Datum(m.Groups[2].Value); }
            d.UCR = NtPolja.Regex1(bez, @"UCR-?No\.?:?([A-Z0-9]{6,})");
            var k = NtPolja.Regex1(bez, @"Numberofpackages:?0*(\d{1,5})");
            if (k != null) d.Koleta = int.Parse(k);
            d.Bruto = NtTekst.Broj(NtPolja.Regex1(bez, @"Grossweight:?(\d[\d.,]*)KG")); d.StranaPolja["Bruto"] = strane[0].Broj;
            d.Neto = NtTekst.Broj(NtPolja.Regex1(bez, @"Netweight:?(\d[\d.,]*)KG")); d.StranaPolja["Neto"] = strane[0].Broj;
            var total = NtTekst.Broj(NtPolja.Regex1(bez, @"Totalnetvalue(\d[\d.,]*,\d{2})"));
            d.Iznos = total;
            d.Valuta = NtPolja.Regex1(bez, @"Curr\.?:?_*([A-Z])_*([A-Z])_*([A-Z])") != null ? Regex.Match(bez, @"Curr[._:]*([A-Z_]{3,7})").Groups[1].Value.Replace("_", "") : "EUR";
            if (string.IsNullOrEmpty(d.Valuta) || d.Valuta.Length != 3) d.Valuta = "EUR";
            // primalac: linija posle „Restricted use … Invoice No.“, levi deo
            foreach (var s in strane.Take(1))
            {
                var l = s.Linije.FirstOrDefault(x => NtTekst.Kljuc(x.Tekst).Contains("invoiceno"));
                var sl = l == null ? null : NtPolja.Posle(s, l).FirstOrDefault();
                if (sl != null) d.Primalac = string.Join(" ", sl.Reci.Where(r => r.Cx < 0.5).Select(r => r.T));
            }
            // stavke: „60 A2V00003340767 1,00 PC 4.530,51 /1PC 4.530,51“ → „customs tariff no.: 86079980“ → „LKZ/CoC: DE“
            NtStavka st = null;
            foreach (var s in strane)
                foreach (var l in s.Linije)
                {
                    var x = l.Tekst.Trim();
                    var xb = Regex.Replace(x, @"\s+", "");
                    var mi = Regex.Match(x, @"^(\d{1,5})\s+[A-Z0-9][A-Z0-9\-./]{3,}\s+\d[\d.,]*\s*[A-Z]{1,3}\b.*?(\d{1,3}(?:\.\d{3})*,\d{2})\s*$");
                    if (mi.Success)
                    {
                        st = new NtStavka { RB = d.Stavke.Count + 1, Iznos = NtTekst.Broj(mi.Groups[2].Value), Strana = s.Broj, Opis = mi.Groups[1].Value };
                        d.Stavke.Add(st); continue;
                    }
                    if (st == null) continue;
                    var mt = Regex.Match(xb, @"customstariffno\.?:?(\d{8,11})", RegexOptions.IgnoreCase);
                    if (mt.Success) { st.Tarifa = mt.Groups[1].Value.Substring(0, 8); continue; }
                    var mp = Regex.Match(xb, @"LKZ/CoC:?([A-Za-z.]{0,3})", RegexOptions.IgnoreCase);
                    if (mp.Success) { var z = NtTekst.ZemljaIso(mp.Groups[1].Value); st.Poreklo = z ?? ""; continue; }
                    if (st.Opis != null && Regex.IsMatch(st.Opis, @"^\d+$") && Regex.IsMatch(x, "[a-z]{3}") && !xb.Contains(":")) st.Opis = x;
                }
            NtFakture.Proveri(d, total);
            return d;
        }
    }

    /// <summary>Bilstein „Rechnung“: broj, datum, isporuka, bruto, neto, stavke (tarifa, poreklo rečima → ISO, iznos), ukupno. Mase po stavci nema.</summary>
    internal sealed class FakturaBilstein : IFakturaCitac
    {
        public string Izgled => "BILSTEIN";
        public bool Prepoznaje(string k) => k.Contains("rechnung") && k.Contains("zolltarifnummer") && k.Contains("ursprungsland");
        public bool Nastavak(string k) => k.Contains("rechnung/datum") || (k.Contains("zolltarifnummer") && k.Contains("ursprungsland")) || k.Contains("ubertrag");
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            var m = Regex.Match(t, @"Rechnung\s+(\d{6,12})\b");
            if (m.Success) d.Broj = m.Groups[1].Value;
            d.Datum = NtTekst.Datum(NtPolja.Regex1(t, @"Datum:\s*(\d{2}\.\d{2}\.\d{4})"));
            d.Otpremnica = NtPolja.Regex1(t, @"Lieferung-Nr\.?:\s*(\d{5,})");
            d.Bruto = NtTekst.Broj(NtPolja.Regex1(t, @"Bruttogewicht:\s*(\d[\d.,]*)\s*KG")); d.StranaPolja["Bruto"] = strane[0].Broj;
            d.Neto = NtTekst.Broj(NtPolja.Regex1(t, @"Nettogewicht:\s*(\d[\d.,]*)\s*KG")); d.StranaPolja["Neto"] = strane[0].Broj;
            var total = NtTekst.Broj(NtPolja.Regex1(t, @"(?m)^\s*Total\s+(\d{1,3}(?:\.\d{3})*,\d{2})\s*$"));
            d.Iznos = total; d.Valuta = "EUR";
            if (Regex.IsMatch(t, @"\bUSD\b") && !Regex.IsMatch(t, @"\bEUR\b")) d.Valuta = "USD";
            d.StranaPolja["Iznos"] = strane[strane.Count - 1].Broj;
            // primalac: blok levo ispod „febi bilstein · Postfach“ (2 reda)
            var s1 = strane[0];
            var li = s1.Linije.FindIndex(l => NtTekst.Kljuc(l.Tekst).Contains("rechnung"));
            if (li >= 0)
            {
                var ime = s1.Linije.Skip(li).Take(4).Select(l => string.Join(" ", l.Reci.Where(r => r.Cx < 0.45).Select(r => r.T)).Trim()).Where(x => x.Length > 2 && !Regex.IsMatch(NtTekst.Kljuc(x), @"rechnung|postfach|wilhelmstr")).Take(2);
                d.Primalac = string.Join(" ", ime);
            }
            NtStavka st = null;
            foreach (var s in strane)
                foreach (var l in s.Linije)
                {
                    var x = l.Tekst.Trim();
                    var mi = Regex.Match(x, @"^(\d{1,5}/\d{1,5})\s+(\S+)\s+(.*?)\s+(\d[\d.,]*)\s+[A-Z]{1,3}\b.*?(\d{1,3}(?:\.\d{3})*,\d{2})\s*$");
                    if (mi.Success)
                    {
                        st = new NtStavka { RB = d.Stavke.Count + 1, Opis = (mi.Groups[2].Value + " " + mi.Groups[3].Value).Trim(), Iznos = NtTekst.Broj(mi.Groups[5].Value), Strana = s.Broj };
                        d.Stavke.Add(st); continue;
                    }
                    if (st == null) continue;
                    var mu = Regex.Match(x, @"Ursprungsland:\s*(.*?)\s*Zolltarifnummer:\s*(\d{8,11})");
                    if (mu.Success)
                    {
                        st.Tarifa = mu.Groups[2].Value.Substring(0, 8);
                        var z = mu.Groups[1].Value.Trim();
                        var iso = NtTekst.ZemljaIso(z);
                        st.Poreklo = iso ?? ("?" + z);
                        if (iso == null) d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "nepoznata zemlja „" + z + "“";
                    }
                }
            NtFakture.Proveri(d, total);
            return d;
        }
    }

    /// <summary>OBO „Customs invoice“: broj, datum, otpremnica, stavke (tarifa, poreklo, masa, iznos), roba, prevoz, ukupno, bruto, neto.</summary>
    internal sealed class FakturaObo : IFakturaCitac
    {
        public string Izgled => "OBO";
        public bool Prepoznaje(string k) => k.Contains("customsinvoice") && k.Contains("customstariffcode");
        public bool Nastavak(string k) => k.Contains("customstariffcode") || (k.StartsWith("invoice:") || Regex.IsMatch(k, @"^invoice:\d")) || k.Contains("totalamount");
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            d.Broj = NtPolja.Regex1(t, @"Invoice No\.?\s*:\s*(\S+)");
            d.Datum = NtTekst.Datum(NtPolja.Regex1(t, @"\bDate\s*:\s*(\d{2}\.\d{2}\.\d{4})"));
            d.Otpremnica = NtPolja.Regex1(t, @"Delivery note\s*:\s*(\S+)");
            d.Iznos = NtTekst.Broj(NtPolja.Regex1(t, @"Total Amount\s*:\s*(\d[\d.,]*)")); d.Valuta = t.Contains("€") || Regex.IsMatch(t, @"\bEUR\b") ? "EUR" : null;
            d.StranaPolja["Iznos"] = strane[strane.Count - 1].Broj;
            d.Bruto = NtTekst.Broj(NtPolja.Regex1(t, @"Dispatch weight\s*:\s*(?:[\d.,]+\s+)*([\d.,]+)\s*kg")); d.StranaPolja["Bruto"] = strane[strane.Count - 1].Broj;
            d.Neto = NtTekst.Broj(NtPolja.Regex1(t, @"Net weight\s*:\s*(?:[\d.,]+\s+)*([\d.,]+)\s*kg")); d.StranaPolja["Neto"] = strane[strane.Count - 1].Broj;
            // roba bez prevoza: red posle „Goods  Net Amount  Freight charges  Total …“
            decimal? roba = null;
            var mg = Regex.Match(t, @"Goods\s+Net Amount[^\n]*\n(?:[^\n]*Tax Amount[^\n]*\n)?\s*(\d{1,3}(?:\.\d{3})*,\d{2})");
            if (mg.Success) roba = NtTekst.Broj(mg.Groups[1].Value);
            var s1 = strane[0];
            var lp = s1.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("invoiceno"));
            if (lp != null) d.Primalac = string.Join(" ", NtPolja.Posle(s1, s1.Linije.First()).Take(0).Select(l => l.Tekst));
            var lc = s1.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("customercode"));
            if (lc != null) { var mc = Regex.Match(lc.Tekst, @"Customer Code\s*:\s*\d+\s+(.+)$"); if (mc.Success) d.Primalac = mc.Groups[1].Value.Trim(); }
            NtStavka st = null;
            foreach (var s in strane)
                foreach (var l in s.Linije)
                {
                    var x = l.Tekst.Trim();
                    var mi = Regex.Match(x, @"^(\d{1,4})\s+(\d{5,})\s+(\d[\d.,]*)\s+\S+.*?(\d{1,3}(?:\.\d{3})*,\d{2})\s*€?\s*$");
                    if (mi.Success && !x.Contains("Order"))
                    {
                        st = new NtStavka { RB = d.Stavke.Count + 1, Iznos = NtTekst.Broj(mi.Groups[4].Value), Strana = s.Broj, Opis = mi.Groups[2].Value };
                        d.Stavke.Add(st); continue;
                    }
                    if (st == null) continue;
                    var mw = Regex.Match(x, @"(?<!Gross )Weight\s*:\s*(\d[\d.,]*)\s*kg", RegexOptions.IgnoreCase);
                    if (mw.Success && st.Neto == null)
                    {
                        st.Neto = NtTekst.Broj(mw.Groups[1].Value);
                        var opis = Regex.Replace(x, @"\s*Gross weight.*$", "", RegexOptions.IgnoreCase).Trim();
                        if (opis.Length > 2) st.Opis = opis;
                    }
                    var mt = Regex.Match(x, @"Customs tariff code\s*:\s*(\d{8,11}).*?Country of origin\s*:\s*([A-Za-z.]{0,3})", RegexOptions.IgnoreCase);
                    if (mt.Success) { st.Tarifa = mt.Groups[1].Value.Substring(0, 8); st.Poreklo = NtTekst.ZemljaIso(mt.Groups[2].Value) ?? ""; }
                }
            NtFakture.Proveri(d, roba ?? d.Iznos);
            return d;
        }
    }

    /// <summary>Ostale fakture (B3): samo zbirno – broj, iznos, valuta, bruto, neto kada su natpisi nedvosmisleni. Što nije nađeno ostaje prazno (sivo).</summary>
    internal sealed class FakturaOpsta : IFakturaCitac
    {
        public string Izgled => "OPSTA";
        public bool Prepoznaje(string k) => Regex.IsMatch(k, @"(invoice|rechnung|faktura|factuur|fattura|facture|racun|proforma)");
        public bool Nastavak(string k) => false;
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            var m = Regex.Match(t, @"(?:Invoice|Rechnung|Faktura|Factuur|Fattura|Facture|Ra[čc]un|Proforma)[^\n]{0,25}?(?:No\.?|Nr\.?|Number|Nummer|br\.?|#)\s*[:.]?\s*([A-Z0-9][A-Z0-9/\-]{3,20})", RegexOptions.IgnoreCase);
            if (m.Success && Regex.IsMatch(m.Groups[1].Value, @"\d")) d.Broj = m.Groups[1].Value;
            var mi = Regex.Match(t, @"(?:Total(?: amount| net value| value)?|Gesamtbetrag|Endbetrag|Rechnungsbetrag|Ukupno|Totaal)\s*:?\s*(?:EUR|USD|€)?\s*(\d{1,3}(?:[.]\d{3})*,\d{2}|\d{1,3}(?:,\d{3})*\.\d{2})(?![\d.,])\s*(EUR|USD|€|CHF|GBP)?", RegexOptions.IgnoreCase);
            if (mi.Success)
            {
                d.Iznos = NtTekst.Broj(mi.Groups[1].Value);
                var v = mi.Groups[2].Value; d.Valuta = v == "€" ? "EUR" : (v.Length == 3 ? v.ToUpperInvariant() : (Regex.IsMatch(t, @"\bEUR\b|€") ? "EUR" : null));
                if (d.Valuta == null) d.Iznos = null;
            }
            var b = Regex.Match(t, @"(?:Gross weight|Bruttogewicht|Bruto masa|Brutto)\s*:?\s*(\d[\d.,]*)\s*kg", RegexOptions.IgnoreCase);
            if (b.Success) d.Bruto = NtTekst.Broj(b.Groups[1].Value);
            var n = Regex.Match(t, @"(?:Net weight|Nettogewicht|Neto masa|Netto)\s*:?\s*(\d[\d.,]*)\s*kg", RegexOptions.IgnoreCase);
            if (n.Success) d.Neto = NtTekst.Broj(n.Groups[1].Value);
            d.Napomena = "izgled fakture nije podržan za stavke – samo zbirno";
            return d;
        }
    }
}
