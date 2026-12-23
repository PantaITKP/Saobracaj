using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // 017 (OP_081): vrsta turnusa na formi Turnusi.
    //  - Redovni: stavke i generator kao do sada.
    //  - Na poziv: bez stavki i bez plana smena (generator ga preskače); radni dan se potvrđuje na Osoblju („Potvrđena“) ili ovde u planu.
    //  - Dežurstvo 24h: trajanje N dana i pravilo odmora (sati rada u 24 h, najmanji odmor posle odjave); stavke pravi forma
    //    (N × „Dežurstvo 24h“ + N × „Slobodan dan“) – sa naslednikom (kartica Parovi) dežurstvo se smenjuje svakih N dana.
    public partial class frmOPTurnusi
    {
        private readonly ComboBox cmbVrsta = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        private readonly NumericUpDown numTrajanje = new NumericUpDown { Minimum = 1, Maximum = 31, Value = 15, Width = 70 };
        private readonly NumericUpDown numSatiRada = new NumericUpDown { Minimum = 1, Maximum = 24, Value = 12, DecimalPlaces = 1, Increment = 0.5m, Width = 70 };
        private readonly NumericUpDown numOdmor = new NumericUpDown { Minimum = 1, Maximum = 48, Value = 6, DecimalPlaces = 1, Increment = 0.5m, Width = 70 };
        private readonly Label lblVrsta = new Label { AutoSize = false };
        private Dictionary<int, VrstaTurnusa> vrsteTurnusa = new Dictionary<int, VrstaTurnusa>();
        private static readonly string[] KodoviVrsta = { VrstaTurnusa.Redovni, VrstaTurnusa.NaPoziv, VrstaTurnusa.Dezurstvo };

        private KarticaPolja NapraviKarticuVrste()
        {
            cmbVrsta.Items.AddRange(KodoviVrsta.Select(VrstaTurnusa.Naziv).Cast<object>().ToArray());
            cmbVrsta.SelectedIndex = 0;
            var k = new KarticaPolja("Vrsta turnusa");
            k.Polje(new Label { Text = "Vrsta" }, cmbVrsta);
            k.Polje(new Label { Text = "Trajanje dežurstva (dana)" }, numTrajanje);
            k.Polje(new Label { Text = "Sati rada u 24 h (prag)" }, numSatiRada);
            k.Polje(new Label { Text = "Najmanji odmor posle odjave (h)" }, numOdmor);
            k.Sadrzaj(lblVrsta, Theme.Dp(48));
            EventHandler promena = (s, e) => VrstaPromenjena();
            cmbVrsta.SelectedIndexChanged += promena;
            numTrajanje.ValueChanged += promena;
            numSatiRada.ValueChanged += (s, e) => { if (!punim) Izmena(); };
            numOdmor.ValueChanged += (s, e) => { if (!punim) Izmena(); };
            OsveziOpisVrste();
            return k;
        }

        private string IzabranaVrsta { get { return cmbVrsta.SelectedIndex < 0 ? VrstaTurnusa.Redovni : KodoviVrsta[cmbVrsta.SelectedIndex]; } }

        private void OsveziOpisVrste()
        {
            string v = IzabranaVrsta;
            numTrajanje.Enabled = numSatiRada.Enabled = numOdmor.Enabled = v == VrstaTurnusa.Dezurstvo;
            lblVrsta.Text = v == VrstaTurnusa.NaPoziv
                ? "Na poziv: radnik je samo u turnusu, plan smena se ne pravi. Radni dan potvrđuje korisnik (Osoblje → „Potvrđena“ ili desni klik na dan u planu)."
                : v == VrstaTurnusa.Dezurstvo
                ? "Dežurstvo: stavke = " + numTrajanje.Value + " × „Dežurstvo 24h“ + " + numTrajanje.Value + " × „Slobodan dan“ (pravi forma). Ako je radnik radio ≥ " +
                  numSatiRada.Value + " h u 24 h, posle odjave mora proći ≥ " + numOdmor.Value + " h pre nove prijave (proverava server pri prijavi)."
                : "Redovni: stavke i generator plana kao do sada.";
        }

        // Prikaz vrste izabranog turnusa (u bloku punim – Prikazi).
        private void PrikaziVrstu(int? id)
        {
            VrstaTurnusa v = TurnusVrsteRepo.Vrsta(vrsteTurnusa, id);
            cmbVrsta.SelectedIndex = Math.Max(0, Array.IndexOf(KodoviVrsta, v.Vrsta));
            numTrajanje.Value = Math.Min(numTrajanje.Maximum, Math.Max(numTrajanje.Minimum, v.TrajanjeDana ?? 15));
            numSatiRada.Value = Math.Min(numSatiRada.Maximum, Math.Max(numSatiRada.Minimum, v.SatiRadaU24h ?? PraviloOdmora.PodrazumevanoSatiRada));
            numOdmor.Value = Math.Min(numOdmor.Maximum, Math.Max(numOdmor.Minimum, v.MinOdmorPosleH ?? PraviloOdmora.PodrazumevanoMinOdmor));
            OsveziOpisVrste();
        }

        // Promena vrste ili trajanja: Na poziv – bez stavki; Dežurstvo – stavke N + N; Redovni – stavke ostaju za uređivanje.
        private void VrstaPromenjena()
        {
            OsveziOpisVrste();
            if (punim) return;
            string v = IzabranaVrsta;
            if (v == VrstaTurnusa.NaPoziv && stavke.Rows.Count > 0) PostaviStavke(new List<int>());
            else if (v == VrstaTurnusa.Dezurstvo)
            {
                List<int> ids = StavkeDezurstvaForme();
                if (ids != null) PostaviStavke(ids);
            }
            Izmena();
        }

        // N × „Dežurstvo 24h“ + N × „Slobodan dan“ (null + poruka ako nema pravila).
        private List<int> StavkeDezurstvaForme()
        {
            PraviloDana dez = PravilaPoId().Values.FirstOrDefault(p => p.Aktivan && p.Naziv == TurnusVrsteRepo.NazivPravilaDezurstva);
            int? slobodan = PrvoPravilo('S');
            if (dez == null || !slobodan.HasValue)
            {
                EkranOP.Poruka(this, "Dežurstvo traži pravila dana „" + TurnusVrsteRepo.NazivPravilaDezurstva + "“ (OP_081) i „Slobodan dan“ (tip S).");
                return null;
            }
            return TurnusVrsteRepo.StavkeDezurstva((int)numTrajanje.Value, dez.ID, slobodan.Value);
        }

        private void PostaviStavke(IList<int> ids)
        {
            tabStavke.EndEdit();
            bool bio = punim;
            punim = true;
            try
            {
                stavke.Rows.Clear();
                foreach (int id in ids)
                {
                    DataRow n = stavke.NewRow();
                    n["PraviloDanID"] = id;
                    n["Jednom"] = false;
                    stavke.Rows.Add(n);
                }
            }
            finally { punim = bio; }
        }

        // Pre čuvanja: stavke prema vrsti; vraća upis vrste za istu transakciju (null = prekid, poruka je data).
        private Action<System.Data.SqlClient.SqlConnection, System.Data.SqlClient.SqlTransaction, int> PripremiVrstu()
        {
            string v = IzabranaVrsta;
            if (v != VrstaTurnusa.Redovni && !TurnusVrsteRepo.ImaVrste()) { EkranOP.Poruka(this, TurnusVrsteRepo.PorukaSema); return null; }
            if (v == VrstaTurnusa.NaPoziv && stavke.Rows.Count > 0)
            {
                if (!EkranOP.Potvrdi(this, "Turnus „Na poziv“ nema stavke (plan smena se ne pravi). Ukloniti stavke i sačuvati?")) return null;
                PostaviStavke(new List<int>());
            }
            int? trajanje = null;
            decimal? sati = null, odmor = null;
            if (v == VrstaTurnusa.Dezurstvo)
            {
                List<int> ids = StavkeDezurstvaForme();
                if (ids == null) return null;
                PostaviStavke(ids);
                trajanje = (int)numTrajanje.Value;
                sati = numSatiRada.Value;
                odmor = numOdmor.Value;
            }
            return (c, tx, id) => TurnusVrsteRepo.SacuvajVrstu(c, tx, id, v, trajanje, sati, odmor);
        }
    }
}
