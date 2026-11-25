using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 7): jednokratna provera pod servisnim nalogom. Lozinka sandučeta, konekcija i ključevi su DPAPI vrednosti naloga
    /// svc_cimprovera, a njegovu lozinku niko ne zna (Instaliraj.ps1 je pravi nasumično) – zato provera ide preko zadatka arhiviranja
    /// („Saobracaj\Arhiva CimProvera“, radi pod svc_cimprovera): Pokreni-KaoServis.ps1 / Proveri-Sanduce.ps1 upisuje fajl „komanda.zahtev“ (jedna
    /// komanda sa spiska) i pokreće zadatak; komanda „arhiviraj“ tada izvršava SAMO tu proveru (bez arhiviranja), izlaz upisuje u „komanda.izlaz.txt“,
    /// a zahtev preimenuje u „komanda.gotovo“. Dozvoljene su samo komande koje ništa ne šalju i ništa ne menjaju (<see cref="Program.KomandeKaoServis"/>) –
    /// v3.2.3: izuzetak je „--popuni-priloge“, koja piše samo fajlove u folder priloga posla i tmpDokument.PutanjaFajla (arhiva pošte se samo čita);
    /// sve drugo se odbija – nikad se ne pokreće obrada pošte.
    /// </summary>
    internal static class KomandaKaoServis
    {
        public const string ImeZahteva = "komanda.zahtev";
        public const string ImeIzlaza = "komanda.izlaz.txt";

        /// <summary>Komanda iz zahteva: prva reč koja nije komentar (#); null = prazan zahtev.</summary>
        internal static string Procitaj(string tekst) =>
            (tekst ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("#"))
                .SelectMany(x => x.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault();

        /// <summary>Izvršava zahtev iz <paramref name="zahtev"/> (fajl se odmah preimenuje u .u_toku, na kraju u .gotovo).</summary>
        internal static int Izvrsi(AgentConfig cfg, Log log, string zahtev, IDictionary<string, Func<AgentConfig, Log, int>> dozvoljene)
        {
            var folder = Path.GetDirectoryName(zahtev);
            var uToku = Path.ChangeExtension(zahtev, ".u_toku");
            if (File.Exists(uToku)) File.Delete(uToku);
            File.Move(zahtev, uToku);
            var komanda = Procitaj(File.ReadAllText(uToku));
            var izlaz = new StringWriter();
            int kod;
            if (komanda == null || !dozvoljene.TryGetValue(komanda, out var radnja))
            {
                izlaz.WriteLine("Komanda „" + (komanda ?? "") + "“ nije dozvoljena preko " + ImeZahteva + " (dozvoljene: " + string.Join(", ", dozvoljene.Keys) + "). Ništa nije pokrenuto.");
                log.Upozorenje("komanda.zahtev: „" + (komanda ?? "") + "“ nije dozvoljena – ništa nije pokrenuto.");
                kod = 1;
            }
            else
            {
                log.Info("komanda.zahtev: " + komanda + " pod nalogom " + Environment.UserName + " (bez arhiviranja, bez obrade pošte, bez slanja).");
                var stari = Console.Out;
                Console.SetOut(izlaz);
                try { kod = radnja(cfg, log); }
                catch (Exception ex) { izlaz.WriteLine("GREŠKA: " + ex.GetType().Name + ": " + ex.Message); log.Greska("komanda.zahtev " + komanda + " nije uspela", ex); kod = 1; }
                finally { Console.SetOut(stari); }
            }
            var tekst = izlaz.ToString();
            File.WriteAllText(Path.Combine(folder, ImeIzlaza), tekst + "# " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + " – " + (komanda ?? "?") + ", nalog " + Environment.UserName + ", kod " + kod + Environment.NewLine, new UTF8Encoding(false));
            Console.Write(tekst);
            File.AppendAllText(uToku, Environment.NewLine + "# " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + " – završeno, kod " + kod + " (izlaz: " + ImeIzlaza + ")" + Environment.NewLine);
            var gotovo = Path.ChangeExtension(zahtev, ".gotovo");
            if (File.Exists(gotovo)) File.Delete(gotovo);
            File.Move(uToku, gotovo);
            return kod;
        }
    }
}
