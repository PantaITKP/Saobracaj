using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Deo teksta sa podlogom.
    internal sealed class MestoUTekstu
    {
        internal int Od, Duzina;
        internal Color Podloga = Color.Empty, Slova = Color.Empty;
    }

    // Nalepljen tekst plana operatike: čist tekst (lepljenje bez formata), sa obojenim rečenicama. Koristi ga pregled teksta i prikaz originala uz plan.
    internal sealed class TekstSaMestima : RichTextBox
    {
        private const int WM_SETREDRAW = 0x000B, EM_GETSCROLLPOS = 0x04DD, EM_SETSCROLLPOS = 0x04DE;

        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int poruka, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int poruka, IntPtr w, ref Point l);

        internal event Action<int> KlikNaZnak;
        internal bool Boji { get; private set; }

        internal TekstSaMestima()
        {
            BorderStyle = BorderStyle.None;
            BackColor = Color.White;
            DetectUrls = false;
            HideSelection = false;
            AcceptsTab = false;
            Font = Theme.Tekstualni(10f);
        }

        internal void Nalepi() { if (!ReadOnly && Clipboard.ContainsText()) SelectedText = Clipboard.GetText(); }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Control | Keys.V) || k == (Keys.Shift | Keys.Insert)) { Nalepi(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && SelectionLength == 0 && TextLength > 0 && KlikNaZnak != null) KlikNaZnak(GetCharIndexFromPosition(e.Location));
        }

        // Kursor i mesto na kome je tekst ostaju, osim kad treba pokazati izabranu rečenicu.
        internal void Oboji(IEnumerable<MestoUTekstu> mesta, int? pokazi = null)
        {
            if (!IsHandleCreated) CreateHandle();
            int start = SelectionStart, duz = SelectionLength;
            var p = new Point();
            SendMessage(Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref p);
            SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            Boji = true;
            try
            {
                SelectAll();
                SelectionBackColor = BackColor;
                SelectionColor = Theme.Tekst;
                foreach (MestoUTekstu m in mesta.Where(q => q.Od >= 0 && q.Duzina > 0 && q.Od < TextLength))
                {
                    Select(m.Od, Math.Min(m.Duzina, TextLength - m.Od));
                    if (m.Podloga != Color.Empty) SelectionBackColor = m.Podloga;
                    if (m.Slova != Color.Empty) SelectionColor = m.Slova;
                }
                Select(Math.Min(start, TextLength), duz);
                SendMessage(Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref p);
                if (pokazi.HasValue && !Vidi(pokazi.Value)) { Select(Math.Min(pokazi.Value, TextLength), 0); ScrollToCaret(); }
            }
            finally
            {
                Boji = false;
                SendMessage(Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                Invalidate();
            }
        }

        private bool Vidi(int znak)
        {
            Point t = GetPositionFromCharIndex(Math.Min(znak, TextLength));
            return t.Y >= 0 && t.Y < ClientSize.Height - Font.Height * 2;
        }

        // Kontrola prelom reda broji kao jedan znak, a sačuvan tekst ga može imati kao dva.
        internal static int Mesto(string tekst, int i)
        {
            int n = 0;
            for (int k = 0; k < i && k < tekst.Length - 1; k++) if (tekst[k] == '\r' && tekst[k + 1] == '\n') n++;
            return i - n;
        }
    }
}
