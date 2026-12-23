using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.8.1 (N64, odluka A1 – UID 4466: 16 TCDD listova redom ~870 s): paralelni OCR strana istog priloga sa 2 radnika – pomoćna nit (svoja Tesseract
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

        private sealed class Rezultat { public List<Rec> Reci; public string Napomena; public int Ugao; }
        private enum Stanje { URadu, Gotova }

        private readonly object brava = new object();
        private readonly Dictionary<string, Rezultat> rezultati = new Dictionary<string, Rezultat>(StringComparer.Ordinal);
        private readonly Dictionary<int, Stanje> strane = new Dictionary<int, Stanje>();
        private readonly int poslednja;
        private readonly Strana radGlavni;
        private readonly Citanje ocrGlavni;
        private readonly Func<bool> stani, pauza;
        private readonly Thread nit;
        private bool kraj;
        private int tekuca = 1;

        /// <summary>Broj slika koje je glavni tok uzeo gotove (log, test).</summary>
        public int Uzeto { get; private set; }

        /// <summary>Prva strana je tovarni list / spisak / najava (null dok nije pročitana) – od toga zavisi da li prateće strane idu na pun OCR (v3.7.0 A3).</summary>
        public bool? PrvaJeList { get { lock (brava) return prvaJeList; } set { lock (brava) prvaJeList = value; } }
        private bool? prvaJeList;

        /// <param name="radPomocni">Pravi se u pomoćnoj niti (svoj PdfDocument i svoja OCR mašina – PdfPig i Tesseract mašina nisu za više niti).</param>
        /// <param name="stani">Rok obrade maila – posle toga se ništa ne čita unapred.</param>
        /// <param name="pauza">Zauzeta memorija – pomoćna nit čeka da se oslobodi, pa nastavlja (4466 „13+3.pdf“: jedna velika strana je gasila čitanje unapred za ostalih 84).</param>
        public PredOcr(int poslednjaStrana, Strana radGlavni, Citanje ocrGlavni, Func<(Strana rad, Citanje ocr, IDisposable resurs)> radPomocni, Func<bool> stani, Func<bool> pauza = null)
        {
            poslednja = poslednjaStrana; this.radGlavni = radGlavni; this.ocrGlavni = ocrGlavni; this.stani = stani ?? (() => false); this.pauza = pauza ?? (() => false);
            nit = new Thread(() =>
            {
                IDisposable resurs = null;
                try
                {
                    var (rad, ocr, res) = radPomocni(); resurs = res;
                    while (true)
                    {
                        if (Sledeca(out var s)) { Procitaj(s, rad, ocr); continue; }
                        if (this.stani() || !this.pauza()) break;
                        lock (brava) { if (kraj || tekuca >= poslednja) break; Monitor.Wait(brava, 500); }
                    }
                }
                catch { /* bez pomoćne niti strane se čitaju redom */ }
                finally { try { resurs?.Dispose(); } catch { } }
            }) { IsBackground = true, Name = "PredOcr" };
        }

        public PredOcr Pokreni() { nit.Start(); return this; }

        /// <summary>Sledeća slobodna strana ispred glavnog toka (redom).</summary>
        private bool Sledeca(out int strana)
        {
            strana = 0;
            if (stani() || pauza()) return false;
            lock (brava)
            {
                if (kraj) return false;
                for (var s = tekuca + 1; s <= poslednja; s++)
                    if (!strane.ContainsKey(s)) { strane[s] = Stanje.URadu; strana = s; return true; }
                return false;
            }
        }

        private void Procitaj(int strana, Strana rad, Citanje ocr)
        {
            try { rad(this, strana, ocr); }
            catch { /* strana ostaje za glavni tok */ }
            finally { lock (brava) { strane[strana] = Stanje.Gotova; Monitor.PulseAll(brava); } }
        }

        /// <summary>OCR slike unapred (pomoćna nit, ili glavni tok dok čeka); vraća kopiju reči (za odluku da li strani treba pun OCR) ili null.</summary>
        public List<Rec> Uradi(byte[] slika, int dpi, Citanje ocr)
        {
            if (slika == null) return null;
            var reci = ocr(slika, dpi, out var nap, out var ugao);
            if (reci == null) return null;
            lock (brava) rezultati[Kljuc(slika, dpi)] = new Rezultat { Reci = Kopija(reci), Napomena = nap, Ugao = ugao };
            return reci;
        }

        /// <summary>
        /// Glavni tok počinje stranu: ako je pomoćna nit već čita, glavni tok u međuvremenu čita sledeće slobodne strane (2 radnika), pa se vraća.
        /// Strana koju niko nije uzeo ostaje glavnom toku.
        /// </summary>
        public void NaStrani(int strana)
        {
            while (true)
            {
                lock (brava)
                {
                    tekuca = Math.Max(tekuca, strana);
                    if (!strane.TryGetValue(strana, out var st)) { strane[strana] = Stanje.Gotova; return; }
                    if (st == Stanje.Gotova) return;
                }
                if (Sledeca(out var druga)) { Procitaj(druga, radGlavni, ocrGlavni); continue; }
                // v3.8.1 (R-L657): pomoćna nit koja je nestala ne sme da zaustavi glavni tok – stranu tada čita on
                lock (brava)
                    while (strane[strana] == Stanje.URadu)
                        if (!Monitor.Wait(brava, 1000) && !nit.IsAlive) strane[strana] = Stanje.Gotova;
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

        /// <summary>Kraj priloga: strana u radu se završava (nativni poziv se ne prekida) da dva priloga nikad ne rade sa tri čitanja istovremeno.</summary>
        public void Dispose()
        {
            lock (brava) { kraj = true; Monitor.PulseAll(brava); }
            if (nit.IsAlive) nit.Join();
        }
    }
}
