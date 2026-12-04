using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Poznavanje pruge (dorada 2): deo pruge Od–Do iz mesta pruge sa stanicom („RB – Naziv“), dugme „Cela pruga“
    // i rok važenja sa „Trajno“. Od = Do je dozvoljeno – samo upozorenje (odluka 3.12.).
    // Menja se samo prosleđena stavka; vraća true ako je dijalog potvrđen.
    internal static class DijalogPoznavanjePruge
    {
        internal static bool Prikazi(IWin32Window vlasnik, string radnik, string pruga, IList<MestoNaPruzi> mesta, StavkaMatrice s)
        {
            if (mesta == null || mesta.Count == 0)
            {
                MessageBox.Show(vlasnik, "Pruga „" + pruga + "“ nema nijedno mesto sa stanicom, pa se deo pruge ne može izabrati.", "Poznavanje pruge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            using (var d = new MaliDijalog("Poznavanje pruge"))
            {
                d.Natpis(radnik + " – " + pruga);
                string[] stavke = mesta.Select(m => m.RB + " – " + m.Naziv).ToArray();
                ComboBox od = d.Izbor("Od", stavke);
                ComboBox doM = d.Izbor("Do", stavke);
                od.SelectedIndex = Indeks(mesta, s.OdID, false);
                doM.SelectedIndex = Indeks(mesta, s.DoID, true);
                d.Dugme("Cela pruga", (o, e) => { od.SelectedIndex = 0; doM.SelectedIndex = stavke.Length - 1; });
                CheckBox trajno = d.Cekiranje("Trajno (bez roka)", !s.VaziDo.HasValue);
                DateTimePicker datum = d.Datum("Važi do", s.VaziDo ?? DateTime.Today.AddYears(1));
                datum.Enabled = !trajno.Checked;
                trajno.CheckedChanged += (o, e) => datum.Enabled = !trajno.Checked;
                if (!d.Prikazi(vlasnik)) return false;

                MestoNaPruzi a = mesta[od.SelectedIndex], b = mesta[doM.SelectedIndex];
                if (a.StanicaID == b.StanicaID)
                    MessageBox.Show(vlasnik, "Od i Do su ista stanica (" + a.Naziv + "). Upisuje se tako, ali proverite izbor.", "Poznavanje pruge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                s.OdID = a.StanicaID;
                s.DoID = b.StanicaID;
                s.VaziDo = trajno.Checked ? (DateTime?)null : datum.Value.Date;
                return true;
            }
        }

        // Od: prvo mesto sa tom stanicom, Do: poslednje; nepoznata ili prazna stanica = kraj cele pruge.
        private static int Indeks(IList<MestoNaPruzi> mesta, int? stanica, bool kraj)
        {
            int i = -1;
            if (stanica.HasValue)
                for (int k = 0; k < mesta.Count; k++)
                    if (mesta[k].StanicaID == stanica.Value) { i = k; if (!kraj) break; }
            return i >= 0 ? i : kraj ? mesta.Count - 1 : 0;
        }
    }
}
