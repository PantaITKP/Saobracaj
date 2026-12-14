using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Saobracaj.Lokalizacija
{
    // Prevodi natpise na vec napravljenim kontrolama modula Transport i Prodaja i prati kasnije promene.
    // Ne dira polja za unos, padajuce liste, celije tabela ni kontrole vezane za podatke.
    // Izbor jezika vazi za forme otvorene posle izbora (meni se pravi ponovo tek posle pokretanja programa).
    public static class Prevodilac
    {
        // Forme (po nazivu tipa) iz modula Transport i Prodaja.
        private static readonly HashSet<string> forme = new HashSet<string>(StringComparer.Ordinal)
        {
            // Planiranje
            "frmOPJobs", "frmOPJobsDokumenta", "frmOPTaskovi", "frmOPNedeljniPlan", "frmOPDostupnost", "frmOPPonudaOsoblja",
            "frmOPTokPosla", "frmOPTrase", "frmOPRegistar", "frmOPStanice", "frmOPLokomotive", "frmOPOsoblje", "frmOPTurnusi",
            "frmOPTablicaMasa", "frmOPParametri", "frmOPMapa", "frmOPPosao", "frmOPGantogramJobs", "frmOPGanttTaskova",
            "MaliDijalog", "DijalogTestNajave", "DijalogTrenutnaStanica", "DijalogSplitRute", "DijalogLokomotiveTaska",
            "DijalogPopuniMesta", "DijalogLokomotivePlaniranje", "DijalogUvozTurnusa", "PeriodCenovnika",
            // Operativa, tabla, radni nalozi
            "frmNotifikacije", "Planer", "DispMain", "IskoriscenjeTrasa", "PlaniranjeVremena", "frmTelegrami", "frmTelegramiPrikazi",
            "MailPreview", "DopunaRadnogNaloga", "IzborStaniceCenovnika", "frmPregledRN", "frmRadniNalogPregled",
            "frmRAdniNalogPregledPoLokomotivama", "frmStampaRadnogNaloga", "frmRAdniNalogPregledServisneUluge", "frmPutniList",
            "frmRadniNalog", "frmTehnologija", "frmTehnologijaPregled", "frmRadniNalogTraseLok", "frmLokomotiveNaTrasi",
            "frmRadniNalogZaposleni", "frmPravljenjeVoza", "frmDokumentaRadniNalog", "frmTeretnica", "frmRaspustiVagone",
            "frmKasnjenja", "frmPodtrase", "frmTeretnicaKopiranjeStavki", "frmTeretnicaTerenIzmena",
            // Prodaja
            "frmOPPonude", "frmOPCenovnik", "frmOPPonudaUNarudzbinu", "frmOPLargoDokumenti", "frmOPVazecePorudzbine",
            "frmOPFakture", "frmOPNoviArtikal",
            // Dijalozi napravljeni u kodu (new Form { ... })
            "Form"
        };

        private static readonly ConditionalWeakTable<object, object> obradjeno = new ConditionalWeakTable<object, object>();
        private static bool ukljuceno;
        private static bool menja;

        public static void Ukljuci()
        {
            if (ukljuceno) return;
            ukljuceno = true;
            // Modalni dijalozi i forme otvorene van glavnog prozora hvataju se cim se petlja poruka smiri.
            Application.Idle += (s, e) =>
            {
                if (!Jezik.Prevodi) return;
                foreach (Form forma in Application.OpenForms.Cast<Form>().ToArray())
                    Primeni(forma);
            };
        }

        public static void Primeni(Form forma)
        {
            if (!Jezik.Prevodi || forma == null || forma.IsDisposed || !forme.Contains(forma.GetType().Name)) return;
            Obradi(forma);
        }

        // Padajuce liste sa stalnim stavkama iz koda (filteri): prevodi se samo prikaz, izbor po indeksu ostaje isti.
        // Ne koristiti za liste cija se vrednost cita preko Text ili se upisuje u bazu.
        public static void Lista(params ComboBox[] liste)
        {
            if (!Jezik.Prevodi) return;
            foreach (ComboBox lista in liste)
            {
                lista.FormattingEnabled = true;
                lista.Format += (s, e) => e.Value = Jezik.T(Convert.ToString(e.ListItem));
            }
        }

        private static bool Novo(object o)
        {
            object nista;
            if (obradjeno.TryGetValue(o, out nista)) return false;
            obradjeno.Add(o, null);
            return true;
        }

        private static void Obradi(Control c)
        {
            if (!Novo(c)) return;

            if (c.ContextMenuStrip != null) Stavke(c.ContextMenuStrip);

            var tabela = c as DataGridView;
            if (tabela != null)
            {
                Tabela(tabela);
                return;
            }
            var traka = c as ToolStrip;
            if (traka != null)
            {
                Stavke(traka);
                return;
            }
            // Vrednosti koje korisnik unosi ili koje dolaze iz baze ne prevode se.
            if (c is TextBoxBase || c is ListControl || c is UpDownBase || c is DateTimePicker || c is WebBrowser) return;

            if (ImaNatpis(c))
            {
                Natpis(c);
                c.TextChanged += (s, e) => Natpis((Control)s);
            }
            c.ControlAdded += (s, e) =>
            {
                if (!(e.Control is Form)) Obradi(e.Control);
            };
            foreach (Control dete in c.Controls.Cast<Control>().ToArray())
                if (!(dete is Form)) Obradi(dete);
        }

        private static bool ImaNatpis(Control c)
        {
            if (c.DataBindings.Count > 0) return false;
            return c is Form || c is Label || c is ButtonBase || c is GroupBox || c is TabPage || c.GetType().Name == "TabPageAdv";
        }

        private static void Natpis(Control c)
        {
            if (menja) return;
            string prevod = Jezik.T(c.Text);
            if (prevod == c.Text) return;
            menja = true;
            try { c.Text = prevod; }
            finally { menja = false; }
        }

        internal static void Stavke(ToolStrip traka)
        {
            if (!Novo(traka)) return;
            foreach (ToolStripItem stavka in traka.Items.Cast<ToolStripItem>().ToArray())
                Stavka(stavka);
            traka.ItemAdded += (s, e) => Stavka(e.Item);
        }

        private static void Stavka(ToolStripItem stavka)
        {
            if (stavka is ToolStripTextBox || stavka is ToolStripComboBox || !Novo(stavka)) return;
            NatpisStavke(stavka);
            stavka.TextChanged += (s, e) => NatpisStavke((ToolStripItem)s);
            var padajuca = stavka as ToolStripDropDownItem;
            if (padajuca != null) Stavke(padajuca.DropDown);
        }

        private static void NatpisStavke(ToolStripItem stavka)
        {
            if (menja) return;
            menja = true;
            try
            {
                string tekst = Jezik.T(stavka.Text);
                if (tekst != stavka.Text) stavka.Text = tekst;
                string opis = Jezik.T(stavka.ToolTipText);
                if (opis != stavka.ToolTipText) stavka.ToolTipText = opis;
            }
            finally { menja = false; }
        }

        // Samo zaglavlja i opisi kolona; Name i DataPropertyName ostaju, pa kod koji cita tabelu radi isto.
        private static void Tabela(DataGridView tabela)
        {
            foreach (DataGridViewColumn kolona in tabela.Columns)
                Kolona(kolona);
            tabela.ColumnAdded += (s, e) => Kolona(e.Column);
            tabela.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn kolona in ((DataGridView)s).Columns)
                    Kolona(kolona);
            };
        }

        private static void Kolona(DataGridViewColumn kolona)
        {
            string zaglavlje = Jezik.T(kolona.HeaderText);
            if (zaglavlje != kolona.HeaderText) kolona.HeaderText = zaglavlje;
            string opis = Jezik.T(kolona.ToolTipText);
            if (opis != kolona.ToolTipText) kolona.ToolTipText = opis;
        }
    }

    // Meni desnog klika cije se stavke prevode pri otvaranju.
    public class PrevedeniMeni : ContextMenuStrip
    {
        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            base.OnOpening(e);
            if (Jezik.Prevodi) Prevodilac.Stavke(this);
        }
    }
}
