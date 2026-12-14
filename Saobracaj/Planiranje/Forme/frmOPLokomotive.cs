using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPLokomotive : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPLokomotive";
        public bool Pravo { get; }

        private readonly DataGridView tabLokomotive = EkranOP.NovaTabela("ID", "SerijaID", "MaticnaStanicaID", "MaticnaStanica", "Zakupodavac", "TrenutnaStanicaID");
        // IzvorniID (veza sa starim šifarnikom) se samo prikazuje u tabeli.
        private readonly DataGridView tabSerije = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabZauzetost = EkranOP.NovaTabela("ID", "LokomotivaID");
        private readonly UredjivacReda poljaLok = new UredjivacReda("Lokomotiva");
        private readonly UredjivacReda poljaSer = new UredjivacReda("Serija");
        private readonly UredjivacReda poljaZau = new UredjivacReda("Zauzetost");

        public frmOPLokomotive()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private async Task Osvezi(int? serija = null)
        {
            await EkranOP.Ucitaj(this, () => new
            {
                Lok = LokomotiveRepo.Lokomotive(false, saLozinkom: true),
                Ser = LokomotiveRepo.Serije(),
                Zau = LokomotiveRepo.Zauzetosti(),
                Stanice = StaniceRepo.ZaRutu()
            }, p =>
            {
                poljaLok.IzvorIzbora("SerijaID", p.Ser, "Oznaka", "ID", true);
                poljaLok.IzvorIzbora("TrenutnaStanicaID", p.Stanice, "Naziv", "ID", true);
                poljaZau.IzvorIzbora("LokomotivaID", p.Lok, "Broj", "ID", false);
                tabLokomotive.DataSource = p.Lok;
                tabSerije.DataSource = p.Ser;
                tabZauzetost.DataSource = p.Zau;
                if (serija.HasValue) IzaberiSeriju(serija.Value);
            });
        }

        private void SacuvajLokomotivu()
        {
            string broj = poljaLok.Tekst("Broj");
            if (broj.Length == 0) { EkranOP.Poruka(this, "Unesite broj lokomotive."); return; }
            string vlasnistvo = poljaLok.Tekst("Vlasnistvo");
            if (vlasnistvo.Length == 0) vlasnistvo = "SOPSTVENA";
            // Zakupodavac i matična stanica nisu na ekranu; postojeća vrednost se čuva.
            DataRow red = poljaLok.Red;
            string zakupodavac = red == null || red["Zakupodavac"] == DBNull.Value ? null : Convert.ToString(red["Zakupodavac"]);
            int? maticna = red == null || red["MaticnaStanicaID"] == DBNull.Value ? (int?)null : Convert.ToInt32(red["MaticnaStanicaID"]);
            // Lozinka je u dbo.Mesta.Password (kao u starom šifarniku lokomotiva) i upisuje se samo kad je promenjena.
            string lozinka = poljaLok.Tekst("Lozinka");
            string staraLozinka = red == null ? "" : Convert.ToString(red["Lozinka"]).Trim();
            if (lozinka.Length > 10) { EkranOP.Poruka(this, "Lozinka može imati najviše 10 znakova."); return; }
            if (!poljaLok.ID.HasValue && lozinka.Length > 0) { EkranOP.Poruka(this, "Lozinka se unosi samo za lokomotive iz starog šifarnika (Mesta). Sačuvajte lokomotivu bez lozinke."); return; }
            string novaLozinka = lozinka == staraLozinka ? null : lozinka;
            // Trenutna stanica (OP_072) se upisuje posebno, samo kad je promenjena.
            int? trenutna = poljaLok.IzabranID("TrenutnaStanicaID");
            int? staraTrenutna = red == null || red["TrenutnaStanicaID"] == DBNull.Value ? (int?)null : Convert.ToInt32(red["TrenutnaStanicaID"]);
            bool uspeh = EkranOP.Izvrsi(this, () =>
            {
                if (poljaLok.ID.HasValue)
                {
                    LokomotiveRepo.SacuvajLokomotivu(poljaLok.ID.Value, poljaLok.RowVer, broj, poljaLok.TekstIliNull("Naziv"), poljaLok.IzabranID("SerijaID"), vlasnistvo, zakupodavac, poljaLok.Cek("ImaGPS"), poljaLok.TekstIliNull("TechnodisID"), maticna, poljaLok.Cek("Aktivna"), novaLozinka);
                    if (trenutna != staraTrenutna)
                        LokomotiveRepo.SacuvajTrenutne(new[] { new System.Collections.Generic.KeyValuePair<int, int?>(poljaLok.ID.Value, trenutna) });
                }
                else
                    LokomotiveRepo.DodajLokomotivu(broj, poljaLok.TekstIliNull("Naziv"), poljaLok.IzabranID("SerijaID"), vlasnistvo, null, poljaLok.Cek("ImaGPS"), poljaLok.TekstIliNull("TechnodisID"), null, poljaLok.Cek("Aktivna"));
            });
            if (uspeh) { var _ = Osvezi(); }
        }

        // Dorada 2 (šifarnik serija): oznaka obavezna, do 20 znakova i jedinstvena; opis do 100; brojevi ≥ 0 sa najviše
        // 2 decimale; Vmax ceo broj. Istovremena izmena (RowVer): poruka, pa se red ponovo učita.
        private void SacuvajSeriju()
        {
            string oznaka = poljaSer.Tekst("Oznaka");
            if (oznaka.Length == 0) { EkranOP.Poruka(this, "Unesite oznaku serije."); return; }
            if (oznaka.Length > 20) { EkranOP.Poruka(this, "Oznaka serije može imati najviše 20 znakova."); return; }
            string opis = poljaSer.TekstIliNull("Opis");
            if (opis != null && opis.Length > 100) { EkranOP.Poruka(this, "Opis može imati najviše 100 znakova."); return; }
            decimal? masa, masaOsovine, snaga, duzina, vmax;
            try
            {
                masa = Nenegativan(poljaSer.DecimalIliNull("MasaT", "Masa (t)"), "Masa (t)", 2);
                masaOsovine = Nenegativan(poljaSer.DecimalIliNull("MasaPoOsovini", "Masa po osovini (t)"), "Masa po osovini (t)", 2);
                snaga = Nenegativan(poljaSer.DecimalIliNull("SnagaKW", "Snaga (kW)"), "Snaga (kW)", 2);
                duzina = Nenegativan(poljaSer.DecimalIliNull("DuzinaM", "Dužina (m)"), "Dužina (m)", 2);
                vmax = Nenegativan(poljaSer.DecimalIliNull("VmaxKmh", "Vmax (km/h)"), "Vmax (km/h)", 0);
            }
            catch (FormatException ex) { EkranOP.Poruka(this, ex.Message); return; }
            int? v = vmax.HasValue ? (int?)vmax.Value : null;
            string vuca = poljaSer.TekstIliNull("VrstaVuce"), vlasnistvo = poljaSer.TekstIliNull("Vlasnistvo");
            int? id = poljaSer.ID;
            bool aktivna = poljaSer.Cek("Aktivna");
            byte[] rowVer = poljaSer.RowVer;
            try
            {
                if (LokomotiveRepo.PostojiOznakaSerije(oznaka, id)) { EkranOP.Poruka(this, "Serija sa oznakom „" + oznaka + "“ već postoji. Oznaka mora biti jedinstvena."); return; }
                if (id.HasValue)
                    LokomotiveRepo.SacuvajSeriju(id.Value, rowVer, oznaka, opis, vuca, masa, masaOsovine, snaga, v, duzina, vlasnistvo, aktivna);
                else
                    LokomotiveRepo.DodajSeriju(oznaka, opis, vuca, masa, masaOsovine, snaga, v, duzina, vlasnistvo, aktivna);
            }
            catch (DBConcurrencyException)
            {
                EkranOP.Poruka(this, "Seriju „" + oznaka + "“ je u međuvremenu promenio drugi korisnik, pa izmena nije sačuvana. Red se ponovo učitava – unesite izmenu ponovo.");
                var __ = Osvezi(id);
                return;
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            var _ = Osvezi(id);
        }

        private static decimal? Nenegativan(decimal? v, string natpis, int decimala)
        {
            if (!v.HasValue) return null;
            if (v.Value < 0) throw new FormatException("Polje „" + natpis + "“ ne može biti negativno.");
            if (decimal.Round(v.Value, decimala) != v.Value)
                throw new FormatException(decimala == 0 ? "Polje „" + natpis + "“ mora biti ceo broj." : "Polje „" + natpis + "“ može imati najviše " + decimala + " decimale.");
            return v;
        }

        // Posle čuvanja ili sukoba izmena: isti red ponovo izabran, a polja popunjena iz baze.
        private void IzaberiSeriju(int id)
        {
            foreach (DataGridViewRow r in tabSerije.Rows)
            {
                var red = (r.DataBoundItem as DataRowView)?.Row;
                if (red == null || Convert.ToInt32(red["ID"]) != id || !r.Visible) continue;
                tabSerije.ClearSelection();
                tabSerije.CurrentCell = r.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                r.Selected = true;
                poljaSer.Popuni(red);
                return;
            }
        }

        // Tablica opterećenja izabrane serije (OP_076); serija bez tablice – forma prikaže prvu.
        private void OtvoriTablicuOpterecenja()
        {
            DataRow red = tabSerije.SelectedRows.Count > 0 ? EkranOP.Izabran(tabSerije) : null;
            var f = new frmOPTabliceOpterecenja(red == null ? null : Convert.ToString(red["Oznaka"]).Trim());
            if (f.Pravo) f.Show(this); else f.Dispose();
        }

        private void SacuvajZauzetost()
        {
            int? lok = poljaZau.IzabranID("LokomotivaID");
            string vrsta = poljaZau.Tekst("Vrsta");
            DateTime od = poljaZau.DatumVreme("Od"), doVreme = poljaZau.DatumVreme("Do");
            if (!lok.HasValue || vrsta.Length == 0) { EkranOP.Poruka(this, "Izaberite lokomotivu i vrstu zauzetosti."); return; }
            if (doVreme <= od) { EkranOP.Poruka(this, "Kraj mora biti posle početka."); return; }
            bool uspeh = EkranOP.Izvrsi(this, () => LokomotiveRepo.SacuvajZauzetost(poljaZau.ID, poljaZau.RowVer, lok.Value, vrsta, od, doVreme, poljaZau.TekstIliNull("Projekat"), poljaZau.TekstIliNull("Napomena")));
            if (uspeh) { var _ = Osvezi(); }
        }

        private void ObrisiZauzetost()
        {
            if (!poljaZau.ID.HasValue || !EkranOP.Potvrdi(this, "Obrisati izabranu zauzetost?")) return;
            if (EkranOP.Izvrsi(this, () => LokomotiveRepo.ObrisiZauzetost(poljaZau.ID.Value, poljaZau.RowVer)))
            {
                poljaZau.Popuni(null);
                var _ = Osvezi();
            }
        }

        private void Dopuni()
        {
            int dodato = 0;
            if (EkranOP.Izvrsi(this, () => dodato = LokomotiveRepo.DopuniIzStarog()))
            {
                EkranOP.Poruka(this, "Dodato novih serija i lokomotiva: " + dodato + ".");
                var _ = Osvezi();
            }
        }
    }
}
