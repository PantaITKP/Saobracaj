using System;
using System.Globalization;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.2.4 (E, 26.11.: noćni prekid 01:47–02:15 i jedna greška DNS-a u 08:19): prekid veze sa sandučetom. Upozorenje „imap“ se ne šalje za jedan
    /// neuspeo prolaz, nego tek kada veza ne radi najmanje <see cref="PragProlaza"/> uzastopna prolaza (≈ 6 min). Kada se veza vrati – jedno kratko
    /// obaveštenje („veza ponovo radi, prekid od – do, obrađeno posle prekida N mailova“), samo ako je upozorenje bilo poslato. Sva vremena su lokalna.
    /// </summary>
    internal sealed class PrekidVeze
    {
        public const int PragProlaza = 3;
        public DateTimeOffset Od { get; set; }
        public DateTimeOffset Poslednji { get; set; }
        public int Neuspelih { get; set; }
        public bool UpozorenjePoslato { get; set; }
        public string Greska { get; set; } = "";
        /// <summary>v3.3.7 (K12): upozorenje je zapisano drugim kanalom (fajl UPOZORENJE_&lt;datum&gt;.txt / Windows event log) – mail ide preko istog servera.</summary>
        public bool VanMailaZapisano { get; set; }

        internal static string Vreme(DateTimeOffset t) => t.ToLocalTime().ToString("dd.MM. HH:mm", CultureInfo.InvariantCulture);
        internal static string Trajanje(TimeSpan d) => d.TotalMinutes < 1 ? "manje od 1 min" : d.TotalHours >= 1 ? (int)d.TotalHours + " h " + d.Minutes + " min" : (int)Math.Round(d.TotalMinutes) + " min";

        /// <summary>Neuspeo prolaz: vraća prekid (nov ili produžen) i da li sada treba poslati upozorenje (tačno jednom po prekidu).</summary>
        internal static (PrekidVeze prekid, bool posaljiUpozorenje, string tekst) Neuspeh(PrekidVeze p, DateTimeOffset sada, string greska)
        {
            p = p ?? new PrekidVeze { Od = sada };
            p.Neuspelih++; p.Poslednji = sada; p.Greska = greska ?? "";
            var posalji = p.Neuspelih >= PragProlaza && !p.UpozorenjePoslato;
            var tekst = "Veza sa sandučetom ne radi od " + Vreme(p.Od) + " (" + p.Neuspelih + ". uzastopni neuspeo prolaz, poslednji " + Vreme(sada) + "): " + p.Greska
                        + (p.Neuspelih < PragProlaza ? " – upozorenje se šalje posle " + PragProlaza + " uzastopna neuspela prolaza." : "");
            return (p, posalji, tekst);
        }

        /// <summary>
        /// v3.3.7 (K12, prekid IMAP-a 7.12. 23:57 – 8.12. 02:11: upozorenje nije moglo mailom preko istog servera): upozorenje drugim kanalom – red u fajlu
        /// &lt;koren agenta&gt;\UPOZORENJE_&lt;yyyyMMdd&gt;.txt i Windows Application event log (izvor CimProvera, samo ako je registrovan – agent ne menja prava).
        /// Vraća putanju fajla.
        /// </summary>
        internal static string ZapisiVanMaila(string koren, string tekst, DateTimeOffset sada, Action<string> log = null)
        {
            var fajl = System.IO.Path.Combine(koren ?? ".", "UPOZORENJE_" + sada.ToLocalTime().ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".txt");
            System.IO.File.AppendAllText(fajl, sada.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + tekst + Environment.NewLine, new System.Text.UTF8Encoding(true));
            try
            {
                if (System.Diagnostics.EventLog.SourceExists("CimProvera"))
                    System.Diagnostics.EventLog.WriteEntry("CimProvera", tekst, System.Diagnostics.EventLogEntryType.Warning, 3207);
                else log?.Invoke("Windows event log: izvor „CimProvera“ nije registrovan – upozorenje je samo u " + fajl);
            }
            catch (Exception ex) { log?.Invoke("Windows event log nije dostupan (" + ex.GetType().Name + ") – upozorenje je samo u " + fajl); }
            return fajl;
        }

        /// <summary>Uspešan prolaz posle prekida: tekst obaveštenja („veza ponovo radi …“) ili null kada prekida nije bilo.</summary>
        internal static string Oporavak(PrekidVeze p, DateTimeOffset sada, int obradjeno)
        {
            if (p == null) return null;
            return "Veza sa sandučetom ponovo radi. Prekid od " + Vreme(p.Od) + " do " + Vreme(sada) + " (" + Trajanje(sada - p.Od) + ", " + p.Neuspelih + " neuspelih prolaza; poslednja greška: " + p.Greska + ")."
                   + " Obrađeno posle prekida: " + obradjeno + " mailova.";
        }
    }
}
