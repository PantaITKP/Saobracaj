using System;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.11 (R-L383, zlatni skup 12.12. 14:21, voz 280): šifarnik iz baze se učitava jednom, kad zatreba – ali greška učitavanja se NE pamti.
    /// Ranije Lazy&lt;T&gt; (podrazumevani režim) je zapamtio prvi SqlException (istek vremena dok je baza bila zauzeta), pa je ceo proces posle toga
    /// smatrao da nijedna stanica ne postoji (r62 iz API-ja odbijen bez potvrde „stanica postoji u OP_Stanice“, 46 puta). Sada: uspešno učitan
    /// šifarnik se pamti; posle greške sledeći pokušaj tek posle pauze (da se baza ne zatrpa), do tada se greška prosleđuje pozivaocu.
    /// </summary>
    public sealed class UcitavanjeSaPonovom<T> where T : class
    {
        private readonly Func<T> ucitaj;
        private readonly TimeSpan pauza;
        private readonly Func<DateTime> sada;
        private readonly object brava = new object();
        private T vrednost;
        private DateTime sledeciPokusaj = DateTime.MinValue;
        private Exception poslednjaGreska;

        public UcitavanjeSaPonovom(Func<T> ucitaj, TimeSpan pauza, Func<DateTime> sada = null)
        {
            this.ucitaj = ucitaj ?? throw new ArgumentNullException(nameof(ucitaj));
            this.pauza = pauza;
            this.sada = sada ?? (() => DateTime.UtcNow);
        }

        /// <summary>Broj stvarnih pokušaja učitavanja (za testove i log).</summary>
        public int Pokusaja { get; private set; }

        public T Value
        {
            get
            {
                lock (brava)
                {
                    if (vrednost != null) return vrednost;
                    if (poslednjaGreska != null && sada() < sledeciPokusaj) throw new InvalidOperationException("šifarnik nije učitan (ponovni pokušaj posle " + sledeciPokusaj.ToString("HH:mm:ss") + ")", poslednjaGreska);
                    Pokusaja++;
                    try { vrednost = ucitaj(); poslednjaGreska = null; return vrednost; }
                    catch (Exception ex) { poslednjaGreska = ex; sledeciPokusaj = sada() + pauza; throw; }
                }
            }
        }
    }
}
