using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.5.0 (D3.1, K1/K2/K9): jedinstveni klasifikator strane – PDF (tekst i sken), slika, Word i Excel. Ocena po ZBIRU znakova:
    /// odluka pravila čitača (natpisi obrasca, zaglavlje spiska, r62…), sidra obrasca, broj kola sa kontrolnom cifrom, oblik r62, tekst
    /// izričitih klasa (ugovor, dozvola, faktura, carinski, EUR.1, sertifikat, ponuda, nedeljni plan), API (vrsta i sigurnost), jezik i pismo;
    /// naslov maila i ime fajla su samo SLAB znak (nikad presudan). Izlaz: klasa, ocena 0–1 i razlozi (koji znaci su odlučili).
    /// Ručna provera samo kada je klasa nesigurna (ocena ispod <see cref="Prag"/>) – nikad samo zbog naslova.
    /// </summary>
    internal static class Klasifikator
    {
        public const string Cim = "CIM", Cuv = "CUV", K501 = "K501", Cit23 = "CIT23", Cit7 = "CIT7", K200 = "K200", Najava = "NAJAVA", Ugovor = "UGOVOR", Dozvola = "DOZVOLA",
            Faktura = "FAKTURA", Carinski = "CARINSKI", Eur1 = "EUR1", Sertifikat = "SERTIFIKAT", Ponuda = "PONUDA", Plan = "PLAN", Slika = "SLIKA", Sds = "SDS", Ostalo = "OSTALO";

        /// <summary>Klase tovarnog lista (izveštaj pošiljaocu, posao). Sve ostalo nije tovarni list.</summary>
        public static readonly HashSet<string> Listovi = new HashSet<string> { Cim, Cuv, K501 };

        /// <summary>Izričite klase koje nisu tovarni list ni spisak – sigurna ocena skida ručnu proveru „liči na obrazac“.</summary>
        public static readonly HashSet<string> NisuList = new HashSet<string> { Ugovor, Dozvola, Faktura, Carinski, Eur1, Sertifikat, Ponuda, Plan, Najava, K200, Sds };

        public const string UZaglavlju = "u zaglavlju strane";

        /// <summary>
        /// Sigurna klasa koja nije tovarni list, a naslov te klase je u zaglavlju strane – jedini slučaj kada klasifikator skida ručnu proveru
        /// strane koja liči na obrazac (pominjanje fakture ili MRN-a u r9 tovarnog lista nije naslov).
        /// </summary>
        public static bool SigurnoNijeList(KlasaStrane k, int sidara) =>
            k != null && (k.Sigurna || k.NijeListSigurno) && NisuList.Contains(k.Klasa) && sidara < 40 && k.Razlozi.Any(r => r.EndsWith(UZaglavlju, StringComparison.Ordinal) || r.StartsWith("API:", StringComparison.Ordinal));

        /// <summary>Prag sigurne klase (ocena 0–1).</summary>
        public const double Prag = 0.60;
        /// <summary>Zbir znakova koji daje punu ocenu (jedan jak znak sadržaja = 2).</summary>
        private const double PunZbir = 2.0;
        /// <summary>Najveći doprinos slabih znakova (naslov maila, ime fajla) – ne može sam da pređe prag.</summary>
        private const double SlabZnak = 0.4;

        internal sealed class Ulaz
        {
            public string Tekst = "";
            /// <summary>Tekst gornjeg dela strane (naslov dokumenta).</summary>
            public string Zaglavlje = "";
            public string Fajl = "";
            /// <summary>pdf-tekst, sken, slika, word, excel.</summary>
            public string Format = "";
            /// <summary>Odluka pravila čitača (TipDokumenta) i natpisi po kojima je doneta.</summary>
            public string TipPravila = "";
            public string RazlogPravila = "";
            public int Sidara;
            public double PouzdanostOcr = 1;
            public string ApiVrsta = "";
            public double ApiSigurnost;
            public string NaslovMaila = "";
        }

        /// <summary>TipDokumenta (odluka pravila čitača) → klasa klasifikatora.</summary>
        internal static string KlasaTipa(string tip, string razlog = "")
        {
            switch (tip ?? "")
            {
                case TipDokumenta.Cim: return (razlog ?? "").IndexOf("K501", StringComparison.OrdinalIgnoreCase) >= 0 ? K501 : Cim;
                case TipDokumenta.Cuv: return Cuv;
                case TipDokumenta.DodatniList: case TipDokumenta.KopijaLista: case TipDokumenta.Poledjina: return Cim;
                case TipDokumenta.SpisakKola: case TipDokumenta.SpisakJedinica: return Cit23;
                case TipDokumenta.Cit7: return Cit7;
                case TipDokumenta.Interni: return K200;
                case TipDokumenta.Najava: return Regex.IsMatch(razlog ?? "", @"(?i)nedeljn\w* plan|weekly plan|plan nedelje|wochenplan") ? Plan : Najava;
                case TipDokumenta.Uputstvo: return Najava;
                case TipDokumenta.Ugovor: return Ugovor;
                case TipDokumenta.DozvolaOtpad: return Dozvola;
                case TipDokumenta.Faktura: return Faktura;
                case TipDokumenta.IzvoznaDeklaracija: case TipDokumenta.TranzitnaDeklaracija: case TipDokumenta.DrugaCarinska: case TipDokumenta.TabelaMrn: case TipDokumenta.AnnexVii: return Carinski;
                case TipDokumenta.Eur1: case TipDokumenta.UverenjeOPoreklu: return Eur1;
                case TipDokumenta.Sertifikat: case TipDokumenta.IzvestajRadioloski: return Sertifikat;
                case TipDokumenta.Ponuda: return Ponuda;
                case TipDokumenta.Sds: return Sds;
                default: return Ostalo;
            }
        }

        private static readonly (string klasa, double tezina, string opis, Regex re)[] ZnaciTeksta =
        {
            (Dozvola, 2.0, "natpis dozvole", new Regex(@"(?i)\b(?:permission\s+no|permit\s+no|povolen[íi]\s+(?:č|c)\.?|genehmigung\s+nr|bewilligung\s+nr|enged[ée]ly\s+sz|zezwoleni[ea]\s+nr|dozvola\s+(?:br|broj)|odobrenje\s+za\s+prevoz|authori[sz]ation\s+no)\b")),
            (Faktura, 1.5, "natpis fakture", new Regex(@"(?i)\b(?:commercial\s+invoice|invoice\s+(?:no|number|nr)|rechnung\s*(?:nr|nummer)?|faktura\s*(?:br|broj|no)?|ra[čc]un\s+(?:br|broj)|sz[áa]mla(?:sz[áa]m)?|factur[aă]\s+(?:nr|fiscal)|fattura)\b")),
            (Faktura, 1.0, "iznos i PDV/IBAN", new Regex(@"(?i)\b(?:iban|swift|vat\s+(?:no|id)|pdv|mwst|ust-?id|total\s+amount|ukupno\s+za\s+uplatu|gesamtbetrag)\b")),
            (Carinski, 2.0, "carinski obrazac (MRN/EX/T1/JCI/VDD/TAD)", new Regex(@"(?i)\b(?:mrn|export\s+declaration|ausfuhr(?:begleit)?dokument|ausfuhranmeldung|tranzitna\s+deklaracija|transit\s+accompanying|versandbegleitdokument|vdd|tad|ead|jedinstvena\s+carinska|jci|t1\s+(?:declaration|deklaracija)|carinska\s+deklaracija|vývozní\s+doprovodný)\b")),
            // v3.8.2 (B5, 1890 str. 1 i 5): JCI na ćirilici sa skena – bar dva natpisa, i sa pogrešno pročitanim slovima („ААРИНАРНИЦА ИЗВОЗАОДРЕДИШТА“, „АРАЦИЈА“)
            (Carinski, 2.5, "JCI na ćirilici", new Regex(@"(?is)АРИНАРНИЦ.{0,200}?(?:ДРЕДИШТ|АРАЦИ|ИСПРАВА)|ИСПРАВА.{0,80}АРАЦИ")),
            // v3.8.2 (B5, 2802): izjava proizvođača (mađarski „gyártóművi nyilatkozat“) – pominje „certificate of origin“, a sama nije EUR.1 / uverenje
            (Sertifikat, 3.5, "izjava proizvođača", new Regex(@"(?i)manufacturer.{0,3}s\s+declaration|gy[áaä]rt[óo]m[űuü]vi\s+nyilatkozat")),
            (Eur1, 2.5, "EUR.1 / uverenje o poreklu", new Regex(@"(?i)(?:\beur\.?\s?1\b|movement\s+certificate|uverenje\s+o\s+(?:poreklu|kretanju)|certificate\s+of\s+origin|ursprungszeugnis|warenverkehrsbescheinigung)")),
            (Sertifikat, 1.5, "sertifikat / running certificate", new Regex(@"(?i)\b(?:running\s+certificates?|certificate\s+of\s+(?:analysis|quality|conformity|inspection)|zertifikat|sertifikat|phytosanitary|fitosanitarn\w*|veterinary\s+certificate|attest)\b")),
            (Ponuda, 1.5, "ponuda / offer", new Regex(@"(?i)\b(?:price\s+offer|our\s+offer|ponuda\s+(?:br|broj|za)|angebot\s+(?:nr|für)|aj[áa]nlat|oferta\s+(?:nr|de\s+pret)|quotation)\b")),
            (Plan, 2.0, "nedeljni plan vozova", new Regex(@"(?i)\b(?:weekly\s+plan|wochenplan|nedeljni\s+plan|plan\s+(?:vozova|za\s+nedelju|for\s+week)|train\s+plan\s+week|kw\s?\d{1,2}\s+plan|plan\s+week\s*\d{1,2}|week\s*\d{1,2}(?:\s*-\s*\d{1,2})?\s*-?\s*plan)\b")),
            (Najava, 1.5, "najava / instrukcija za utovar", new Regex(@"(?i)\b(?:najava\s+voza|train\s+announcement|zuganmeldung|loading\s+instructions?|instrukcij\w+\s+za\s+utovar|eta\s*[:\-]?\s*\d{1,2}[.:]\d{2})\b")),
            (Cit7, 2.0, "CIT 7 (naknadni nalog)", new Regex(@"(?i)\b(?:cit\s?7\b|nachtr[äa]gliche\s+verf[üu]gung|ordre\s+ult[ée]rieur|subsequent\s+order|naknadn\w+\s+nalog)")),
            (K200, 2.0, "interni obrazac KP (K-200/KOL-65)", new Regex(@"(?i)\b(?:k-?200|kol-?65|kombinovani\s+prevoz\s+d\.?o\.?o\.?\s+teretnica)\b")),
            (Cit23, 1.5, "zaglavlje spiska kola (CIT 23)", new Regex(@"(?i)\b(?:cit\s?23|wagenliste|list\s+of\s+wagons|spisak\s+kola|liste\s+des\s+wagons|kocsijegyz[ée]k|wykaz\s+wagon[óo]w|v[ýy]kaz\s+voz[ůu])\b")),
            (Cim, 2.0, "naslov obrasca tovarnog lista", new Regex(@"(?i)(?:frachtbrief\s+cim|lettre\s+de\s+voiture\s+cim|consignment\s+note\s+cim|tovarni\s+list\s+cim|cim\s+ta[sş][iı]ma|list\s+przewozowy|fuvarlev[ée]l|scrisoare\s+de\s+tr[aă]sur[aă])")),
            (Cuv, 2.0, "naslov kolskog lista (CUV)", new Regex(@"(?i)(?:wagenbrief\s+cuv|wagon\s+note|lettre\s+wagon\s+cuv|kolski\s+list|колски\s+лист)")),
        };

        /// <summary>Ime fajla obrasca KP: „K200“, „K-200 S-2078“, „Kol65“, „K65Bosna“, „KOL-65“ (ne „K2000“, ne „SK200“).</summary>
        internal static readonly Regex ImeK200 = new Regex(@"(?i)(?<![a-z\d])k(?:ol)?\s?-?\s?(?:200|65)(?!\d)", RegexOptions.Compiled);

        private static readonly Regex R62 = new Regex(@"(?<!\d)\d{2}\s?\d{5}(?:\s?-\s?\d)?\s+\d{4}\s+\d{4,8}(?!\d)", RegexOptions.Compiled);

        public static KlasaStrane Oceni(Ulaz u)
        {
            var zbir = new Dictionary<string, double>();
            var razlozi = new Dictionary<string, List<string>>();
            void Dodaj(string k, double t, string r)
            {
                if (t <= 0) return;
                zbir[k] = (zbir.TryGetValue(k, out var x) ? x : 0) + t;
                if (!razlozi.TryGetValue(k, out var l)) razlozi[k] = l = new List<string>();
                if (!l.Contains(r)) l.Add(r);
            }
            var tekst = u.Tekst ?? "";
            var razlogPr = u.RazlogPravila ?? "";

            // 1) odluka pravila čitača: jak znak kada je doneta po sadržaju, slab kada je samo po imenu fajla
            var kp = KlasaTipa(u.TipPravila, razlogPr);
            if (kp != Ostalo)
            {
                var samoIme = razlogPr.Length > 0 && Regex.Split(razlogPr, @",\s*").All(x => x.StartsWith("ime:", StringComparison.Ordinal));
                Dodaj(kp, samoIme ? SlabZnak : razlogPr.Length == 0 ? 1.0 : 2.0, "pravila čitača: " + u.TipPravila + (razlogPr.Length > 0 ? " (" + Skrati(razlogPr, 80) + ")" : ""));
            }

            // 2) sadržaj: tekst izričitih klasa
            var t = " " + TekstUtil.Kljuc(tekst) + " ";
            var samoPominje = LokalniCitac.PominjanjeNijeObrazac(tekst) != null;
            foreach (var (klasa, tez, opis, re) in ZnaciTeksta)
            {
                if (klasa == Cit23 && samoPominje) continue;   // v3.8.2 (B5, 1890 str. 4): „Prilog: Specifikacija CIT23“ u izjavi nije zaglavlje spiska
                if (re.IsMatch(tekst) || re.IsMatch(t)) Dodaj(klasa, tez, opis);
            }
            // naslov dokumenta je u zaglavlju strane – pominjanje u sredini (r9 tovarnog lista: „Rechnung“, „MRN“, „EUR.1“) nije naslov
            if (!string.IsNullOrWhiteSpace(u.Zaglavlje))
                foreach (var (klasa, _, opis, re) in ZnaciTeksta)
                    if (re.IsMatch(u.Zaglavlje)) Dodaj(klasa, 1.0, opis + " " + UZaglavlju);
            if (LokalniCitac.UgovorZnaci(tekst) is string ug) Dodaj(Ugovor, 2.5, Skrati(ug, 60));

            // 3) obrazac: sidra (natpisi rubrika) i r62 / šifra stanice sa kontrolnom cifrom
            if (u.Sidara >= 40) Dodaj(Cim, 2.0, u.Sidara + " sidara obrasca");
            else if (u.Sidara >= 12) Dodaj(Cim, 1.0, u.Sidara + " sidara obrasca");
            if (R62.IsMatch(tekst)) Dodaj(Cim, 1.0, "oblik r62");
            if (LokalniCitac.SifraStaniceUic.IsMatch(tekst)) Dodaj(Cim, 0.5, "šifra stanice UIC");
            var kola = Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(tekst).Count;
            // v3.8.2 (B5, N71): fotografije kola u PDF-u („35 80 4956 830-8.pdf“, ime = ispravan broj kola) – strana bez reči je SLIKA, ne nepročitan dokument
            var imeFajla = System.IO.Path.GetFileNameWithoutExtension(u.Fajl ?? "");
            var bk = Regex.Replace(imeFajla, @"\D", "");
            if (u.Format == "sken" && kp == Ostalo && bk.Length == 12 && Regex.IsMatch(imeFajla, @"^[\d\s\-]+$") && Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(imeFajla).Count == 1
                && Regex.Matches(tekst, @"\p{L}{3,}").Count < 15) Dodaj(Slika, 1.5, "fotografija kola " + bk);
            if (kola >= 3) Dodaj(Cit23, 1.0, kola + " brojeva kola (UIC)");

            // 4) API (vrsta strane i sigurnost)
            if (!string.IsNullOrEmpty(u.ApiVrsta) && u.ApiSigurnost > 0)
            {
                var ka = KlasaApiVrste(u.ApiVrsta);
                // v3.5.0 (S1, 1703 „DAE .pdf“): sigurna vrsta API-ja (≥ 0,95, citat sa strane) je jača od pretpostavke čitača „kopija lista bez naslova“
                if (ka != Ostalo) Dodaj(ka, (u.ApiSigurnost >= 0.95 ? 2.5 : 2.0) * Math.Min(1, u.ApiSigurnost), "API: " + Skrati(u.ApiVrsta, 40) + " (" + u.ApiSigurnost.ToString("0.00", CultureInfo.InvariantCulture) + ")");
            }

            // 5) slika bez teksta (potpis, fotografija bez sadržaja dokumenta)
            var reci = Regex.Matches(tekst, @"\p{L}{3,}").Count;
            // (samo fotografija/slika – sken PDF-a sa malo pročitanog teksta je nepročitan dokument, ne „slika“)
            if (u.Format == "slika" && reci < 15 && zbir.Count == 0) Dodaj(Slika, 1.5, "slika sa " + reci + " reči");

            // 5a) v3.5.0 (S1, 1608/3102 „Kol65.pdf“, „K200Bosna.pdf“, „K200.xlsx“): obrazac KP K-200/KOL-65 se prepoznaje po imenu fajla – sadržaj je
            // spisak kola (CIT 23 znaci), a klasa je uža (interni obrazac KP); utiče samo na klasu (SigurnoNijeList traži razlog u zaglavlju ili API)
            if (ImeK200.IsMatch(System.IO.Path.GetFileNameWithoutExtension(u.Fajl ?? "")) && !Listovi.Contains(KlasaTipa(u.TipPravila, razlogPr)))
                Dodaj(K200, 4.0, "ime fajla: obrazac KP K-200/KOL-65");

            // 6) slabi znaci: ime fajla i naslov maila (najviše SlabZnak, nikad presudni)
            foreach (var (izvor, s) in new[] { ("ime fajla", u.Fajl ?? ""), ("naslov maila", u.NaslovMaila ?? "") })
            {
                if (s.Length == 0) continue;
                foreach (var (klasa, _, opis, re) in ZnaciTeksta)
                    if (re.IsMatch(s)) { Dodaj(klasa, SlabZnak / 2, izvor + ": " + opis); break; }
            }

            var poredak = zbir.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
            var rez = new KlasaStrane { Fajl = u.Fajl ?? "" };
            if (poredak.Count == 0) { rez.Klasa = Ostalo; rez.Ocena = 0; rez.Razlozi.Add("nijedan znak"); }
            else
            {
                var prvi = poredak[0];
                var drugi = poredak.Count > 1 ? poredak[1].Value : 0;
                rez.Klasa = prvi.Key;
                // ocena = koliko je prva klasa ispred druge × koliko je jak zbir (jedan jak znak sadržaja = puna snaga)
                rez.Ocena = Math.Round(prvi.Value / (prvi.Value + drugi) * Math.Min(1, prvi.Value / PunZbir), 2);
                rez.Razlozi.AddRange(razlozi[prvi.Key]);
                if (poredak.Count > 1) rez.Razlozi.Add("druga: " + poredak[1].Key + " " + poredak[1].Value.ToString("0.0", CultureInfo.InvariantCulture));
            }
            // jezik i pismo – za razloge (D3.9)
            var cir = Regex.Matches(tekst, @"[Ѐ-ӿ]").Count; var lat = Regex.Matches(tekst, @"[A-Za-z]").Count;
            if (cir + lat > 20) rez.Razlozi.Add("pismo: " + (cir > lat ? "ćirilica" : "latinica"));
            rez.Sigurna = rez.Ocena >= Prag;
            // v3.5.0 (D3.1, M8 – „50.500 KG GYÁRTÓMŰVI.pdf“: FAKTURA 0,58 uz EUR1/SERTIFIKAT, API „manufacturer's declaration“): kada su znaci skoro
            // samo za klase koje nisu list (≥ 85 % zbira, bar jedan pun znak), strana sigurno nije tovarni list i kada nije jasno koja je to klasa
            var nijeList = zbir.Where(x => NisuList.Contains(x.Key)).Sum(x => x.Value);
            var ukupno = zbir.Sum(x => x.Value);
            rez.NijeListSigurno = NisuList.Contains(rez.Klasa) && nijeList >= PunZbir && ukupno > 0 && nijeList / ukupno >= 0.85;
            if (rez.NijeListSigurno && !rez.Sigurna) rez.Razlozi.Add("nije tovarni list (" + Math.Round(100 * nijeList / ukupno) + " % znakova za dokumente koji nisu list)");
            return rez;
        }

        /// <summary>Vrsta strane po API-ju (slobodan tekst) → klasa.</summary>
        internal static string KlasaApiVrste(string v)
        {
            v = (v ?? "").ToLowerInvariant();
            if (Regex.IsMatch(v, @"\bk-?200\b|\bkol-?65\b")) return K200;   // v3.8.2 (A2): fotografija obrasca KP
            if (Regex.IsMatch(v, @"permission|permit|authori[sz]ation|approval|autorizzazion|genehmigung|bewilligung|povolen|zezwolen|enged[ée]ly|dozvol|odobrenj|consent|zustimmung|souhlas|hozz[áa]j[áa]rul|saglasnost")) return Dozvola;   // v3.5.0 (R-L566): i saglasnost (CDC „consent letter“, Zustimmung)
            // v3.5.0: izjava proizvođača / dobavljača o poreklu robe je sertifikat (ni EUR.1 ni faktura – „manufacturer“ sadrži „factur“)
            if (Regex.IsMatch(v, @"manufacturer|supplier.?s declaration|declaration of origin|origin of goods|ursprungserkl|gy[áa]rt[óo]i|nyilatkozat")) return Sertifikat;
            if (Regex.IsMatch(v, @"invoice|faktur|rechnung|sz[áa]mla|(?<!manu)factur|ra[čc]un")) return Faktura;
            if (Regex.IsMatch(v, @"eur\.?\s?1|origin|poreklu")) return Eur1;
            if (Regex.IsMatch(v, @"customs|declaration|mrn|transit|t1|t2|export|vdd|tad|ead|carin|jci|zoll")) return Carinski;
            if (Regex.IsMatch(v, @"certificat|sertifikat|zertifikat|analysis|attest")) return Sertifikat;
            if (Regex.IsMatch(v, @"contract|agreement|vertrag|ugovor")) return Ugovor;
            if (Regex.IsMatch(v, @"offer|quotation|ponud|angebot")) return Ponuda;
            if (Regex.IsMatch(v, @"plan|schedule")) return Plan;
            if (Regex.IsMatch(v, @"wagon list|list of wagons|wagenliste|cit ?23|spisak")) return Cit23;
            if (Regex.IsMatch(v, @"announcement|instruction|najava|notice of arrival|aviso")) return Najava;
            if (Regex.IsMatch(v, @"cuv|wagon note")) return Cuv;
            if (Regex.IsMatch(v, @"\bcim\b|consignment note|frachtbrief|tovarni")) return Cim;
            if (Regex.IsMatch(v, @"photo|signature|image|potpis")) return Slika;
            return Ostalo;
        }

        private static string Skrati(string s, int n) => (s ?? "").Length <= n ? s ?? "" : s.Substring(0, n - 1) + "…";
    }
}
