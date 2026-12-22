using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // OP_066: kolona OJ (organizaciona jedinica, stanica iz OP_Stanice) i potvrda današnje smene na tabu Osobe.
    // Potvrda i skidanje idu kroz zajednički servis (TurnusPlanRepo.PotvrdiDanas / SkiniPotvrdu), koji posle upisa javlja
    // PotvrdaSmene.Promenjeno; ova forma i forma Turnusi tada odmah osvežavaju taj red / ćeliju. Pri aktiviranju prozora
    // stanje danas se ponovo čita iz baze (izmena sa drugog računara).
    public partial class frmOPOsoblje
    {
        private readonly DataGridViewComboBoxColumn cmbOJ = KolonaStanice("cmbOJ", "OJStanicaID", "OJ");
        private DataGridViewCheckBoxColumn kolPotvrdjena;
        // Poslednje promene današnjeg dana po radniku (tooltip „Smena danas“ i „Potvrđena“).
        private Dictionary<int, string> promeneDanas = new Dictionary<int, string>();
        private DateTime poslednjeAktiviranje = DateTime.MinValue;
        private bool ucitanoOsoblje;
        // Kolone koje se osvežavaju iz baze bez diranja korisnikovih izmena u redu.
        private static readonly string[] KoloneStanjaDanas =
        {
            "SmenaDanas", "SmenaDanasTip", "SmenaDanasOds", "SmenaSutra", "SmenaSutraTip", "SmenaSutraOds", "Potvrdjena", "PotvrdaMoguca", "PlanDanasID", "VrstaDanas"
        };

        // 017: radnik danas na turnusu „Na poziv“ ili „Dežurstvo 24h“ – „Potvrđena“ pravi / poništava zapis radnog dana (OP_TurnusPotvrdjenDan).
        private static bool PotvrdaRadnogDana(DataRow r)
        {
            if (!r.Table.Columns.Contains("VrstaDanas") || r.IsNull("VrstaDanas")) return false;
            string v = Convert.ToString(r["VrstaDanas"]).Trim();
            return v == VrstaTurnusa.NaPoziv || v == VrstaTurnusa.Dezurstvo;
        }
        private const string KolonaPotvrde = "Potvrdjena";

        // Kolona „Potvrđena“ odmah posle „Smena danas“ (poziva DefinisiKoloneOsoba).
        private DataGridViewCheckBoxColumn NapraviKolonuPotvrde()
        {
            kolPotvrdjena = new DataGridViewCheckBoxColumn
            {
                Name = KolonaPotvrde, DataPropertyName = KolonaPotvrde, HeaderText = "Potvrđena", Width = 78, ReadOnly = true,
                ToolTipText = "Potvrda današnje smene. Klik: potvrdi / skini potvrdu (uz razlog). Sivo = danas nema radne smene."
            };
            return kolPotvrdjena;
        }

        private void PostaviPotvrduOsoblja()
        {
            PotvrdaSmene.Promenjeno += PotvrdaPromenjena;
            FormClosed += (s, e) => PotvrdaSmene.Promenjeno -= PotvrdaPromenjena;
            Activated += (s, e) =>
            {
                if (!ucitanoOsoblje || EkranOP.UcitavaSe(this) || (DateTime.Now - poslednjeAktiviranje).TotalSeconds < 5) return;
                poslednjeAktiviranje = DateTime.Now;
                var _ = OsveziStanjeDanas(null);
            };
            tabOsoblje.CellContentClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || tabOsoblje.Columns[e.ColumnIndex].Name != KolonaPotvrde) return;
                DataRow r = RedGrida(tabOsoblje, e.RowIndex);
                if (r != null) PromeniPotvrdu(r);
            };
            tabOsoblje.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || tabOsoblje.Columns[e.ColumnIndex].Name != KolonaPotvrde) return;
                DataRow r = RedGrida(tabOsoblje, e.RowIndex);
                if (r == null) return;
                if (!Bit(r, "PotvrdaMoguca") && !Bit(r, KolonaPotvrde))
                    e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = BojaNeaktivno;
            };
            tabOsoblje.CellToolTipTextNeeded += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                string ime = tabOsoblje.Columns[e.ColumnIndex].Name;
                if (ime != "SmenaDanas" && ime != KolonaPotvrde) return;
                DataRow r = RedGrida(tabOsoblje, e.RowIndex);
                if (r == null) return;
                string promene;
                promeneDanas.TryGetValue(Convert.ToInt32(r["DeSifra"]), out promene);
                string glava = ime == KolonaPotvrde && PotvrdaRadnogDana(r)
                    ? VrstaTurnusa.Naziv(Convert.ToString(r["VrstaDanas"]).Trim()) + ": " +
                      (Bit(r, KolonaPotvrde) ? "radni dan danas je potvrđen – klik poništava potvrdu (uz razlog)." : "klik potvrđuje da je radnik danas radio (zapis radnog dana).")
                    : ime == KolonaPotvrde
                    ? (Bit(r, KolonaPotvrde) ? "Potvrđeno – klik skida potvrdu (uz razlog)." : Bit(r, "PotvrdaMoguca") ? "Klik potvrđuje današnju smenu." : "Potvrda nije moguća: danas nema radne smene.")
                    : Convert.ToString(r["SmenaDanas"]);
                e.ToolTipText = (glava + (promene == null ? "" : "\n\n" + promene)).Trim();
            };
        }

        // Klik na „Potvrđena“: potvrda odmah u bazu; skidanje traži razlog (dijalog).
        private void PromeniPotvrdu(DataRow r)
        {
            int de = Convert.ToInt32(r["DeSifra"]);
            string ime = Convert.ToString(r["Naziv"]);
            DateTime danas = DateTime.Today;
            if (PotvrdaRadnogDana(r))
            {
                // 017: Na poziv / Dežurstvo 24h – zapis radnog dana (Od / Do prazni, dopunjuju se kasnije), poništenje uz razlog; istorija u bazi.
                if (Bit(r, KolonaPotvrde))
                {
                    string razlogP = DijalogRazloga.Pitaj(this, Font, "Poništi potvrdu", "Poništenje potvrde radnog dana – " + ime + ", " + danas.ToString("dd.MM.yyyy.") + ".\nRazlog (obavezno):");
                    if (razlogP == null) return;
                    var p0 = EkranOP.Ucitaj(this, () => { TurnusVrsteRepo.PonistiRadniDan(de, danas, razlogP, DateTime.Now); return true; },
                                            d => { PotvrdaSmene.Javi(de, danas); });
                    return;
                }
                var p1 = EkranOP.Ucitaj(this, () => TurnusVrsteRepo.PotvrdiRadniDan(de, danas, null, null, null, PotvrdaSmene.FormaOsoblje, DateTime.Now),
                                        d => { PotvrdaSmene.Javi(de, danas); });
                return;
            }
            if (Bit(r, KolonaPotvrde))
            {
                string razlog = DijalogRazloga.Pitaj(this, Font, "Skini potvrdu", "Skidanje potvrde današnje smene – " + ime + ".\nRazlog (obavezno):");
                if (razlog == null) return;
                var _ = EkranOP.Ucitaj(this, () => TurnusPlanRepo.SkiniPotvrdu(de, razlog, PotvrdaSmene.FormaOsoblje, danas), d => { });
                return;
            }
            if (!Bit(r, "PotvrdaMoguca"))
            {
                var __ = EkranOP.Ucitaj(this, () => PotvrdaSmene.ZastoNeMoze(TurnusPlanRepo.DanasRadnika(de, danas), danas),
                    z => EkranOP.Poruka(this, "Potvrda nije moguća (" + ime + "): " + (z ?? "stanje se promenilo – osvežite prikaz.")));
                if (r != null) { var ___ = OsveziStanjeDanas(de); }
                return;
            }
            var ____ = EkranOP.Ucitaj(this, () => TurnusPlanRepo.PotvrdiDanas(de, PotvrdaSmene.FormaOsoblje, danas), d => { });
        }

        // Obaveštenje servisa (može doći sa pozadinske niti): osveži red tog radnika ako je dan danas ili sutra.
        private void PotvrdaPromenjena(int deSifra, DateTime datum)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (datum != DateTime.Today && datum != DateTime.Today.AddDays(1)) return;
            try { BeginInvoke((Action)(() => { if (!IsDisposed) { var _ = OsveziStanjeDanas(deSifra); } })); }
            catch (InvalidOperationException) { }
        }

        // Stanje danas / sutra i potvrda iz baze: jedan radnik (deSifra) ili svi (null). Korisnikove neusačuvane izmene u redu ostaju.
        private async Task OsveziStanjeDanas(int? deSifra)
        {
            var t = tabOsoblje.DataSource as DataTable;
            if (t == null) return;
            List<int> radnici = deSifra.HasValue ? new List<int> { deSifra.Value } : t.Rows.Cast<DataRow>().Select(x => Convert.ToInt32(x["DeSifra"])).ToList();
            await EkranOP.Ucitaj(this, () => new
            {
                Redovi = deSifra.HasValue ? new[] { OsobljeRepo.Radnik(deSifra.Value) }.Where(x => x != null).ToList()
                                          : OsobljeRepo.Svi(false).Rows.Cast<DataRow>().ToList(),
                Promene = TurnusPlanRepo.PoslednjePromene(radnici, DateTime.Today, 6)
            }, p =>
            {
                var tabela = tabOsoblje.DataSource as DataTable;
                if (tabela == null) return;
                foreach (DataRow izvor in p.Redovi)
                {
                    int de = Convert.ToInt32(izvor["DeSifra"]);
                    DataRow cilj = tabela.Rows.Cast<DataRow>().FirstOrDefault(x => x.RowState != DataRowState.Deleted && Convert.ToInt32(x["DeSifra"]) == de);
                    if (cilj != null) PrepisiStanjeDanas(cilj, izvor);
                }
                foreach (int de in radnici)
                {
                    string tekst;
                    if (p.Promene.TryGetValue(de, out tekst)) promeneDanas[de] = tekst; else promeneDanas.Remove(de);
                }
                tabOsoblje.Invalidate();
            });
        }

        private static void PrepisiStanjeDanas(DataRow cilj, DataRow izvor)
        {
            bool bezIzmena = cilj.RowState == DataRowState.Unchanged && !cilj.HasVersion(DataRowVersion.Proposed);
            bool promena = false;
            foreach (string k in KoloneStanjaDanas)
            {
                if (!cilj.Table.Columns.Contains(k) || !izvor.Table.Columns.Contains(k)) continue;
                if (Equals(cilj[k], izvor[k])) continue;
                cilj[k] = izvor[k];
                promena = true;
            }
            // Red bez korisnikovih izmena ostaje „neizmenjen“ (Sačuvaj ga ne šalje); izmenjen red zadržava svoje izmene.
            if (promena && bezIzmena) cilj.AcceptChanges();
        }

        // Tooltip „Smena danas“ za sve prikazane radnike (posle Osveži).
        private async Task UcitajPromeneDanas()
        {
            var t = tabOsoblje.DataSource as DataTable;
            if (t == null) return;
            List<int> radnici = t.Rows.Cast<DataRow>().Select(x => Convert.ToInt32(x["DeSifra"])).ToList();
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.PoslednjePromene(radnici, DateTime.Today, 6), d => { promeneDanas = d; ucitanoOsoblje = true; });
        }

        // Nazivi stanica za sortiranje combo kolona po nazivu (Matična stanica, OJ).
        private void PostaviNaziveStanica(DataTable osobe)
        {
            foreach (string k in new[] { "MaticnaNaziv", "OJNaziv" })
                if (!osobe.Columns.Contains(k)) osobe.Columns.Add(k, typeof(string));
            foreach (DataRow o in osobe.Rows)
            {
                o["MaticnaNaziv"] = NazivStanice(o, "MaticnaStanicaID");
                o["OJNaziv"] = NazivStanice(o, "OJStanicaID");
            }
        }

        private object NazivStanice(DataRow o, string kolona)
        {
            if (!o.Table.Columns.Contains(kolona) || o.IsNull(kolona)) return DBNull.Value;
            string n;
            return naziviStanica.TryGetValue(Convert.ToInt32(o[kolona]), out n) ? (object)n : DBNull.Value;
        }

        // Izbor stanice u combo koloni: naziv za sortiranje.
        private void StanicaIzabrana(DataRow r, DataGridViewColumn kolona)
        {
            string nazivKol = kolona == cmbOJ ? "OJNaziv" : "MaticnaNaziv";
            if (!r.Table.Columns.Contains(nazivKol)) return;
            object naziv = NazivStanice(r, kolona.DataPropertyName);
            if (!Equals(r[nazivKol], naziv)) r[nazivKol] = naziv;
        }

        private string KolonaSortiranja(DataGridViewColumn kolona)
        {
            if (kolona == cmbTurnus) return "TurnusNaziv";
            if (kolona == cmbMaticna) return "MaticnaNaziv";
            if (kolona == cmbOJ) return "OJNaziv";
            return kolona.DataPropertyName;
        }
    }
}
