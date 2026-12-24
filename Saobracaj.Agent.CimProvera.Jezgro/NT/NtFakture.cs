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
        public static readonly IFakturaCitac[] Citaci = { new FakturaSiemens(), new FakturaBilstein(), new FakturaObo(), new FakturaNovelis(), new FakturaNlmk() };
        public static readonly IFakturaCitac Opsta = new FakturaOpsta();

        internal static NtDokument Nova(List<NtStrana> strane, string izgled)
        {
            var d = new NtDokument { Vrsta = NtVrsta.Faktura, Izgled = izgled, StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            return d;
        }

        /// <summary>v3.8.2: linija / strana sa jednim razmakom (PdfPig: široki razmak = 3 razmaka) – za obrasce čitača Novelis i NLMK.</summary>
        internal static string Jedan(string t) => Regex.Replace(t ?? "", "[ \t]+", " ");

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

    /// <summary>v3.8.2 (BN3, tačka 24): Novelis „Commercial Invoice“ – jedna strana po fakturi; broj ispod natpisa „Invoice Customer Date Page“, stavke
    /// („Item Gross KG“, „Commodity code“, „Country of origin“), ukupno „Total EUR“, „Net weight“ / „Gross weight“, otpremnica „Delivery“.</summary>
    internal sealed class FakturaNovelis : IFakturaCitac
    {
        private const string B = @"(\d{1,3}(?:\.\d{3})*(?:,\d{1,3})?)";
        public string Izgled => "NOVELIS";
        public bool Prepoznaje(string k) => k.Contains("novelis") && k.Contains("commercialinvoice") && (k.Contains("commoditycode") || k.Contains("totaleur"));
        public bool Nastavak(string k) => false;   // strane iste fakture spaja NtCitac.SledecaStranaFakture (broj i „n / m“)
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = NtFakture.Jedan(string.Join("\n", strane.Select(s => s.Tekst)));
            var m = Regex.Match(t, @"(?m)^\s*(\d{6,12})\s+(\d{4,10})\s+(\d{2}\.\d{2}\.\d{4})\s+\d{1,3}\s*$");
            if (m.Success) { d.Broj = m.Groups[1].Value; d.Datum = NtTekst.Datum(m.Groups[3].Value); }
            d.Otpremnica = NtPolja.Regex1(t, @"\bDelivery:\s*(\d{5,})");
            var ukupno = Regex.Matches(t, @"\bTotal\s+([A-Z]{3})\s+(\d{1,3}(?:\.\d{3})*,\d{2})(?!\d)").Cast<Match>().LastOrDefault();
            if (ukupno != null) { d.Valuta = ukupno.Groups[1].Value; d.Iznos = NtTekst.Broj(ukupno.Groups[2].Value); d.StranaPolja["Iznos"] = strane[strane.Count - 1].Broj; }
            d.Neto = NtTekst.Broj(NtPolja.Regex1(t, @"\bNet weight:\s*" + B + @"\s*KG")); d.StranaPolja["Neto"] = strane[strane.Count - 1].Broj;
            d.Bruto = NtTekst.Broj(NtPolja.Regex1(t, @"\bGross weight:\s*" + B + @"\s*KG")); d.StranaPolja["Bruto"] = strane[strane.Count - 1].Broj;
            var s1 = strane[0];
            var iv = s1.Linije.FindIndex(l => NtTekst.Kljuc(l.Tekst).StartsWith("iban", StringComparison.Ordinal));
            if (iv >= 0) d.Primalac = s1.Linije.Skip(iv + 1).Select(l => string.Join(" ", l.Reci.Where(r => r.Cx < 0.55).Select(r => r.T)).Trim()).FirstOrDefault(x => Regex.IsMatch(x, "[A-Za-z]{3}"));
            // red stavke: „3  10.890  10.890,000  4.015,68  Bev.can body stock“, pa „11.010 KG /1000 KG …  43.730,76“, pa tarifa i poreklo
            NtStavka st = null;
            foreach (var s in strane)
                foreach (var l in s.Linije)
                {
                    var x = NtFakture.Jedan(l.Tekst).Trim();
                    var mi = Regex.Match(x, @"^(\d{1,4})\s+(\d{1,3}(?:\.\d{3})*)\s+(\d{1,3}(?:\.\d{3})*,\d{3})\s+(\d{1,3}(?:\.\d{3})*,\d{2})\s*(.*)$");
                    if (mi.Success)
                    {
                        st = new NtStavka { RB = d.Stavke.Count + 1, Neto = NtTekst.Broj(mi.Groups[3].Value), Opis = mi.Groups[5].Value.Trim(), Strana = s.Broj, Poreklo = "" };
                        d.Stavke.Add(st); continue;
                    }
                    if (st == null) continue;
                    if (st.Iznos == null)
                    {
                        var mz = Regex.Match(x, @"^(\d{1,3}(?:\.\d{3})*)\s+KG\b.*?(\d{1,3}(?:\.\d{3})*,\d{2})\s*$");
                        if (mz.Success) { st.Bruto = NtTekst.Broj(mz.Groups[1].Value + ",000"); st.Iznos = NtTekst.Broj(mz.Groups[2].Value); continue; }
                    }
                    var mt = Regex.Match(x, @"Commodity code:\s*(\d{8})", RegexOptions.IgnoreCase);
                    if (mt.Success && st.Tarifa == null) st.Tarifa = mt.Groups[1].Value;
                    var mp = Regex.Match(x, @"Country of origin:\s*([A-Z]{2})\b", RegexOptions.IgnoreCase);
                    if (mp.Success && st.Poreklo == "") st.Poreklo = NtTekst.ZemljaIso(mp.Groups[1].Value) ?? "";
                }
            NtFakture.Proveri(d, d.Iznos);
            return d;
        }
    }

    /// <summary>v3.8.2 (BN4, tačka 13): NLMK Plate Sales – „Invoice / Pro forma invoice“ u tri strane („Page 1 / 3“): zaglavlje, stavke, „ANNEXURE … SUMMARY“.
    /// Masa je u tonama (TO) → kg; iznos „Final amount“.</summary>
    internal sealed class FakturaNlmk : IFakturaCitac
    {
        public string Izgled => "NLMK";
        public bool Prepoznaje(string k) => k.Contains("nlmk") && Regex.IsMatch(k, @"(proforma)?invoice\d{8,12}") && k.Contains("currency");
        public bool Nastavak(string k) => false;   // strane iste fakture spaja NtCitac.SledecaStranaFakture (broj i „n / m“)
        private static decimal? Br(string s) => NtTekst.Broj(Regex.Replace(s ?? "", @"\s", ""));
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = NtFakture.Jedan(string.Join("\n", strane.Select(s => s.Tekst)));
            var m = Regex.Match(t, @"(?:Pro ?forma )?Invoice\s+(\d{8,12})\s+Currency\s+([A-Z]{3})\s+Date\s+(\d{2}\.\d{2}\.\d{4})", RegexOptions.IgnoreCase);
            if (m.Success) { d.Broj = m.Groups[1].Value; d.Valuta = m.Groups[2].Value.ToUpperInvariant(); d.Datum = NtTekst.Datum(m.Groups[3].Value); }
            // vrednost ume da stoji u redu iznad natpisa („3.617,28“ / „Final amount“)
            const string Izn = @"(\d{1,3}(?:[. ]\d{3})*,\d{2})";
            d.Iznos = Br(NtPolja.Regex1(t, @"Final amount " + Izn + @"(?!\d)") ?? NtPolja.Regex1(t, @"(?m)^" + Izn + @"\s*\nFinal amount"));
            if (d.Valuta == null) d.Iznos = null;
            var to = Br(NtPolja.Regex1(t, @"Items total\s+(\d{1,3}(?:\.\d{3})*,\d{3})(?!\d)"));
            if (to.HasValue) d.Neto = to * 1000m;
            var poreklo = "";
            var mo = Regex.Match(t, @"(?m)^(?:E\.?C\.?\s+)?([A-Za-z]+)\s*\nORIGIN OF THE GOODS|ORIGIN OF THE GOODS: *(?:E\.?C\.? +)?([A-Za-z]+)", RegexOptions.IgnoreCase);
            if (mo.Success && mo.Groups[2].Success) poreklo = NtTekst.ZemljaIso(mo.Groups[2].Value) ?? "";
            else if (mo.Success) poreklo = NtTekst.ZemljaIso(mo.Groups[1].Value) ?? "";
            foreach (var s in strane)
            {
                if (Regex.IsMatch(s.Tekst, @"Items total", RegexOptions.IgnoreCase)) { d.StranaPolja["Neto"] = s.Broj; d.StranaPolja["Iznos"] = s.Broj; }
                if (s.Kljuc.Contains("annexure"))
                    foreach (var l in s.Linije)
                    {
                        // „56542 002 6000 X 2000 X 30,00 7225404000 6 17,340 1 280,00 22 195,20“
                        var mi = Regex.Match(NtFakture.Jedan(l.Tekst).Trim(), @"\s(\d{10})\s+(\d{1,4})\s+(\d{1,3},\d{3})\s+(\d{1,3}(?:[ .]\d{3})*,\d{2})\s+(\d{1,3}(?:[ .]\d{3})*,\d{2})\s*$");
                        if (mi.Success) d.Stavke.Add(new NtStavka { RB = d.Stavke.Count + 1, Tarifa = mi.Groups[1].Value.Substring(0, 8), Neto = Br(mi.Groups[3].Value) * 1000m, Iznos = Br(mi.Groups[5].Value), Poreklo = poreklo, Strana = s.Broj });
                    }
                if (d.Primalac == null)
                {
                    // naziv kupca je desno od „No UST 56542“ ili u redu iznad njega
                    var i0 = s.Linije.FindIndex(l => Regex.IsMatch(NtTekst.Kljuc(l.Tekst), @"^noust\d+"));
                    if (i0 > 0 && !Regex.IsMatch(NtTekst.Kljuc(s.Linije[i0 - 1].Tekst), @"^(page|production)")) d.Primalac = s.Linije[i0 - 1].Tekst.Trim();
                    else if (i0 >= 0) { var pr = Regex.Match(NtFakture.Jedan(s.Linije[i0].Tekst), @"UST \d+ (.+)$"); if (pr.Success) d.Primalac = pr.Groups[1].Value.Trim(); }
                }
            }
            NtFakture.Proveri(d, d.Iznos);
            return d;
        }
    }

    /// <summary>Ostale fakture (B3): samo zbirno – broj, iznos, valuta, bruto, neto kada su natpisi nedvosmisleni. Što nije nađeno ostaje prazno (sivo).</summary>
    internal sealed class FakturaOpsta : IFakturaCitac
    {
        public string Izgled => "OPSTA";
        public bool Prepoznaje(string k) => Regex.IsMatch(k, @"(invoice|rechnung|faktura|factuur|fattura|facture|racun|proforma)");
        public bool Nastavak(string k) => false;

        /// <summary>Broj fakture: natpis „Invoice No.“, ali nikad poreski broj („Invoice Our VAT No. SI81312784“, UID 4843) – tada broj iz reda ispod zaglavlja „No. Date“
        /// (v3.8.2 BN4, tačka 27).</summary>
        internal static string BrojFakture(string t)
        {
            foreach (Match m in Regex.Matches(t ?? "", @"(?:Invoice|Rechnung|Faktura|Factuur|Fattura|Facture|Ra[čc]un|Proforma)([^\n]{0,25}?)(?:No\.?|Nr\.?|Number|Nummer|br\.?|#)\s*[:.]?\s*([A-Z0-9][A-Z0-9/\-]{3,20})", RegexOptions.IgnoreCase))
                if (Regex.IsMatch(m.Groups[2].Value, @"\d") && !Regex.IsMatch(m.Groups[1].Value, @"VAT|UST|UID|TAX|STEUER|PIB|MWST|IVA|BTW|DDV|PDV", RegexOptions.IgnoreCase)) return m.Groups[2].Value;
            var r = Regex.Match(t ?? "", @"(?m)^\s*No\.?\s+Date\b[^\n]*\n(?:[^\n]*\n)?\s*(?=[A-Z0-9/\-]*\d)([A-Z0-9][A-Z0-9/\-]{4,20})\s+\d{1,2}[./]\d{1,2}[./]\d{4}\b");
            return r.Success ? r.Groups[1].Value : null;
        }
        public NtDokument Citaj(List<NtStrana> strane)
        {
            var d = NtFakture.Nova(strane, Izgled);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            d.Broj = BrojFakture(t);
            var mi = Regex.Match(t, @"(?:Total(?: amount| net value| value)?|Final amount|Gesamtbetrag|Endbetrag|Rechnungsbetrag|Ukupno|Totaal)\s*:?\s*(?:EUR|USD|€)?\s*(\d{1,3}(?:[.]\d{3})*,\d{2}|\d{1,3}(?:,\d{3})*\.\d{2})(?![\d.,])\s*(EUR|USD|€|CHF|GBP)?", RegexOptions.IgnoreCase);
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
