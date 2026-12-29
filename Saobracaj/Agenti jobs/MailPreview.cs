using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Saobracaj.Agenti_jobs
{
    public partial class MailPreview : Form
    {
        // Poziva se sa tekstom koji je korisnik kopirao. Samo otvaranje prozora ne znači da je mail poslat.
        private readonly Action<string> kopirano;

        public MailPreview() : this("")
        {
        }

        public MailPreview(string tekstMaila, Action<string> kopirano = null)
        {
            InitializeComponent();
            this.kopirano = kopirano;
            txtMail.Text = tekstMaila ?? "";
            var meni = new ContextMenuStrip();
            var kopiraj = meni.Items.Add("Kopiraj", null, (s, e) => Kopiraj(false));
            meni.Items.Add("Kopiraj ceo mail", null, (s, e) => Kopiraj(true));
            meni.Items.Add("Označi sve", null, (s, e) => txtMail.SelectAll());
            meni.Opening += (s, e) => kopiraj.Enabled = txtMail.SelectionLength > 0;
            txtMail.ContextMenuStrip = meni;
            Disposed += (s, e) => meni.Dispose();
        }

        private void btnKopiraj_Click(object sender, EventArgs e) { Kopiraj(true); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (txtMail.Focused && (keyData == (Keys.Control | Keys.C) || keyData == (Keys.Control | Keys.Insert)))
            {
                if (txtMail.SelectionLength > 0) Kopiraj(false);
                return true;
            }
            if (txtMail.Focused && (keyData == (Keys.Control | Keys.X) || keyData == (Keys.Shift | Keys.Delete)) && txtMail.SelectionLength > 0)
            {
                if (Kopiraj(false)) txtMail.SelectedText = "";
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool Kopiraj(bool sve)
        {
            int od = txtMail.SelectionStart, duzina = txtMail.SelectionLength;
            string tekst;
            try
            {
                if (sve) txtMail.SelectAll();
                tekst = txtMail.SelectedText;
                if (tekst.Length == 0) return false;
                txtMail.Copy();
            }
            catch (ExternalException ex)
            {
                Lokalizacija.Poruka.Show(this, "Mail nije kopiran: " + ex.Message, "Mail");
                return false;
            }
            finally { if (sve) txtMail.Select(od, duzina); }
            if (kopirano != null) kopirano(tekst);
            return true;
        }
    }
}
