using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Krsne slave (OP_068, KP-26-12-14): slava svakog aktivnog zaposlenog (dbo.Delavci A / G, samo čitanje) i šifarnik slava.
    // Dan slave je neradni dan u turnusu (odsustvo SL): posle čuvanja se plan radnika usklađuje od sutra; ručni i potvrđeni dani se
    // samo navode. Pristup kao forma Osoblje (kod forme Krsne slave nije upisan u dbo.Forme).
    public partial class frmOPKrsneSlave : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPKrsneSlave";
        public bool Pravo { get; }

        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private const string BezSlave = "Bez slave";

        // Radnici: kolone definiše forma (Šifra, Zaposleni, Slava, Datum, Napomena); SlavaNaziv služi za sortiranje i filter.
        private readonly DataGridView tabRadnici = EkranOP.NovaTabela("SlavaNaziv");
        private readonly DataGridViewComboBoxColumn kolSlava = new DataGridViewComboBoxColumn
        {
            Name = "kolSlava", DataPropertyName = "SlavaID", HeaderText = "Slava", DisplayMember = "Prikaz", ValueMember = "ID",
            DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing, FlatStyle = FlatStyle.Flat, Width = 200, SortMode = DataGridViewColumnSortMode.NotSortable
        };
        private readonly ComboBox cbPrikaz = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox txtIme = new TextBox();
        private readonly Saobracaj.Tema.Controls.KarticaPolja kartRadnici = new Saobracaj.Tema.Controls.KarticaPolja("Slava radnika");
        private readonly Label lblStanje = new Label();

        // Šifarnik slava.
        private readonly DataGridView tabSlave = EkranOP.NovaTabela("ID", "Dan", "Mesec", "Pokretna", "DatumOveGodine", "DatumUnos", "Izmenio", "DatumIzmene");
        private readonly UredjivacReda poljaSlave = new UredjivacReda("Šifarnik slava");
        private readonly ComboBox cbGodina = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private Button btnAktivna;

        private DataTable slave;            // šifarnik (OP_Slava) za izabranu godinu
        private DataTable izborSlave;       // izvor combo kolone: prazno + slave
        private string sortRadnika;
        private bool filtriram, menjamDatum;

        public frmOPKrsneSlave()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(frmOPOsoblje.code);
        }

        private int Godina
        {
            get { return cbGodina.SelectedItem == null ? DateTime.Today.Year : Convert.ToInt32(cbGodina.SelectedItem); }
        }

        // ---------- Učitavanje ----------

        private async Task Osvezi()
        {
            if (ImaNesacuvano() && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene slava radnika. Osvežiti bez čuvanja?")) return;
            int godina = Godina;
            await EkranOP.Ucitaj(this, () =>
            {
                if (!SlaveRepo.Postoji()) throw new InvalidOperationException("U bazi nema tabela krsnih slava. Pokrenite skriptu OP_068_Krsne_slave.sql.");
                return new { R = SlaveRepo.Radnici(), S = SlaveRepo.Slave(godina), P = SlaveRepo.Pokretne() };
            }, p =>
            {
                p.P.Columns.Add("Prikaz", typeof(string), "Kod + ' – ' + Naziv");
                poljaSlave.IzvorIzbora("Pokretna", p.P, "Prikaz", "Kod", true);
                PrikaziSlave(p.S);
                PrikaziRadnike(p.R);
            });
        }

        private async Task OsveziSlave()
        {
            int godina = Godina;
            int? izabrana = poljaSlave.ID;
            await EkranOP.Ucitaj(this, () => SlaveRepo.Slave(godina), t =>
            {
                PrikaziSlave(t);
                if (izabrana.HasValue) IzaberiSlavu(izabrana.Value);
                // Datum radnika zavisi od šifarnika (promena datuma slave).
                if (tabRadnici.DataSource is DataTable r) PopuniDatume(r);
                tabRadnici.Invalidate();
            });
        }

        private void PrikaziSlave(DataTable t)
        {
            t.Columns.Add("Datum", typeof(string));
            t.Columns.Add("DatumUnos", typeof(string));
            foreach (DataRow r in t.Rows)
            {
                int? dan = r.IsNull("Dan") ? (int?)null : Convert.ToInt32(r["Dan"]);
                int? mesec = r.IsNull("Mesec") ? (int?)null : Convert.ToInt32(r["Mesec"]);
                string pok = r.IsNull("Pokretna") ? null : Convert.ToString(r["Pokretna"]).Trim();
                r["Datum"] = dan.HasValue && mesec.HasValue && pok == null ? KrsnaSlava.DanMesec(dan.Value, mesec.Value)
                           : pok != null ? "pokretna (" + pok + ")" : "";
                r["DatumUnos"] = dan.HasValue && mesec.HasValue ? KrsnaSlava.DanMesec(dan.Value, mesec.Value) : "";
            }
            t.AcceptChanges();
            slave = t;
            // Izvor combo kolone: prazno = bez slave; neaktivna se vidi samo kod radnika koji je već ima (izbor se proverava).
            var izbor = new DataTable();
            izbor.Columns.Add("ID", typeof(int));
            izbor.Columns.Add("Prikaz", typeof(string));
            izbor.Rows.Add(DBNull.Value, "");
            foreach (DataRow r in t.Rows)
                izbor.Rows.Add(Convert.ToInt32(r["ID"]), Convert.ToString(r["Naziv"]) + (Convert.ToBoolean(r["Aktivna"]) ? "" : " (neaktivna)"));
            izborSlave = izbor;
            kolSlava.DataSource = izbor;
            tabSlave.DataSource = t;
        }

        private void PrikaziRadnike(DataTable t)
        {
            t.Columns.Add("SlavaNaziv", typeof(string));
            t.Columns["Datum"].ReadOnly = false;
            t.Columns["Datum"].MaxLength = 60;
            PopuniDatume(t);
            t.AcceptChanges();
            if (sortRadnika != null) { t.Locale = Srpski; t.DefaultView.Sort = sortRadnika; }
            tabRadnici.DataSource = t;
            PrimeniFilter();
        }

        // Datum i naziv slave radnika iz šifarnika (ne menja stanje reda: kolone su samo za prikaz).
        private void PopuniDatume(DataTable t)
        {
            foreach (DataRow r in t.Rows)
            {
                if (r.RowState == DataRowState.Deleted) continue;
                bool bio = r.RowState == DataRowState.Unchanged;
                DataRow s = SlavaReda(r);
                r["Datum"] = s == null ? "" : TekstDatuma(s);
                r["SlavaNaziv"] = s == null ? (object)DBNull.Value : Convert.ToString(s["Naziv"]);
                if (bio) r.AcceptChanges();
            }
        }

        private DataRow SlavaReda(DataRow radnik)
        {
            if (radnik.IsNull("SlavaID") || slave == null) return null;
            int id = Convert.ToInt32(radnik["SlavaID"]);
            return slave.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["ID"]) == id);
        }

        private static string TekstDatuma(DataRow s)
        {
            return KrsnaSlava.TekstDatuma(s.IsNull("Dan") ? (int?)null : Convert.ToInt32(s["Dan"]), s.IsNull("Mesec") ? (int?)null : Convert.ToInt32(s["Mesec"]),
                                          s.IsNull("Pokretna") ? null : Convert.ToString(s["Pokretna"]), s.IsNull("DatumOveGodine") ? (DateTime?)null : Convert.ToDateTime(s["DatumOveGodine"]));
        }

        // ---------- Filter i sortiranje radnika ----------

        // Redovi se skrivaju u gridu (RowFilter koristi filter u zaglavlju kolona) – kao na formi Osoblje.
        private void PrimeniFilter()
        {
            if (filtriram || !(tabRadnici.DataSource is DataTable)) return;
            filtriram = true;
            try
            {
                int? izabran = IzabranRadnik;
                tabRadnici.EndEdit();
                tabRadnici.CurrentCell = null;
                string ime = Saobracaj.Agenti_jobs.StationNames.Normalize(txtIme.Text.Trim());
                int prikaz = cbPrikaz.SelectedIndex;
                int vidljivih = 0, bez = 0;
                foreach (DataGridViewRow g in tabRadnici.Rows)
                {
                    var r = (g.DataBoundItem as DataRowView)?.Row;
                    if (r == null) continue;
                    bool ima = !r.IsNull("SlavaID");
                    if (!ima) bez++;
                    bool vidi = (prikaz <= 0 || (prikaz == 1 && !ima) || (prikaz == 2 && ima))
                                && (ime.Length == 0 || Saobracaj.Agenti_jobs.StationNames.Normalize(Convert.ToString(r["Zaposleni"])).Contains(ime));
                    if (g.Visible != vidi) g.Visible = vidi;
                    if (vidi) vidljivih++;
                }
                lblStanje.Text = "Prikazano " + vidljivih + " od " + tabRadnici.Rows.Count + " radnika; bez slave: " + bez + ".";
                IzaberiRadnika(izabran);
            }
            finally { filtriram = false; }
        }

        private int? IzabranRadnik
        {
            get
            {
                DataRow r = EkranOP.Izabran(tabRadnici);
                return r == null ? (int?)null : Convert.ToInt32(r["DeSifra"]);
            }
        }

        private void IzaberiRadnika(int? sifra)
        {
            if (!sifra.HasValue) return;
            foreach (DataGridViewRow g in tabRadnici.Rows)
            {
                var r = (g.DataBoundItem as DataRowView)?.Row;
                if (r != null && g.Visible && Convert.ToInt32(r["DeSifra"]) == sifra.Value)
                {
                    tabRadnici.CurrentCell = g.Cells["Zaposleni"];
                    return;
                }
            }
        }

        private void SortirajRadnike(DataGridViewColumn kolona, bool rastuce)
        {
            var t = tabRadnici.DataSource as DataTable;
            if (t == null) return;
            int? izabran = IzabranRadnik;
            tabRadnici.EndEdit();
            string k = kolona == kolSlava ? "SlavaNaziv" : kolona.DataPropertyName;
            sortRadnika = "[" + k + "] " + (rastuce ? "ASC" : "DESC");
            t.Locale = Srpski;
            t.DefaultView.Sort = sortRadnika;
            PrimeniFilter();
            IzaberiRadnika(izabran);
        }

        private object PrikazZaFilter(string kolona, object v)
        {
            if (kolona != "SlavaID") return v;
            if (v == null || v == DBNull.Value) return BezSlave;
            DataRow s = slave == null ? null : slave.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["ID"]) == Convert.ToInt32(v));
            return s == null ? v : s["Naziv"];
        }

        // ---------- Izmena slave radnika ----------

        // Izbor iz combo-a: neaktivna slava se ne bira za radnika koji je nije imao.
        private void SlavaPromenjena(int red)
        {
            DataRow r = RedGrida(red);
            if (r == null) return;
            if (!r.IsNull("SlavaID"))
            {
                DataRow s = SlavaReda(r);
                object stara = r.HasVersion(DataRowVersion.Original) ? r["SlavaID", DataRowVersion.Original] : DBNull.Value;
                if (s != null && !Convert.ToBoolean(s["Aktivna"]) && !Equals(stara, r["SlavaID"]))
                {
                    EkranOP.Poruka(this, "Slava „" + s["Naziv"] + "“ je deaktivirana i ne bira se za nove radnike. Aktivirajte je u šifarniku ako je potrebna.");
                    r["SlavaID"] = stara;
                }
            }
            DataRow nova = SlavaReda(r);
            r["Datum"] = nova == null ? "" : TekstDatuma(nova);
            r["SlavaNaziv"] = nova == null ? (object)DBNull.Value : Convert.ToString(nova["Naziv"]);
        }

        // Kucanje „DD.MM“ u koloni Datum bira slavu sa tim datumom: jedna – izabere se; više – izbor; nijedna – ponuda nove slave.
        private void DatumUnet(int red)
        {
            if (menjamDatum) return;
            DataRow r = RedGrida(red);
            if (r == null) return;
            string uneto = Convert.ToString(r["Datum"]).Trim();
            DataRow trenutna = SlavaReda(r);
            string ocekivano = trenutna == null ? "" : TekstDatuma(trenutna);
            menjamDatum = true;
            try
            {
                if (uneto == ocekivano) return;
                if (uneto.Length == 0) { r["Datum"] = ocekivano; return; }
                int dan, mesec;
                if (!KrsnaSlava.ParsirajDanMesec(uneto, out dan, out mesec))
                {
                    EkranOP.Poruka(this, "Datum slave se unosi kao DD.MM (npr. 19.12). Pokretnu slavu (Lazareva subota, Svete Trojice) izaberite u koloni Slava.");
                    r["Datum"] = ocekivano;
                    return;
                }
                List<DataRow> kandidati = slave.Rows.Cast<DataRow>()
                    .Where(s => Convert.ToBoolean(s["Aktivna"]) && !s.IsNull("Dan") && !s.IsNull("Mesec") && Convert.ToInt32(s["Dan"]) == dan && Convert.ToInt32(s["Mesec"]) == mesec)
                    .OrderBy(s => Convert.ToString(s["Naziv"]), StringComparer.Create(Srpski, true)).ToList();
                int? izabrana = null;
                string naziv = Convert.ToString(r["Zaposleni"]);
                if (kandidati.Count == 1) izabrana = Convert.ToInt32(kandidati[0]["ID"]);
                else if (kandidati.Count > 1)
                {
                    using (var d = new MaliDijalog("Slava – " + naziv))
                    {
                        d.Natpis("Na " + KrsnaSlava.DanMesec(dan, mesec) + ". pada više slava u šifarniku. Izaberite slavu radnika.");
                        ComboBox c = d.Izbor("Slava", kandidati.Select(s => Convert.ToString(s["Naziv"])).ToArray());
                        if (d.Prikazi(this) && c.SelectedIndex >= 0) izabrana = Convert.ToInt32(kandidati[c.SelectedIndex]["ID"]);
                    }
                }
                else izabrana = NovaSlavaZaDatum(naziv, dan, mesec);
                if (izabrana.HasValue) r["SlavaID"] = izabrana.Value;
                DataRow s2 = SlavaReda(r);
                r["Datum"] = s2 == null ? "" : TekstDatuma(s2);
                r["SlavaNaziv"] = s2 == null ? (object)DBNull.Value : Convert.ToString(s2["Naziv"]);
            }
            finally { menjamDatum = false; }
        }

        // Nema slave sa tim datumom: ponuda nove slave u šifarniku (upisuje se odmah; slava radnika tek na Sačuvaj).
        private int? NovaSlavaZaDatum(string radnik, int dan, int mesec)
        {
            if (!EkranOP.Potvrdi(this, "U šifarniku nema aktivne slave na " + KrsnaSlava.DanMesec(dan, mesec) + ". Dodati novu slavu?")) return null;
            string naziv;
            using (var d = new MaliDijalog("Nova slava (" + radnik + ")"))
            {
                TextBox t = d.Tekst("Naziv slave");
                d.Natpis("Datum: " + KrsnaSlava.DanMesec(dan, mesec) + " (svake godine)");
                if (!d.Prikazi(this)) return null;
                naziv = t.Text.Trim();
            }
            int id = 0;
            var red = new SlavaRed { Naziv = naziv, Dan = dan, Mesec = mesec, Aktivna = true };
            if (!EkranOP.Izvrsi(this, () => id = SlaveRepo.Dodaj(red))) return null;
            // Šifarnik u memoriji dobija novu slavu odmah (combo i datum); grid šifarnika se osvežava posle.
            DataRow s = slave.NewRow();
            s["ID"] = id; s["Naziv"] = naziv; s["Dan"] = dan; s["Mesec"] = mesec; s["Aktivna"] = true; s["Radnika"] = 0;
            s["Datum"] = KrsnaSlava.DanMesec(dan, mesec); s["DatumUnos"] = s["Datum"];
            slave.Rows.Add(s);
            slave.AcceptChanges();
            izborSlave.Rows.Add(id, naziv);
            var _ = OsveziSlave();
            return id;
        }

        private DataRow RedGrida(int red)
        {
            return red < 0 || red >= tabRadnici.Rows.Count ? null : (tabRadnici.Rows[red].DataBoundItem as DataRowView)?.Row;
        }

        // Izmenjeni radnici: slava ili napomena različita od učitane (Datum i SlavaNaziv su samo prikaz).
        private List<IzmenaSlaveRadnika> Izmene()
        {
            tabRadnici.EndEdit();
            var t = tabRadnici.DataSource as DataTable;
            var lista = new List<IzmenaSlaveRadnika>();
            if (t == null) return lista;
            foreach (DataRow r in t.Rows)
            {
                if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
                if (r.RowState != DataRowState.Modified) continue;
                object staraS = r["SlavaID", DataRowVersion.Original], novaS = r["SlavaID"];
                string staraN = Convert.ToString(r["Napomena", DataRowVersion.Original]).Trim(), novaN = Convert.ToString(r["Napomena"]).Trim();
                if (Equals(staraS, novaS) && staraN == novaN) continue;
                lista.Add(new IzmenaSlaveRadnika
                {
                    DeSifra = Convert.ToInt32(r["DeSifra"]), Naziv = Convert.ToString(r["Zaposleni"]),
                    StaraSlavaID = staraS == DBNull.Value ? (int?)null : Convert.ToInt32(staraS),
                    NovaSlavaID = novaS == DBNull.Value ? (int?)null : Convert.ToInt32(novaS),
                    Napomena = novaN
                });
            }
            return lista;
        }

        private bool ImaNesacuvano()
        {
            return Izmene().Count > 0;
        }

        private async Task SacuvajRadnike()
        {
            List<IzmenaSlaveRadnika> izmene = Izmene();
            if (izmene.Count == 0) { EkranOP.Poruka(this, "Nema izmena slava radnika."); return; }
            DateTime sada = DateTime.Now;
            string poruka = null;
            await EkranOP.Ucitaj(this, () =>
            {
                List<int> promenjeni = SlaveRepo.SacuvajRadnike(izmene);
                TurnusPlanRepo.RezultatUskladjivanja rez = TurnusPlanRepo.UskladiPosleSlave(promenjeni, sada);
                return "Sačuvano: " + izmene.Count + " " + TurnusStavke.Mnozina(izmene.Count, "radnik", "radnika", "radnika") +
                       (promenjeni.Count > 0 ? " (promenjena slava: " + promenjeni.Count + ")." : ".") + OpisPlana(rez);
            }, p => poruka = p);
            if (poruka == null) return;
            foreach (DataRow r in ((DataTable)tabRadnici.DataSource).Rows) r.AcceptChanges();
            EkranOP.Poruka(this, poruka);
            await Osvezi();
        }

        // Rezultat usklađivanja plana turnusa (samo kada ima plana ili ručnih dana).
        private static string OpisPlana(TurnusPlanRepo.RezultatUskladjivanja rez)
        {
            if (rez == null || rez.Promenjeno.Count + rez.Rucni.Count == 0) return "";
            return "\n\nPlan turnusa (od sutra):\n" + rez.Opis;
        }

        // ---------- Šifarnik ----------

        private void IzaberiSlavu(int id)
        {
            foreach (DataGridViewRow g in tabSlave.Rows)
            {
                var r = (g.DataBoundItem as DataRowView)?.Row;
                if (r != null && Convert.ToInt32(r["ID"]) == id) { tabSlave.CurrentCell = g.Cells["Naziv"]; return; }
            }
        }

        private SlavaRed CitajSlavu()
        {
            string unos = poljaSlave.Tekst("DatumUnos");
            string pokretna = ((ComboBox)poljaSlave.Polje("Pokretna")).SelectedValue as string;
            if (string.IsNullOrWhiteSpace(pokretna)) pokretna = null;
            int dan = 0, mesec = 0;
            bool imaDatum = unos.Length > 0;
            if (imaDatum && !KrsnaSlava.ParsirajDanMesec(unos, out dan, out mesec))
                throw new FormatException("Datum slave se unosi kao DD.MM (npr. 19.12); 29.02. nije dozvoljen.");
            return new SlavaRed
            {
                Naziv = poljaSlave.Tekst("Naziv"), Dan = imaDatum ? dan : (int?)null, Mesec = imaDatum ? mesec : (int?)null,
                Pokretna = pokretna?.Trim(), Aktivna = poljaSlave.Cek("Aktivna")
            };
        }

        private async Task SacuvajSlavu()
        {
            SlavaRed red = null;
            if (!EkranOP.Izvrsi(this, () => red = CitajSlavu())) return;
            int? id = poljaSlave.ID;
            if (id.HasValue && poljaSlave.Red != null && Convert.ToInt32(poljaSlave.Red["Radnika"]) > 0)
            {
                bool pomeren = Convert.ToString(poljaSlave.Red["DatumUnos"]) != (red.Dan.HasValue ? KrsnaSlava.DanMesec(red.Dan.Value, red.Mesec.Value) : "")
                               || (poljaSlave.Red.IsNull("Pokretna") ? null : Convert.ToString(poljaSlave.Red["Pokretna"]).Trim()) != red.Pokretna;
                if (pomeren && !EkranOP.Potvrdi(this, "Slavu „" + poljaSlave.Red["Naziv"] + "“ ima " + poljaSlave.Red["Radnika"] + " radnika. Promena datuma pomera njihov neradni dan " +
                                                       "(plan turnusa se usklađuje od sutra). Nastaviti?")) return;
            }
            DateTime sada = DateTime.Now;
            string poruka = null;
            int noviID = 0;
            await EkranOP.Ucitaj(this, () =>
            {
                if (!id.HasValue) { noviID = SlaveRepo.Dodaj(red); return "Slava „" + red.Naziv.Trim() + "“ je dodata u šifarnik."; }
                List<int> pomereni = SlaveRepo.Sacuvaj(id.Value, red);
                noviID = id.Value;
                return "Slava „" + red.Naziv.Trim() + "“ je sačuvana." + OpisPlana(TurnusPlanRepo.UskladiPosleSlave(pomereni, sada));
            }, p => poruka = p);
            if (poruka == null) return;
            EkranOP.Poruka(this, poruka);
            await OsveziSlave();
            IzaberiSlavu(noviID);
        }

        private async Task PromeniAktivnu()
        {
            int? id = poljaSlave.ID;
            if (!id.HasValue || poljaSlave.Red == null) { EkranOP.Poruka(this, "Izaberite slavu u šifarniku."); return; }
            bool aktivna = !Convert.ToBoolean(poljaSlave.Red["Aktivna"]);
            int radnika = Convert.ToInt32(poljaSlave.Red["Radnika"]);
            if (!aktivna && !EkranOP.Potvrdi(this, "Deaktivirati slavu „" + poljaSlave.Red["Naziv"] + "“? Neće se nuditi za nove radnike" +
                                                   (radnika > 0 ? "; " + radnika + " radnika koji je imaju je zadržavaju (dan slave i dalje važi)." : ".")))
                return;
            bool uspeh = false;
            await EkranOP.Ucitaj(this, () => { SlaveRepo.PostaviAktivna(id.Value, aktivna); return true; }, _ => uspeh = true);
            if (uspeh) await OsveziSlave();
        }

        private async Task ObrisiSlavu()
        {
            int? id = poljaSlave.ID;
            if (!id.HasValue || poljaSlave.Red == null) { EkranOP.Poruka(this, "Izaberite slavu u šifarniku."); return; }
            if (Convert.ToInt32(poljaSlave.Red["Radnika"]) > 0)
            {
                EkranOP.Poruka(this, "Slava „" + poljaSlave.Red["Naziv"] + "“ je dodeljena radnicima (" + poljaSlave.Red["Radnika"] + ") i ne briše se – može samo da se deaktivira.");
                return;
            }
            if (!EkranOP.Potvrdi(this, "Obrisati slavu „" + poljaSlave.Red["Naziv"] + "“ iz šifarnika?")) return;
            bool uspeh = false;
            await EkranOP.Ucitaj(this, () => { SlaveRepo.Obrisi(id.Value); return true; }, _ => uspeh = true);
            if (!uspeh) return;
            poljaSlave.Popuni(null);
            await OsveziSlave();
        }
    }
}
