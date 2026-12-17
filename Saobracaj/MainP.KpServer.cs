using Saobracaj.KpKlijent;

namespace Saobracaj
{
    // Čet i obaveštenja iz servera kPrevozKP (dorada mobile 007). Sve je iza prekidača KpServer:Enabled:
    // kad je isključen, ovde se ništa ne dešava i glavni prozor je isti kao ranije.
    public partial class MainP
    {
        private void PoveziKpServer()
        {
            if (!KpSesija.Instanca.Ukljuceno) return;
            FormClosed += (s, e) => KpSesija.Instanca.Zatvoren(this);
        }
    }
}
