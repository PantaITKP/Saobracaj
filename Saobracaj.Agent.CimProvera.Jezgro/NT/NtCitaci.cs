using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1 (B1): EX A / ABD / EAD – zaglavlje (prva strana) i naimenovanja (strane „LISTE DER POSITIONEN“), polja po broju [xx xx].</summary>
    internal static class CitacEx
    {
        /// <summary>Vrsta i broj paketa naimenovanja [18 06] (UN/ECE šifra pakovanja + broj): „PK 29“, „PK 0“, „CT 12“.</summary>
        internal static readonly Regex PaketiRx = new Regex(@"^(CT|PC|PK|PX|BX|CS|PA|SL|NE|BG|CR|PL|CO|BE|BL|RO|PP|ZZ)\s+(\d{1,6})(\s|$)", RegexOptions.Compiled);

        public static NtDokument Citaj(List<NtStrana> strane)
        {
            var d = new NtDokument { Vrsta = NtVrsta.EX, Izgled = "EX", StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            var s1 = strane[0];
            // MRN: prvi MRN na strani (zaglavlje gore desno); provera kontrolne cifre, OCR zamena
            foreach (var s in strane.Take(2))
            {
                var m = NtTekst.MrnSlobodno.Match(s.Tekst.ToUpperInvariant());
                if (!m.Success) m = NtTekst.MrnSlobodno.Match(Regex.Replace(s.Tekst.ToUpperInvariant(), @"(?<=[A-Z0-9]) (?=[A-Z0-9])", ""));
                if (m.Success)
                {
                    var mrn = m.Groups[1].Value; bool isp;
                    var ok = NtTekst.MrnIspravan(mrn);
                    if (!ok && s.Ocr) { mrn = NtTekst.MrnIspravi(mrn, out isp); d.MrnIspravljenOcr = isp; ok = isp; }
                    d.MRN = mrn; d.MrnIspravan = ok; d.StranaPolja["MRN"] = s.Broj; break;
                }
            }
            // Datum prihvatanja [15 09]
            var n = NtPolja.NadjiKod(s1, "15 09");
            if (n != null) d.Datum = NtTekst.Datum(n.Desno) ?? NtTekst.Datum(NtPolja.Ispod(s1, n));
            // Pozicije i koleta (natpisi bez koda: „Positionen“, „Packst. insges.“ / „Items“, „Total packages“)
            var lPoz = s1.Linije.FirstOrDefault(l => Regex.IsMatch(NtTekst.Kljuc(l.Tekst), "positionen|packst|totalpackages|colli"));
            if (lPoz != null)
            {
                var rPoz = lPoz.Reci.FirstOrDefault(r => Regex.IsMatch(NtTekst.Kljuc(r.T), "^position|^items?$|^artikel"));
                var rKol = lPoz.Reci.FirstOrDefault(r => Regex.IsMatch(NtTekst.Kljuc(r.T), "^packst|^colli|^packages"));
                int? Ispod(Citanje.Rec lab, double xDo)
                {
                    if (lab == null) return null;
                    foreach (var l in s1.Linije.Where(x => x.Y > lPoz.Y + 0.002).OrderBy(x => x.Y).Take(4))
                        foreach (var r in l.Reci.Where(r => r.Cx >= lab.X0 - 0.03 && r.Cx < xDo))
                            if (Regex.IsMatch(r.T, @"^\d{1,5}$")) return int.Parse(r.T);
                    return null;
                }
                if (rPoz != null) d.BrojNaimenovanja = Ispod(rPoz, rKol != null ? rKol.X0 - 0.003 : rPoz.X1 + 0.08);
                if (rKol != null)
                {
                    // belgijski EDMS „Totaal aantal colli : [18 04] Brutomassa“ (UID 4796): broj stoji ispod „Totaal“, a kolona se završava kod sledećeg koda „[..“
                    var iKol = lPoz.Reci.IndexOf(rKol);
                    var iOd = iKol;
                    while (iOd > 0 && Regex.IsMatch(NtTekst.Kljuc(lPoz.Reci[iOd - 1].T), "^(totaal|aantal)$")) iOd--;
                    var sledeci = lPoz.Reci.Skip(iKol + 1).FirstOrDefault(r => r.T.StartsWith("[", StringComparison.Ordinal));
                    d.Koleta = Ispod(lPoz.Reci[iOd], sledeci != null ? sledeci.X0 - 0.005 : 1.0); d.StranaPolja["Koleta"] = s1.Broj;
                }
            }
            // Bruto [18 04] – samo iz zaglavlja
            n = NtPolja.NadjiKod(s1, "18 04");
            if (n != null) { d.Bruto = NtTekst.Broj(NtPolja.BrojIspod(s1, n)); d.StranaPolja["Bruto"] = s1.Broj; }
            // LRN [12 09], UCR [12 08]
            n = NtPolja.NadjiKod(s1, "12 09");
            if (n != null) d.LRN = NtPolja.Ispod(s1, n, t => t.Length >= 5)?.Split(' ')[0];
            n = NtPolja.NadjiKod(s1, "12 08");
            if (n != null) d.UCR = NtPolja.Ispod(s1, n, t => Regex.IsMatch(t, @"[A-Z0-9]{5,}"))?.Split(' ').FirstOrDefault(x => x.Length >= 5);
            // Izlazna [17 01], izvozna [17 02]
            n = NtPolja.NadjiKod(s1, "17 01");
            if (n != null)
            {
                var t = NtPolja.Ispod(s1, n, x => NtTekst.IspostavaRegex.IsMatch(x.ToUpperInvariant())) ?? n.Desno;
                var m = NtTekst.IspostavaRegex.Match((t ?? "").ToUpperInvariant());
                if (m.Success) { d.IzlaznaIspostava = m.Groups[1].Value + m.Groups[2].Value; d.Ispostave[d.IzlaznaIspostava] = ""; }
            }
            n = NtPolja.NadjiKod(s1, "17 02");
            if (n != null)
            {
                var m = NtTekst.IspostavaRegex.Match((n.Desno + " " + NtPolja.Ispod(s1, n)).ToUpperInvariant());
                if (m.Success) { d.PolaznaIspostava = m.Groups[1].Value + m.Groups[2].Value; d.Ispostave[d.PolaznaIspostava] = ""; }
            }
            // Primalac [13 03]: prva linija ispod natpisa (levi segment)
            n = NtPolja.NadjiKod(s1, "13 03");
            if (n != null)
            {
                n.XDo = Math.Max(n.XDo, 0.45);
                d.Primalac = NtPolja.Ispod(s1, n, t => Regex.IsMatch(t, "[A-Za-z]{3}"), 3);
            }
            n = NtPolja.NadjiKod(s1, "13 01") ?? NtPolja.NadjiKod(s1, "13 02");
            if (n != null) { n.XDo = Math.Max(n.XDo, 0.45); d.Posiljalac = NtPolja.Ispod(s1, n, t => Regex.IsMatch(t, "[A-Za-z]{3}") && !t.StartsWith("ID"), 3); }
            // Iznos [14 06] / valuta [14 05]
            n = NtPolja.NadjiKod(s1, "14 06");
            if (n != null) { var t = NtPolja.BrojIspod(s1, n, 2); d.Iznos = NtTekst.Broj(t); if (d.Iznos.HasValue) d.StranaPolja["Iznos"] = s1.Broj; }
            n = NtPolja.NadjiKod(s1, "14 05");
            if (n != null) { var t = NtPolja.Ispod(s1, n, x => Regex.IsMatch(x, @"^[A-Z]{3}\b"), 2); if (t != null) d.Valuta = t.Substring(0, 3); }
            if (d.Iznos.HasValue && d.Valuta == null) d.Iznos = null;   // iznos bez valute nije pouzdan (H stoji u istoj koloni)

            Naimenovanja(d, strane);
            // EX sa tekstualnim slojem bez ispravnog MRN-a (sken sa OCR slojem skenera – „Rohmasso“, „Positlonsnummor“, UID 2374 str. 8: bruto 9 umesto 26.920)
            // nije pouzdan: vrednosti se prikazuju, ali ne daju crveno
            if (d.Nacin == "TEKST" && (string.IsNullOrEmpty(d.MRN) || !d.MrnIspravan))
            {
                d.Nacin = "OCR"; d.Pouzdanost = Math.Min(d.Pouzdanost > 0 ? d.Pouzdanost : 0.5, 0.5);
                d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "MRN nije pročitan ili nije ispravan – tekstualni sloj nepouzdan";
            }
            return d;
        }

        /// <summary>
        /// Naimenovanja: posle zaglavlja strane (linija sa [12 04]/[12 02]) – „N  opis“ → tarifa (8 cifara) → „DE XS bruto neto“ → „poreklo region postupak“ → isprave sa [N380].
        /// Naimenovanje sme da pređe na sledeću stranu (zaglavlje strane se preskače).
        /// </summary>
        private static void Naimenovanja(NtDokument d, List<NtStrana> strane)
        {
            var redovi = new List<Tuple<Citanje.Linija, int>>();
            foreach (var s in strane)
            {
                if (!Regex.IsMatch(s.Kljuc, @"\[1103\]|\(1103\]|positionsnummer|itemnumber")) continue;
                // kraj zaglavlja: poslednja linija sa [12 04] ili [12 02] ili [12 01] u gornjoj polovini strane
                var zag = s.Linije.Where(l => l.Y < 0.6 && Regex.IsMatch(NtTekst.Kljuc(l.Tekst).Replace('(', '[').Replace('{', '['), @"\[12(04|02|01)\]")).Select(l => l.Y).DefaultIfEmpty(-1).Max();
                foreach (var l in s.Linije.Where(l => l.Y > zag + 0.002)) redovi.Add(Tuple.Create(l, s.Broj));
            }
            NtStavka st = null; int sledeci = 1; bool posleMase = false;
            var fakture = new List<string>();
            var viseFaktura = new HashSet<NtStavka>();   // naimenovanje sa više faktura nema jednu fakturu – EX se poredi sa zbirom faktura
            string opisNa = null;   // opis (desna kolona) pre broja pozicije u istom redu naimenovanja
            int? koletaNa = null;   // „PK n“ [18 06] pre broja pozicije
            Action<int, string> nova = (strana, opis) =>
            {
                st = new NtStavka { RB = sledeci++, Opis = opis, Strana = strana, Koleta = koletaNa };
                d.Stavke.Add(st); posleMase = false; koletaNa = null;
            };
            foreach (var red in redovi)
            {
                var l = red.Item1;
                var t = l.Tekst.Trim();
                var w0 = l.Reci[0];
                // broj pozicije: ceo broj u levoj koloni (može biti u svom redu, opis je desno ili red iznad)
                if (Regex.IsMatch(w0.T, @"^\d{1,4}$") && w0.X0 < 0.2 && int.Parse(w0.T) == sledeci)
                {
                    var ostatak = string.Join(" ", l.Reci.Skip(1).Select(r => r.T)).Trim();
                    nova(red.Item2, ostatak.Length > 0 ? ostatak : opisNa);
                    opisNa = null;
                    continue;
                }
                // tarifa (8 cifara); druga tarifa u istom naimenovanju = novo naimenovanje (OCR nije video broj pozicije)
                var mt = Regex.Match(t, @"^(\d{8})(\s|$)");
                if (mt.Success)
                {
                    if (st == null || !string.IsNullOrEmpty(st.Tarifa)) nova(red.Item2, opisNa);
                    st.Tarifa = mt.Groups[1].Value; st.Strana = red.Item2; opisNa = null;
                    continue;
                }
                if (st == null || !string.IsNullOrEmpty(st.Tarifa) && posleMase && st.Poreklo != null)
                {
                    // opis sledećeg naimenovanja (desna kolona, bez broja)
                    if (w0.X0 > 0.4 && Regex.IsMatch(t, "[A-Za-zÄÖÜäöüß]{4}") && !Regex.IsMatch(t, @"^(CT|PC|PK|PX|BX|CS|PA|SL|NE|BG|CR|PL)\s+\d")) opisNa = opisNa ?? t;
                    var mkn = PaketiRx.Match(t);
                    if (mkn.Success && st != null) { koletaNa = koletaNa ?? int.Parse(mkn.Groups[2].Value); continue; }
                }
                if (st == null) continue;
                // „Art und Anzahl der Pakete“ [18 06]: „PK 29 …“ / „PK 0 …“ (ambalaža) – u naimenovanju pre tarife
                if (string.IsNullOrEmpty(st.Tarifa) && !st.Koleta.HasValue)
                {
                    var mk = PaketiRx.Match(t);
                    if (mk.Success) { st.Koleta = int.Parse(mk.Groups[2].Value); continue; }
                }
                if (!string.IsNullOrEmpty(st.Tarifa) && !posleMase)
                {
                    var mm = Regex.Match(t, @"^([A-Z]{2})\s+([A-Z]{2})\s+(\d[\d.,]*)\s+(\d[\d.,]*)\s*$", RegexOptions.IgnoreCase);
                    if (mm.Success) { st.Bruto = NtTekst.Broj(mm.Groups[3].Value); st.Neto = NtTekst.Broj(mm.Groups[4].Value); posleMase = true; continue; }
                }
                else if (posleMase && st.Poreklo == null)
                {
                    var mp = Regex.Match(t, @"^([A-Z]{2})\s+\d{2}\b", RegexOptions.IgnoreCase);
                    if (mp.Success) { st.Poreklo = mp.Groups[1].Value.ToUpperInvariant(); continue; }
                    if (Regex.IsMatch(t, @"^\d{2}\s+\d{2}")) { st.Poreklo = ""; continue; }
                }
                // v3.8.2 (BN3, tačka 25): „[N380] 90907809; 90907810“ – svi brojevi istog naimenovanja (nastavak samo posle „;“ ili „,“ i istog oblika)
                foreach (Match mf in Regex.Matches(t, @"\[N380\]\s*([A-Za-z0-9][A-Za-z0-9/\-.]*)((?:\s*[;,]\s*[A-Za-z0-9][A-Za-z0-9/\-.]*)*)"))
                {
                    var b = mf.Groups[1].Value.TrimEnd('.');
                    if (string.IsNullOrEmpty(st.BrojFakture) && !viseFaktura.Contains(st)) st.BrojFakture = b;
                    if (!fakture.Contains(b)) fakture.Add(b);
                    foreach (var x in mf.Groups[2].Value.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(y => y.TrimEnd('.')))
                        if (x.Length == b.Length && Regex.IsMatch(x, @"\d{4}") && !fakture.Contains(x)) { fakture.Add(x); st.BrojFakture = null; viseFaktura.Add(st); }
                }
            }
            d.Fakture = fakture;
            if (d.Stavke.Count > 0)
            {
                d.Neto = d.Stavke.Sum(x => x.Neto ?? 0);
                d.StranaPolja["Neto"] = d.Stavke[0].Strana;
                if (d.Neto <= 0) { d.Neto = null; d.Napomena += (string.IsNullOrEmpty(d.Napomena) ? "" : "; ") + "neto stavki nije pročitan"; }   // 0 = nepročitano, ne masa
                // v3.8.2 (BN3, tačka 25): OCR broj naimenovanja („4“ umesto „1“) ne važi kada pročitana naimenovanja daju tačno bruto iz zaglavlja
                if (d.Nacin == "OCR" && d.BrojNaimenovanja.HasValue && d.BrojNaimenovanja != d.Stavke.Count && d.Bruto > 0
                    && d.Stavke.All(x => !string.IsNullOrEmpty(x.Tarifa) && x.Neto.HasValue && x.Bruto.HasValue) && d.Stavke.Sum(x => x.Bruto.Value) == d.Bruto.Value)
                {
                    d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "broj naimenovanja " + d.BrojNaimenovanja + " (OCR) ispravljen na " + d.Stavke.Count + " – zbir bruto = zaglavlje";
                    d.BrojNaimenovanja = d.Stavke.Count;
                }
                var tarife = d.Stavke.Count(x => !string.IsNullOrEmpty(x.Tarifa) && x.Neto.HasValue);
                d.StavkePotpune = (!d.BrojNaimenovanja.HasValue || d.BrojNaimenovanja == d.Stavke.Count) && tarife == d.Stavke.Count;
                if (d.StavkePotpune == false)
                    d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "naimenovanja: pročitano " + d.Stavke.Count + " od " + (d.BrojNaimenovanja?.ToString() ?? "?") + ", sa tarifom i masom " + tarife;
            }
        }
    }

    /// <summary>NT1 (B4): NT – tranzitni prateći dokument (TAD), polja po „NT pravila“ odeljak 4.</summary>
    internal static class CitacNt
    {
        public static NtDokument Citaj(List<NtStrana> strane)
        {
            var d = new NtDokument { Vrsta = NtVrsta.NT, Izgled = "NT", StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            var s1 = strane[0];
            var sve = string.Join("\n", strane.Select(s => s.Tekst));
            var gore = sve.ToUpperInvariant();
            // LRN: 20 cifara (26 + PIB nosioca + …)
            var m = Regex.Match(gore, @"(?<!\d)(\d{2}101555174\d{9})(?!\d)");
            if (!m.Success) m = Regex.Match(gore, @"(?<!\d)(\d{20})(?!\d)");
            if (m.Success) d.LRN = m.Groups[1].Value;
            // MRN NT-a: 26RS + ispostava + N…J (zaglavlje „M R N“)
            foreach (Match mm in NtTekst.MrnSlobodno.Matches(gore))
                if (mm.Groups[1].Value.Substring(2, 2) == "RS") { d.MRN = mm.Groups[1].Value; d.MrnIspravan = NtTekst.MrnIspravan(d.MRN); d.StranaPolja["MRN"] = s1.Broj; break; }
            if (d.MRN != null)
            {
                var md = Regex.Match(sve, @"#\d{6,10}\s+(\d{2}\.\d{2}\.\d{4})");
                if (md.Success) d.Datum = NtTekst.Datum(md.Groups[1].Value);
            }
            // Ukup.br.naim. / Ukupan broj pakovanja / Ukupna bruto masa / Sigurnost
            var lab = s1.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("ukupanbrojpakovanja") || NtTekst.Kljuc(l.Tekst).Contains("ukup.br.naim"));
            if (lab != null)
                foreach (var l in NtPolja.Posle(s1, lab).Take(4))
                {
                    var mm = Regex.Match(l.Tekst, @"(?:^|\s)(\d{1,4})\s+(\d{1,6})\s+(\d{1,3}(?:\.\d{3})*,\d{1,3})\s+(\d)\s*$");
                    if (!mm.Success) continue;
                    d.BrojNaimenovanja = int.Parse(mm.Groups[1].Value);
                    d.Koleta = int.Parse(mm.Groups[2].Value); d.StranaPolja["Koleta"] = s1.Broj;
                    d.Bruto = NtTekst.Broj(mm.Groups[3].Value); d.StranaPolja["Bruto"] = s1.Broj;
                    // primalac: levo od brojeva u liniji iznad / istoj
                    break;
                }
            var n = NtPolja.NadjiKod(s1, "13 03");
            if (n != null) d.Primalac = NtPolja.Ispod(s1, new NtPolja.Natpis { Linija = n.Linija, IndeksPocetka = n.IndeksPocetka, IndeksKraja = n.IndeksKraja, XOd = n.XOd, XDo = 0.55 }, t => Regex.IsMatch(t, "[A-Za-z]{3}"), 2);
            n = NtPolja.NadjiKod(s1, "13 02");
            if (n != null) d.Posiljalac = NtPolja.Ispod(s1, new NtPolja.Natpis { Linija = n.Linija, IndeksPocetka = n.IndeksPocetka, IndeksKraja = n.IndeksKraja, XOd = n.XOd, XDo = 0.55 }, t => Regex.IsMatch(t, "[A-Za-z]{3}"), 2);
            // 19 05: vrsta/oznaka/država
            n = NtPolja.NadjiKod(s1, "19 05");
            if (n != null)
            {
                var t = NtPolja.Ispod(s1, new NtPolja.Natpis { Linija = n.Linija, IndeksPocetka = n.IndeksPocetka, IndeksKraja = n.IndeksKraja, XOd = n.XOd, XDo = 0.6 }, x => Regex.IsMatch(x, @"^\d{2}\s*/"), 3);
                if (t != null) PrevoznoSredstvo(d, t);
                d.StranaPolja["Jedinica"] = s1.Broj;
            }
            // 17 03 / 17 05
            var l17 = s1.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("[1705]"));
            if (l17 != null)
                foreach (var l in NtPolja.Posle(s1, l17).Take(3))
                {
                    var kodovi = NtTekst.IspostavaRegex.Matches(l.Tekst.ToUpperInvariant()).Cast<Match>().Select(x => x.Groups[1].Value + x.Groups[2].Value).ToList();
                    if (kodovi.Count == 0) continue;
                    var r05 = NtPolja.NadjiKod(s1, "17 05");
                    // levi kod = polazna (17 03), desni = odredišna (17 05)
                    var reci = l.Reci.Where(r => NtTekst.IspostavaRegex.IsMatch(r.T.ToUpperInvariant())).ToList();
                    foreach (var r in reci)
                    {
                        var k = NtTekst.IspostavaRegex.Match(r.T.ToUpperInvariant()); var kod = k.Groups[1].Value + k.Groups[2].Value;
                        if (r05 != null && r.Cx >= r05.XOd - 0.05) d.OdredisnaIspostava = kod; else d.PolaznaIspostava = kod;
                    }
                    if (reci.Count == 1 && r05 == null) { d.PolaznaIspostava = null; d.OdredisnaIspostava = kodovi[0]; }
                    // nazivi u sledećoj liniji
                    var ln = NtPolja.Posle(s1, l).FirstOrDefault();
                    var cel = ln?.Celije ?? new string[0];
                    if (d.PolaznaIspostava != null) d.Ispostave[d.PolaznaIspostava] = cel.Length >= 2 ? NazivIspostave(cel[0]) : "";
                    if (d.OdredisnaIspostava != null) d.Ispostave[d.OdredisnaIspostava] = cel.Length >= 2 ? NazivIspostave(cel[cel.Length - 1]) : cel.Length == 1 ? NazivIspostave(cel[0]) : "";
                    d.StranaPolja["OdredisnaIspostava"] = s1.Broj;
                    break;
                }
            // strana 2: isprave 12 03, tarifa 18 09, neto 18 01
            foreach (var s in strane)
            {
                var l1203 = s.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("prilozenaisprava[1203]") || NtTekst.Kljuc(l.Tekst).StartsWith("prilozenaisprava"));
                if (l1203 != null && s.Broj != s1.Broj || (l1203 != null && strane.Count == 1))
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var l in NtPolja.Posle(s, l1203))
                    {
                        var k = NtTekst.Kljuc(l.Tekst);
                        if (k.StartsWith("primalac") || k.Contains("[1303]") || k.Contains("[1204]")) break;
                        sb.Append(' ').Append(l.Tekst);
                    }
                    Isprave(d, sb.ToString());
                    if (d.Fakture.Count > 0) d.StranaPolja["Fakture"] = s.Broj;
                }
                var l1809 = s.Linije.FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains("[1809]"));
                if (l1809 != null)
                {
                    var n09 = NtPolja.NadjiKod(s, "18 09");
                    var n01 = NtPolja.NadjiKod(s, "18 01");
                    foreach (var l in NtPolja.Posle(s, l1809).Take(2))
                    {
                        foreach (var r in l.Reci)
                        {
                            if (d.Tarifa == null && Regex.IsMatch(r.T, @"^\d{6,10}$") && (n09 == null || Math.Abs(r.Cx - n09.Pocetak.Cx) < 0.12)) { d.Tarifa = r.T.Length > 6 ? r.T.Substring(0, 6) : r.T; d.StranaPolja["Tarifa"] = s.Broj; }
                            else if (d.Neto == null && Regex.IsMatch(r.T, @"^\d{1,3}(\.\d{3})*,\d{3}$") && (n01 == null || r.Cx >= n01.XOd - 0.05)) { d.Neto = NtTekst.Broj(r.T); d.StranaPolja["Neto"] = s.Broj; }
                        }
                        if (d.Tarifa != null) break;
                    }
                }
            }
            if (d.Bruto == null)
            {
                var mb = Regex.Match(sve, @"Ukupna bruto masa.*?\n.*?(\d{1,3}(?:\.\d{3})*,\d{3})");
                if (mb.Success) d.Bruto = NtTekst.Broj(mb.Groups[1].Value);
            }
            return d;
        }

        private static string NazivIspostave(string s) => Regex.Replace((s ?? "").Trim(), @"^(CI|CR|CO|CU)\s+", "").Trim();

        /// <summary>19 05: „30/HROM4242 LKWA9042428/DE“, „30/ABEU 580576-8/DE“, „21/338027440142/DE“, „21/315459684389/315459568798/CZ“.</summary>
        internal static void PrevoznoSredstvo(NtDokument d, string t)
        {
            var m = Regex.Match(t, @"^(\d{2})\s*/\s*(.+?)\s*/\s*([A-Z]{2})\s*$");
            var sredina = m.Success ? m.Groups[2].Value : Regex.Replace(t, @"^\d{2}\s*/", "");
            var kola = Regex.Matches(sredina, @"(?<!\d)(\d{12})(?!\d)").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            if (kola.Count > 0) { d.Jedinica = kola.Count == 1 ? kola[0] : kola[0] + "-" + kola[kola.Count - 1]; return; }
            var j = NtTekst.Jedinica(sredina);
            var nj = NtTekst.JedinicaNeispravna(sredina);
            if (j != null || nj != null)
            {
                d.Jedinica = j; d.JedinicaNeispravna = nj;
                var ostatak = NtTekst.JedinicaRegex.Replace(sredina.ToUpperInvariant(), "").Replace("-", " ").Trim();
                var tab = Regex.Match(ostatak, @"\b([A-Z]{1,4}\s?[A-Z0-9]{3,7})\b");
                if (tab.Success) d.Tablica = tab.Groups[1].Value.Replace(" ", "");
            }
            else d.Tablica = sredina.Trim();
        }

        /// <summary>12 03: „1/O006//; 2/N380/438Q5800746636; …“; N380 može imati više brojeva („12684972;12684973“, „,“).</summary>
        internal static void Isprave(NtDokument d, string t)
        {
            t = Regex.Replace(t ?? "", @"\s+", " ");
            var delovi = Regex.Split(t, @"(?=(?<![\w/])\d{1,3}/[A-Z][A-Z0-9]{3}/)");
            foreach (var deo in delovi)
            {
                var m = Regex.Match(deo.Trim(), @"^\d{1,3}/([A-Z][A-Z0-9]{3})/(.*)$");
                if (!m.Success) continue;
                if (m.Groups[1].Value != "N380") continue;
                foreach (var b in m.Groups[2].Value.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var x = b.Trim().TrimEnd('/');
                    if (x.Length >= 3 && Regex.IsMatch(x, @"\d") && !d.Fakture.Contains(x)) d.Fakture.Add(x);
                }
            }
        }
    }

    /// <summary>NT1 (B4): TCD – specifikacija uz procenjeni iznos dažbina.</summary>
    internal static class CitacTcd
    {
        public static NtDokument Citaj(List<NtStrana> strane)
        {
            var d = new NtDokument { Vrsta = NtVrsta.TCD, Izgled = "TCD", StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            d.Broj = NtPolja.Regex1(t, @"\b(TCD\s?\d{8})\b")?.Replace(" ", "");
            // Cena u valuti po stavci: red počinje brojem bez hiljada (najviše 2 decimale), iza njega samo valuta ili ništa
            // („12230,75 EUR 30,00 %“, „3086,4 EUR“, „267107,14“ pa „EUR“ u sledećem redu). Zbir svih stavki = iznos TCD-a;
            // broj stavki mora biti „ZAKLJUČNO SA REDNIM BROJEM N“, inače iznos ostaje nepročitan (sivo).
            var mv = Regex.Match(t, @"\b(EUR|USD|CHF|GBP|CZK|HUF|PLN)\b");
            if (mv.Success) d.Valuta = mv.Groups[1].Value;
            var cene = new List<decimal>();
            foreach (var red in t.Split('\n'))
            {
                if (Regex.IsMatch(red, @"TOTAL", RegexOptions.IgnoreCase)) break;
                var mc = Regex.Match(red.Trim(), @"^(\d+(?:,\d{1,2})?)(?=\s|$)");
                if (!mc.Success || red.Trim().Length == 0) continue;
                var ostatak = red.Trim().Substring(mc.Groups[1].Length).Trim();
                if (ostatak.Length > 0 && !Regex.IsMatch(ostatak, @"^(EUR|USD|CHF|GBP|CZK|HUF|PLN)\b")) continue;
                if (ostatak.Length == 0 && !Regex.IsMatch(mc.Groups[1].Value, @",\d{2}$")) continue; // „5“ = prelomljen kraj osnovice
                var v = NtTekst.Broj(mc.Groups[1].Value);
                if (v.HasValue && v.Value > 0) cene.Add(v.Value);
            }
            var nz = Regex.Match(t, @"REDNIM\s+BROJEM\s+(\d+)", RegexOptions.IgnoreCase);
            if (cene.Count > 0 && (!nz.Success || int.Parse(nz.Groups[1].Value) == cene.Count)) d.Iznos = cene.Sum();
            else if (cene.Count > 0) d.Napomena = "TCD: pročitano " + cene.Count + " cena, a stavki je " + nz.Groups[1].Value + " – iznos nije pročitan";
            var k = Regex.Match(t, @"(?<![\d.,])(\d{2,3},\d{4})(?![\d])");
            if (k.Success) d.Kurs = NtTekst.Broj(k.Groups[1].Value);
            // Osnovica: prvi broj reda TOTAL (u redu stavke broj se ume prelomiti: "10.820.529,4" / "5").
            var o = Regex.Match(t, @"TOTAL:?\s+(\d{1,3}(?:\.\d{3})*,\d{2})\b");
            if (!o.Success) o = Regex.Match(t, @"\b1\s+x\s+(\d{1,3}(?:\.\d{3})+,\d{2})");
            if (o.Success) d.Osnovica = NtTekst.Broj(o.Groups[1].Value);
            return d;
        }
    }

    /// <summary>NT1: Ladeliste (Siemens) – broj, pošiljke (SIF, koleta, bruto), ukupno, MRN po pošiljci.</summary>
    internal static class CitacLadeliste
    {
        public static NtDokument Citaj(List<NtStrana> strane)
        {
            var d = new NtDokument { Vrsta = NtVrsta.Ladeliste, Izgled = "SIEMENS", StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            var bez = Regex.Replace(t, @"[ \t]+", "");
            var m = Regex.Match(t, @"\b(\d{10})\s+(\d{2}\.\d{2}\.\d{4})");
            if (m.Success) { d.Broj = m.Groups[1].Value; d.Datum = NtTekst.Datum(m.Groups[2].Value); }
            foreach (Match x in Regex.Matches(bez, @"(SIF\d{12})(\d{1,3})(\d{1,3}(?:\.\d{3})*,\d{3})KG", RegexOptions.IgnoreCase))
                if (!d.UcrSpisak.Contains(x.Groups[1].Value)) d.UcrSpisak.Add(x.Groups[1].Value);
            var g = Regex.Match(bez, @"Gesamtgewicht:?(\d{1,3}(?:\.\d{3})*,\d{3})KG", RegexOptions.IgnoreCase);
            if (g.Success) { d.Bruto = NtTekst.Broj(g.Groups[1].Value); d.StranaPolja["Bruto"] = Strana(strane, "gesamtgewicht"); }
            var k = Regex.Match(bez, @"GesamtmengePackst(?:ü|u|ue)cke:?(\d{1,5})", RegexOptions.IgnoreCase);
            if (k.Success) { d.Koleta = int.Parse(k.Groups[1].Value); d.StranaPolja["Koleta"] = Strana(strane, "gesamtmengepackst"); }
            foreach (Match x in Regex.Matches(t.ToUpperInvariant(), @"(SIF\d{12})\s+(\d{2}[A-Z]{2}[A-Z0-9]{14})"))
                if (!d.MrnSpisak.Contains(x.Groups[2].Value)) { d.MrnSpisak.Add(x.Groups[2].Value); d.StranaPolja["MrnSpisak"] = Strana(strane, x.Groups[2].Value.ToLowerInvariant()); }
            return d;
        }
        private static int Strana(List<NtStrana> strane, string kljuc) => strane.FirstOrDefault(s => s.Kljuc.Contains(kljuc))?.Broj ?? strane[0].Broj;
    }

    /// <summary>NT1: CMR (rubrike 7/8 koleta, 11 bruto) i otpremni nalog / Speditionsauftrag / Packing slip – samo koleta i bruto (merilo za koleta uz EX i NT).</summary>
    internal static class CitacPrateci
    {
        public static NtDokument Citaj(List<NtStrana> strane, string vrsta)
        {
            var d = new NtDokument { Vrsta = vrsta, Izgled = "OPSTA", StranaOd = strane[0].Broj, StranaDo = strane[strane.Count - 1].Broj };
            NtCitac.Nacin(d, strane);
            var t = string.Join("\n", strane.Select(s => s.Tekst));
            if (vrsta == NtVrsta.CMR)
            {
                var k = Regex.Match(t, @"Gesamtmenge\s+(\d{1,5})\b", RegexOptions.IgnoreCase);
                if (k.Success) d.Koleta = int.Parse(k.Groups[1].Value);
                var b = Regex.Match(t, @"TOTAL\s+(\d{1,3}(?:\.\d{3})*,\d{1,3})\s*kg", RegexOptions.IgnoreCase);
                if (b.Success) d.Bruto = NtTekst.Broj(b.Groups[1].Value);
                return d;
            }
            // Speditionsauftrag (Bilstein): „Gesamt:“ → „Anzahl Packstücke Volumen in m3 Gewicht in kg“ → „100 62,5 12.824,98“
            var g = Regex.Match(t, @"Gesamt:\s*\n[^\n]*Packst[^\n]*\n\s*(\d{1,5})\s+[\d.,]+\s+(\d{1,3}(?:\.\d{3})*(?:,\d{1,3})?)", RegexOptions.IgnoreCase);
            if (g.Success) { d.Koleta = int.Parse(g.Groups[1].Value); d.Bruto = NtTekst.Broj(g.Groups[2].Value); d.StranaPolja["Koleta"] = strane[strane.Count - 1].Broj; }
            var sn = Regex.Match(t, @"Sendungsnummer:\s*(\d{6,})", RegexOptions.IgnoreCase);
            if (sn.Success) d.Broj = sn.Groups[1].Value;
            var ps = Regex.Match(t, @"Packing Slip\s*:\s*(\S+)", RegexOptions.IgnoreCase);
            if (ps.Success) d.Broj = ps.Groups[1].Value;
            var gw = Regex.Match(t, @"Gross Weight\s*:\s*(\d[\d.,]*)\s*kg", RegexOptions.IgnoreCase);
            if (gw.Success && d.Bruto == null) d.Bruto = NtTekst.Broj(gw.Groups[1].Value);
            var nw = Regex.Match(t, @"Net Weight\s*:\s*(\d[\d.,]*)\s*kg", RegexOptions.IgnoreCase);
            if (nw.Success) d.Neto = NtTekst.Broj(nw.Groups[1].Value);
            foreach (Match f in Regex.Matches(t, @"\((\d{6,})\)"))
                if (!d.Fakture.Contains(f.Groups[1].Value)) d.Fakture.Add(f.Groups[1].Value);
            return d;
        }
    }
}
