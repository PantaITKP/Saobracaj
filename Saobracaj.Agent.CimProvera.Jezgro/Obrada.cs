using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>Rezultat obrade jednog maila / foldera.</summary>
    internal sealed class Ishod
    {
        public RezultatProvere Provera;
        public List<string> Preskoceno = new List<string>();
        public List<string> NisuProcitani = new List<string>();
        /// <summary>Prilozi koji nisu mogli da se pročitaju ili klasifikuju – nisu dokaz da tovarnog lista nema.</summary>
        public List<string> Neprepoznati = new List<string>();
        /// <summary>Svaki prilog i njegova klasifikacija („ime – tovarni list CIM“).</summary>
        public List<string> OpisPriloga = new List<string>();
        /// <summary>v3.5.0 (D3.1): klasa svake strane / dokumenta po jedinstvenom klasifikatoru.</summary>
        public List<KlasaStrane> Klase = new List<KlasaStrane>();
        /// <summary>v3.8.4 (B): RID roba voza i bezbednosni listovi.</summary>
        public SdsProvera.Ishod Sds;
        /// <summary>Prilozi sa stranama skena niske pouzdanosti (ispod 0,75) koje nisu prepoznate kao tovarni list (v2.8).</summary>
        public List<string> NisaPouzdanost = new List<string>();
        public bool PrivremenaGreska;
        public bool Engleski;
        /// <summary>v3.2.4 (F, odluka 26.11.): strane koje je API odbacio kao ne-tovarni list i koje mail NIJE vratio na ručnu proveru („fajl str. N: API: …“) –
        /// za log, INTERNO i dnevni sažetak.</summary>
        public List<string> ApiOdbacene = new List<string>();
    }

    /// <summary>
    /// Zajedničko jezgro za dolazni i odlazni mail i za CLI: svaki prilog se otvara; PDF i slike čita Claude,
    /// Excel se čita direktno; zatim rules engine nad svim dokumentima iz maila.
    /// </summary>
    internal sealed class Obrada
    {
        private readonly PravilaSkup pravila;
        private readonly ICitacDokumenata citac;
        private readonly Log log;
        private readonly double prag;

        /// <summary>v3.3.6 (A3): poziva se pre čitanja svakog PDF-a/slike (upis priloga u stanje – posle pada procesa zna se koji je prilog bio u obradi).</summary>
        public Action<string> PrePriloga;
        /// <summary>v3.3.6 (A3): prilozi pri kojima je proces pao u ranijem pokušaju – ne čitaju se (INTERNO, ručna provera).</summary>
        public HashSet<string> PreskociPriloge = new HashSet<string>();

        public Obrada(PravilaSkup pravila, ICitacDokumenata citac, Log log, double prag)
        {
            this.pravila = pravila; this.citac = citac; this.log = log; this.prag = prag;
        }

        public Ishod Proveri(IEnumerable<(string ime, byte[] sadrzaj)> prilozi, string posiljalac, bool interni, DateTime referentniDatum,
            bool engleski, string rezimKp = "auto")
        {
            var ishod = new Ishod { Engleski = engleski };
            var dokumenti = new List<Dokument>();
            var fajlovi = new List<Prilog>();
            foreach (var (ime, b) in prilozi)
                fajlovi.AddRange(Raspakivanje.Raspakuj(ime, b, ishod.Preskoceno));
            foreach (var x in ishod.Preskoceno)
                if (x.Contains(Raspakivanje.NedozvoljenTip)) log?.Upozorenje("  prilog " + x + " – preskočen (pročitane strane .strane.json se prihvataju samo u testovima)");
                else log?.Info("  prilog " + x + " – preskočen");

            // Prilozi koji se ne čitaju: OpenOffice tabela, Pages, XPS, TIFF… nisu dokaz da tovarnog lista nema.
            foreach (var x in ishod.Preskoceno)
                if (Regex.IsMatch(x, @"\.(ods|pages|xps|tif|tiff|bmp)\b", RegexOptions.IgnoreCase)) ishod.Neprepoznati.Add(Regex.Replace(x, @"\s*\(.*$", ""));
            var lc = citac as LokalniCitac;
            var odbacene = new List<(string fajl, bool fajlImaList, ApiOdbacenaStrana s)>();

            // v3.3.2 (H3, H4): redosled čitanja – Excel/Word, PDF tovarnih listova i spiskova, ostali PDF-ovi, pa fotografije (samo kada drugog nema);
            // posle MaxMinutaPoMailu ostali prilozi se ne čitaju (INTERNO „obrada prekinuta – ručna provera“) – mail se ne gubi
            var sat = System.Diagnostics.Stopwatch.StartNew();
            // v3.3.4 (I1, odluka korisnika 1.12.: 20 min): rok važi i usred priloga – posle svake strane i pre svakog poziva API-ja (PdfStrane.Rok)
            PdfStrane.Rok = DateTime.Now.AddMinutes(MaxMinutaPoMailu); PdfStrane.RokMinuta = MaxMinutaPoMailu; PdfStrane.NeprocitanoPosleRoka = 0;
            try {
            int RedCitanja(Prilog x)
            {
                if (x.Vrsta == VrstaPriloga.Excel || x.Vrsta == VrstaPriloga.Word) return 0;
                if (JeFotografija(x)) return 3;
                return ImeTovarnog.IsMatch(System.IO.Path.GetFileNameWithoutExtension(x.Naziv) ?? "") || Regex.IsMatch(x.Naziv ?? "", @"(?i)cim|cuv|cit ?23|spisak|wagon|teretnic|k-?200|kol-?65") ? 1 : 2;
            }
            // Isti fajl dvaput u mailu (npr. i u ZIP-u i kao prilog) čita se jednom.
            var redom = fajlovi.GroupBy(x => x.Hes).Select(g => g.First()).Select((x, i) => (x, i)).OrderBy(x => RedCitanja(x.x)).ThenBy(x => x.i).Select(x => x.x).ToList();
            var fotografija = 0;
            var izPoruke = new Dictionary<string, List<string>>();   // v3.8.4 (C8)
            foreach (var f in redom)
            {
                lc?.PostaviSledece(redom.SkipWhile(x => x != f).ToList());   // v3.8.1 (N64)
                var pre = dokumenti.Count;
                if (sat.Elapsed.TotalMinutes > MaxMinutaPoMailu && f.Vrsta != VrstaPriloga.Excel && f.Vrsta != VrstaPriloga.Word)
                {
                    var t0 = System.IO.Path.GetFileName(f.Naziv.Split('/').Last());
                    log?.Upozorenje("  prilog " + f.Naziv + " – nije čitan: obrada maila traje duže od " + MaxMinutaPoMailu + " min (v3.3.4 I1)");
                    ishod.NisuProcitani.Add(f.Naziv + ": obrada prekinuta posle " + MaxMinutaPoMailu + " min – ručna provera");
                    ishod.OpisPriloga.Add(t0 + " – nije čitan (obrada prekinuta posle " + MaxMinutaPoMailu + " min – ručna provera)");
                    continue;
                }
                // v3.3.2 (H3): fotografija (Viber) kada u mailu već postoji tekstualni spisak kola i tovarni list – samo brza klasifikacija, bez punog OCR-a
                if (JeFotografija(f) && dokumenti.Any(d => d.Tip == TipDokumenta.SpisakKola && d.Izvor != "ocr" && d.Izvor != "api" && d.Spisak.Count > 0 && d.Spisak[0].Kola.Count > 0)
                    && dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)))
                {
                    log?.Info("  prilog " + f.Naziv + " – fotografija, nije čitana OCR-om: u mailu postoje tovarni list i tekstualni spisak kola (v3.3.2 H3)");
                    dokumenti.Add(new Dokument { Tip = TipDokumenta.Ostalo, Strane = { 1 }, Fajl = f.Naziv, Izvor = "ocr", Opis = "fotografija – nije čitana (tekstualni izvor istog sadržaja postoji)" });
                    ishod.OpisPriloga.Add(System.IO.Path.GetFileName(f.Naziv.Split('/').Last()) + " – fotografija, nije čitana (tekstualni spisak i tovarni list postoje)");
                    // v3.5.0 (R-L574, „K-200 S-2078.jpg“): i fotografija koja se ne čita dobija klasu (po imenu fajla; inače SLIKA)
                    // v3.8.2 (A2, N72): i brzo razvrstavanje preko API-ja (samo vrsta, najviše 6 po mailu – trajanje maila, M10)
                    var vf = fotografija++ < 6 && Raspakivanje.Ukras(f) == null ? lc?.VrstaFotografije(f) ?? ("", 0.0) : ("", 0.0);
                    var kf = Citanje.Klasifikator.Oceni(new Citanje.Klasifikator.Ulaz { Fajl = f.Naziv ?? "", Format = "slika", ApiVrsta = vf.Item1, ApiSigurnost = vf.Item2 });
                    kf.Fajl = f.Naziv; kf.Strana = 1;
                    ishod.Klase.Add(kf);
                    continue;
                }
                // Logo, slika iz potpisa, ikona: ne čita se (nema OCR-a) i nije razlog za ručnu proveru
                if (Raspakivanje.Ukras(f) is string ukras)
                {
                    log?.Info("  prilog " + f.Naziv + " – slika iz potpisa/logo, ne proverava se: " + ukras);
                    ishod.OpisPriloga.Add(System.IO.Path.GetFileName(f.Naziv.Split('/').Last()) + " – slika iz potpisa/logo (ne proverava se)");
                    continue;
                }
                // v3.8.4 (C8, UID 5445: dve priložene poruke sa 53 fotografije vagona – 14 min OCR-a): fotografija iz priložene poruke se samo razvrstava
                if (JeFotografija(f) && UPorucI.Match(f.Naziv ?? "") is Match mp && mp.Success)
                {
                    if (!izPoruke.TryGetValue(mp.Value, out var vrste)) izPoruke[mp.Value] = vrste = new List<string>();
                    var pitaj = vrste.Count < 6;
                    var vp = pitaj ? lc?.VrstaFotografije(f) ?? ("", 0.0) : ("", 0.0);
                    if (pitaj) vrste.Add(vp.Item1.Length == 0 ? "" : Citanje.Klasifikator.KlasaApiVrste(vp.Item1));
                    if (SamoRazvrstana(vrste, pitaj))
                    {
                        log?.Info("  prilog " + f.Naziv + " – fotografija iz priložene poruke, samo razvrstana" + (pitaj ? " (" + vp.Item1 + ")" : " (prvih " + vrste.Count + " iste poruke su fotografije)") + " (v3.8.4 C8)");
                        ishod.OpisPriloga.Add(System.IO.Path.GetFileName(f.Naziv.Split('/').Last()) + " – fotografija iz priložene poruke (samo razvrstana, nije čitana)");
                        var ks = Citanje.Klasifikator.Oceni(new Citanje.Klasifikator.Ulaz { Fajl = f.Naziv ?? "", Format = "slika", ApiVrsta = vp.Item1, ApiSigurnost = vp.Item2 });
                        ks.Fajl = f.Naziv; ks.Strana = 1;
                        ishod.Klase.Add(ks);
                        continue;
                    }
                }
                // v2.9.2 (3.1c): sopstveni PDF primer agenta (vraćen u prepisci) se ne proverava i ne upisuje
                if (Raspakivanje.SopstveniPrimer(f) is string primer)
                {
                    log?.Info("  prilog " + f.Naziv + " – " + primer + ", preskočeno (ne proverava se i ne upisuje).");
                    ishod.Preskoceno.Add(System.IO.Path.GetFileName(f.Naziv.Split('/').Last()) + " – sopstveni PDF primer (Primer ispravnog popunjavanja – Kombinovani prevoz)");
                    continue;
                }
                try
                {
                    if (f.Vrsta == VrstaPriloga.Excel || f.Vrsta == VrstaPriloga.Word)
                    {
                        // Tovarni list CIM/CUV kao Excel/Word obrazac: čita se iz ćelija (bez OCR-a); inače Excel = spisak kola / tabela MRN.
                        var word = f.Vrsta == VrstaPriloga.Word;
                        // Word tabela (.docx/.docm su ZIP); .doc/.rtf nemaju tabelu u XML-u – idu direktno u PDF
                        List<List<Celija>> celije = null;
                        if (!word) celije = TabelarniCim.IzExcela(f.Sadrzaj);
                        else if (f.Sadrzaj.Length > 4 && f.Sadrzaj[0] == 'P' && f.Sadrzaj[1] == 'K') try { celije = TabelarniCim.IzWorda(f.Sadrzaj); } catch { celije = null; }
                        // v3.3.8 (W1, UID 2885 / 2912 „CIM instukció Smederevo- Eperjeske KP.xlsx“ – Excel obrazac CIM-a): instrukcija / nalog za ispostavljanje CIM-a
                        // nije tovarni list – ne čita se kao CIM (ne proverava se po rubrikama, ništa pošiljaocu, ne otvara posao)
                        // v3.3.9 (V13, #108, UID 3090 „AM03 LOADING INSTRUCTIONS“ – AM03.docx obrazac CIM-a sa r62 bez broja otpravljanja): instrukcija za utovar po
                        // imenu fajla ili naslovu maila – nije tovarni list (po A je najava iz teksta maila)
                        var instrukcija = ExcelCitac.InstrukcijaZaCim(System.IO.Path.GetFileNameWithoutExtension(f.Naziv ?? ""))
                                          || Citanje.NajavaPosla.JeInstrukcijaZaUtovar(System.IO.Path.GetFileNameWithoutExtension(f.Naziv ?? "") + " " + NaslovMaila);
                        // v3.8.4 (A2): obrazac za OM broj (i Word) nije tovarni list ni spisak – po sadržaju ćelija
                        var om = celije == null ? null : Prilozi.ObrazacOmCitac.Procitaj(celije.Select(red => red.Select(x => x?.Tekst ?? "").ToArray()).ToList());
                        if (om != null) instrukcija = false;
                        var tovarni = celije == null || instrukcija || om != null ? null : lc?.TovarniIzTabele(f, celije, word ? "word" : "excel");
                        // v3.3.0 (G, UID 1650): Excel K501 – popunjen obrazac (podaci u tekstualnim okvirima preko slike obrasca), ne tabela
                        if (tovarni == null && om == null && !word && !instrukcija && K501IzExcela(f) is Dokument k501) tovarni = k501;
                        if (instrukcija) dokumenti.Add(new Dokument { Tip = TipDokumenta.Uputstvo, Strane = { 1 }, Opis = ExcelCitac.OpisInstrukcije, Fajl = f.Naziv, Izvor = word ? "word" : "excel" });
                        else if (tovarni != null) dokumenti.Add(tovarni);
                        else if (word && om != null) dokumenti.Add(new Dokument { Tip = TipDokumenta.ZahtevOm, Strane = { 1 }, Opis = om.Opis(), Fajl = f.Naziv, Izvor = "word", Om = om });
                        else if (!word) dokumenti.AddRange(ExcelCitac.Procitaj(f, pravila.Kp));
                        else ProcitajWord(f, dokumenti, ishod);
                        if (tovarni != null || !word)
                            log?.Info("  prilog " + f.Naziv + " (" + f.Vrsta + "): " + VrstePoStranama(dokumenti.Skip(pre)) + (tovarni != null ? " – " + tovarni.Opis : ""));
                    }
                    else if (PreskociPriloge != null && PreskociPriloge.Contains(f.Naziv))
                    {
                        // v3.3.6 (A3): bezbedni režim posle pada procesa
                        log?.Upozorenje("  prilog " + f.Naziv + " – nije čitan: proces agenta je pao tokom čitanja ovog priloga u prethodnom pokušaju (bezbedni režim, v3.3.6 A3)");
                        ishod.NisuProcitani.Add(f.Naziv + ": prilog nije pročitan – proces agenta je pao tokom njegovog čitanja (bezbedni režim) – ručna provera");
                    }
                    else
                    {
                        var preRoka = PdfStrane.NeprocitanoPosleRoka;
                        var preMem = PdfStrane.NeprocitanoZbogMemorije;
                        PdfStrane.PocniPrilog();
                        PrePriloga?.Invoke(f.Naziv);
                        RezultatPriloga r;
                        // v3.6.0 (A10): listovi i kola iz tekstualnih priloga ovog maila – kopija na skenu se ne čita punim OCR-om ni API-jem
                        var poznato = PoznatiListovi.IzDokumenata(dokumenti);
                        // v3.7.0 (A6): i listovi ranijih mailova (istorija listova) – kopija na skenu bez punog OCR-a i API-ja
                        try { poznato.DodajRanije(RanijiListovi?.Invoke(), DateTime.Now); } catch (Exception) { }
                        PdfStrane.Poznato = poznato.Prazno ? null : poznato;
                        try { r = citac.Procitaj(f); }
                        catch (OutOfMemoryException)
                        {
                            // v3.3.6 (A2): nestanak memorije van OCR strane – prilog na ručnu proveru, memorija se oslobađa, ostali prilozi se čitaju
                            PdfStrane.Oslobodi();
                            throw new TrajnaGreskaCitanja("nestalo memorije (OutOfMemoryException) – prilog nije pročitan, ručna provera");
                        }
                        finally { PdfStrane.MemorijaPrekinuta = false; PdfStrane.Poznato = null; }
                        if (PdfStrane.NeprocitanoZbogMemorije > preMem)
                        {
                            var nm = PdfStrane.NeprocitanoZbogMemorije - preMem;
                            log?.Upozorenje("  prilog " + f.Naziv + " – nestalo memorije (OutOfMemory): OCR priloga prekinut, " + nm + " str. nije pročitano (v3.3.6 A2)");
                            ishod.NisuProcitani.Add(f.Naziv + ": nestalo memorije (OutOfMemory) – " + nm + " str. nije pročitano, ručna provera");
                        }
                        PdfStrane.Oslobodi();
                        if (PdfStrane.NeprocitanoPosleRoka > preRoka)
                        {
                            var n = PdfStrane.NeprocitanoPosleRoka - preRoka;
                            log?.Upozorenje("  prilog " + f.Naziv + " – obrada prekinuta posle " + MaxMinutaPoMailu + " min: " + n + " str. nije pročitano (v3.3.4 I1)");
                            ishod.NisuProcitani.Add(f.Naziv + ": obrada prekinuta posle " + MaxMinutaPoMailu + " min – " + n + " str. nije pročitano, ručna provera");
                        }
                        dokumenti.AddRange(r.Dokumenti);
                        foreach (var k in r.Klase ?? new List<KlasaStrane>()) { k.Fajl = f.Naziv; ishod.Klase.Add(k); }
                        foreach (var o in r.ApiOdbacene ?? new List<ApiOdbacenaStrana>()) odbacene.Add((f.Naziv, r.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)), o));
                        log?.Info("  prilog " + f.Naziv + " (" + f.Vrsta + "): " + VrstePoStranama(r.Dokumenti) + (r.NeprocitaneStrane > 0 ? ", nepročitano str.: " + r.NeprocitaneStrane : ""));
                        if (r.StraneOpis.Count > 0) log?.Info("    strane: " + string.Join(" | ", r.StraneOpis));
                        if (r.NeprocitaneStrane > 0 && !r.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)))
                            ishod.NisuProcitani.Add(f.Naziv + ": " + r.NeprocitaneStrane + " str. nije pročitano (" + r.Napomena + ")");
                        if (r.NisaPouzdanost.Count > 0)
                            ishod.NisaPouzdanost.Add(f.Naziv + ": str. " + string.Join(", ", r.NisaPouzdanost) + " skena niske pouzdanosti (ispod 0,75)");
                    }
                }
                catch (PrivremenaGreskaCitanja ex)
                {
                    ishod.PrivremenaGreska = true;
                    ishod.NisuProcitani.Add(f.Naziv + ": " + ex.Message);
                    log?.Upozorenje("  " + f + ": " + ex.Message);
                }
                catch (Exception ex)
                {
                    ishod.NisuProcitani.Add(f.Naziv + ": " + ex.Message);
                    log?.Upozorenje("  " + f + ": nije pročitan – " + ex.Message + (ex is TrajnaGreskaCitanja ? "" : Environment.NewLine + ex.StackTrace));
                }
                var novi = dokumenti.Skip(pre).ToList();
                if (novi.Count == 0 && ishod.NisuProcitani.Any(x => x.StartsWith(f.Naziv + ":"))) ishod.Neprepoznati.Add(f.Naziv);
                ishod.OpisPriloga.Add(System.IO.Path.GetFileName(f.Naziv.Split('/').Last()) + " – " + OpisPriloga(f, novi, ishod.Neprepoznati.Contains(f.Naziv)));
                // v3.5.0 (D3.1): Excel, Word i dokumenti bez strana iz čitača PDF-a – klasa po dokumentu (odluka čitača + opis), isti klasifikator
                if (!ishod.Klase.Any(k => k.Fajl == f.Naziv))
                    foreach (var d in novi)
                    {
                        var k = Citanje.Klasifikator.Oceni(new Citanje.Klasifikator.Ulaz
                        {
                            Tekst = d.Opis ?? "", Fajl = f.Naziv ?? "", TipPravila = d.Tip, RazlogPravila = d.Opis ?? "",
                            Format = f.Vrsta == VrstaPriloga.Excel ? "excel" : f.Vrsta == VrstaPriloga.Word ? "word" : f.Vrsta == VrstaPriloga.Pdf ? "pdf-tekst" : "slika",
                        });
                        k.Fajl = f.Naziv; k.Strana = d.Strane.FirstOrDefault();
                        ishod.Klase.Add(k);
                    }
                // v3.5.0 (S1, „K-200 S-2078.jpg“): prilog bez pročitanog dokumenta (fotografija koja se ne čita) – klasa po imenu fajla i vrsti
                if (!ishod.Klase.Any(k => k.Fajl == f.Naziv) && novi.Count == 0)
                {
                    var vf = JeFotografija(f) && fotografija++ < 6 ? lc?.VrstaFotografije(f) ?? ("", 0.0) : ("", 0.0);   // v3.8.2 (A2)
                    var k = Citanje.Klasifikator.Oceni(new Citanje.Klasifikator.Ulaz
                    {
                        Fajl = f.Naziv ?? "", ApiVrsta = vf.Item1, ApiSigurnost = vf.Item2,
                        Format = f.Vrsta == VrstaPriloga.Excel ? "excel" : f.Vrsta == VrstaPriloga.Word ? "word" : f.Vrsta == VrstaPriloga.Pdf ? "pdf-tekst" : "slika",
                    });
                    k.Fajl = f.Naziv; k.Strana = 1;
                    ishod.Klase.Add(k);
                }
            }
            foreach (var n in ishod.Neprepoznati.Where(n => !fajlovi.Any(f => f.Naziv == n))) ishod.OpisPriloga.Add(System.IO.Path.GetFileName(n) + " – nije prepoznat");
            } finally { lc?.PostaviSledece(null); PdfStrane.Rok = null; }

            ApiOdbaceneStrane(odbacene, dokumenti, ishod, NaslovMaila, TeloMaila, log);

            IstiListDvaput(dokumenti, log);

            // v2.8.4 (8): dosije pošiljke – raniji mailovi iste pošiljke (7 dana); prateći dokumenti iz dosijea važe kao priloženi
            PoslednjaPosiljka = null; RazlogVeze = null;
            if (Dosije != null && MailDosijea != null)
                try
                {
                    var pos = Dosije.Nadji(MailDosijea, dokumenti, out var razlog);
                    if (pos != null)
                    {
                        PoslednjaPosiljka = pos; RazlogVeze = razlog;
                        // v3.3.0 (A1, A3): samo dokumenti istog voza – raniji dan samo uz isti r62 ili ista kola
                        var iz = global::Saobracaj.Agent.CimProvera.Dosije.DokumentiZaMail(pos, MailDosijea, dokumenti, out var odbijeni);
                        log?.Info("  dosije pošiljke " + pos.Id + " (" + razlog + "; ranije: " + string.Join(", ", pos.Mailovi) + ")" + (iz.Count > 0 ? ", dokumenti iz dosijea: " + string.Join(", ", iz.Select(d => d.Tip + " (" + d.Fajl + ")")) : "")
                                  + (odbijeni.Count > 0 ? "; nisu uzeti (drugi voz / raniji dan bez znaka iz sadržaja): " + string.Join(", ", odbijeni) : ""));
                        dokumenti.AddRange(iz);
                    }
                }
                catch (Exception ex) { log?.Upozorenje("  dosije pošiljke nije pročitan: " + ex.Message); }

            // v3.2 (odluka 24.11., tačka 3): r25 iz API-ja (pouzdanost 0,50–0,80, bruto = neto + tara) – prihvata se uz slaganje sa spiskom kola
            // v3.8.1 (N61): kolona „tare“ čiji je zbir neto iz r25 je neto kola
            try { foreach (var t in NetoUKoloniTare(dokumenti)) log?.Info("  " + t); }
            catch (Exception ex) { log?.Upozorenje("  provera kolone tare prema r25 nije urađena: " + ex.Message); }
            try { PotvrdiApiKandidate(dokumenti); }
            catch (Exception ex) { log?.Upozorenje("  potvrda API kandidata nije urađena: " + ex.Message); }

            var u = new UlazProvere
            {
                Dokumenti = dokumenti, Posiljalac = posiljalac, InterniPosiljalac = interni,
                ReferentniDatum = referentniDatum, Engleski = engleski, RezimKp = rezimKp, Prag = prag,
            };
            ishod.Provera = new Motor(pravila, log).Proveri(u);
            ProveriSds(ishod);   // v3.8.4 (B): pre odluke o jeziku – zahtev za SDS čini da izveštaj ide pošiljaocu
            // v2.8: interni izveštaj (KP tovarni list / ručna provera) je uvek na srpskom – nalazi se ponovo sastavljaju na srpskom
            if (engleski && Izvestaj.RazlogInternog(ishod.Provera, pravila) != null)
            {
                u.Engleski = false; ishod.Engleski = false;
                ishod.Provera = new Motor(pravila, log).Proveri(u);
                ProveriSds(ishod);
            }
            foreach (var t in ishod.Sds?.Interno ?? new List<string>()) log?.Info("  INTERNO: " + t);
            if (ishod.Sds?.Voz != null) log?.Info("  SDS " + ishod.Sds.Voz.Stanje() + ": " + string.Join("; ", ishod.Sds.Voz.Roba.Select(x => x.Opis() + (x.Sds.Length > 0 ? " – stigao" : " – nedostaje"))));
            ishod.Provera.OpisPriloga = ishod.OpisPriloga;
            // v2.8.4 (8): nova verzija istog lista / skenirana i overena verzija već proverenog digitalnog lista
            if (PoslednjaPosiljka != null)
                try { global::Saobracaj.Agent.CimProvera.Dosije.Primeni(PoslednjaPosiljka, ishod.Provera, ishod.Engleski); }
                catch (Exception ex) { log?.Upozorenje("  dosije (verzije) nije primenjen: " + ex.Message); }
            // v2.8.1: CIT 7 – veza sa listom iz istog maila ili iz ranije obrađenih (stanje\listovi.json), izmene i provere (interno)
            try { ishod.Provera.Cit7 = Cit7Provera.Proveri(ishod.Provera, RanijiListovi?.Invoke(), referentniDatum, NaslovMaila, CekajuciCit7Izvor?.Invoke()); }
            catch (Exception ex) { log?.Upozorenje("  CIT 7 nije proveren: " + ex.Message); }
            // v2.9.0 (7a.3): broj kola u tovarnom listu i na spisku kola (i iz dosijea) – interna napomena u izveštaju
            try { NapomenaBrojaKola(ishod.Provera); }
            catch (Exception ex) { log?.Upozorenje("  napomena o broju kola nije dodata: " + ex.Message); }
            // v3.2 (0a/3): čitanje preko Claude API-ja – koje rubrike su pročitane preko API-ja, neslaganja i odbijena čitanja (interno)
            try { NapomeneApi(ishod.Provera); }
            catch (Exception ex) { log?.Upozorenje("  napomene API-ja nisu dodate: " + ex.Message); }
            // v3.8.0 (C3, S8): jedan red po (pravilo, rubrika, list, primalac) posle svih koraka – bez duplih i kontradiktornih redova
            try { Motor.Dedupliciraj(ishod.Provera); }
            catch (Exception ex) { log?.Upozorenje("  deduplikacija nalaza nije uradjena: " + ex.Message); }
            return ishod;
        }

        /// <summary>v3.8.4 (B): bezbednosni listovi za svaku RID robu voza (mail, nit, dosije); greška ne prekida obradu maila.</summary>
        private void ProveriSds(Ishod ishod)
        {
            try { ishod.Sds = SdsProvera.Proveri(ishod.Provera, pravila, Sds, MailDosijea, PoslednjaPosiljka?.Id, ishod.Engleski); }
            catch (Exception ex) { ishod.Sds = null; log?.Upozorenje("  SDS nije proveren: " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + ex.StackTrace); }
        }

        internal static bool ListPraznihKola(CimList c)
        {
            var nhm = (c.R24?.Tekst ?? "") + " " + string.Join(" ", (c.R24?.Stavke ?? new List<SifraTekst>()).Select(x => x.Sifra));
            if (System.Text.RegularExpressions.Regex.IsMatch(nhm, @"(?<!\d)992[12]")) return true;
            var robe = System.Text.RegularExpressions.Regex.Match(nhm, @"(?<!\d)\d{4}(?=\d{0,4}(?!\d))").Value;
            return Baza.PosaoIzDokumenata.PraznaKolaLista(c.Obrazac, robe, null, 0, (c.R21?.Tekst ?? "") + " " + (c.R21?.OpisRobe ?? "")).prazna;
        }

        /// <summary>
        /// v3.8.1 (N61, posao 5812): spisak čija kola imaju samo „taru“, a njen zbir je neto iz r25 tovarnog lista istog maila (± 0,1 %) i nije tara iz r25 –
        /// kolona je neto: vrednosti se prebacuju u neto, tara ostaje prazna. Bez upisane tare/bruta u r25 odlučuje samo zbir neta. Vraća opis izmena.
        /// </summary>
        internal static List<string> NetoUKoloniTare(List<Dokument> dokumenti)
        {
            var opis = new List<string>();
            bool Blizu(double a, double b) => a > 0 && b > 0 && Math.Abs(a - b) <= 0.001 * Math.Max(a, b);
            // code-review 3.8.1: list praznih kola (NHM 9921/9922, CUV bez robe, „prazna“ u r21) – jedini broj u r25 je tara, spisak se ne dira
            if (dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim).Any(c => ListPraznihKola(c))) return opis;
            var mase = dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim).Select(c => Citanje.CitanjeApi.MaseApi(c.R25?.Tekst ?? ""))
                .Where(m => m.n > 0).Select(m => (n: m.n.Value, t: m.t > 0 ? m.t : m.b > m.n ? m.b - m.n : null)).Distinct().ToList();
            if (mase.Count == 0) return opis;
            foreach (var s in dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak))
            {
                var kola = s.Kola.Where(k => k.TaraKg > 0).ToList();
                if (kola.Count < 2 || kola.Count < s.Kola.Count || s.Kola.Any(k => k.NetoKg > 0 || k.Prazna)) continue;
                var zbir = kola.Sum(k => k.TaraKg.Value);
                var m = mase.FirstOrDefault(x => Blizu(x.n, zbir) && !(x.t.HasValue && Math.Abs(x.t.Value - zbir) <= 0.005 * zbir));
                if (!(m.n > 0) || mase.Any(x => x.t.HasValue && Blizu(x.t.Value, zbir))) continue;
                foreach (var k in kola) { k.NetoKg = k.TaraKg; k.TaraKg = null; if (k.BrutoKg.HasValue && Math.Abs(k.BrutoKg.Value - k.NetoKg.Value) < 1) k.BrutoKg = null; k.Natovarena = true; }
                s.NetoKg = zbir; s.TaraKg = null; s.BrutoKg = kola.All(k => k.BrutoKg.HasValue) ? kola.Sum(k => k.BrutoKg) : null;
                if (s.UkupnoTaraKg.HasValue && Blizu(s.UkupnoTaraKg.Value, zbir)) { if (!(s.UkupnoNetoKg > 0)) s.UkupnoNetoKg = s.UkupnoTaraKg; s.UkupnoTaraKg = null; }
                opis.Add("spisak (" + kola.Count + " kola): kolona pročitana kao tara ima zbir " + (zbir / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " t = neto iz r25 – upisana kao neto, tara prazna");
            }
            return opis;
        }

        /// <summary>
        /// v3.2 (odluka 24.11., tačka 3): r25 iz API-ja sa pouzdanošću 0,50–0,80 i bruto = neto + tara prihvata se kada se neto i još jedna masa
        /// slažu sa zbirom spiska kola istog maila (do 0,5 %). Inače ostaje OCR (kandidat se samo beleži).
        /// </summary>
        internal static void PotvrdiApiKandidate(List<Dokument> dokumenti)
        {
            var spiskovi = dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak)
                .Select(s => (t: s.UkupnoTaraKg ?? s.TaraKg, n: s.UkupnoNetoKg ?? s.NetoKg, b: s.UkupnoBrutoKg ?? s.BrutoKg)).Where(x => x.n > 0).ToList();
            bool Blizu(double? a, double? b) => a > 0 && b > 0 && Math.Abs(a.Value - b.Value) <= 0.005 * Math.Max(a.Value, b.Value);
            foreach (var c in dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim))
            {
                var k = c.ApiKandidati?.FirstOrDefault(x => x.Rubrika == "25");
                if (k == null || c.ApiRubrike.Contains("25")) continue;
                var (t, n, b, _) = Citanje.CitanjeApi.MaseApi(k.Vrednost);
                var sp = spiskovi.FirstOrDefault(x => Blizu(x.n, n) && (Blizu(x.t, t) || Blizu(x.b, b)));
                if (sp.n == null)
                {
                    // v3.3.11 (T3, #157, UID 1375 / 1556): bez spiska – API od 0,60 uz tačnu invarijantu (±1 kg) i mase po kolima u granicama
                    int brojKola = Baza.PosaoIzDokumenata.KolaIzLista(c).Count;
                    if (brojKola == 0) brojKola = Baza.PosaoIzDokumenata.BrojKolaIzOpisa(c.R21?.Tekst ?? "") is int b21 && b21 > 0 ? b21 : Baza.PosaoIzDokumenata.BrojKolaIzOpisa(c.R18?.Tekst ?? "");
                    var (ok, razlog) = MaseApiPoInvarijanti(t, n, b, brojKola, k.Pouzdanost);
                    if (ok)
                    {
                        c.R25 = Citanje.CimParser.MasaIzTeksta(k.Vrednost, k.Pouzdanost);
                        c.ApiRubrike.Add("25");
                        c.ApiNapomene.Add("API r25 prihvaćen po pravilu invarijante (#157, str. " + k.Strana + ", pouzdanost " + k.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): " + razlog + " – proveriti.");
                        continue;
                    }
                    c.ApiNapomene.Add("API r25 „" + k.Vrednost.Replace("\n", " / ") + "“ (pouzdanost " + k.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") nije prihvaćen: nema potvrde spiskom kola (" + razlog + ") – zadržan OCR.");
                    continue;
                }
                c.R25 = Citanje.CimParser.MasaIzTeksta(k.Vrednost, k.Pouzdanost);
                c.ApiRubrike.Add("25");
                c.ApiNapomene.Add("API potvrđen (r25, str. " + k.Strana + ", pouzdanost " + k.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): bruto = neto + tara i spisak kola (neto " + (sp.n / 1000.0)?.ToString("0.000", CultureInfo.InvariantCulture) + " t).");
            }
        }

        /// <summary>
        /// v3.3.11 (T3, #157, odluka 12.12. – pragovi sigurnosti): mase r25 iz API-ja bez potvrde spiskom prihvataju se od pouzdanosti 0,60 kada je bruto = neto + tara
        /// tačno (±1 kg) i mase po kolima su u granicama (neto ≤ 92 t, tara 8–45 t; tara 0 samo za vozila na sopstvenim točkovima – #53 posle). Mase u kg.
        /// </summary>
        internal static (bool ok, string razlog) MaseApiPoInvarijanti(double? t, double? n, double? b, int brojKola, double pouzdanost)
        {
            if (pouzdanost < PragoviSigurnosti.MaseApiDonji) return (false, "pouzdanost " + pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " < " + PragoviSigurnosti.MaseApiDonji.ToString("0.00", CultureInfo.InvariantCulture));
            if (!(n > 0) || !(b > 0) || !t.HasValue || t < 0) return (false, "nisu pročitane sve tri mase");
            var raz = Math.Abs(b.Value - (n.Value + t.Value));
            if (raz > PragoviSigurnosti.MaseInvarijantaKg) return (false, "bruto ≠ neto + tara (razlika " + raz.ToString("0.###", CultureInfo.InvariantCulture) + " kg)");
            if (brojKola <= 0) return (false, "broj kola nepoznat – mase po kolima se ne mogu proveriti");
            double netoPoKolima = n.Value / 1000.0 / brojKola, taraPoKolima = t.Value / 1000.0 / brojKola;
            if (netoPoKolima > PragoviSigurnosti.MaxNetoPoKolimaT) return (false, "neto po kolima " + netoPoKolima.ToString("0.0", CultureInfo.InvariantCulture) + " t > " + PragoviSigurnosti.MaxNetoPoKolimaT + " t");
            if (t.Value > 0 && (taraPoKolima < PragoviSigurnosti.MinTaraPoKolimaT || taraPoKolima > PragoviSigurnosti.MaxTaraPoKolimaT))
                return (false, "tara po kolima " + taraPoKolima.ToString("0.0", CultureInfo.InvariantCulture) + " t van " + PragoviSigurnosti.MinTaraPoKolimaT + "–" + PragoviSigurnosti.MaxTaraPoKolimaT + " t");
            return (true, "bruto = neto + tara (±" + PragoviSigurnosti.MaseInvarijantaKg + " kg), " + brojKola + " kola, neto " + netoPoKolima.ToString("0.0", CultureInfo.InvariantCulture) + " t / tara "
                          + taraPoKolima.ToString("0.0", CultureInfo.InvariantCulture) + " t po kolima");
        }

        /// <summary>v3.2: interne napomene čitanja preko API-ja po listu (INFO-API) – nikad pošiljaocu.</summary>
        internal static void NapomeneApi(RezultatProvere r)
        {
            foreach (var l in r.Listovi.Where(x => x.Cim != null && x.Cim.ApiNapomene != null && x.Cim.ApiNapomene.Count > 0))
                for (int i = 0; i < l.Cim.ApiNapomene.Count; i++)
                {
                    var t = l.Cim.ApiNapomene[i];
                    if (l.Nalazi.Any(x => x.Pravilo == "INFO-API" && x.Tekst == t)) continue;
                    l.Nalazi.Add(new Nalaz { Pravilo = "INFO-API", Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t, Detalj = t, Kljuc = "INFO-API|" + l.Oznaka + "|" + i, SamoInterno = true, Primer = "" });
                }
        }

        /// <summary>
        /// v2.9.2 (3.2): nepročitan prilog može biti tovarni list – strana liči na CIM/CUV (natpisi rubrika na nepouzdanom skenu) ili naslov /
        /// tekst maila pominje CIM, CUV, tovarni list, teretnicu ili Frachtbrief. Inače nepročitan prilog ne traži internu poruku.
        /// </summary>
        /// <summary>
        /// v3.2.4 (F, odluka 26.11.): strana koja liči na obrazac CIM/CUV, a API je (≥ 0,90, opis vrste i citat sa strane) prepoznaje kao drugi dokument, nije
        /// nepročitana – osim kada naslov ili tekst maila pominje CIM/CUV/tovarni list/teretnicu ili je u mailu nađen tovarni list (strana može biti njegova
        /// kopija ili poleđina): tada ide na ručnu proveru kao i ranije, uz odluku API-ja u napomeni. Bez tovarnog lista u mailu ishod je „nema CIM/CUV“.
        /// </summary>
        internal static void ApiOdbaceneStrane(List<(string fajl, bool fajlImaList, ApiOdbacenaStrana s)> odbacene, List<Dokument> dokumenti, Ishod ishod, string naslov, string telo, Log log)
        {
            if (odbacene.Count == 0) return;
            // v3.3.14 (D8, N14 – UID 3711 / 3726 CD Cargo „Permission No 054/26“, API 0,97 „permission letter“): dozvola (prevoza, za vanredne pošiljke,
            // za blok voz) nije tovarni list ni kada naslov maila pominje CIM – tip „dozvola“, bez ručne provere (R-L465)
            foreach (var x in odbacene.Where(x => JeDozvola(x.s)).ToList())
            {
                var t = System.IO.Path.GetFileName(x.fajl.Split('/').Last()) + " str. " + x.s.Strana + ": dozvola – " + x.s.Opis();
                ishod.ApiOdbacene.Add(t);
                log?.Info("  " + t + " – dozvola, ne računa se kao nepročitana strana (bez ručne provere)");
                odbacene.Remove(x);
            }
            if (odbacene.Count == 0) return;
            var imaList = dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip));
            var pominje = PominjeCim.IsMatch((naslov ?? "") + " " + (telo ?? ""));
            // v3.5.0 (D3.1): ručna provera nikad samo zbog naslova – kada u mailu nema tovarnog lista, a klasifikator (sadržaj + API ≥ 0,90) je siguran
            // da strana nije tovarni list (faktura, carinski, dozvola, ugovor…), strana se ne vraća na ručnu proveru samo zato što naslov pominje CIM
            // v3.5.0 (R-L566, M8 – „50.500 KG GYÁRTÓMŰVI.pdf“ uz CIM u mailu): i kada je u mailu tovarni list – strana koju API (≥ 0,90) opisuje kao drugi
            // dokument (izjava proizvođača, sertifikat, faktura…), a klasifikator je siguran, nije kopija ni poleđina lista
            //   (i bez sigurne klase: API ≥ 0,95 opisuje vrstu koja nije list – izjava proizvođača štampana na obrascu sličnom CIT-u)
            if (imaList || pominje)
                foreach (var x in odbacene.Where(x => ((x.s.KlasaSigurna && x.s.Pouzdanost >= 0.90)
                                                       || (x.s.Pouzdanost >= 0.95 && Citanje.Klasifikator.NisuList.Contains(Citanje.Klasifikator.KlasaApiVrste(x.s.Vrsta))
                                                           // A4 važi „uz CIM“: bez lista u mailu (samo naslov pominje CIM) carinska strana može biti sam CIM kao tranzitni dokument
                                                           && (imaList || Citanje.Klasifikator.KlasaApiVrste(x.s.Vrsta) != Citanje.Klasifikator.Carinski)))
                                                      // uz list u mailu carinska/tranzitna strana ostaje ručna provera (CIM kao tranzitni dokument – 3.2.4 F) – osim kada je API siguran
                                                      // (v3.6.0 A4, odluka korisnika: carinska strana uz CIM – EX A, T1 – sa API ≥ 0,95 ne ide na ručnu proveru; klasa JCI/T1 je pouzdana)
                                                      && !(imaList && x.s.Pouzdanost < 0.95 && (x.s.Klasa == Citanje.Klasifikator.Carinski || Citanje.Klasifikator.KlasaApiVrste(x.s.Vrsta) == Citanje.Klasifikator.Carinski))).ToList())
                {
                    var t = System.IO.Path.GetFileName(x.fajl.Split('/').Last()) + " str. " + x.s.Strana + ": " + x.s.Opis() + "; klasifikator: " + x.s.Klasa;
                    ishod.ApiOdbacene.Add(t);
                    log?.Info("  " + t + " – klasifikator siguran (nije tovarni list), naslov maila sam ne traži ručnu proveru");
                    odbacene.Remove(x);
                }
            if (odbacene.Count == 0) return;
            if (imaList || pominje)
            {
                var razlog = pominje ? "naslov ili tekst maila pominje CIM/CUV/tovarni list" : "u mailu je tovarni list – strana može biti njegova kopija ili poleđina";
                foreach (var g in odbacene.Where(x => !x.fajlImaList).GroupBy(x => x.fajl))
                    ishod.NisuProcitani.Add(g.Key + ": " + g.Count() + " str. nije pročitano (" + string.Join("; ", g.Select(x => x.s.Napomena + " (" + x.s.Opis() + "; ručna provera ostaje: " + razlog + ")")) + ")");
                log?.Info("  API odbacio " + odbacene.Count + " str. kao ne-tovarni list, ali ručna provera ostaje (" + razlog + ")");
                return;
            }
            foreach (var x in odbacene)
            {
                var t = System.IO.Path.GetFileName(x.fajl.Split('/').Last()) + " str. " + x.s.Strana + ": " + x.s.Opis();
                ishod.ApiOdbacene.Add(t);
                log?.Info("  " + t + " – ne računa se kao nepročitana strana");
            }
        }

        /// <summary>v3.3.14 (D8, R-L465): API (≥ 0,90) opisuje stranu kao dozvolu (višejezično: permission, permit, authorisation, Genehmigung, Bewilligung,
        /// povolení, zezwolenie, engedély, autorizzazione, dozvola, odobrenje) – nije tovarni list.</summary>
        internal static bool JeDozvola(ApiOdbacenaStrana s) =>
            s != null && s.Pouzdanost >= 0.90 && Regex.IsMatch(s.Vrsta ?? "",   // code-review 3.3.14: samo vrsta strane – citat (broj odobrenja na poleđini CIM-a) nije dozvola
               
                @"(?i)\b(?:permission|permit|authori[sz]ation|genehmigung|bewilligung|erlaubnis|povolen[íi]|zezwoleni[ea]|enged[ée]ly|autorizzazione|autorisation|dozvol[aeui]|odobrenj[ea]|consent|zustimmung|souhlas|saglasnost)\b");

        internal static bool MozdaCim(Ishod ishod, string naslov, string telo)
        {
            if (ishod.NisuProcitani.Any(x => x.IndexOf("liči na CIM", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("liči na obrazac CIM", StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            if (ishod.Neprepoznati.Concat(ishod.NisuProcitani).Any(x => PominjeCim.IsMatch(System.IO.Path.GetFileName((x ?? "").Split(':')[0])))) return true;
            // registar R-L126 (UID 1451 „Dokumentacija za predaju ID 1738“: CIM na fotografiji nepročitan, uz K-200/KOL-65 – mail bez ručne provere): nepročitana
            // fotografija/sken uz naslov KP pripreme („Dokumentacija za predaju“, „Zaduženje ID“) ili uz spisak kola istog maila može biti tovarni list
            var slika = ishod.NisaPouzdanost.Concat(ishod.NisuProcitani).Concat(ishod.Neprepoznati).Any(x => Regex.IsMatch(x ?? "", @"(?i)\.(?:jpe?g|png|heic|bmp|tiff?|gif)\b"));
            // v3.3.6 (Q5, UID 2393/2394 „Zaduženje ID 1779 ABEU …“ – TAD, CMR/dostavnica, faktura, izvozna deklaracija bez CIM-a): strane niske pouzdanosti u
            // fajlu koji je već razvrstan kao carinski/CMR/faktura (bez tovarnog lista) nisu znak CIM-a – isti obrazac, isti ishod
            var nesigurniBezPoznatih = ishod.NisaPouzdanost.Where(x => !FajlSamoPrateci(ishod, x)).ToList();
            if ((slika || nesigurniBezPoznatih.Count > 0) && Regex.IsMatch(naslov ?? "", @"(?i)\b(?:dokumentacij\w*\s+za\s+predaju|dokumenatcij\w*\s+za\s+predaju|zadu[žz]enj\w*)\b")) return true;
            if (slika && (ishod.Provera?.Dokumenti.Any(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Any(s => s.Kola.Count > 0)) ?? false)) return true;
            return PominjeCim.IsMatch((naslov ?? "") + " " + (telo ?? ""));
        }

        /// <summary>v3.3.6 (Q5): prateći dokumenti (carinski, CMR/dostavnica, faktura) – njihove nesigurne strane nisu znak tovarnog lista.</summary>
        private static readonly HashSet<string> PrateciTipovi = new HashSet<string>
            { TipDokumenta.Cmr, TipDokumenta.TranzitnaDeklaracija, TipDokumenta.IzvoznaDeklaracija, TipDokumenta.Faktura, TipDokumenta.TabelaMrn };

        /// <summary>v3.3.6 (Q5): fajl iz zapisa „ime.pdf: str. …“ ima bar jedan prateći dokument, a nijedan tovarni list ni spisak kola.</summary>
        internal static bool FajlSamoPrateci(Ishod ishod, string zapis)
        {
            var i = (zapis ?? "").IndexOf(": ", StringComparison.Ordinal);
            if (i <= 0 || ishod.Provera == null) return false;
            var fajl = zapis.Substring(0, i);
            var dok = ishod.Provera.Dokumenti.Where(d => !d.IzDosijea && string.Equals(d.Fajl, fajl, StringComparison.OrdinalIgnoreCase)).ToList();
            return dok.Any(d => PrateciTipovi.Contains(d.Tip)) && !dok.Any(d => TipDokumenta.JeTovarniList(d.Tip) || d.Tip == TipDokumenta.SpisakKola);
        }

        private static readonly Regex PominjeCim = new Regex(@"(?i)(?<![\p{L}])(cim|cuv|tovarn\p{L}*\s+list\p{L}*|teretnic\p{L}*|frachtbrief\p{L}*|consignment\s+note|wagon\s+note|lettre\s+de\s+voiture|товарн\p{L}*\s+лист\p{L}*|теретниц\p{L}*)(?![\p{L}])", RegexOptions.Compiled);

        /// <summary>
        /// v2.9.0 (7a.3): kada se broj kola u r21 (ili r18) razlikuje od broja kola na spisku kola istog maila / dosijea, u izveštaj ide
        /// interna napomena „Broj kola u r21 (26) ne odgovara spisku kola (28).“ (samo kada su svi spiskovi istog broja kola).
        /// </summary>
        internal static void NapomenaBrojaKola(RezultatProvere r)
        {
            var spiskovi = r.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).Where(s => s.Kola.Count > 0)
                .Select(s => s.Kola.Select(k => k.Broj).Distinct().Count()).Distinct().ToList();
            if (spiskovi.Count != 1) return;
            var naSpisku = spiskovi[0];
            foreach (var l in r.Listovi.Where(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac)))
            {
                var (rub, n) = Provere.BrojKolaUTekstu(l.Cim.R21?.Tekst) is int a && a > 0 ? ("21", a) : ("18", Provere.BrojKolaUTekstu(l.Cim.R18?.Tekst));
                if (n <= 0 || n == naSpisku || l.Nalazi.Any(x => x.Pravilo == "INFO-KOLA")) continue;
                var t = "Broj kola u r" + rub + " (" + n + ") ne odgovara spisku kola (" + naSpisku + ").";
                l.Nalazi.Add(new Nalaz { Pravilo = "INFO-KOLA", Rubrika = rub, Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t, Detalj = t, Kljuc = "INFO-KOLA|" + l.Oznaka, SamoInterno = true, Primer = "proverite broj kola u tovarnom listu i na spisku kola" });
            }
        }

        /// <summary>v2.8.4 (8): dosije pošiljaka (stanje\posiljke.json) i podaci o mailu; null = bez dosijea.</summary>
        public Dosije Dosije;
        /// <summary>v3.8.4 (B): RID vozovi i njihovi SDS-ovi (stanje\sds.json); null = bez istorije.</summary>
        public SdsStanje Sds;
        public MailZaDosije MailDosijea;
        /// <summary>Pošiljka sa kojom je poslednji mail povezan (null = nova pošiljka) i razlog veze.</summary>
        public Dosije.Posiljka PoslednjaPosiljka;
        public string RazlogVeze;

        /// <summary>Zapis poslednjeg maila u dosije (posle odluke o odgovoru) i čuvanje stanja.</summary>
        public void ZapamtiUDosije(RezultatProvere r)
        {
            if (Dosije == null || MailDosijea == null || r == null) return;
            Dosije.Zapamti(PoslednjaPosiljka, MailDosijea, r.Dokumenti.Where(d => !d.IzDosijea).ToList(), r);
            Dosije.Sacuvaj();
        }

        /// <summary>v3.3.0 (G): domaći tovarni list K501 iz Excel-a (tekstualni okviri); null kada nije K501.</summary>
        internal Dokument K501IzExcela(Prilog f)
        {
            var bl = K501Citac.OkviriExcela(f.Sadrzaj);
            if (bl.Count < 3 || K501Citac.Znaci(f.Naziv, bl) is null) return null;
            var c = K501Citac.Procitaj(bl, f.Naziv, out var opis);
            if (c == null) return null;
            log?.Info("    K501 (Excel, tekstualni okviri): " + string.Join("; ", opis));
            return new Dokument { Tip = TipDokumenta.Cim, Fajl = f.Naziv, Strane = { 1 }, Cim = { c }, Izvor = "excel", Opis = "domaći tovarni list K501 (Excel obrazac)" };
        }

        /// <summary>v2.8.1: ranije obrađeni tovarni listovi (za CIT 7 bez lista u istom mailu); null = nema istorije.</summary>
        public Func<List<ZapisLista>> RanijiListovi;
        /// <summary>v3.3.0 (B3): CIT 7 koji čekaju svoj tovarni list (stanje\cit7_cekaju.json); null = nema.</summary>
        public Func<List<CekajuciCit7>> CekajuciCit7Izvor;
        /// <summary>Naslov maila koji se obrađuje (za istoriju listova).</summary>
        public string NaslovMaila;
        /// <summary>v3.2.4 (F): telo maila (bez priloga) – da li mail pominje CIM/CUV kada je API odbacio stranu.</summary>
        public string TeloMaila;

        private static readonly Regex ImeTovarnog = new Regex(@"(^|[^a-z])(cim|cuv|smgs)([^a-z]|$)|frachtbrief|wagenbrief|tovarni|consignment|nakladni|lettre", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Word prilog bez tabele obrasca: pretvara se u PDF (Syncfusion) i čita istim putem kao PDF (klasifikacija strana, šablon,
        /// vrednosti iz tekstualnog sloja). Neuspelo pretvaranje, ili ime koje liči na tovarni list a obrazac nije prepoznat → ručna
        /// provera (nikad „nema tovarnog lista“ pošiljaocu). Log: pretvoren, trajanje, broj strana i vrsta svake strane.
        /// </summary>
        /// <summary>v3.3.2 (H4): najviše minuta čitanja priloga po mailu (posle toga INTERNO „obrada prekinuta – ručna provera“).</summary>
        public double MaxMinutaPoMailu = 20;

        /// <summary>v3.3.2 (H3): fotografija (JPG/PNG/HEIC…), ne PDF sken.</summary>
        /// <summary>v3.8.4 (C8): prilog iz poruke priložene mailu („… .eml/slika.jpg“, „… .msg/slika.jpg“).</summary>
        private static readonly Regex UPorucI = new Regex(@"(?i)^.*\.(?:eml|msg)/");

        /// <summary>
        /// v3.8.4 (C8): fotografija iz priložene poruke ne ide na OCR kada je API vidi kao fotografiju, fakturu ili carinski dokument (0,80 i više).
        /// List, spisak, K-200 i fotografija bez odgovora API-ja se čitaju kao i ranije. Posle prvih 6 iste poruke ostale se preskaču samo ako su svih 6 fotografije.
        /// </summary>
        internal static bool SamoRazvrstana(IList<string> vrste, bool poslednjaPitana)
        {
            if (!poslednjaPitana) return vrste.Count > 0 && vrste.All(v => v == Citanje.Klasifikator.Slika);
            var v0 = vrste[vrste.Count - 1];
            return v0 == Citanje.Klasifikator.Slika || v0 == Citanje.Klasifikator.Faktura || v0 == Citanje.Klasifikator.Carinski;
        }

        internal static bool JeFotografija(Prilog f) => Regex.IsMatch(f?.Naziv ?? "", @"(?i)\.(jpe?g|png|heic|bmp|gif|webp)$");

        private void ProcitajWord(Prilog f, List<Dokument> dokumenti, Ishod ishod)
        {
            var pdf = WordUPdf.Pretvori(f, out var razlog, out var trajanje);
            if (pdf == null)
            {
                if (WordUPdf.NedostajaoKljuc && !WordUPdf.KljucUcitan) log?.Greska("  prilog " + f.Naziv + " (Word): " + razlog);
                else log?.Upozorenje("  prilog " + f.Naziv + " (Word): " + razlog);
                ishod.NisuProcitani.Add(f.Naziv + ": " + razlog);
                return;
            }
            // v3.5.0 (D3.2): .doc koji DocIO ne otvara – pročitan rezervnim putem (tekst iz binarnog fajla)
            if (WordUPdf.RezervniPut is string rp) log?.Upozorenje("  prilog " + f.Naziv + " (Word): " + rp);
            var pp = new Prilog { Naziv = f.Naziv, Sadrzaj = pdf, Vrsta = VrstaPriloga.Pdf, MediaType = "application/pdf", IzWorda = true };
            var r = citac.Procitaj(pp);
            foreach (var d in r.Dokumenti) { d.Fajl = f.Naziv; d.Izvor = "word"; }
            dokumenti.AddRange(r.Dokumenti);
            var strana = r.StraneOpis.Count > 0 ? r.StraneOpis.Count : r.Dokumenti.SelectMany(d => d.Strane).DefaultIfEmpty(0).Max();
            log?.Info("  prilog " + f.Naziv + " (Word): pretvoren u PDF za " + (int)trajanje.TotalMilliseconds + " ms, strana " + strana + " – " + VrstePoStranama(r.Dokumenti)
                      + (r.NeprocitaneStrane > 0 ? ", nepročitano str.: " + r.NeprocitaneStrane : ""));
            if (r.StraneOpis.Count > 0) log?.Info("    strane: " + string.Join(" | ", r.StraneOpis));
            // v3.6.0 (R-L609, UID 1021 „CIM 6&6 … .docx“): ime fajla ne traži ručnu proveru kada su sve strane prepoznate kao odobrenje po CIM čl. 6 § 6 (LokalniCitac.OdobrenjeCimClan6)
            var samoOdobrenje = r.NeprocitaneStrane == 0 && r.StraneOpis.Count > 0 && r.StraneOpis.All(x => x.Contains("odobrenje prevoza jednim tovarnim listom"));
            if (!r.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)) && (r.NeprocitaneStrane > 0 || !samoOdobrenje && ImeTovarnog.IsMatch(System.IO.Path.GetFileNameWithoutExtension(f.Naziv) ?? "")))
            {
                var zasto = "Word prilog je pretvoren u PDF, ali obrazac tovarnog lista nije prepoznat" + (r.NeprocitaneStrane > 0 ? " (nepročitano strana: " + r.NeprocitaneStrane + ")" : " (ime fajla liči na tovarni list)") + " – potrebna je ručna provera";
                log?.Upozorenje("  prilog " + f.Naziv + ": " + zasto);
                ishod.NisuProcitani.Add(f.Naziv + ": " + zasto);
                if (!ishod.Neprepoznati.Contains(f.Naziv)) ishod.Neprepoznati.Add(f.Naziv);
            }
        }

        /// <summary>
        /// Isti tovarni list i kao PDF i kao Excel/Word (ista identifikacija r62 ili isto mesto i datum r29): proverava se jednom.
        /// Prednost ima PDF ako je potpisan ili pečatiran (sken, potpis u r1, pročitana r58a), inače tabela (pouzdano čitanje).
        /// </summary>
        internal static void IstiListDvaput(List<Dokument> dokumenti, Log log)
        {
            string Kljuc(CimList c) => Regex.Replace((c.R62.Zemlja ?? "") + (c.R62.Stanica ?? "") + (c.R62.Preduzece ?? "") + (c.R62.Broj ?? ""), @"\W", "").ToUpperInvariant() is var k && k.Length >= 8
                ? k : Regex.Replace((c.R29.Mesto ?? "") + (c.R29.Datum ?? ""), @"\W", "").ToUpperInvariant();
            var tabele = dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip) && (d.Izvor == "excel" || d.Izvor == "word") && d.Cim.Count == 1 && string.IsNullOrEmpty(d.Cim[0].NeprepoznatObrazac)).ToList();
            foreach (var t in tabele)
            {
                var kt = Kljuc(t.Cim[0]);
                if (kt.Length < 6) continue;
                var pdf = dokumenti.FirstOrDefault(d => d != t && TipDokumenta.JeTovarniList(d.Tip) && d.Izvor != "excel" && d.Izvor != "word" && d.Cim.Any(c => string.IsNullOrEmpty(c.NeprepoznatObrazac) && Kljuc(c) == kt));
                if (pdf == null) continue;
                var c0 = pdf.Cim.First(c => Kljuc(c) == kt);
                var potpisan = pdf.Izvor == "ocr" || c0.R1.Potpis || c0.R58a.Popunjena;
                var izbacen = potpisan ? t : pdf;
                var ostaje = potpisan ? pdf : t;
                ostaje.Opis += "; isti list je i u " + System.IO.Path.GetFileName(izbacen.Fajl) + " – proveren je " + System.IO.Path.GetFileName(ostaje.Fajl) + (potpisan ? " (potpisan/pečatiran PDF)" : " (čitanje iz ćelija)");
                if (izbacen.Cim.Count <= 1) { izbacen.Tip = TipDokumenta.Ostalo; izbacen.Opis = "isti tovarni list kao " + System.IO.Path.GetFileName(ostaje.Fajl) + " (proverava se jednom)"; izbacen.Cim.Clear(); }
                else izbacen.Cim.Remove(izbacen.Cim.First(c => Kljuc(c) == kt));
                log?.Info("  isti tovarni list u " + izbacen.Fajl + " i " + ostaje.Fajl + " – proverava se " + ostaje.Fajl);
            }
        }

        /// <summary>Kako je prilog klasifikovan, za izveštaj: „tovarni list CIM“, „spisak kola“, „izveštaj o sastavu voza (ne proverava se)“…</summary>
        internal static string OpisPriloga(Prilog f, List<Dokument> docs, bool neprepoznat)
        {
            if (neprepoznat || docs.Count == 0) return "nije prepoznat";
            var ime = (f.Naziv ?? "").ToLowerInvariant();
            string Naziv(Dokument d)
            {
                switch (d.Tip)
                {
                    case TipDokumenta.Cim: case TipDokumenta.Cuv:
                        if (d.Cim.Count == 0) return d.Opis;
                        var c = d.Cim[0];
                        if (!string.IsNullOrEmpty(c.NeprepoznatObrazac)) return "tovarni list " + (d.Tip == TipDokumenta.Cuv ? "CUV" : "CIM") + " (obrazac nije automatski prepoznat – ručna provera)";
                        return "tovarni list " + (d.Tip == TipDokumenta.Cuv ? "CUV" : "CIM") + (d.Cim.Count > 1 ? " (" + d.Cim.Count + " lista)" : "") + (d.Izvor == "excel" ? " (Excel)" : d.Izvor == "word" ? " (Word)" : "");
                    case TipDokumenta.SpisakKola:
                        return Regex.IsMatch(ime, @"train ?list|load ?list|ladeliste") || d.Spisak.Any(s => s.Kola.Count > 0 && s.Kola.All(k => k.Uti.Count > 0) && Regex.IsMatch(ime, "train|load"))
                            ? "spisak tovarnih jedinica" : "spisak kola";
                    case TipDokumenta.SastavVoza: return "izveštaj o sastavu voza (ne proverava se)";
                    case TipDokumenta.Cmr: return "CMR – drumski tovarni list (ne proverava se, bez posla)";
                    case TipDokumenta.Sds: return d.Opis;
                    case TipDokumenta.ZahtevOm: return "zahtev za OM broj (nije spisak kola, ne proverava se)";
                    case TipDokumenta.Uputstvo: return "uputstvo za prevoz (ne proverava se, bez posla)";
                    case TipDokumenta.SpisakJedinica: return "spisak tovarnih jedinica";
                    case TipDokumenta.Cit7: return "CIT 7 – naknadni zahtev (interni izveštaj)";
                    case TipDokumenta.DodatniList: return "dodatni list";
                    case TipDokumenta.IzvoznaDeklaracija: return "izvozna deklaracija";
                    case TipDokumenta.TranzitnaDeklaracija: return "tranzitna deklaracija";
                    case TipDokumenta.DrugaCarinska: return "carinski dokument";
                    case TipDokumenta.Eur1: return "EUR.1";
                    case TipDokumenta.UverenjeOPoreklu: return "uverenje o poreklu";
                    case TipDokumenta.Sertifikat: return "sertifikat";
                    case TipDokumenta.Faktura: return "faktura";
                    case TipDokumenta.TabelaMrn: return "tabela MRN";
                    case TipDokumenta.DozvolaOtpad: return "dozvola za otpad";
                    case TipDokumenta.AnnexVii: return "dokument o kretanju otpada (Annex VII)";
                    case TipDokumenta.IzvestajRadioloski: return "izveštaj o radiološkoj kontroli";
                    case TipDokumenta.Poledjina: return "poleđina lista";
                    case TipDokumenta.Najava: return "najava voza (ne proverava se)";
                    case TipDokumenta.Interni: return "interni obrazac KP";
                    case TipDokumenta.Ugovor: return "ugovor";
                    case TipDokumenta.Ponuda: return "ponuda";
                    default: return string.IsNullOrEmpty(d.Opis) || !d.Opis.StartsWith("isti tovarni list") ? "ostalo (ne proverava se)" : d.Opis;
                }
            }
            var nazivi = docs.Select(Naziv).Distinct().ToList();
            // „ostalo“ uz prepoznate dokumente iz istog PDF-a se ne navodi posebno
            if (nazivi.Count > 1) nazivi.Remove("ostalo (ne proverava se)");
            return string.Join(", ", nazivi);
        }

        /// <summary>Vrsta dokumenta po stranama za log, npr. "str.1 izvozna_deklaracija, str.5-6 tranzitna_deklaracija, str.7 cim, str.8 spisak_kola".</summary>
        internal static string VrstePoStranama(IEnumerable<Dokument> docs)
        {
            var d = docs.ToList();
            if (d.Count == 0) return "bez prepoznatih dokumenata";
            return string.Join(", ", d.Select(x => (x.Strane.Count == 0 ? "" : "str." + (x.Strane.Count == 1 ? x.Strane[0].ToString() : x.Strane.Min() + "-" + x.Strane.Max()) + " ")
                + x.Tip + (x.Tip == TipDokumenta.Cim || x.Tip == TipDokumenta.Cuv ? "(" + (x.Cim.FirstOrDefault()?.Sablon is string s && s.Length > 0 ? s : "?") + ")" : "")));
        }

        private static readonly string[] SrpskiDomeni = { "rs", "ba", "me", "hr", "si" };

        /// <summary>
        /// v2.8: jezik izveštaja po POŠILJAOCU, ne po (citiranom) tekstu maila: interni domen (@kprevoz.co.rs) uvek srpski;
        /// spoljni po vršnom domenu – .rs, .ba, .me, .hr, .si srpski, ostali engleski. Vraća true za engleski.
        /// </summary>
        public static bool EngleskiZaPosiljaoca(string adresa, Func<string, bool> jeInterni) => EngleskiZaPosiljaoca(adresa, jeInterni, null, null);

        /// <summary>
        /// v2.8.1: opšti mail domeni (gmail.com, yahoo.com, outlook.com, hotmail.com, live.com, icloud.com…) ne govore ništa o
        /// jeziku – jezik se određuje po tekstu koji je pošiljalac SAM napisao (naslov i telo bez citiranog dela i potpisa):
        /// srpska slova (č, ć, š, ž, đ, ćirilica) ili srpske reči („poštovani“, „pozdrav“, „vagon“, „tovarni“, „izvoz“) → srpski.
        /// </summary>
        public static bool EngleskiZaPosiljaoca(string adresa, Func<string, bool> jeInterni, string naslov, string telo)
        {
            if (string.IsNullOrWhiteSpace(adresa)) return false;
            if (jeInterni != null && jeInterni(adresa)) return false;
            var domen = adresa.Substring(adresa.LastIndexOf('@') + 1).Trim().TrimEnd('>', '.').ToLowerInvariant();
            var tld = domen.Substring(domen.LastIndexOf('.') + 1);
            if (SrpskiDomeni.Contains(tld)) return false;
            if (JeOpstiDomen(domen)) return !JeSrpskiTekst(TekstPosiljaoca(naslov, telo));
            return true;
        }

        private static readonly Regex OpstiDomen = new Regex(@"^(gmail|googlemail|yahoo|ymail|rocketmail|outlook|hotmail|live|msn|icloud|me|mac|aol|gmx|web|mail|email|proton|protonmail|pm|zoho|yandex|inbox|t-online|freemail|seznam|libero|virgilio|orange|wanadoo|free)\.[a-z.]{2,6}$", RegexOptions.Compiled);

        /// <summary>Opšti (besplatni) mail domen – ne pripada firmi i ne govori ništa o jeziku pošiljaoca.</summary>
        public static bool JeOpstiDomen(string domen) => OpstiDomen.IsMatch((domen ?? "").Trim().ToLowerInvariant());

        private static readonly Regex Citat = new Regex(
            @"^\s*(-{2,}\s*(original message|forwarded message|izvorna poruka|originalna poruka|prosle[dđ]ena poruka|urspr[uü]ngliche nachricht|weitergeleitete nachricht|message d'origine)"
            + @"|_{5,}"
            + @"|(from|od|šalje|salje|von|de|sent|poslato|gesendet|envoy[eé])\s*:\s*\S"
            + @"|on .{4,120}wrote:|dana .{4,120}(je )?napisa[oela]|am .{4,120}schrieb|le .{4,120}a [eé]crit)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Pozdrav = new Regex(
            @"^\s*(s po[sš]tovanjem|srda[cč]an pozdrav|srda[cč]no|pozdrav|pozdravi|lp|best regards|kind regards|regards|best wishes|mit freundlichen gr[uü](ß|ss)en|freundliche gr[uü](ß|ss)e|viele gr[uü](ß|ss)e|lg|cordialement|[uü]dv[oö]zlettel|pozdrawiam|s pozdravom)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Tekst koji je pošiljalac sam napisao: naslov (bez RE:/FW:) i telo do citiranog dela („From:“, „-----Original Message-----“,
        /// „On … wrote:“, redovi sa „&gt;“) i bez potpisa (posle „-- “ ili posle reda sa pozdravom).
        /// </summary>
        public static string TekstPosiljaoca(string naslov, string telo)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Regex.Replace(naslov ?? "", @"^\s*((re|fw|fwd|aw|wg|tr|odg|sv)\s*:\s*)+", "", RegexOptions.IgnoreCase));
            foreach (var red0 in (telo ?? "").Replace("\r", "").Split('\n'))
            {
                var red = red0.TrimEnd();
                if (Citat.IsMatch(red) || Regex.IsMatch(red, @"^--\s*$")) break;
                if (red.TrimStart().StartsWith(">")) continue;
                sb.AppendLine(red);
                // v3.2.7 (B5, UID 1422 „S pozdravom | Srdačan pozdrav | Best regards“): i dvojezična / trojezična linija pozdrava (do 60 znakova)
                if (red.Trim().Length <= 60 && Pozdrav.IsMatch(red)) break;
            }
            return sb.ToString();
        }

        private static readonly string[] SrpskeReci =
        {
            "postovani", "postovana", "pozdrav", "pozdravi", "pozdravom", "srdacan", "srdacno", "molim", "molimo", "hvala", "prilogu", "prilog",
            "dostavljam", "dostavljamo", "saljem", "saljemo", "vagon", "vagona", "vagoni", "vagone", "tovarni", "tovarnog", "tovarne", "tovarnih",
            "izvoz", "uvoz", "kola", "voz", "voza", "vozu", "carina", "carinjenje", "otprema", "isporuka", "dokumentacija", "dokumentaciju",
            "dokumenta", "spisak", "lp", "danas", "sutra", "ispravka", "ispravljen", "ispravljeni",
        };

        /// <summary>Tekst je na srpskom (i srodnim jezicima regiona): srpska slova ili ćirilica, ili bar jedna srpska reč.</summary>
        public static bool JeSrpskiTekst(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return false;
            if (Regex.IsMatch(tekst, @"[Ѐ-ӿ]")) return true;
            // č/š/ž postoje i u češkom, slovačkom, poljskom – ali tada ima i slova kojih u srpskom nema (ř, ě, ů, ľ, ą, ł, ő…)
            var tudja = Regex.IsMatch(tekst, "[řěůľťďňôäąęłńśźżőűșțăŘĚŮĽŤĎŇÔÄĄĘŁŃŚŹŻŐŰȘȚĂ]");
            if (!tudja && Regex.IsMatch(tekst, "[čćšžđČĆŠŽĐ]")) return true;
            var t = " " + PraviloKp.Normalizuj(tekst) + " ";
            return SrpskeReci.Any(r => Regex.IsMatch(t, @"(?<![a-z0-9])" + r + @"(?![a-z0-9])"));
        }

        /// <summary>Engleski odgovor ako je mail pošiljaoca na nemačkom ili engleskom (prosta procena po rečima).</summary>
        public static bool JeEngleskiIliNemacki(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return false;
            var t = " " + PraviloKp.Normalizuj(tekst) + " ";
            int Broj(params string[] reci) => reci.Sum(r => Regex.Matches(t, " " + r + " ").Count);
            var sr = Broj("postovani", "pozdrav", "pozdravom", "molim", "molimo", "tovarni", "prilogu", "hvala", "srdacan", "srdacno", "lp", "dostavljam", "saljem", "voz", "kola")
                     + Regex.Matches(tekst, "[čćšžđČĆŠŽĐ]").Count / 3;
            var en = Broj("dear", "please", "attached", "regards", "kind", "thank", "thanks", "find", "the", "and", "best",
                          "sehr", "geehrte", "anbei", "freundlichen", "grussen", "bitte", "danke", "und", "die", "der");
            return en > sr && en >= 2;
        }
    }
}
