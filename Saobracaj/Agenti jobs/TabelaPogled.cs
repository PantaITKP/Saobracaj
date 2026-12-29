using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows.Forms;

namespace Saobracaj.Agenti_jobs
{
    // Gde korisnik stoji u tabeli: red po ID-u, kolona po nazivu podatka, pomeraj u oba pravca i širine kolona.
    // Vraća se posle svakog ponovnog vezivanja, jer vezivanje, širine i izbor ćelije pomeraju pogled.
    internal sealed class TabelaPogled
    {
        private readonly Dictionary<string, int> sirine = new Dictionary<string, int>();
        private readonly object kljuc, prviKljuc;
        private readonly string kolona;
        private readonly int red = -1, prvi = -1, pomeraj;
        private readonly bool dodat, prazanRed;

        internal TabelaPogled(DataGridView g)
        {
            foreach (DataGridViewColumn c in g.Columns) if (c.Visible && c.DataPropertyName != "") sirine[c.DataPropertyName] = c.Width;
            pomeraj = g.HorizontalScrollingOffset;
            prvi = g.FirstDisplayedScrollingRowIndex;
            if (prvi >= 0) prviKljuc = Kljuc(g.Rows[prvi]);
            if (g.CurrentCell == null) return;
            red = g.CurrentCell.RowIndex;
            kolona = g.CurrentCell.OwningColumn.DataPropertyName;
            prazanRed = g.CurrentRow.IsNewRow;
            var view = g.CurrentRow.DataBoundItem as DataRowView;
            dodat = !prazanRed && view != null && (view.Row.RowState == DataRowState.Added || view.Row.RowState == DataRowState.Detached);
            if (!dodat && !prazanRed) kljuc = Kljuc(g.CurrentRow);
        }

        internal bool Prazan { get { return sirine.Count == 0; } }

        internal static object Kljuc(DataGridViewRow r)
        {
            var view = r.DataBoundItem as DataRowView;
            if (view == null) return null;
            foreach (string k in new[] { "ID", "FullId" })
                if (view.Row.Table.Columns.Contains(k)) return view[k] == DBNull.Value ? null : view[k];
            return null;
        }

        internal static int Nadji(DataGridView g, object kljuc)
        {
            if (kljuc != null)
                foreach (DataGridViewRow r in g.Rows)
                {
                    object k = Kljuc(r);
                    if (k != null && Convert.ToString(k) == Convert.ToString(kljuc)) return r.Index;
                }
            return -1;
        }

        // izaberi: red koji treba označiti umesto dosadašnjeg (nov voz).
        internal void Vrati(DataGridView g, object izaberi = null)
        {
            foreach (DataGridViewColumn c in g.Columns)
            {
                int w;
                if (c.Visible && sirine.TryGetValue(c.DataPropertyName, out w) && c.Width != w) c.Width = w;
            }
            if (g.RowCount == 0) return;

            int cilj = Nadji(g, izaberi);
            bool nov = cilj >= 0;
            if (!nov && prazanRed && g.NewRowIndex >= 0) cilj = g.NewRowIndex;
            if (cilj < 0 && dodat) cilj = Nadji(g, g.Rows.Cast<DataGridViewRow>().Select(Kljuc).Where(k => k != null).OrderByDescending(k => { long n; return long.TryParse(Convert.ToString(k), out n) ? n : 0; }).FirstOrDefault());
            if (cilj < 0) cilj = Nadji(g, kljuc);
            int podataka = g.NewRowIndex >= 0 ? g.NewRowIndex : g.RowCount;
            if (cilj < 0 && red >= 0 && podataka > 0) cilj = Math.Min(red, podataka - 1);     // reda više nema: najbliži
            if (cilj < 0 && podataka > 0) cilj = 0;
            if (cilj >= 0)
            {
                DataGridViewCell celija = g.Rows[cilj].Cells.Cast<DataGridViewCell>().FirstOrDefault(x => x.Visible && x.OwningColumn.DataPropertyName == kolona && !string.IsNullOrEmpty(kolona))
                    ?? g.Rows[cilj].Cells.Cast<DataGridViewCell>().Where(x => x.Visible).OrderBy(x => x.OwningColumn.DisplayIndex).FirstOrDefault();
                if (celija != null && g.CurrentCell != celija) try { g.CurrentCell = celija; } catch (InvalidOperationException) { }
            }

            // Izbor ćelije pomera tabelu, pa se pomeraj vraća poslednji. Nov red mora da ostane u vidnom polju.
            if (prvi >= 0)
            {
                int p = Nadji(g, prviKljuc);
                if (p < 0) p = Math.Min(prvi, g.RowCount - 1);
                PrviRed(g, p);
                if (nov && !g.Rows[cilj].Displayed) PrviRed(g, cilj);
            }
            if (g.HorizontalScrollingOffset != pomeraj) g.HorizontalScrollingOffset = pomeraj;
        }

        private static void PrviRed(DataGridView g, int i)
        {
            if (i < 0 || !g.Rows[i].Visible || g.FirstDisplayedScrollingRowIndex == i) return;
            try { g.FirstDisplayedScrollingRowIndex = i; }
            catch (InvalidOperationException) { }       // tabela je previsoka ili preniska da bi se pomerila
        }
    }
}
