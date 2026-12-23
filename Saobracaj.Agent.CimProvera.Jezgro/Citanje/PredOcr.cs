using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.8.1 (N64, odluka A1 – UID 4466: 16 TCDD listova redom ~870 s): paralelni OCR strana sa 2 radnika – pomoćna nit (svoja Tesseract
    /// mašina) i glavni tok, koji dok čeka stranu u radu čita sledeću slobodnu. Ishod je isti kao redom (R6): glavni tok i dalje ide stranu po stranu i
    /// donosi sve odluke (brzo čitanje, kopije, carinske strane, keš); odavde uzima samo rezultat OCR-a TAČNO istih bajtova slike i istog dpi-ja, umesto
    /// da ga sam računa. Strana koju niko nije pročitao unapred, ili na kojoj je OCR pao, čita se kao do sada.
    /// </summary>
    internal sealed class PredOcr : IDisposable
    {
        /// <summary>OCR jedne slike (mašina radnika koji poziva).</summary>
        internal delegate List<Rec> Citanje(byte[] slika, int dpi, out string napomena, out int ugao);
        /// <summary>Čitanje jedne strane unapred: za svaku sliku koja će biti potrebna poziva <see cref="Uradi"/>.</summary>
        internal delegate void Strana(PredOcr p, int strana, Citanje ocr);

        /// <summary>Prilog koji pomoćna nit čita unapred (otvara ga ona, svoj PdfDocument).</summary>
        internal sealed class Prilog { public string Id; public int Poslednja; public Strana Rad; public IDisposable Resurs; }

        private sealed class Rezultat { public List<Rec> Reci; public string Napomena; public int Ugao; }
        private enum Stanje { URadu, Gotova }
        private sealed class Deo
        {
            public string Id; public int Poslednja, Tekuca; public Strana Rad; public IDisposable Resurs; public bool? Prva; public bool Napusten;
            public readonly Dictionary<int, Stanje> Strane = new Dictionary<int, Stanje>();
        }

        private readonly object brava = new object();
        private readonly Dictionary<string, Rezultat> rezultati = new Dictionary<string, Rezultat>(StringComparer.Ordinal);
        private readonly List<Deo> delovi = new List<Deo>();
        private readonly Citanje ocrGlavni;
        private readonly Func<bool> stani, pauza;
        private readonly Func<ICollection<string>, Prilog> sledeci;
        private readonly Thread nit;
        private Deo tekuci;
        private Strana radGlavni;
        private bool kraj;

        /// <summary>Broj slika koje je glavni tok uzeo gotove (log, test).</summary>
        public int Uzeto { get; private set; }
        /// <summary>Slika pročitano unapred i sekundi pauze zbog memorije (log).</summary>
        public int Procitano { get; private set; }
        public double PauzaSekundi { get; private set; }

        /// <summary>Prilog koji glavni tok sada čita (null = nijedan, npr. dok klasifikuje strane).</summary>
        public string TekuciId { get { lock (brava) return tekuci?.Id; } }

        /// <summary>Prva strana priloga je tovarni list / spisak / najava (null dok nije pročitana) – od toga zavisi da li prateće strane idu na pun OCR (v3.7.0 A3).</summary>
        public bool? PrvaJeList(string id) { lock (brava) return delovi.FirstOrDefault(d => d.Id == id)?.Prva; }
        public void PostaviPrvaJeList(string id, bool v) { lock (brava) { var d = delovi.FirstOrDefault(x => x.Id == id); if (d != null && d.Prva == null) d.Prva = v; } }

        /// <param name="radPomocni">Pravi se u pomoćnoj niti (svoj PdfDocument i svoja OCR mašina – PdfPig i Tesseract mašina nisu za više niti).</param>
        /// <param name="stani">Rok obrade maila – posle toga se ništa ne čita unapred.</param>
        /// <param name="pauza">Zauzeta memorija – pomoćna nit čeka da se oslobodi, pa nastavlja (4466 „13+3.pdf“: jedna velika strana je gasila čitanje unapred za ostalih 84).</param>
        /// <param name="sledeci">Sledeći prilog istog maila (dobija id-ove već poznatih): kada su strane tekućeg priloga gotove, a glavni tok klasifikuje ili čeka API,
        /// pomoćna nit čita prilog koji dolazi. Null = samo ovaj prilog.</param>
        public PredOcr(int poslednjaStrana, Strana radGlavni, Citanje ocrGlavni, Func<(Strana rad, Citanje ocr, IDisposable resurs)> radPomocni, Func<bool> stani, Func<bool> pauza = null,
            string id = "", Func<ICollection<string>, Prilog> sledeci = null)
        {
            this.radGlavni = radGlavni; this.ocrGlavni = ocrGlavni; this.stani = stani ?? (() => false); this.pauza = pauza ?? (() => false); this.sledeci = sledeci;
            var prvi = new Deo { Id = id, Poslednja = poslednjaStrana, Tekuca = 1 };
            delovi.Add(prvi); tekuci = prvi;
            nit = new Thread(() =>
            {
                try
                {
                    var (rad, ocr, res) = radPomocni();
                    lock (brava) { prvi.Rad = rad; prvi.Resurs = res; }
                    while (true)
                    {
                        Zatvori(false);
                        if (SledecaPomocne(out var d, out var s)) { Procitaj(d, s, d.Rad, ocr); continue; }
                        lock (brava) if (kraj) break;
                        if (this.stani()) break;
                        var stoji = this.pauza();
                        if (!stoji)
                        {
                            if (sledeci == null) break;
                            if (Dodaj()) continue;
                        }
                        else PauzaSekundi += 0.5;
                        lock (brava) { if (kraj) break; Monitor.Wait(brava, 500); }
                    }
                }
                catch { /* bez pomoćne niti strane se čitaju redom */ }
                finally { Zatvori(true); }
            }) { IsBackground = true, Name = "PredOcr" };
        }

        public PredOcr Pokreni() { nit.Start(); return this; }

        /// <summary>Pomoćna nit zatvara svoje dokumente (samo ona ih koristi).</summary>
        private void Zatvori(bool sve)
        {
            List<Deo> l;
            lock (brava) l = delovi.Where(d => d.Resurs != null && (sve || d.Napusten)).ToList();
            foreach (var d in l) { try { d.Resurs.Dispose(); } catch { } d.Resurs = null; }
        }

        private bool Dodaj()
        {
            List<string> poznati;
            // prilog do koga je glavni tok stigao pre pomoćne niti (Rad == null) nije „poznat“ – pomoćna nit mu se pridružuje
            lock (brava) poznati = delovi.Where(d => d.Rad != null || d.Napusten).Select(d => d.Id).ToList();
            Prilog n;
            try { n = sledeci(poznati); } catch { n = null; }
            if (n == null) return false;
            lock (brava)
            {
                var d = delovi.FirstOrDefault(x => x.Id == n.Id);
                // glavni tok je u međuvremenu sam stigao do ovog priloga – pomoćna nit mu se pridružuje sa svojim dokumentom
                if (d == null) delovi.Add(d = new Deo { Id = n.Id, Poslednja = n.Poslednja });
                d.Rad = n.Rad; d.Resurs = n.Resurs;
            }
            return true;
        }

        /// <summary>Glavni tok počinje čitanje priloga (koji je pomoćna nit možda već počela).</summary>
        public void Nastavi(string id, int poslednjaStrana, Strana radGlavni)
        {
            lock (brava)
            {
                if (tekuci != null && tekuci.Id != id) tekuci.Napusten = true;
                this.radGlavni = radGlavni;
                tekuci = delovi.FirstOrDefault(d => d.Id == id);
                if (tekuci == null) delovi.Add(tekuci = new Deo { Id = id, Poslednja = poslednjaStrana });
                tekuci.Napusten = false;
                Monitor.PulseAll(brava);
            }
        }

        /// <summary>Glavni tok je završio strane priloga – preostale strane tog priloga više nisu potrebne.</summary>
        public void Zavrsi() { lock (brava) { if (tekuci != null) tekuci.Napusten = true; tekuci = null; Monitor.PulseAll(brava); } }

        /// <summary>Sledeća slobodna strana tekućeg priloga ispred glavnog toka (redom).</summary>
        private bool Slobodna(Deo d, out int strana)
        {
            for (strana = d.Tekuca + 1; strana <= d.Poslednja; strana++)
                if (!d.Strane.ContainsKey(strana)) { d.Strane[strana] = Stanje.URadu; return true; }
            strana = 0;
            return false;
        }

        private bool SledecaPomocne(out Deo deo, out int strana)
        {
            deo = null; strana = 0;
            if (stani() || pauza()) return false;
            lock (brava)
            {
                if (kraj) return false;
                foreach (var d in (tekuci != null ? new[] { tekuci } : new Deo[0]).Concat(delovi.Where(x => x != tekuci)))
                    if (!d.Napusten && d.Rad != null && Slobodna(d, out strana)) { deo = d; return true; }
                return false;
            }
        }

        private bool SledecaGlavnog(Deo d, out int strana)
        {
            strana = 0;
            if (stani() || pauza()) return false;
            lock (brava) return !kraj && Slobodna(d, out strana);
        }

        private void Procitaj(Deo d, int strana, Strana rad, Citanje ocr)
        {
            try { rad(this, strana, ocr); }
            catch { /* strana ostaje za glavni tok */ }
            finally { lock (brava) { d.Strane[strana] = Stanje.Gotova; Monitor.PulseAll(brava); } }
        }

        /// <summary>OCR slike unapred (pomoćna nit, ili glavni tok dok čeka); vraća kopiju reči (za odluku da li strani treba pun OCR) ili null.</summary>
        public List<Rec> Uradi(byte[] slika, int dpi, Citanje ocr)
        {
            if (slika == null) return null;
            var reci = ocr(slika, dpi, out var nap, out var ugao);
            if (reci == null) return null;
            lock (brava) { rezultati[Kljuc(slika, dpi)] = new Rezultat { Reci = Kopija(reci), Napomena = nap, Ugao = ugao }; Procitano++; }
            return reci;
        }

        /// <summary>
        /// Glavni tok počinje stranu: ako je pomoćna nit već čita, glavni tok u međuvremenu čita sledeće slobodne strane (2 radnika), pa se vraća.
        /// Strana koju niko nije uzeo ostaje glavnom toku.
        /// </summary>
        public void NaStrani(int strana)
        {
            Deo d;
            lock (brava) d = tekuci;
            if (d == null) return;
            while (true)
            {
                lock (brava)
                {
                    d.Tekuca = Math.Max(d.Tekuca, strana);
                    if (!d.Strane.TryGetValue(strana, out var st)) { d.Strane[strana] = Stanje.Gotova; return; }
                    if (st == Stanje.Gotova) return;
                }
                if (SledecaGlavnog(d, out var druga)) { Procitaj(d, druga, radGlavni, ocrGlavni); continue; }
                // v3.8.1 (R-L657): pomoćna nit koja je nestala ne sme da zaustavi glavni tok – stranu tada čita on
                lock (brava)
                    while (d.Strane[strana] == Stanje.URadu)
                        if (!Monitor.Wait(brava, 1000) && !nit.IsAlive) d.Strane[strana] = Stanje.Gotova;
            }
        }

        /// <summary>Gotov rezultat za tačno ove bajtove i dpi; false = čitati kao do sada. Rezultat se izdaje jednom (memorija).</summary>
        public bool Uzmi(byte[] slika, int dpi, out List<Rec> reci, out string napomena, out int ugao)
        {
            reci = null; napomena = ""; ugao = 0;
            var k = Kljuc(slika, dpi);
            lock (brava)
            {
                if (!rezultati.TryGetValue(k, out var r)) return false;
                rezultati.Remove(k);
                reci = r.Reci; napomena = r.Napomena ?? ""; ugao = r.Ugao;
                Uzeto++;
                return true;
            }
        }

        private static string Kljuc(byte[] slika, int dpi) => Prilozi.Prilog.Sha256(slika) + "|" + dpi;
        private static List<Rec> Kopija(List<Rec> l) => l.Select(r => r.Kopija()).ToList();

        /// <summary>Kraj maila (ili priloga kada se ne zna šta sledi): strana u radu se završava (nativni poziv se ne prekida) da dva priloga nikad ne rade sa tri čitanja istovremeno.</summary>
        public void Dispose()
        {
            lock (brava) { kraj = true; Monitor.PulseAll(brava); }
            if (nit.IsAlive) nit.Join();
        }
    }
}
