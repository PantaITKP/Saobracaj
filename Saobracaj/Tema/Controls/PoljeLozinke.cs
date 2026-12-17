using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Saobracaj.Tema.Controls
{
    /// <summary>
    /// Polje za lozinku koje tekst ne daje drugim procesima (009, Faza 0).
    /// Windows ne štiti WM_GETTEXT polja sa ES_PASSWORD kada ga šalje drugi proces,
    /// a podrazumevani AccessibleObject obicnog TextBox-a vraca upisani tekst kao Name.
    /// Zato: poruke koje citaju tekst (ili skidaju masku) a stignu iz druge niti
    /// dobijaju prazan odgovor, a UI Automation / MSAA vide samo naziv „Lozinka”.
    /// Sopstveni kod (Text na UI niti) radi kao i do sada.
    /// </summary>
    [ToolboxItem(true)]
    public class PoljeLozinke : Syncfusion.Windows.Forms.Tools.TextBoxExt
    {
        private const int WM_GETTEXT = 0x000D;
        private const int WM_GETTEXTLENGTH = 0x000E;
        private const int EM_GETLINE = 0x00C4;
        private const int EM_SETPASSWORDCHAR = 0x00CC;
        private const int ISMEX_SEND = 0x00000001;

        [DllImport("user32.dll")]
        private static extern int InSendMessageEx(IntPtr lpReserved);

        public PoljeLozinke()
        {
            UseSystemPasswordChar = true;
            AccessibleName = "Lozinka";
        }

        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WM_GETTEXT || m.Msg == WM_GETTEXTLENGTH || m.Msg == EM_GETLINE || m.Msg == EM_SETPASSWORDCHAR)
                && IzDrugeNiti())
            {
                if (m.Msg == WM_GETTEXT && m.WParam != IntPtr.Zero && m.LParam != IntPtr.Zero)
                    Marshal.WriteInt16(m.LParam, 0);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private static bool IzDrugeNiti()
        {
            try { return (InSendMessageEx(IntPtr.Zero) & ISMEX_SEND) != 0; }
            catch { return true; }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new PristupLozinci(this);
        }

        private sealed class PristupLozinci : ControlAccessibleObject
        {
            public PristupLozinci(Control vlasnik) : base(vlasnik) { }

            public override string Name
            {
                get { return string.IsNullOrEmpty(Owner.AccessibleName) ? "Lozinka" : Owner.AccessibleName; }
                set { }
            }

            public override string Value
            {
                get { return string.Empty; }
                set { }
            }
        }
    }
}
