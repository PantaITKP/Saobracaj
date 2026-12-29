using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Saobracaj.Agenti_jobs
{
    internal static class PlanTextView
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SendMessage")]
        private static extern IntPtr SendMessagePoint(IntPtr h, int msg, IntPtr w, ref Point l);
        private const int EM_GETSCROLLPOS = 0x04DD, EM_SETSCROLLPOS = 0x04DE;

        // Zamena teksta bez pomeranja kursora i pogleda. mesto: gde je isto mesto u novom tekstu.
        internal static void Zameni(RichTextBox box, string tekst, Func<int, int> mesto)
        {
            if (box.Text == tekst) return;
            int a = box.SelectionStart, b = a + box.SelectionLength;
            var pogled = new Point();
            SendMessagePoint(box.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref pogled);
            box.Text = tekst;
            a = Math.Max(0, Math.Min(mesto(a), box.TextLength));
            b = Math.Max(a, Math.Min(mesto(b), box.TextLength));
            box.Select(a, b - a);
            SendMessagePoint(box.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref pogled);
        }

        internal static void Paint(RichTextBox box, PlanSnapshot plan)
        {
            int start = box.SelectionStart, length = box.SelectionLength;
            int line = (int)SendMessage(box.Handle, 0x00CE, IntPtr.Zero, IntPtr.Zero);
            if (box.Text != plan.Text)
                box.Text = plan.Text;
            box.SelectAll();
            box.SelectionBackColor = box.BackColor;
            foreach (var mark in plan.Marks)
                if (mark.Start >= 0 && mark.Length > 0 && mark.Start <= box.TextLength - mark.Length && box.Text.Substring(mark.Start, mark.Length) == mark.Text)
                {
                    box.Select(mark.Start, mark.Length);
                    box.SelectionBackColor = Color.LightGreen;
                }

            box.Select(Math.Min(start, box.TextLength), Math.Min(length, Math.Max(0, box.TextLength - start)));
            int now = (int)SendMessage(box.Handle, 0x00CE, IntPtr.Zero, IntPtr.Zero);
            SendMessage(box.Handle, 0x00B6, IntPtr.Zero, (IntPtr)(line - now));
        }
    }
}
