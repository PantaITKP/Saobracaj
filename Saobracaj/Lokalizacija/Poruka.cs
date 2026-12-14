using System.Windows.Forms;

namespace Saobracaj.Lokalizacija
{
    // Zamena za MessageBox na prevedenim ekranima (using MessageBox = Saobracaj.Lokalizacija.Poruka;).
    // Natpise na dugmadima (OK, Da, Ne) daje Windows na jeziku sistema.
    public static class Poruka
    {
        public static DialogResult Show(string tekst)
            => MessageBox.Show(Jezik.T(tekst));

        public static DialogResult Show(string tekst, string naslov)
            => MessageBox.Show(Jezik.T(tekst), Jezik.T(naslov));

        public static DialogResult Show(string tekst, string naslov, MessageBoxButtons dugmad)
            => MessageBox.Show(Jezik.T(tekst), Jezik.T(naslov), dugmad);

        public static DialogResult Show(string tekst, string naslov, MessageBoxButtons dugmad, MessageBoxIcon ikona)
            => MessageBox.Show(Jezik.T(tekst), Jezik.T(naslov), dugmad, ikona);

        public static DialogResult Show(string tekst, string naslov, MessageBoxButtons dugmad, MessageBoxIcon ikona, MessageBoxDefaultButton podrazumevano)
            => MessageBox.Show(Jezik.T(tekst), Jezik.T(naslov), dugmad, ikona, podrazumevano);

        public static DialogResult Show(IWin32Window vlasnik, string tekst)
            => MessageBox.Show(vlasnik, Jezik.T(tekst));

        public static DialogResult Show(IWin32Window vlasnik, string tekst, string naslov)
            => MessageBox.Show(vlasnik, Jezik.T(tekst), Jezik.T(naslov));

        public static DialogResult Show(IWin32Window vlasnik, string tekst, string naslov, MessageBoxButtons dugmad)
            => MessageBox.Show(vlasnik, Jezik.T(tekst), Jezik.T(naslov), dugmad);

        public static DialogResult Show(IWin32Window vlasnik, string tekst, string naslov, MessageBoxButtons dugmad, MessageBoxIcon ikona)
            => MessageBox.Show(vlasnik, Jezik.T(tekst), Jezik.T(naslov), dugmad, ikona);

        public static DialogResult Show(IWin32Window vlasnik, string tekst, string naslov, MessageBoxButtons dugmad, MessageBoxIcon ikona, MessageBoxDefaultButton podrazumevano)
            => MessageBox.Show(vlasnik, Jezik.T(tekst), Jezik.T(naslov), dugmad, ikona, podrazumevano);
    }
}
