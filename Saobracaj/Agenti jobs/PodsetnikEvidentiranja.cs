using System;
using System.Data;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Saobracaj.Agenti_jobs
{
    // Na pola sata podseća na završene vozove koji nisu evidentirani. Sam ništa ne evidentira.
    internal sealed class PodsetnikEvidentiranja : IDisposable
    {
        private const int IntervalMinuta = 30, PonovoMinuta = 1, MirnoSekundi = 5;
        internal const int NajviseRedova = 15;

        private readonly Form forma;
        private readonly Func<bool> zauzeto;
        private readonly Timer tajmer = new Timer { Interval = IntervalMinuta * 60000 };
        private bool radi, ugasen;

        // zauzeto: forma u tom trenutku čuva, evidentira ili korisnik unosi podatke.
        internal PodsetnikEvidentiranja(Form forma, Func<bool> zauzeto)
        {
            this.forma = forma;
            this.zauzeto = zauzeto;
            tajmer.Tick += async (s, e) => await Proveri();
        }

        internal void Pokreni() { if (!ugasen) tajmer.Start(); }

        private async Task Proveri()
        {
            if (radi || ugasen) return;
            radi = true;
            int sledece = IntervalMinuta;
            tajmer.Stop();
            try
            {
                if (Ometa()) { sledece = PonovoMinuta; return; }
                DataTable vozovi = await Task.Run(() => OperationsRepository.NeevidentiraniVozovi());
                if (ugasen || forma.IsDisposed || vozovi.Rows.Count == 0) return;
                if (Ometa()) { sledece = PonovoMinuta; return; }
                Telegrami.TelegramNotifier.PrikaziPoruku(forma.TopLevelControl as Form ?? forma, Lokalizacija.Jezik.T("Vozovi za evidentiranje"), Tekst(vozovi), MessageBoxIcon.Information);
            }
            catch (Exception ex) { OperationalDiagnostics.Write("Podsetnik za evidentiranje: " + ex); }
            finally
            {
                radi = false;
                if (!ugasen) { tajmer.Interval = sledece * 60000; tajmer.Start(); }
            }
        }

        internal static string Tekst(DataTable vozovi)
        {
            int n = vozovi.Rows.Count;
            var b = new StringBuilder("Završeni vozovi koji nisu evidentirani: " + n + "\n\n");
            foreach (DataRow r in vozovi.Rows.Cast<DataRow>().Take(NajviseRedova))
                b.Append(Db.Text(r, "Train").Trim()).Append(", ").Append(Db.Text(r, "From").Trim()).Append(" – ").Append(Db.Text(r, "To").Trim()).Append(", ")
                    .Append(r.IsNull("CompletedAtLocal") ? "vreme završetka nije uneto" : Convert.ToDateTime(r["CompletedAtLocal"]).ToString("dd.MM.yyyy HH:mm")).Append('\n');
            if (n > NajviseRedova) b.Append("… i još ").Append(n - NajviseRedova).Append('\n');
            return b.Append("\nPotrebno je da ih evidentirate dugmetom Evidentiraj završene.").ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO { internal uint cbSize, dwTime; }
        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr h);

        // Otvoren je drugi dijalog (prozor je tada onemogućen).
        internal static bool Onemogucena(Form f)
        {
            var glavna = f.TopLevelControl ?? f;
            return !glavna.IsHandleCreated || !IsWindowEnabled(glavna.Handle);
        }

        private bool Ometa()
        {
            if (forma.IsDisposed || !forma.IsHandleCreated || Onemogucena(forma) || zauzeto()) return true;
            if (!forma.ContainsFocus) return false;
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount - info.dwTime) < MirnoSekundi * 1000;
        }

        public void Dispose()
        {
            ugasen = true;
            tajmer.Stop();
            tajmer.Dispose();
        }
    }
}
