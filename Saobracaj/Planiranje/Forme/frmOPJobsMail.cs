using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // JOBS, „Pošalji email“ (migracija Najave → JOBS, 003 faza D): mejl jednog pravca, kao „Pošalji email“ na Najavama.
    // Primalac je e-mail platioca, CC e-mail operatera kome se predaje (samo na poslednjem pravcu, O4); prilozi iz dokumentacije posla
    // ili sa diska. Red „PREVOZNIK“ je operater kome se predaje (stari mejl je tu greškom ispisivao primaoca). Slanje se upisuje u LOG JOBS-a.
    internal sealed class frmOPJobsMail : BaseForm
    {
        private const string Posiljalac = "disp@kprevoz.co.rs";

        private readonly PravacIzvestaja p;
        private readonly TextBox txtZa = new TextBox();
        private readonly TextBox txtCC = new TextBox();
        private readonly TextBox txtTema = new TextBox();
        private readonly TextBox txtTekst = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
        private readonly CheckedListBox lstPrilozi = new CheckedListBox { CheckOnClick = true, IntegralHeight = false };
        private readonly List<string> putanje = new List<string>();

        internal bool Poslato { get; private set; }

        internal frmOPJobsMail(PravacIzvestaja pravac, DataTable prilozi)
        {
            p = pravac;
            Text = "Pošalji email · posao " + p.Oznaka + (p.BrojPravaca > 1 ? " · pravac " + p.Pravac : "");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(Theme.Dp(720), Theme.Dp(600));
            Font = Theme.Tekstualni(9.5f);

            txtZa.Text = p.PlatilacEmail ?? "";
            txtCC.Text = p.PredajeOperateruEmail ?? "";
            txtTema.Text = "JOBS " + p.Oznaka + " · " + p.PrevozniPut + (string.IsNullOrEmpty(p.Voz) ? "" : " · voz " + p.Voz);
            foreach (DataRow r in prilozi.Rows)
            {
                putanje.Add(Convert.ToString(r["Putanja"]));
                lstPrilozi.Items.Add(r["Vrsta"] + " · " + r["Fajl"] + (Convert.ToString(r["Izvor"]) == "JOBS" ? "" : " (" + r["Izvor"] + ")"), false);
            }

            var mreza = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(Theme.Dp(10)) };
            mreza.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dp(90)));
            mreza.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<string, Control, SizeType, float> red = (natpis, c, tip, visina) =>
            {
                mreza.RowStyles.Add(new RowStyle(tip, visina));
                mreza.Controls.Add(new Label { Text = natpis, AutoSize = true, Margin = new Padding(0, Theme.Dp(6), 0, 0) });
                c.Dock = DockStyle.Fill;
                mreza.Controls.Add(c);
            };
            red("Od:", new Label { Text = Posiljalac, AutoSize = true, Margin = new Padding(0, Theme.Dp(6), 0, 0) }, SizeType.Absolute, Theme.Dp(30));
            red("Za:", txtZa, SizeType.Absolute, Theme.Dp(30));
            red("CC:", txtCC, SizeType.Absolute, Theme.Dp(30));
            red("Tema:", txtTema, SizeType.Absolute, Theme.Dp(30));
            red("Tekst:", txtTekst, SizeType.Percent, 40);
            red("Prilozi:", lstPrilozi, SizeType.Percent, 60);
            if (p.Upozorenja.Count > 0)
                red("Upozorenje:", new Label { Text = string.Join(Environment.NewLine, p.Upozorenja), AutoSize = true, ForeColor = ColorTranslator.FromHtml("#C62828"), MaximumSize = new Size(Theme.Dp(600), 0) },
                    SizeType.AutoSize, 0);

            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(46), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.Dp(8)) };
            var posalji = new Button { Text = "Pošalji", AutoSize = true };
            var odustani = new Button { Text = "Odustani", AutoSize = true, DialogResult = DialogResult.Cancel };
            var dodaj = new Button { Text = "Dodaj fajl…", AutoSize = true };
            posalji.Click += (s, e) => Posalji();
            dodaj.Click += (s, e) => DodajFajl();
            dugmad.Controls.Add(posalji);
            dugmad.Controls.Add(odustani);
            dugmad.Controls.Add(dodaj);
            CancelButton = odustani;
            Controls.Add(mreza);
            Controls.Add(dugmad);
        }

        private void DodajFajl()
        {
            using (var d = new OpenFileDialog { Multiselect = true, Title = "Izaberite datoteke" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in d.FileNames)
                {
                    putanje.Add(f);
                    lstPrilozi.Items.Add(Path.GetFileName(f) + " (sa diska)", true);
                }
            }
        }

        private static string H(object v)
        {
            return WebUtility.HtmlEncode(v == null ? "" : Convert.ToString(v));
        }

        private static string Broj(decimal? v)
        {
            return v.HasValue ? v.Value.ToString("0.###") : "";
        }

        // Isti raspored kao stari mejl najave; podaci samo iz izabranog pravca.
        internal static string Telo(PravacIzvestaja p, string dodatno)
        {
            var sb = new StringBuilder();
            sb.Append("<hr>JOBS broj / Train designation in Kombinovani Prevoz: " + H(p.Oznaka) + "<br/><hr>");
            sb.Append("<style>table { font-family:arial,sans-serif; font-size:12px; border-collapse:collapse; width:100%;} td,th { border:2px solid #dddddd; text-align:center; padding:5px;}</style>");
            sb.Append("<table>");
            Action<string, string, string> red = (sr, en, v) => sb.Append("<tr><td>" + sr + "</td><td>" + en + "</td><td>" + H(v) + "</td></tr>");
            red("BROJ VOZA:", "TRAIN NUMBER:", p.Voz);
            red("POŠILJALAC:", "SENDER:", "");
            red("PRIMALAC:", "CONSIGNEE:", "");
            red("OTPRAVNA STANICA:", "FORWARDING STATION:", p.Od);
            red("UPUTNA STANICA:", "STATION OF DESTINATION:", p.Do);
            red("PREVOZNIK:", "TRANSPORT OPERATOR:", p.PredajeOperateru);
            red("PREVOZNI PUT:", "TRAVELING ROUTE:", p.PrevozniPut);
            red("BROJ KOLA", "NUMBER OF WAGON", p.BrojKola.HasValue ? p.BrojKola.Value.ToString() : "");
            red("TEŽINA VOZA", "TRAIN BRUTOWEIGHT", Broj(p.Bruto));
            red("DUŽINA VOZA", "TRAINLENGTH", Broj(p.Duzina));
            red("ROBA:", "GOODS-NHM:", p.NHM);
            red("RID:", "RID:", p.RIDBroj);
            red("ETA", "ETA:", p.Predaja.HasValue ? p.Predaja.Value.ToString("dd.MM.yyyy HH:mm") : "");
            sb.Append("</table><hr>");
            sb.Append("<style>table { font-family:arial,sans-serif; font-size:12px; border-collapse:collapse; width:100%;} td,th { border:1px solid #dddddd; text-align:left; padding:1px;}</style>");
            sb.Append("<table>");
            sb.Append("<tr><td></td><td>Odgovor železničkog prevoznika/Next carrier response:</td><td></td></tr>");
            sb.Append("<tr><td>Voz će biti prihvaćen:</td><td>Train will be accepted:</td><td></td></tr>");
            sb.Append("<tr><td>Datum i vreme:</td><td>Date and time:</td><td></td></tr>");
            sb.Append("<tr><td>Odgovorna osoba:</td><td>Responsible person:</td><td></td></tr>");
            sb.Append("<tr><td>Komentar:</td><td>Comment:</td><td></td></tr>");
            sb.Append("</table>");
            sb.Append("<br/>" + H((dodatno ?? "").TrimEnd()).Replace("\r\n", "<br/>").Replace("\n", "<br/>"));
            return sb.ToString();
        }

        private static IEnumerable<string> Adrese(string tekst)
        {
            return (tekst ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(a => a.Trim()).Where(a => a.Length > 0);
        }

        private void Posalji()
        {
            List<string> za = Adrese(txtZa.Text).ToList(), cc = Adrese(txtCC.Text).ToList();
            if (za.Count == 0) { EkranOP.Poruka(this, "Unesite adresu primaoca (Za)."); return; }
            List<string> prilozi = lstPrilozi.CheckedIndices.Cast<int>().Select(i => putanje[i]).ToList();
            List<string> nema = prilozi.Where(f => !File.Exists(f)).ToList();
            if (nema.Count > 0) { EkranOP.Poruka(this, "Fajl ne postoji:\n" + string.Join("\n", nema)); return; }
            try
            {
                UseWaitCursor = true;
                using (var m = new MailMessage { From = new MailAddress(Posiljalac), Subject = txtTema.Text, Body = Telo(p, txtTekst.Text), IsBodyHtml = true })
                {
                    foreach (string a in za) m.To.Add(a);
                    foreach (string a in cc) m.CC.Add(a);
                    foreach (string f in prilozi)
                    {
                        var data = new Attachment(f, MediaTypeNames.Application.Octet);
                        data.ContentDisposition.CreationDate = File.GetCreationTime(f);
                        data.ContentDisposition.ModificationDate = File.GetLastWriteTime(f);
                        m.Attachments.Add(data);
                    }
                    frmSendEmailWithAttacment.PosaljiKaoDispecer(m);
                }
                Poslato = true;
                try
                {
                    JobsRepo.Zapisi(p.JobID, "MAIL", (p.BrojPravaca > 1 ? "Pravac " + p.Pravac + ": " : "") + "poslat mejl na " + string.Join(", ", za)
                        + (cc.Count > 0 ? " (CC " + string.Join(", ", cc) + ")" : "") + ", tema „" + txtTema.Text + "“"
                        + (prilozi.Count > 0 ? ", prilozi: " + string.Join(", ", prilozi.Select(Path.GetFileName)) : ", bez priloga") + ".");
                }
                catch (Exception ex)
                {
                    EkranOP.Poruka(this, "Mejl je poslat, ali slanje nije upisano u LOG: " + ex.Message);
                }
                UseWaitCursor = false;
                EkranOP.Poruka(this, "Uspešno poslato.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is SmtpException || ex is FormatException || ex is InvalidOperationException || ex is IOException)
            {
                UseWaitCursor = false;
                EkranOP.Greska(this, ex);
            }
        }
    }
}
