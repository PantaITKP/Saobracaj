using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Saobracaj.Agenti_jobs;
using Saobracaj.KpKlijent;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Mobile
{
    // Dorada mobile 009: otvaranje na zahtevu iz Windows obaveštenja OdsustvoZahtev (kp://odsustvo-zahtev/<ID>)
    // i Faza 4 – odluka o zahtevu upisuje odsustvo u turnus i javlja je zaposlenom (OdsustvoOdgovor). Samo kad je KpServer uključen.
    public partial class frmSlobodniDani
    {
        private int? trazeniZahtev;

        public frmSlobodniDani(string Korisnik, int zahtevId) : this(Korisnik)
        {
            trazeniZahtev = zahtevId;
        }

        private int? otvorenNaZahtevu;   // 012: zahtev na kom je forma upravo otvorena (posle tabela.Prikazi → PosleIzboraZahteva)

        // Red za izbor posle osvežavanja: traženi zahtev (jednom), inače dosadašnji izbor.
        private int? RedZaIzbor()
        {
            int? r = trazeniZahtev ?? tabela.Izabran;
            otvorenNaZahtevu = trazeniZahtev;
            trazeniZahtev = null;
            return r;
        }

        // Poziva RefreshDataGrid posle tabela.Prikazi.
        private void PosleOsvezavanja()
        {
            if (!otvorenNaZahtevu.HasValue) return;
            int id = otvorenNaZahtevu.Value;
            otvorenNaZahtevu = null;
            var _ = PosleIzboraZahteva(id);
        }

        // 012: forma otvorena na zahtevu (zvonce „Otvori zahtev” ili Windows obaveštenje).
        //  - Izbor reda iz koda ne javlja RedIzabran (samo izbor korisnika), pa se „Zahtev ID” i napomena pune ovde – inače bi
        //    „Odobri” / „Odbij” radili bez ID-ja (greška iz 009).
        //  - Zahtev koji je već rešen: red je izabran (lista prikazuje i status), uz poruku „Zahtev je već rešen.”.
        private async Task PosleIzboraZahteva(int zahtevId)
        {
            if (IsDisposed) return;
            PopuniPolja(zahtevId);
            ZahtevOdsustva z = null;
            try { z = await Task.Run(() => MobilniTurnus.ZahtevOdsustvaPoId(zahtevId)); }
            catch (Exception ex) { OperationalDiagnostics.Write("Zahtev odsustva " + zahtevId + ": " + ex.Message); return; }
            if (IsDisposed) return;
            if (z == null) { EkranOP.Poruka(this, "Zahtev #" + zahtevId + " ne postoji."); return; }
            if (z.Status == 0) return;
            EkranOP.Poruka(this, "Zahtev je već rešen.\n\n" + NazivZahteva(z) + ": " + (z.Status == 2 ? "odobren" : z.Status == 1 ? "odbijen" : "status " + z.Status) + ".");
        }

        // Syncfusion tabela pri prvom prikazu forme gubi izbor napravljen iz koda (SelectedRecords prazan, iako je red tekući),
        // pa se polja pune iz podataka, a izbor se ponavlja kada je forma prikazana (Odobri / Odbij čitaju izabran red).
        private void PopuniPolja(int zahtevId)
        {
            DataRow red = tabela.IzabranRed;
            if (red == null || red.IsNull("ID") || Convert.ToInt32(red["ID"]) != zahtevId)
                red = tabela.Tabela == null ? null : tabela.Tabela.AsEnumerable().FirstOrDefault(r => !r.IsNull("ID") && Convert.ToInt32(r["ID"]) == zahtevId);
            if (red == null) return;
            txtID.Text = red["ID"].ToString();
            txtNapomena.Text = red["Napomena"].ToString();
            PrikaziKoOdlucuje(red);
            if (tabela.IzabranRed == null && IsHandleCreated)
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || tabela.IzabranRed != null) return;
                    tabela.Izaberi(zahtevId);
                }));
        }

        // 023: zahtev o kome odlučuje drugi nadređeni je samo za čitanje (dugmad onemogućena, napomena ko odlučuje); ista provera ostaje i u proceduri.
        private void PrikaziKoOdlucuje(DataRow r)
        {
            int ja = cboZaposleni.SelectedValue == null ? 0 : Convert.ToInt32(cboZaposleni.SelectedValue);
            bool moj = ja > 0 && !r.IsNull("NadredjeniSifra") && Convert.ToInt32(r["NadredjeniSifra"]) == ja;
            metroButton2.Enabled = metroButton3.Enabled = moj;
            string ko = r.IsNull("Nadredjeni") ? "nije upisan (Delavci.DeOdobrava)" : Convert.ToString(r["Nadredjeni"]);
            lblOdlucuje.Text = moj ? "" : "Zahtev #" + r["ID"] + " je samo za čitanje. Odlučuje nadređeni: " + ko + ".";
        }

        // 012 B: ponuda „Potrebno je da evidentirate GO i izdate rešenje?” ne važi za slobodan dan (VrstaZahtevaID = 1).
        private static bool JeSlobodanDan(int zahtevId)
        {
            try
            {
                ZahtevOdsustva z = MobilniTurnus.ZahtevOdsustvaPoId(zahtevId);
                return z != null && z.VrstaZahtevaID == 1;
            }
            catch (Exception ex)
            {
                OperationalDiagnostics.Write("Vrsta zahteva " + zahtevId + ": " + ex.Message);
                return false;   // ne zna se vrsta – ponuda ostaje kao do sada
            }
        }

        internal void IzaberiZahtev(int zahtevId)
        {
            trazeniZahtev = zahtevId;
            RefreshDataGrid();
            if (tabela.Izabran != zahtevId)
            {
                tabela.PonistiFiltere();
                if (tabela.Izaberi(zahtevId)) PopuniPolja(zahtevId);
            }
        }

        // Novi tok važi kada je server uključen; u test režimu (KpServer:TestSamoZaposleni) samo za navedene zaposlene, ostali idu starim putem.
        private ZahtevOdsustva MobilniZahtev(int zahtevId)
        {
            if (!MobilniTurnus.Ukljuceno) return null;
            ZahtevOdsustva z = MobilniTurnus.ZahtevOdsustvaPoId(zahtevId);
            return z != null && MobilniTurnus.Dozvoljen(z.Zaposleni) ? z : null;
        }

        private static string NazivZahteva(ZahtevOdsustva z)
        {
            return (string.IsNullOrWhiteSpace(z.Radnik) ? "Zaposleni " + z.Zaposleni : z.Radnik) + ", " + z.Opis + " (zahtev #" + z.ID + ")";
        }

        // Odobri: provera plana (preklapanje, ručni dani, smene koje se ukidaju) pre bilo kakvog upisa, pa odluka procedurom (015):
        // status, obaveštenje, odsustvo, plan i zaključavanje dana u jednoj transakciji. true = odobreno (posle toga ide dosadašnja evidencija GO).
        private async Task<bool> OdobriMobilno(ZahtevOdsustva z, string napomena, int odobrio)
        {
            if (z.Status == 2) return await DopuniOdobren(z, odobrio);
            string naziv = NazivZahteva(z);
            TurnusPlanRepo.ProbaOdsustvaZahteva p = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.ProbaOdobrenogZahteva(z.ID, z.Zaposleni, z.Kod, z.Od, z.Do, DateTime.Now), x => p = x);
            if (p == null) return false;
            if (!string.IsNullOrEmpty(p.Preklapanje) &&
                !EkranOP.Potvrdi(this, naziv + ":\n\n" + p.Preklapanje + "\n\nIpak odobriti?"))
                return false;
            if (p.Rucni.Count > 0)
            {
                string lista = string.Join("\n", p.Rucni.Take(25).Select(x => "  " + x.Datum.ToString("ddd dd.MM.", MobilniTurnus.Srpski) + "  " + x.Tekst + " (" + x.Opis + ") → " +
                                                                              (x.NovaOznaka == null ? "bez odsustva" : TurnusPlan.NazivOdsustva(x.NovaOznaka))).ToArray()) +
                               (p.Rucni.Count > 25 ? "\n  … još " + (p.Rucni.Count - 25) : "");
                if (!EkranOP.Potvrdi(this, naziv + ": odsustvo pada na ručno menjane dane plana (planer / radnik / potvrđeno):\n\n" + lista +
                                           "\n\nOznačiti ih kao odsustvo? Smena tog dana se uklanja (ručna smena u OP_Smena se ne dira), a sadržaj dana ostaje u istoriji. " +
                                           "„Ne“ = zahtev se ne odobrava."))
                    return false;
            }
            string smene = p.Smene.Count == 0 ? "U planu nema smena koje se ukidaju." :
                           "Smene koje se ukidaju:\n  " + string.Join("\n  ", p.Smene.Take(25).ToArray()) + (p.Smene.Count > 25 ? "\n  … još " + (p.Smene.Count - 25) : "");
            if (!EkranOP.Potvrdi(this, "Odobriti: " + naziv + "?\n\n" + smene + "\n\nZaposleni dobija obaveštenje na telefonu."))
                return false;

            return await Odluci(z, 2, napomena, odobrio);
        }

        // Odbij: obavezna napomena za zaposlenog (ide u obaveštenje i u napomenu zahteva). Odobren zahtev = naknadno odbijanje:
        // procedura briše odsustvo zahteva iz evidencije, otključava dane i vraća plan perioda na turnus.
        private async Task<bool> OdbijMobilno(ZahtevOdsustva z, string napomena, int odobrio)
        {
            if (z.Status == 1) { EkranOP.Poruka(this, "Zahtev #" + z.ID + " je već odbijen."); return false; }
            // Pri izboru reda forma upisuje napomenu zaposlenog u polje Napomena – ona nije razlog odbijanja.
            string razlog = (napomena ?? "").Trim();
            if (razlog.Length < 3 || string.Equals(razlog, z.Napomena, StringComparison.Ordinal))
                razlog = DijalogRazloga.Pitaj(this, Font, (z.Status == 2 ? "Naknadno odbij odobren zahtev #" : "Odbij zahtev #") + z.ID, "Razlog odbijanja (vidi ga zaposleni):");
            if (razlog == null || razlog.Trim().Length < 3)
            {
                if (razlog != null) EkranOP.Poruka(this, "Razlog odbijanja je obavezan (najmanje 3 znaka).");
                return false;
            }
            razlog = razlog.Trim();
            if (!EkranOP.Potvrdi(this, (z.Status == 2 ? "Naknadno odbiti ODOBREN zahtev: " : "Odbiti: ") + NazivZahteva(z) + "?\n\nRazlog: " + razlog +
                                       (z.Status == 2 ? "\n\nOdsustvo zahteva se briše iz evidencije, dani se otključavaju i vraćaju na turnus." : "") +
                                       "\n\nZaposleni dobija obaveštenje na telefonu."))
                return false;
            return await Odluci(z, 1, razlog, odobrio);
        }

        // Odobren pre 010 (bez reda u OP_Odsustvo): ponovno „Odobri“ samo dopisuje odsustvo u evidenciju – bez nove odluke i bez obaveštenja.
        private async Task<bool> DopuniOdobren(ZahtevOdsustva z, int odobrio)
        {
            System.Collections.Generic.List<int> vezani = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.OdsustvaZahteva(z.ID, z.Zaposleni), x => vezani = x);
            if (vezani == null) return false;
            if (vezani.Count > 0)
            {
                EkranOP.Poruka(this, "Zahtev #" + z.ID + " je već odobren i upisan u odsustva (ID " + string.Join(", ", vezani.Select(x => x.ToString()).ToArray()) + ").");
                return false;
            }
            if (!EkranOP.Potvrdi(this, NazivZahteva(z) + " je već odobren, ali odsustvo nije upisano u evidenciju odsustava (Osoblje → Odsustva).\n\n" +
                                       "Upisati ga sada? Zaposleni ne dobija novo obaveštenje."))
                return false;
            await Odluci(z, 2, null, odobrio);   // procedura: zahtev je već odobren, upisuje samo odsustvo (bez obaveštenja) i zaključava dane
            return false;   // bez dosadašnje evidencije GO (već je ponuđena pri prvom odobrenju)
        }

        // 015: odluka ide samo kroz proceduru planiranje.OP_OdluciZahtevOdsustva (OP_080) – status zahteva, obaveštenje, red u OP_Odsustvo
        // („Zahtev #ID“), plan perioda uz istoriju (Forma „Saobracaj“) i zaključavanje dana, sve u jednoj transakciji. Ako procedura odbije
        // odluku (npr. „Niste nadređeni ovom zaposlenom.“, dan zaključan drugim zahtevom), ništa nije upisano. true = uspeh.
        private async Task<bool> Odluci(ZahtevOdsustva z, int odluka, string napomena, int odobrio)
        {
            RezultatProcedure r = null;
            await EkranOP.Ucitaj(this, () => MobilniTurnus.OdluciOdsustvoProcedurom(z, odluka, odobrio, napomena), x => r = x);
            if (r == null || IsDisposed) return false;
            if (!r.Uspeh)
            {
                EkranOP.Poruka(this, NazivZahteva(z) + ":\n\nOdluka NIJE upisana: " + r.Poruka);
                return false;
            }
            ObavestenjePlana.Javi(z.Zaposleni);
            RefreshDataGrid();
            KpUgradjeniProzor.OsveziObavestenja();   // 012: server zatvara obaveštenje rešenog zahteva pri učitavanju liste
            EkranOP.Poruka(this, r.Poruka);
            return true;
        }
    }
}
