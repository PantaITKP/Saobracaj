using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Unos, izmena i brisanje odsustva sa forme Turnusi (desni klik na dan) i Osoblje (panel „Odsustva“), OP_064.
    // Upis ide kroz TurnusPlanRepo: provera preklapanja, istorija, preračun plana radnika od danas; ručni dani plana se označavaju
    // tek posle potvrde (lista dana), a ručne smene na danima odsustva se samo javljaju.
    internal static class OdsustvoTok
    {
        internal static readonly string[] Kodovi = { "GO", "SD", "LP", "BO", "OS" };

        internal sealed class Unos
        {
            internal string Kod = "GO";
            internal DateTime Od = DateTime.Today, Do = DateTime.Today;
            internal TimeSpan? OdVreme, DoVreme;
            internal string Napomena;
        }

        internal static string NazivVrste(string kod) { return TurnusPlan.NazivOdsustva(kod) + " (" + kod + ")"; }

        internal static string Period(OdsustvoRadnika o)
        {
            return o.Od.ToString("dd.MM.yyyy.") + (o.Do != o.Od ? " – " + o.Do.ToString("dd.MM.yyyy.") : "") +
                   (o.OdVreme.HasValue ? " " + o.OdVreme.Value.ToString(@"hh\:mm") + "–" + o.DoVreme.Value.ToString(@"hh\:mm") : "");
        }

        // Dijalog: vrsta, period, lekarski u delu dana (samo LP i jedan dan), napomena. null = odustao.
        internal static Unos Dijalog(Form forma, string naslov, Unos pocetno)
        {
            Unos u = pocetno ?? new Unos();
            using (var d = new MaliDijalog(naslov))
            {
                ComboBox vrsta = d.Izbor("Vrsta odsustva", Kodovi.Select(NazivVrste).ToArray());
                vrsta.SelectedIndex = Math.Max(0, Array.IndexOf(Kodovi, u.Kod));
                DateTimePicker od = d.Datum("Od", u.Od), @do = d.Datum("Do (uključivo)", u.Do);
                CheckBox deo = d.Cekiranje("Lekarski pregled u delu dana (jedan dan, smena koja se preklapa ± " + TurnusPlan.LekarskiRezervaSati + " h se ne planira)",
                                           u.OdVreme.HasValue);
                DateTimePicker odV = d.Datum("Pregled od (sat)", DateTime.Today + (u.OdVreme ?? new TimeSpan(9, 0, 0)), true);
                DateTimePicker doV = d.Datum("Pregled do (sat)", DateTime.Today + (u.DoVreme ?? new TimeSpan(11, 0, 0)), true);
                foreach (DateTimePicker t in new[] { odV, doV }) { t.CustomFormat = "HH:mm"; t.ShowUpDown = true; }
                TextBox nap = d.Tekst("Napomena");
                nap.MaxLength = 500;
                nap.Text = u.Napomena ?? "";
                d.Natpis("Odsustvo za prošle dane se upisuje, ali se prošli dani plana ne preračunavaju.");
                Action osvezi = () =>
                {
                    bool lp = Kodovi[Math.Max(0, vrsta.SelectedIndex)] == "LP";
                    deo.Enabled = lp && od.Value.Date == @do.Value.Date;
                    if (!deo.Enabled) deo.Checked = false;
                    odV.Enabled = doV.Enabled = deo.Checked;
                };
                vrsta.SelectedIndexChanged += (s, e) => osvezi();
                od.ValueChanged += (s, e) => { if (@do.Value.Date < od.Value.Date) @do.Value = od.Value.Date; osvezi(); };
                @do.ValueChanged += (s, e) => osvezi();
                deo.CheckedChanged += (s, e) => osvezi();
                osvezi();
                if (!d.Prikazi(forma)) return null;
                var r = new Unos
                {
                    Kod = Kodovi[Math.Max(0, vrsta.SelectedIndex)], Od = od.Value.Date, Do = @do.Value.Date,
                    Napomena = string.IsNullOrWhiteSpace(nap.Text) ? null : nap.Text.Trim()
                };
                if (deo.Checked)
                {
                    r.OdVreme = new TimeSpan(odV.Value.Hour, odV.Value.Minute, 0);
                    r.DoVreme = new TimeSpan(doV.Value.Hour, doV.Value.Minute, 0);
                }
                string greska = TurnusPlan.ProveriOdsustvo(r.Kod, r.Od, r.Do, r.OdVreme, r.DoVreme, null, null);
                if (greska != null) { EkranOP.Poruka(forma, greska); return null; }
                return r;
            }
        }

        // Upis (id = null) ili izmena; ručni dani traže potvrdu. true = upisano.
        internal static async Task<bool> Sacuvaj(Form forma, int? id, int deSifra, string naziv, Unos u, int? razlogId, int? odobrio, char uloga)
        {
            RezultatOdsustva r = null;
            await EkranOP.Ucitaj(forma, () => TurnusPlanRepo.SacuvajOdsustvo(id, deSifra, u.Kod, u.Od, u.Do, u.OdVreme, u.DoVreme, u.Napomena, razlogId, odobrio,
                                                                             false, uloga, DateTime.Now), x => r = x);
            if (r == null) return false;
            if (r.CekaPotvrdu)
            {
                string lista = string.Join("\n", r.Rucni.Take(25).Select(x => "  " + x.Datum.ToString("ddd dd.MM.") + "  " + x.Tekst + " (" + x.Opis + ") → " +
                                                                              (x.NovaOznaka == null ? "bez odsustva" : TurnusPlan.NazivOdsustva(x.NovaOznaka))).ToArray()) +
                               (r.Rucni.Count > 25 ? "\n  … još " + (r.Rucni.Count - 25) : "");
                if (!EkranOP.Potvrdi(forma, naziv + ": odsustvo pada na ručno menjane dane plana (planer / radnik / potvrđeno):\n\n" + lista +
                                            "\n\nOznačiti ih kao odsustvo? Smena tog dana se uklanja (ručna smena u OP_Smena se ne dira), a sadržaj dana ostaje u istoriji. " +
                                            "„Ne“ = odsustvo se ne upisuje."))
                    return false;
                r = null;
                await EkranOP.Ucitaj(forma, () => TurnusPlanRepo.SacuvajOdsustvo(id, deSifra, u.Kod, u.Od, u.Do, u.OdVreme, u.DoVreme, u.Napomena, razlogId, odobrio,
                                                                                 true, uloga, DateTime.Now), x => r = x);
                if (r == null) return false;
            }
            ObavestenjePlana.Javi(deSifra);
            EkranOP.Poruka(forma, naziv + ": " + Izvestaj(r));
            return true;
        }

        internal static async Task<bool> Obrisi(Form forma, OdsustvoRadnika o, string naziv, char uloga)
        {
            if (o == null || o.Izvor != "PLANIRANJE")
            {
                EkranOP.Poruka(forma, "Odsustvo iz kadrovske evidencije (bolovanje, godišnji) se ovde ne briše.");
                return false;
            }
            int? veza = TurnusPlanRepo.ZahtevIzNapomene(o.Napomena);
            if (veza.HasValue) { EkranOP.Poruka(forma, naziv + ": " + TurnusPlanRepo.PorukaVezanogOdsustva(veza.Value)); return false; }
            if (!EkranOP.Potvrdi(forma, naziv + ": obrisati odsustvo " + TurnusPlan.NazivOdsustva(o.Kod) + " " + Period(o) + "?\n\n" +
                                        "Dani od danas se vraćaju na predlog turnusa; ručno menjani dani zadržavaju svoj sadržaj. Zapis ostaje u istoriji odsustava."))
                return false;
            RezultatOdsustva r = null;
            await EkranOP.Ucitaj(forma, () => TurnusPlanRepo.ObrisiOdsustvo(o.IzvorID, uloga, DateTime.Now), x => r = x);
            if (r == null) return false;
            ObavestenjePlana.Javi(null);
            EkranOP.Poruka(forma, naziv + ": " + Izvestaj(r));
            return true;
        }

        internal static string Izvestaj(RezultatOdsustva r)
        {
            var l = new List<string> { r.Opis + "." };
            l.Add("Plan od danas: preračunato dana generatora " + r.Preracunato +
                  (r.OznacenoRucnih > 0 ? ", ručnih dana označeno kao odsustvo " + r.OznacenoRucnih : "") +
                  (r.SkinutoRucnih > 0 ? ", ručnih dana vraćeno na svoj sadržaj " + r.SkinutoRucnih : "") + ".");
            if (r.RucneSmene.Count > 0)
                l.Add("Ručne smene na danima odsustva NISU dirane – rešite ih na gantogramu osoblja:\n  " + string.Join("\n  ", r.RucneSmene.ToArray()));
            return string.Join("\n", l.ToArray());
        }
    }
}
