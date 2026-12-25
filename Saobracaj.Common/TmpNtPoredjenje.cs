using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Saobracaj.Common.NT
{
    /// <summary>
    /// NT1 (PROMPT_NT1, odeljak C): poređenje pročitanih dokumenata jedne pošiljke – čista funkcija, bez baze i bez forme.
    /// Merilo za masu, tarifu i poreklo je EX; za iznos faktura. Ništa se ne ispravlja, samo se pokazuje.
    /// Crveno samo kada su obe vrednosti pouzdano pročitane; OCR vrednost je žuta, osim kada se tačno slaže (zeleno uz „OCR“).
    /// </summary>
    public static class NtPoredjenje
    {
        private const string NEPOUZDANO = "OCR ili zbirno čitanje – nije pouzdano";
        private static readonly HashSet<string> EU = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "AT","BE","BG","HR","CY","CZ","DK","EE","FI","FR","DE","GR","EL","HU","IE","IT","LV","LT","LU","MT","NL","PL","PT","RO","SK","SI","ES","SE" };

        /// <summary>NT koji važi: sa MRN-om pre onog bez njega, pa najnoviji. v3.8.2 (BN2): NT sa neispravnim brojem jedinice ne važi kada je posle njega
        /// stigao NT sa ispravnim („NOVI LRN (koristi ovaj)“, UID 4814 → 4963).</summary>
        public static NtDokument GlavniNT(IEnumerable<NtDokument> dokumenti)
        {
            var nts = (dokumenti ?? Enumerable.Empty<NtDokument>()).Where(d => d != null && d.Vrsta == NtVrsta.NT).ToList();
            var vaze = nts.Where(d => string.IsNullOrEmpty(d.JedinicaNeispravna)
                || !nts.Any(x => !string.IsNullOrEmpty(x.Jedinica) && (x.Primljeno ?? DateTime.MinValue) > (d.Primljeno ?? DateTime.MinValue)))
                // v3.8.3 (B2): ispravljen NT istog LRN-a zamenjuje raniji – stara verzija se ne poredi (osim kada samo ona ima MRN)
                .Where(d => !nts.Any(x => !ReferenceEquals(x, d) && !string.IsNullOrEmpty(d.LRN) && x.LRN == d.LRN && (string.IsNullOrEmpty(d.MRN) || x.MRN == d.MRN)
                    && (x.Primljeno ?? DateTime.MinValue) > (d.Primljeno ?? DateTime.MinValue) && DrugaVerzijaNT(d, x)));
            return vaze.OrderByDescending(d => string.IsNullOrEmpty(d.MRN) ? 0 : 1).ThenByDescending(d => d.Primljeno ?? DateTime.MinValue).FirstOrDefault();
        }

        /// <summary>
        /// v3.8.3 (B2, N91 – UID 4814 → 4963 „NOVI LRN (koristi ovaj)“: isti LRN, jedinica LKWA0512147 → LKWA0513147): NT istog LRN-a i MRN-a sa drugom jedinicom,
        /// masom, brojem koleta ili fakturama je nova verzija, ne kopija. Podatak koji nova verzija nema se ne poredi.
        /// </summary>
        public static bool DrugaVerzijaNT(NtDokument stari, NtDokument novi)
        {
            string J(NtDokument d) => Norm(string.IsNullOrEmpty(d.Jedinica) ? d.JedinicaNeispravna : d.Jedinica);
            if (J(novi).Length > 0 && J(novi) != J(stari)) return true;
            if (novi.Bruto.HasValue && stari.Bruto.HasValue && Math.Abs(novi.Bruto.Value - stari.Bruto.Value) > 0.5m) return true;
            if (novi.Koleta.HasValue && stari.Koleta.HasValue && novi.Koleta != stari.Koleta) return true;
            var a = new HashSet<string>(stari.Fakture.Select(Norm).Where(x => x.Length > 0)); var b = new HashSet<string>(novi.Fakture.Select(Norm).Where(x => x.Length > 0));
            return a.Count > 0 && b.Count > 0 && !a.SetEquals(b);
        }

        /// <summary>v3.8.3 (B16): oznaka u Napomeni dokumenta MAIL („status vozila: OTKACENO – rečenica¦“) i podatak crvenog reda.</summary>
        public const string OznakaStatusa = "status vozila: ", PodatakStatusa = "Status vozila";

        /// <summary>v3.8.2 (BN5): oznaka u Napomeni dokumenta MAIL – mail zamenjuje fakturu; iza „: “ stoje izričito povučeni brojevi.</summary>
        public const string OznakaZamene = "zamena faktura";

        /// <summary>
        /// v3.8.2 (BN5, tačka 19): fakture koje je kasniji mail zamenio. Izričito povučen broj („SI26B01511 skloniti“) uvek; inače („right invoices“) samo faktura
        /// starija od tog maila čiji broj nije ni na jednom EX-u ni na NT-u, dok je bar jedna faktura iz tog maila na njima.
        /// </summary>
        public static HashSet<NtDokument> Zamenjene(List<NtDokument> svi, NtDokument nt)
        {
            var rez = new HashSet<NtDokument>();
            var fakture = svi.Where(d => d.Vrsta == NtVrsta.Faktura && !string.IsNullOrEmpty(d.Broj)).ToList();
            var naIspravama = new HashSet<string>(svi.Where(d => d.Vrsta == NtVrsta.EX).SelectMany(d => d.Fakture).Concat(nt == null ? new List<string>() : nt.Fakture).Select(Norm).Where(x => x.Length > 0));
            foreach (var m in svi.Where(d => d.Vrsta == NtVrsta.Mail && (d.Napomena ?? "").Contains(OznakaZamene)))
            {
                var iza = m.Napomena.Substring(m.Napomena.IndexOf(OznakaZamene, StringComparison.Ordinal) + OznakaZamene.Length);
                if (iza.StartsWith(": ", StringComparison.Ordinal))
                {
                    var povucene = new HashSet<string>(iza.Substring(2).Split(',').Select(Norm).Where(x => x.Length > 0));
                    foreach (var f in fakture.Where(x => povucene.Contains(Norm(x.Broj)))) rez.Add(f);
                    continue;
                }
                var izMaila = fakture.Where(f => f.UID.HasValue ? f.UID == m.UID : f.MessageID != null && f.MessageID == m.MessageID).ToList();
                var prave = new HashSet<string>(izMaila.Select(f => Norm(f.Broj)));
                if (prave.Count == 0) continue;
                if (naIspravama.Count == 0)
                {
                    // EX bez pročitanih brojeva faktura (sken, UID 3078): dokaz je masa – neto faktura iz tog maila = neto ili bruto svih EX-a
                    var neto = Zbir(izMaila.GroupBy(f => Norm(f.Broj)).Select(g => g.First().Neto));
                    var ex = svi.Where(d => d.Vrsta == NtVrsta.EX).GroupBy(d => d.MRN ?? d.HashFajla ?? "").Select(g => g.First()).ToList();
                    var en = Zbir(ex.Select(d => d.Neto)); var eb = Zbir(ex.Select(d => d.Bruto));
                    if (!neto.HasValue || !(en.HasValue && Math.Abs(en.Value - neto.Value) <= 1m || eb.HasValue && Math.Abs(eb.Value - neto.Value) <= 1m)) continue;
                }
                else if (!prave.Any(naIspravama.Contains)) continue;
                foreach (var f in fakture)
                    if (!prave.Contains(Norm(f.Broj)) && !naIspravama.Contains(Norm(f.Broj)) && (f.Primljeno ?? DateTime.MinValue) < (m.Primljeno ?? DateTime.MinValue)) rez.Add(f);
            }
            return rez;
        }

        public static NtRezultat Uporedi(IEnumerable<NtDokument> dokumenti, NtPragovi pragovi = null)
        {
            pragovi = pragovi ?? new NtPragovi();
            var rez = new NtRezultat();
            var svi = (dokumenti ?? Enumerable.Empty<NtDokument>()).Where(d => d != null).ToList();
            // EX: jedan po MRN-u (isti EX u dva fajla); bez MRN-a ostaje
            var exs = new List<NtDokument>();
            foreach (var e in svi.Where(d => d.Vrsta == NtVrsta.EX))
                if (string.IsNullOrEmpty(e.MRN) || !exs.Any(x => x.MRN == e.MRN)) exs.Add(e);
            var fakture = new List<NtDokument>();
            foreach (var f in svi.Where(d => d.Vrsta == NtVrsta.Faktura))
                if (string.IsNullOrEmpty(f.Broj) || !fakture.Any(x => Norm(x.Broj) == Norm(f.Broj))) fakture.Add(f);
            var nt = GlavniNT(svi);
            var zamenjene = Zamenjene(svi, nt);
            foreach (var f in fakture.Where(zamenjene.Contains).ToList())
            {
                fakture.Remove(f);
                if (!(f.Napomena ?? "").Contains("zamenjena")) f.Napomena = (string.IsNullOrEmpty(f.Napomena) ? "" : f.Napomena + "; ") + "zamenjena";
            }
            var tcd = svi.FirstOrDefault(d => d.Vrsta == NtVrsta.TCD);
            var lade = svi.Where(d => d.Vrsta == NtVrsta.Ladeliste).ToList();
            var otpr = svi.Where(d => d.Vrsta == NtVrsta.Otpremnica || d.Vrsta == NtVrsta.CMR).ToList();
            var mail = svi.Where(d => d.Vrsta == NtVrsta.Mail).OrderByDescending(d => d.Primljeno ?? DateTime.MinValue).ToList();

            int rb = 0;
            Action<NtRed> dodaj = r => { r.RB = ++rb; rez.Redovi.Add(r); };

            foreach (var b in zamenjene.Select(f => f.Broj).Distinct())
            {
                var f = zamenjene.First(x => x.Broj == b);
                dodaj(new NtRed { Grupa = "Faktura " + b, Podatak = "Zamenjena faktura", Faktura = b, Ocena = NtOcena.SIVO, Razlog = "zamenjena kasnijim mailom – ne poredi se i ne ulazi u zbir", DokFaktura = f, StranaFaktura = f.StranaOd });
            }

            // ---------- 1. uparivanje faktura ↔ EX ----------
            var grupaEx = new Dictionary<NtDokument, List<NtDokument>>();
            foreach (var f in fakture)
            {
                NtDokument ex = null; string nacin = null;
                var nf = Norm(f.Broj);
                if (!string.IsNullOrEmpty(f.UCR))
                {
                    var k = exs.Where(e => Norm(e.UCR) == Norm(f.UCR) || e.UcrSpisak.Any(u => Norm(u) == Norm(f.UCR))).ToList();
                    if (k.Count == 1) { ex = k[0]; nacin = "UCR"; }
                }
                if (ex == null && nf.Length > 0)
                {
                    var k = exs.Where(e => e.Fakture.Any(x => Norm(x) == nf) || e.Stavke.Any(s => Norm(s.BrojFakture) == nf)).ToList();
                    if (k.Count == 1) { ex = k[0]; nacin = "N380"; }
                }
                if (ex == null && !string.IsNullOrEmpty(f.Otpremnica))
                {
                    var no = Norm(f.Otpremnica);
                    var k = exs.Where(e => Norm(e.UCR) == no || Norm(e.Otpremnica) == no || e.Fakture.Any(x => Norm(x) == no)).ToList();
                    if (k.Count == 1) { ex = k[0]; nacin = "otpremnica"; }
                }
                if (ex == null && exs.Count == 1 && fakture.Count == 1) { ex = exs[0]; nacin = "jedini par"; }
                if (ex == null)
                {
                    rez.NeupareneFakture.Add(f.Broj ?? f.ImeFajla);
                    dodaj(new NtRed
                    {
                        Grupa = "Faktura " + (f.Broj ?? f.ImeFajla), Podatak = "Uparivanje sa EX-om", Faktura = f.Broj, Ocena = NtOcena.ZUTO,
                        Razlog = exs.Count == 0 ? "nema EX-a u pošiljci" : "faktura nije uparena (UCR, [N380], otpremnica)", DokFaktura = f, StranaFaktura = f.StranaOd
                    });
                    continue;
                }
                if (!grupaEx.ContainsKey(ex)) grupaEx[ex] = new List<NtDokument>();
                grupaEx[ex].Add(f);
                rez.Parovi.Add(new KeyValuePair<string, string>(f.Broj ?? f.ImeFajla, ex.MRN));
                f.Napomena = (f.Napomena ?? "");
                if (nacin != null && !f.Napomena.Contains("uparena")) f.Napomena += (f.Napomena.Length > 0 ? "; " : "") + "uparena po: " + nacin;
            }

            // ---------- 2. poređenje po fakturi ----------
            foreach (var kv in grupaEx)
            {
                var ex = kv.Key;
                var deljiv = ex.Stavke.Any(s => !string.IsNullOrEmpty(s.BrojFakture)) && kv.Value.All(f => ex.Stavke.Any(s => Norm(s.BrojFakture) == Norm(f.Broj)));
                if (deljiv || kv.Value.Count == 1)
                    foreach (var f in kv.Value)
                    {
                        var deo = deljiv ? ex.Stavke.Where(s => Norm(s.BrojFakture) == Norm(f.Broj)).ToList() : ex.Stavke;
                        PoFakturi(dodaj, pragovi, "Faktura " + (f.Broj ?? f.ImeFajla), new List<NtDokument> { f }, ex, deo, !deljiv);
                    }
                else
                    PoFakturi(dodaj, pragovi, "Fakture " + string.Join(", ", kv.Value.Select(f => f.Broj ?? f.ImeFajla)), kv.Value, ex, ex.Stavke, true);
            }
            // EX bez fakture
            foreach (var ex in exs.Where(e => !grupaEx.ContainsKey(e)))
                dodaj(new NtRed { Grupa = "EX " + ex.MRN, Podatak = "Uparivanje sa fakturom", EX = ex.MRN, Ocena = fakture.Count == 0 ? NtOcena.SIVO : NtOcena.ZUTO, Razlog = fakture.Count == 0 ? "nema fakture u pošiljci" : "EX nije uparen ni sa jednom fakturom", DokEX = ex, StranaEX = ex.StranaOd });

            // OCR vrednost EX-a koja se tačno slaže sa tekstualnom fakturom (uparenom) važi kao potvrđena (pravilo C.2: zeleno uz „OCR“)
            var potvrdjenNeto = new HashSet<NtDokument>(); var potvrdjenBruto = new HashSet<NtDokument>();
            foreach (var kv in grupaEx)
            {
                var ex = kv.Key; var fs = kv.Value;
                if (ex.Pouzdan || !fs.All(f => f.Pouzdan)) continue;
                var fn = Zbir(fs.Select(f => f.Neto)); var en = ExNeto(ex, ex.Stavke);
                if (fn.HasValue && en.HasValue && fs.All(f => f.Neto.HasValue) && Math.Abs(fn.Value - en.Value) <= pragovi.MasaZelenoKg) potvrdjenNeto.Add(ex);
                var fb = Zbir(fs.Select(f => f.Bruto));
                if (fb.HasValue && ex.Bruto.HasValue && fs.All(f => f.Bruto.HasValue) && Math.Abs(fb.Value - ex.Bruto.Value) <= pragovi.MasaZelenoKg) potvrdjenBruto.Add(ex);
            }

            // ---------- 3. pošiljka ----------
            const string P = "Pošiljka";
            var exPouzdani = exs.All(e => e.Pouzdan);
            var exPouzdanNeto = exs.All(e => e.Pouzdan || potvrdjenNeto.Contains(e));
            var exPouzdanBruto = exs.All(e => e.Pouzdan || potvrdjenBruto.Contains(e));
            decimal? exBruto = Zbir(exs.Select(e => e.Bruto));
            decimal? exNeto = Zbir(exs.Select(e => ExNeto(e, e.Stavke)));
            decimal? fBruto = Zbir(fakture.Select(f => f.Bruto));
            decimal? fNeto = Zbir(fakture.Select(f => f.Neto));
            int? exKoleta = ZbirInt(exs.Select(e => e.Koleta));

            // Bruto: zbir faktura ↔ zbir EX ↔ NT (merilo EX)
            {
                var r = new NtRed { Grupa = P, Podatak = "Bruto (kg)", Faktura = NtFormat.Kg(fBruto), EX = NtFormat.Kg(exBruto), NT = NtFormat.Kg(nt?.Bruto), DokNT = nt, StranaNT = nt?.StranaZa("Bruto"), DokEX = exs.FirstOrDefault(), StranaEX = exs.FirstOrDefault()?.StranaZa("Bruto"), DokFaktura = fakture.FirstOrDefault(), StranaFaktura = fakture.FirstOrDefault()?.StranaZa("Bruto") };
                var oc = new List<Tuple<NtOcena, string, string>>();
                if (exs.Count > 0 && fakture.Count > 0) oc.Add(Masa(fBruto, exBruto, fakture.All(f => f.Pouzdan), exPouzdanBruto, pragovi, "faktura", "EX", fakture.Any(f => !f.Bruto.HasValue)));
                if (nt != null && exs.Count > 0) oc.Add(Masa(nt.Bruto, exBruto, nt.Pouzdan, exPouzdanBruto, pragovi, "NT", "EX", false));
                else if (nt != null && fakture.Count > 0) oc.Add(Masa(nt.Bruto, fBruto, nt.Pouzdan, fakture.All(f => f.Pouzdan), pragovi, "NT", "faktura", fakture.Any(f => !f.Bruto.HasValue)));
                Najgora(r, oc, "nema bar dva dokumenta sa bruto masom");
                dodaj(r);
            }
            // Neto NT ↔ zbir EX
            if (nt != null || exs.Count > 0)
            {
                var r = new NtRed { Grupa = P, Podatak = "Neto NT (kg)", Faktura = NtFormat.Kg(fNeto), EX = NtFormat.Kg(exNeto), NT = NtFormat.Kg(nt?.Neto), DokNT = nt, StranaNT = nt?.StranaZa("Neto"), DokEX = exs.FirstOrDefault(), StranaEX = exs.FirstOrDefault()?.StranaZa("Neto") };
                if (nt == null) { r.Ocena = NtOcena.SIVO; r.Razlog = "NT još nije stigao"; }
                else if (exs.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema EX-a"; }
                else
                {
                    var t = Masa(nt.Neto, exNeto, nt.Pouzdan, exPouzdanNeto, pragovi, "NT", "EX", false); Postavi(r, t);
                    if (r.Ocena != NtOcena.SIVO && !exPouzdani && exPouzdanNeto) r.Razlog = (r.Razlog == null ? "" : r.Razlog + "; ") + "OCR EX potvrđen fakturom";
                    // NT1 deo 2, odluka 2 (23.12., UID 941): razlika NT ↔ EX tačno jednaka neto masi ambalaže na EX-u (tarifa 4415, 0 koleta) je žuta
                    var amb = AmbalazaNaEx(exs);
                    if ((r.Ocena == NtOcena.CRVENO || r.Ocena == NtOcena.ZUTO) && amb.HasValue && nt.Neto.HasValue && exNeto.HasValue
                        && Math.Abs(exNeto.Value - nt.Neto.Value - amb.Value) <= pragovi.AmbalazaKg)
                    { r.Ocena = NtOcena.ZUTO; r.Razlog = "ambalaža na EX-u: " + amb.Value.ToString("#,##0.###", new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." }) + " kg"; }
                }
                dodaj(r);
            }
            // Iznos: zbir faktura ↔ TCD
            {
                var valute = fakture.Where(f => !string.IsNullOrEmpty(f.Valuta)).Select(f => f.Valuta).Distinct().ToList();
                decimal? fIznos = Zbir(fakture.Select(f => f.Iznos));
                var r = new NtRed { Grupa = P, Podatak = "Iznos", Faktura = NtFormat.Iznos(fIznos, valute.Count == 1 ? valute[0] : null), NT = tcd == null ? "" : "TCD " + NtFormat.Iznos(tcd.Iznos, tcd.Valuta), DokNT = tcd, StranaNT = tcd?.StranaOd, DokFaktura = fakture.FirstOrDefault(), StranaFaktura = fakture.FirstOrDefault()?.StranaZa("Iznos") };
                if (tcd == null || !tcd.Iznos.HasValue) { r.Ocena = NtOcena.SIVO; r.Razlog = tcd == null ? "nema TCD-a" : "iznos na TCD-u nije pročitan"; }
                else if (fakture.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema fakture"; }
                else if (fakture.Any(f => !f.Iznos.HasValue)) { r.Ocena = NtOcena.SIVO; r.Razlog = "iznos nije pročitan na svakoj fakturi"; }
                else if (valute.Count > 1 || (valute.Count == 1 && !string.IsNullOrEmpty(tcd.Valuta) && !string.Equals(valute[0], tcd.Valuta, StringComparison.OrdinalIgnoreCase)))
                { r.Ocena = NtOcena.ZUTO; r.Razlog = "valute su različite"; }
                else
                {
                    var d = Math.Abs(fIznos.Value - tcd.Iznos.Value);
                    r.Razlika = d == 0 ? "" : NtFormat.Iznos(fIznos.Value - tcd.Iznos.Value);
                    if (d <= pragovi.IznosZeleno) { r.Ocena = NtOcena.ZELENO; r.Razlog = Ocr(fakture.Concat(new[] { tcd })) ? "OCR – slaže se" : null; }
                    else if (fakture.All(f => f.Pouzdan) && tcd.Pouzdan) { r.Ocena = NtOcena.CRVENO; r.Razlog = "zbir faktura ≠ TCD"; }
                    else { r.Ocena = NtOcena.ZUTO; r.Razlog = NEPOUZDANO; }
                }
                dodaj(r);
            }
            // Koleta: zbir EX ↔ NT ↔ otpremni nalog / Ladeliste
            {
                var ost = lade.Concat(otpr).FirstOrDefault(d => d.Koleta.HasValue);
                var r = new NtRed { Grupa = P, Podatak = "Koleta", EX = NtFormat.Ceo(exKoleta), NT = NtFormat.Ceo(nt?.Koleta), Faktura = ost == null ? "" : ost.Vrsta.ToLowerInvariant() + " " + ost.Koleta, DokNT = nt, StranaNT = nt?.StranaZa("Koleta"), DokEX = exs.FirstOrDefault(), StranaEX = exs.FirstOrDefault()?.StranaZa("Koleta"), DokFaktura = ost, StranaFaktura = ost?.StranaZa("Koleta") };
                var vrednosti = new List<Tuple<int, bool, string>>();
                if (exKoleta.HasValue && exs.All(e => e.Koleta.HasValue)) vrednosti.Add(Tuple.Create(exKoleta.Value, exPouzdani, "EX"));
                if (nt?.Koleta != null) vrednosti.Add(Tuple.Create(nt.Koleta.Value, nt.Pouzdan, "NT"));
                if (ost?.Koleta != null) vrednosti.Add(Tuple.Create(ost.Koleta.Value, ost.Pouzdan, ost.Vrsta.ToLowerInvariant()));
                if (vrednosti.Count < 2) { r.Ocena = NtOcena.SIVO; r.Razlog = "koleta su pročitana na manje od dva dokumenta"; }
                else if (vrednosti.Select(v => v.Item1).Distinct().Count() == 1) { r.Ocena = NtOcena.ZELENO; r.Razlog = vrednosti.Any(v => !v.Item2) ? "OCR – slaže se" : null; }
                else if (vrednosti.All(v => v.Item2)) { r.Ocena = NtOcena.CRVENO; r.Razlog = "broj koleta se razlikuje: " + string.Join(", ", vrednosti.Select(v => v.Item3 + " " + v.Item1)); }
                else { r.Ocena = NtOcena.ZUTO; r.Razlog = NEPOUZDANO; }
                dodaj(r);
            }
            // Brojevi faktura: mail ↔ NT N380
            if (nt != null)
            {
                var uMailu = new HashSet<string>(fakture.Where(f => !string.IsNullOrEmpty(f.Broj)).Select(f => Norm(f.Broj)));
                var naNt = new HashSet<string>(nt.Fakture.Select(Norm).Where(x => x.Length > 0));
                var r = new NtRed { Grupa = P, Podatak = "Brojevi faktura", Faktura = string.Join("; ", fakture.Select(f => f.Broj)), NT = string.Join("; ", nt.Fakture), DokNT = nt, StranaNT = nt.StranaZa("Fakture") };
                var nedostaje = uMailu.Where(x => !naNt.Contains(x)).ToList();
                var visak = naNt.Where(x => !uMailu.Contains(x)).ToList();
                if (naNt.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "na NT-u nema isprave N380"; }
                else if (fakture.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "u pošiljci nema faktura"; }
                else if (uMailu.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "brojevi faktura nisu pročitani"; }
                else if (nedostaje.Count == 0 && visak.Count == 0) r.Ocena = NtOcena.ZELENO;
                else
                {
                    var nepotpuno = fakture.Any(f => string.IsNullOrEmpty(f.Broj) || !f.Pouzdan) || !nt.Pouzdan;
                    r.Ocena = nepotpuno ? NtOcena.ZUTO : NtOcena.CRVENO;
                    r.Razlog = (nedostaje.Count > 0 ? "nema na NT-u: " + string.Join(", ", nedostaje) : "") + (nedostaje.Count > 0 && visak.Count > 0 ? "; " : "") + (visak.Count > 0 ? "višak na NT-u: " + string.Join(", ", visak) : "") + (nepotpuno ? " (neka faktura nije pouzdano pročitana)" : "");
                }
                dodaj(r);
            }
            // Jedinica: mail ↔ NT 19 05
            if (mail.Count > 0 || nt != null)
            {
                var m = mail.FirstOrDefault(x => !string.IsNullOrEmpty(x.Jedinica));
                var r = new NtRed { Grupa = P, Podatak = "Tovarna jedinica", Faktura = m == null ? "" : "mail: " + m.Jedinica, NT = nt?.Jedinica, DokNT = nt, StranaNT = nt?.StranaZa("Jedinica") };
                // v3.8.2 (BN2): broj koji postoji, a ne prolazi kontrolnu cifru, nikad nije „nema u NT“
                if (nt != null && string.IsNullOrEmpty(nt.Jedinica) && !string.IsNullOrEmpty(nt.JedinicaNeispravna))
                {
                    r.NT = nt.JedinicaNeispravna;
                    r.Ocena = m != null && nt.Pouzdan ? NtOcena.CRVENO : NtOcena.ZUTO;
                    r.Razlog = (m != null ? "mail " + m.Jedinica + ", " : "") + "NT " + nt.JedinicaNeispravna + " (kontrolna cifra ne prolazi" + (nt.Pouzdan ? ")" : "; " + NEPOUZDANO + ")");
                }
                else Jednako(r, m?.Jedinica, nt?.Jedinica, m != null, nt != null && nt.Pouzdan, "mail", "NT");
                dodaj(r);
            }
            // Odredišna ispostava: mail ↔ NT 17 05
            if (nt != null)
            {
                var m = mail.FirstOrDefault(x => !string.IsNullOrEmpty(x.OdredisnaIspostava));
                var r = new NtRed { Grupa = P, Podatak = "Odredišna ispostava", Faktura = m == null ? "" : "mail: " + m.OdredisnaIspostava, NT = nt.OdredisnaIspostava, DokNT = nt, StranaNT = nt.StranaZa("OdredisnaIspostava") };
                if (m == null) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema u mailu"; }
                else Jednako(r, m.OdredisnaIspostava, nt.OdredisnaIspostava, true, nt.Pouzdan, "mail", "NT");
                dodaj(r);
            }
            // Primalac: faktura ↔ EX ↔ NT (samo žuto)
            {
                var pf = fakture.Select(f => f.Primalac).FirstOrDefault(x => !string.IsNullOrEmpty(x));
                var pe = exs.Select(e => e.Primalac).FirstOrDefault(x => !string.IsNullOrEmpty(x));
                var pn = nt?.Primalac;
                var r = new NtRed { Grupa = P, Podatak = "Primalac", Faktura = pf, EX = pe, NT = pn, DokNT = nt, DokEX = exs.FirstOrDefault(), DokFaktura = fakture.FirstOrDefault() };
                var lista = new[] { pf, pe, pn }.Where(x => !string.IsNullOrEmpty(x)).ToList();
                if (lista.Count < 2) { r.Ocena = NtOcena.SIVO; r.Razlog = "primalac je pročitan na manje od dva dokumenta"; }
                else
                {
                    double min = 1;
                    for (int i = 0; i < lista.Count; i++) for (int j = i + 1; j < lista.Count; j++) min = Math.Min(min, SlicnostNaziva(lista[i], lista[j]));
                    r.Razlika = min.ToString("0.00", CultureInfo.InvariantCulture);
                    if (min >= pragovi.PragNaziva) r.Ocena = NtOcena.ZELENO;
                    else { r.Ocena = NtOcena.ZUTO; r.Razlog = "nazivi se razlikuju (ispod praga)"; }
                }
                dodaj(r);
            }
            // Tarifa NT-a (6) ↔ EX
            if (nt != null && !string.IsNullOrEmpty(nt.Tarifa))
            {
                var exTarife = exs.SelectMany(e => e.Stavke).Select(s => s.Tarifa).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
                var r = new NtRed { Grupa = P, Podatak = "Tarifa NT-a", NT = nt.Tarifa, EX = exTarife.Count > 6 ? exTarife.Count + " tarifa" : string.Join(", ", exTarife), DokNT = nt, StranaNT = nt.StranaZa("Tarifa") };
                if (exTarife.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema tarifa sa EX-a"; }
                else if (exTarife.Any(t => t.StartsWith(nt.Tarifa, StringComparison.Ordinal))) r.Ocena = NtOcena.ZELENO;
                else { r.Ocena = NtOcena.ZUTO; r.Razlog = "tarifa NT-a nije početak nijedne tarife sa EX-a"; }
                dodaj(r);
            }
            // MRN EX-a: Ladeliste ↔ EX
            if (exs.Count > 0)
            {
                var l = lade.FirstOrDefault(x => x.MrnSpisak.Count > 0);
                var exMrn = new HashSet<string>(exs.Where(e => !string.IsNullOrEmpty(e.MRN)).Select(e => e.MRN));
                var r = new NtRed { Grupa = P, Podatak = "MRN EX-a", EX = string.Join("; ", exMrn), Faktura = l == null ? "" : "Ladeliste: " + string.Join("; ", l.MrnSpisak), DokFaktura = l, StranaFaktura = l?.StranaZa("MrnSpisak") };
                if (l == null) { r.Ocena = lade.Count > 0 || svi.Any(d => d.Izgled == "SIEMENS") ? NtOcena.ZUTO : NtOcena.SIVO; r.Razlog = "nema Ladeliste sa MRN-ovima"; }
                else
                {
                    var ls = new HashSet<string>(l.MrnSpisak);
                    if (ls.SetEquals(exMrn)) r.Ocena = NtOcena.ZELENO;
                    else if (l.Pouzdan && exPouzdani) { r.Ocena = NtOcena.CRVENO; r.Razlog = "nema EX-a: " + string.Join(", ", ls.Where(x => !exMrn.Contains(x))) + "; nema na Ladeliste: " + string.Join(", ", exMrn.Where(x => !ls.Contains(x))); }
                    else { r.Ocena = NtOcena.ZUTO; r.Razlog = "OCR – nije pouzdano"; }
                }
                dodaj(r);
            }
            // MRN kontrolna cifra (EX, NT)
            foreach (var d in exs.Concat(nt == null ? new NtDokument[0] : new[] { nt }).Where(x => !string.IsNullOrEmpty(x.MRN) && (!x.MrnIspravan || x.MrnIspravljenOcr)))
                dodaj(new NtRed { Grupa = d.Vrsta + " " + d.MRN, Podatak = "MRN – kontrolna cifra", EX = d.Vrsta == NtVrsta.EX ? d.MRN : null, NT = d.Vrsta == NtVrsta.NT ? d.MRN : null, Ocena = NtOcena.ZUTO, Razlog = d.MrnIspravljenOcr ? "ispravljen OCR (jedina kombinacija koja prolazi)" : "kontrolna cifra ne prolazi – nije siguran", DokEX = d.Vrsta == NtVrsta.EX ? d : null, DokNT = d.Vrsta == NtVrsta.NT ? d : null });
            // TCD – provera računa (osnovica = cena × kurs)
            if (tcd != null && tcd.Iznos.HasValue && tcd.Kurs.HasValue && tcd.Osnovica.HasValue)
            {
                var racun = Math.Round(tcd.Iznos.Value * tcd.Kurs.Value, 2);
                var d = Math.Abs(racun - tcd.Osnovica.Value);
                if (d > 1m)
                    dodaj(new NtRed { Grupa = "TCD " + tcd.Broj, Podatak = "Račun TCD-a", NT = NtFormat.Iznos(tcd.Osnovica) + " RSD", Faktura = NtFormat.Iznos(racun) + " RSD", Razlika = NtFormat.Iznos(racun - tcd.Osnovica.Value), Ocena = NtOcena.ZUTO, Razlog = "osnovica ≠ cena × kurs", DokNT = tcd, StranaNT = tcd.StranaOd });
            }

            // v3.8.3 (B16): poništena isprava ili otkačena kola – važi poslednji mail; pošiljka je crvena i kada se mase slažu
            var status = mail.FirstOrDefault(m => (m.Napomena ?? "").StartsWith(OznakaStatusa, StringComparison.Ordinal));
            if (status != null)
            {
                var opis = status.Napomena.Substring(OznakaStatusa.Length).Split('¦')[0]; var stanje = opis.Split(' ')[0];
                // posle poništenja je stigla nova isprava (EX ili NT) – proveriti, nije više crveno; otkačena kola ostaju crvena
                var novaIsprava = stanje != "OTKACENO" && svi.Any(d => (d.Vrsta == NtVrsta.EX || d.Vrsta == NtVrsta.NT) && d.Primljeno.HasValue && status.Primljeno.HasValue && d.Primljeno > status.Primljeno);
                dodaj(new NtRed { Grupa = "Jedinica", Podatak = PodatakStatusa, Faktura = status.Jedinica, EX = stanje, Ocena = novaIsprava ? NtOcena.ZUTO : NtOcena.CRVENO,
                    Razlog = (stanje == "OTKACENO" ? "kola su otkačena iz voza" : "isprava je poništena" + (novaIsprava ? ", posle toga je stigla nova – proveriti" : "")) + ": „" + (opis.Length > stanje.Length + 3 ? opis.Substring(stanje.Length + 3) : "") + "“ (UID " + status.UID + ")" });
            }

            // ---------- 4. status ----------
            rez.Redovi = rez.Redovi.OrderBy(r => (int)r.Ocena).ThenBy(r => r.RB).ToList();
            var imaPar = grupaEx.Count > 0;
            rez.Status = rez.Crvenih > 0 ? "RAZLIKA" : (!imaPar || !rez.Redovi.Any(x => x.Ocena == NtOcena.ZELENO || x.Ocena == NtOcena.ZUTO)) ? "CEKA_DOKUMENTA" : rez.Zutih > 0 ? "PROVERITI" : "SLAZE_SE";
            rez.StanjeNT = nt == null ? "CEKA_NT" : !string.IsNullOrEmpty(nt.MRN) ? "MRN" : "LRN";
            return rez;
        }

        /// <summary>Redovi jedne fakture (ili grupe faktura bez podele po [N380]) prema EX-u.</summary>
        private static void PoFakturi(Action<NtRed> dodaj, NtPragovi pragovi, string grupa, List<NtDokument> fs, NtDokument ex, List<NtStavka> exDeo, bool ceoEx)
        {
            var f0 = fs[0];
            var fPouzdan = fs.All(f => f.Pouzdan);
            var stavkePotpune = fs.All(f => f.StavkePotpune == true);
            // Neto: faktura ↔ EX te fakture
            {
                decimal? fn = Zbir(fs.Select(f => f.Neto));
                decimal? en = ceoEx ? ExNeto(ex, exDeo) : Zbir(exDeo.Select(s => s.Neto));
                var r = new NtRed { Grupa = grupa, Podatak = "Neto (kg)", Faktura = NtFormat.Kg(fn), EX = NtFormat.Kg(en), DokFaktura = f0, StranaFaktura = f0.StranaZa("Neto"), DokEX = ex, StranaEX = exDeo.Select(s => (int?)s.Strana).FirstOrDefault() ?? ex.StranaOd };
                Postavi(r, Masa(fn, en, fPouzdan, ex.Pouzdan, pragovi, "faktura", "EX", fs.Any(f => !f.Neto.HasValue)));
                dodaj(r);
            }
            // Iznos faktura ↔ EX (samo ako je upisan na EX-u)
            if (ex.Iznos.HasValue && ceoEx)
            {
                decimal? fi = Zbir(fs.Select(f => f.Iznos));
                var r = new NtRed { Grupa = grupa, Podatak = "Iznos (EX)", Faktura = NtFormat.Iznos(fi, f0.Valuta), EX = NtFormat.Iznos(ex.Iznos, ex.Valuta), DokFaktura = f0, DokEX = ex, StranaEX = ex.StranaZa("Iznos"), StranaFaktura = f0.StranaZa("Iznos") };
                if (!fi.HasValue) { r.Ocena = NtOcena.SIVO; r.Razlog = "iznos fakture nije pročitan"; }
                else if (!string.IsNullOrEmpty(ex.Valuta) && !string.IsNullOrEmpty(f0.Valuta) && !string.Equals(ex.Valuta, f0.Valuta, StringComparison.OrdinalIgnoreCase)) { r.Ocena = NtOcena.ZUTO; r.Razlog = "valute su različite"; }
                else
                {
                    var d = Math.Abs(fi.Value - ex.Iznos.Value);
                    r.Razlika = d == 0 ? "" : NtFormat.Iznos(fi.Value - ex.Iznos.Value);
                    r.Ocena = d <= pragovi.IznosZeleno ? NtOcena.ZELENO : fPouzdan && ex.Pouzdan ? NtOcena.CRVENO : NtOcena.ZUTO;
                    if (r.Ocena == NtOcena.CRVENO) r.Razlog = "iznos fakture ≠ iznos na EX-u"; else if (r.Ocena == NtOcena.ZUTO) r.Razlog = NEPOUZDANO;
                }
                dodaj(r);
            }
            var fStavke = fs.SelectMany(f => f.Stavke).ToList();
            if (fStavke.Count == 0)
            {
                dodaj(new NtRed { Grupa = grupa, Podatak = "Stavke", Faktura = "", EX = exDeo.Count + " naimenovanja", Ocena = NtOcena.SIVO, Razlog = "izgled fakture nije podržan za stavke (samo zbirno)", DokFaktura = f0, DokEX = ex });
                return;
            }
            if (!stavkePotpune)
                dodaj(new NtRed { Grupa = grupa, Podatak = "Čitanje stavki", Faktura = fStavke.Count + " redova", EX = exDeo.Count + " naimenovanja", Ocena = NtOcena.ZUTO, Razlog = "zbir stavki ne daje ukupno na fakturi – čitanje nije potpuno, stavke se ne ocenjuju crveno", DokFaktura = f0, DokEX = ex });
            var crvenoDozvoljeno = stavkePotpune && fPouzdan && ex.Pouzdan;

            // Tarife (skup, 8 cifara)
            var tf = new HashSet<string>(fStavke.Select(s => T8(s.Tarifa)).Where(t => t.Length > 0));
            var te = new HashSet<string>(exDeo.Select(s => T8(s.Tarifa)).Where(t => t.Length > 0));
            var samoF = tf.Where(t => !te.Contains(t)).OrderBy(t => t).ToList();
            var samoE = te.Where(t => !tf.Contains(t)).OrderBy(t => t).ToList();
            foreach (var t in samoF)
                dodaj(new NtRed { Grupa = grupa, Podatak = "Tarifa " + t, Faktura = t, EX = "", Ocena = crvenoDozvoljeno ? NtOcena.CRVENO : NtOcena.ZUTO, Razlog = "tarifa samo na fakturi", DokFaktura = f0, StranaFaktura = fStavke.First(s => T8(s.Tarifa) == t).Strana, DokEX = ex });
            foreach (var t in samoE)
                dodaj(new NtRed { Grupa = grupa, Podatak = "Tarifa " + t, Faktura = "", EX = t, Ocena = crvenoDozvoljeno ? NtOcena.CRVENO : NtOcena.ZUTO, Razlog = "tarifa samo na EX-u", DokEX = ex, StranaEX = exDeo.First(s => T8(s.Tarifa) == t).Strana, DokFaktura = f0 });
            var iste = tf.Count(t => te.Contains(t));
            if (iste > 0)
                dodaj(new NtRed { Grupa = grupa, Podatak = "Tarife", Faktura = tf.Count.ToString(), EX = te.Count.ToString(), Ocena = NtOcena.ZELENO, Zbirni = true, Razlog = iste + (iste == 1 ? " tarifa se slaže" : " tarife se slažu"), DokFaktura = f0, DokEX = ex });

            // Poreklo (tarifa + zemlja): po redovima fakture, zbirno po (tarifa, poreklo fakture)
            var exPoreklo = exDeo.Where(s => T8(s.Tarifa).Length > 0).GroupBy(s => T8(s.Tarifa)).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(s => Zemlja(s.Poreklo)).Where(z => z.Length > 0)));
            int zelenoPoreklo = 0;
            foreach (var g in fStavke.Where(s => T8(s.Tarifa).Length > 0 && te.Contains(T8(s.Tarifa))).GroupBy(s => T8(s.Tarifa) + "|" + Zemlja(s.Poreklo)).OrderBy(g => g.Key))
            {
                var tarifa = T8(g.First().Tarifa); var z = Zemlja(g.First().Poreklo);
                HashSet<string> ez; exPoreklo.TryGetValue(tarifa, out ez); ez = ez ?? new HashSet<string>();
                var r = new NtRed { Grupa = grupa, Podatak = "Poreklo " + tarifa, Faktura = (z.Length == 0 ? "nije upisano" : z) + " (" + g.Count() + (g.Count() == 1 ? " red)" : " redova)"), EX = string.Join(", ", ez.OrderBy(x => x)), DokFaktura = f0, StranaFaktura = g.First().Strana, DokEX = ex, StranaEX = exDeo.FirstOrDefault(s => T8(s.Tarifa) == tarifa)?.Strana };
                if (ez.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "na EX-u nema porekla"; }
                else if (z.Length == 0) { r.Ocena = NtOcena.ZUTO; r.Razlog = "na fakturi poreklo nije upisano"; }
                else if (ez.Contains(z) || (z == "EU" && ez.All(x => EU.Contains(x)))) { zelenoPoreklo += g.Count(); continue; }
                // NT1 deo 2, odluka 1 (23.12.): poreklo se ne upisuje u NT – razlika faktura ↔ EX je žuta za sve pošiljaoce, uz obe zemlje
                else { r.Ocena = NtOcena.ZUTO; r.Razlog = "druga zemlja porekla – EX: " + string.Join(", ", ez.OrderBy(x => x)) + ", faktura: " + z; }
                dodaj(r);
            }
            if (zelenoPoreklo > 0)
                dodaj(new NtRed { Grupa = grupa, Podatak = "Poreklo", Faktura = zelenoPoreklo + " redova", Ocena = NtOcena.ZELENO, Zbirni = true, Razlog = zelenoPoreklo + " redova sa istim poreklom kao na EX-u", DokFaktura = f0, DokEX = ex });

            // Neto po tarifi – samo ako faktura ima masu po stavci
            if (fStavke.All(s => s.Neto.HasValue) && exDeo.Any(s => s.Neto.HasValue))
            {
                int zeleno = 0;
                foreach (var t in tf.Where(x => te.Contains(x)).OrderBy(x => x))
                {
                    var a = fStavke.Where(s => T8(s.Tarifa) == t).Sum(s => s.Neto.Value);
                    var b = exDeo.Where(s => T8(s.Tarifa) == t).Sum(s => s.Neto ?? 0);
                    var o = Masa(a, b, fPouzdan && stavkePotpune, ex.Pouzdan, pragovi, "faktura", "EX", false);
                    if (o.Item1 == NtOcena.ZELENO && string.IsNullOrEmpty(o.Item3)) { zeleno++; continue; }
                    var r = new NtRed { Grupa = grupa, Podatak = "Neto " + t, Faktura = NtFormat.Kg(a), EX = NtFormat.Kg(b), DokFaktura = f0, StranaFaktura = fStavke.First(s => T8(s.Tarifa) == t).Strana, DokEX = ex, StranaEX = exDeo.First(s => T8(s.Tarifa) == t).Strana };
                    Postavi(r, o);
                    dodaj(r);
                }
                if (zeleno > 0)
                    dodaj(new NtRed { Grupa = grupa, Podatak = "Neto po tarifi", Ocena = NtOcena.ZELENO, Zbirni = true, Razlog = zeleno + (zeleno == 1 ? " tarifa se slaže po masi" : " tarifa se slaže po masi"), Faktura = zeleno.ToString(), DokFaktura = f0, DokEX = ex });
            }
        }

        /// <summary>Neto masa naimenovanja ambalaže na EX-ima (tarifa 4415, pročitano 0 koleta); null kada ih nema.</summary>
        internal static decimal? AmbalazaNaEx(IEnumerable<NtDokument> exs)
        {
            var a = exs.SelectMany(e => e.Stavke).Where(s => T8(s.Tarifa).StartsWith("4415", StringComparison.Ordinal) && s.Koleta == 0 && s.Neto.HasValue && s.Neto.Value > 0).ToList();
            return a.Count == 0 ? (decimal?)null : a.Sum(s => s.Neto.Value);
        }

        /// <summary>Neto EX-a (ili dela): zbir naimenovanja; bez naimenovanja – neto iz zaglavlja.</summary>
        private static decimal? ExNeto(NtDokument ex, List<NtStavka> deo)
        {
            if (deo != null && deo.Count > 0 && deo.Any(s => s.Neto.HasValue)) return deo.Sum(s => s.Neto ?? 0);
            return ex.Neto;
        }

        /// <summary>Poređenje dve mase. Item1 = ocena, Item2 = razlika, Item3 = razlog.</summary>
        public static Tuple<NtOcena, string, string> Masa(decimal? a, decimal? b, bool aPouzdan, bool bPouzdan, NtPragovi p, string imeA, string imeB, bool aNepotpun)
        {
            if (!a.HasValue || !b.HasValue)
                return Tuple.Create(NtOcena.SIVO, "", "nema u " + (!a.HasValue ? imeA : imeB));
            var d = a.Value - b.Value;
            var ad = Math.Abs(d);
            var raz = ad == 0 ? "" : (d > 0 ? "+" : "") + NtFormat.Kg(d);
            if (ad <= p.MasaZelenoKg)
                return Tuple.Create(aNepotpun ? NtOcena.ZUTO : NtOcena.ZELENO, raz, aNepotpun ? "nije pročitana masa na svakom dokumentu (" + imeA + ")" : (!aPouzdan || !bPouzdan ? "OCR – slaže se" : null));
            var max = Math.Max(Math.Abs(a.Value), Math.Abs(b.Value));
            if (ad <= p.MasaZutoKg && (max == 0 || ad * 100m / max <= p.MasaZutoProcenat))
                return Tuple.Create(NtOcena.ZUTO, raz, "mala razlika (" + imeA + " / " + imeB + ")");
            if (aNepotpun) return Tuple.Create(NtOcena.ZUTO, raz, "nije pročitana masa na svakom dokumentu (" + imeA + ")");
            if (aPouzdan && bPouzdan) return Tuple.Create(NtOcena.CRVENO, raz, imeA + " ≠ " + imeB);
            return Tuple.Create(NtOcena.ZUTO, raz, "OCR vrednost – nije pouzdano (" + imeA + " / " + imeB + ")");
        }

        private static void Postavi(NtRed r, Tuple<NtOcena, string, string> t) { r.Ocena = t.Item1; r.Razlika = t.Item2; r.Razlog = t.Item3; }

        private static void Najgora(NtRed r, List<Tuple<NtOcena, string, string>> oc, string bez)
        {
            var bez0 = oc.Where(o => o.Item1 != NtOcena.SIVO).ToList();
            if (bez0.Count == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = oc.Count > 0 ? oc[0].Item3 : bez; return; }
            var n = bez0.OrderBy(o => (int)o.Item1).First();
            Postavi(r, n);
        }

        private static void Jednako(NtRed r, string a, string b, bool imaA, bool bPouzdan, string imeA, string imeB)
        {
            var na = Norm(a); var nb = Norm(b);
            if (na.Length == 0 && nb.Length == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema ni u " + imeA + " ni u " + imeB; }
            else if (na.Length == 0 || nb.Length == 0) { r.Ocena = NtOcena.SIVO; r.Razlog = "nema u " + (na.Length == 0 ? imeA : imeB); }
            else if (na == nb) r.Ocena = NtOcena.ZELENO;
            else if (bPouzdan) { r.Ocena = NtOcena.CRVENO; r.Razlog = imeA + " ≠ " + imeB; }
            else { r.Ocena = NtOcena.ZUTO; r.Razlog = NEPOUZDANO; }
        }

        private static bool Ocr(IEnumerable<NtDokument> d) => d.Any(x => x != null && !x.Pouzdan);

        private static decimal? Zbir(IEnumerable<decimal?> v)
        {
            var l = v.ToList();
            if (l.Count == 0 || l.All(x => !x.HasValue)) return null;
            return l.Sum(x => x ?? 0);
        }
        private static int? ZbirInt(IEnumerable<int?> v)
        {
            var l = v.ToList();
            if (l.Count == 0 || l.All(x => !x.HasValue)) return null;
            return l.Sum(x => x ?? 0);
        }

        /// <summary>Normalizovan broj (samo slova i cifre, velika slova).</summary>
        public static string Norm(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        private static string T8(string t) { var c = new string((t ?? "").Where(char.IsDigit).ToArray()); return c.Length >= 8 ? c.Substring(0, 8) : c; }
        /// <summary>Zemlja porekla: ISO 2 slova; „CE“, „EU“ → „EU“; „.“ / prazno → „“; XS = RS.</summary>
        public static string Zemlja(string z)
        {
            var t = (z ?? "").Trim().ToUpperInvariant();
            if (t.Length == 0 || t == "." || t == "-") return "";
            if (t == "CE" || t == "EU") return "EU";
            if (t == "XS") return "RS";
            return t.Length == 2 ? t : "";
        }

        // ---------- sličnost naziva (prag naziva) ----------
        private static readonly HashSet<string> Opste = new HashSet<string>(StringComparer.Ordinal)
        { "doo","d","o","gmbh","co","kg","ag","ltd","srl","sa","spa","bv","nv","ad","as","sro","kft","zrt","sp","z","oo","inc","llc","und","and","the","i","dd","mbh" };

        public static double SlicnostNaziva(string a, string b)
        {
            var ta = Reci(a); var tb = Reci(b);
            // v3.8.2 (BN4, tačka 27): „MOTO-PLAST“ = „MOTOPLAST“ – dve susedne reči jednog naziva su jedna reč drugog
            ta = Spoji(ta, tb); tb = Spoji(tb, ta);
            if (ta.Count == 0 || tb.Count == 0) return 0;
            int pog = ta.Count(x => tb.Any(y => IstaRec(x, y)));
            return (double)pog / Math.Min(ta.Count, tb.Count);
        }
        private static List<string> Spoji(List<string> a, List<string> b)
        {
            for (int i = 0; i + 1 < a.Count; i++)
                if (b.Contains(a[i] + a[i + 1]) && !b.Contains(a[i])) return a.Take(i).Concat(new[] { a[i] + a[i + 1] }).Concat(a.Skip(i + 2)).ToList();
            return a;
        }
        private static List<string> Reci(string s)
        {
            var n = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in n)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            return sb.ToString().Replace("đ", "dj").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x.Length > 1 && !Opste.Contains(x) && !x.All(char.IsDigit)).Distinct().Take(6).ToList();
        }
        private static bool IstaRec(string x, string y)
        {
            if (x == y) return true;
            if (x.Length < 5 || y.Length < 5) return false;
            return Levenshtein(x, y) <= 1;
        }
        private static int Levenshtein(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }
    }
}
