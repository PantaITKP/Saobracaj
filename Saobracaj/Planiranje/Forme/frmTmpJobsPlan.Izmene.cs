using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Ručne izmene: svaka radi na kopiji plana, preračunava ga, proverava i odmah čuva; prethodno stanje ide na stek za „Poništi izmenu“.
    public partial class frmTmpJobsPlan
    {
        private sealed class Korak
        {
            internal PlanTmp Plan;
            internal string Opis;
            internal List<IzuzetakPlana> Uneti = new List<IzuzetakPlana>();
            internal List<IzuzetakPlana> Skinuti = new List<IzuzetakPlana>();
        }

        private const int NajviseKoraka = 50;
        private readonly LinkedList<Korak> ponisti = new LinkedList<Korak>();

        private void Zapamti(PlanTmp stari, string opis, Korak k)
        {
            k = k ?? new Korak();
            k.Plan = stari;
            k.Opis = opis;
            ponisti.AddLast(k);
            if (ponisti.Count > NajviseKoraka) ponisti.RemoveFirst();
            OsveziDugmad();
        }

        private bool MozeIzmena()
        {
            if (zauzeto) return false;
            string razlog = plan == null ? "Prvo napraviti plan." : plan.Potvrdjen ? "Plan v" + plan.Verzija + " je potvrđen i ne menja se. Za izmene kliknuti „" + btnNapravi.Text + "“ (nova verzija)."
                : plan.Do < DateTime.Now ? "Period plana v" + plan.Verzija + " je istekao. Kliknuti „" + btnNapravi.Text + "“ za novu verziju." : null;
            if (razlog != null) EkranOP.Poruka(this, razlog);
            return razlog == null;
        }

        private static bool Isti(IzuzetakPlana a, IzuzetakPlana b) { return a.Vrsta == b.Vrsta && a.JobID == b.JobID && a.Izvor == b.Izvor && a.Grupa == b.Grupa; }

        // izmena vraća izuzetke koje treba upisati; skini su izuzeci koje izmena poništava (posao vraćen u plan).
        private async Task Primeni(string opis, Func<PlanTmp, IshodIzmene> izmena, List<IzuzetakPlana> skini = null, bool preracun = true, DateTime? trazeno = null)
        {
            if (!MozeIzmena()) return;
            PlanTmp stari = plan;
            UlazPlana u = ulaz;
            TmpPlaner pl = planer;
            skini = (skini ?? new List<IzuzetakPlana>()).Where(x => u.Izuzeci.Any(q => Isti(q, x))).ToList();
            int? rb = null;
            var korak = new Korak { Skinuti = skini };
            await Radi("Izmena i provera…", () =>
            {
                List<IzuzetakPlana> pre = u.Izuzeci.ToList();
                PlanTmp p = stari.Kopija();
                try
                {
                    IshodIzmene i = izmena(p);
                    if (i.Greska != null) throw new OdbijenaIzmena(i.Greska);
                    rb = i.ZadatakRB;
                    korak.Uneti = i.Izuzeci.Where(x => !u.Izuzeci.Any(q => Isti(q, x))).ToList();
                    u.Izuzeci.RemoveAll(x => skini.Any(q => Isti(q, x)));
                    u.Izuzeci.AddRange(korak.Uneti);
                    if (preracun) pl.Preracunaj(p);
                    TmpPlanRepo.Sacuvaj(p, opis, korak.Uneti, skini);
                    return p;
                }
                catch { u.Izuzeci = pre; throw; }
            }, p =>
            {
                Zapamti(stari, opis, korak);
                Prikazi(p);
                ZadatakPlana z = p.Zadatak(rb);
                if (z == null) return;
                Izaberi(z.RB, z.Vucna, null);
                // Fiksno vreme koje se ne uklapa se pomera, umesto da lokomotiva bude na dva mesta.
                if (trazeno.HasValue && Math.Abs((z.Polazak - trazeno.Value).TotalMinutes) > 1)
                    lblStanje.Text = "Polazak je pomeren sa " + trazeno.Value.ToString("dd.MM. HH:mm") + " na " + z.Polazak.ToString("dd.MM. HH:mm") + ": ranije lokomotiva ili kola nisu slobodni.";
            });
        }

        private async Task PonistiIzmenu()
        {
            if (ponisti.Count == 0 || !MozeIzmena()) return;
            Korak k = ponisti.Last.Value;
            UlazPlana u = ulaz;
            PlanTmp sada = plan;
            await Radi("Poništavanje izmene…", () =>
            {
                PlanTmp p = k.Plan.Kopija();
                p.RowVer = sada.RowVer;
                TmpPlanRepo.Sacuvaj(p, "Poništeno: " + k.Opis, k.Skinuti, k.Uneti);
                u.Izuzeci.RemoveAll(x => k.Uneti.Any(q => Isti(q, x)));
                u.Izuzeci.AddRange(k.Skinuti);
                return p;
            }, p => { ponisti.RemoveLast(); Prikazi(p); lblStanje.Text = "Poništeno: " + k.Opis + "."; });
        }

        // ---------- taskovi ----------

        private void DodajTask()
        {
            if (!MozeIzmena()) return;
            PrevozPosla x = IzabranPrevoz;
            ZadatakPlana posl = izabranaLok.HasValue ? plan.ZaLok(izabranaLok.Value).LastOrDefault(z => !z.Stajanje) : null;
            LokomotivaPlana lok = izabranaLok.HasValue ? plan.Lok(izabranaLok.Value) : null;
            DateTime sada = DateTime.Now, od = posl == null ? sada : posl.SlobodnaOd(izabranaLok.Value);
            if (od < sada) od = sada;
            if (x != null && x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > od) od = x.RaspolozivOd.Value;
            // Kola koja je deo puta već prevezao drugi zadatak čekaju u njegovoj krajnjoj stanici.
            ZadatakPlana pre = x == null ? null : plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).OrderByDescending(z => z.Dolazak).FirstOrDefault();
            int? st = pre != null && pre.DoID != x.DoID ? pre.DoID : x != null ? x.OdID : posl != null ? posl.DoID : lok == null ? null : lok.StanicaID;
            Uredi(new UnosZadatka
            {
                Vrsta = x != null && x.Spreman ? VrstaZadatka.Prevoz : VrstaZadatka.Rezi, Prevoz = x == null ? null : x.Kljuc, LokomotivaID = izabranaLok,
                OdID = st ?? 0, DoID = x != null && x.DoID.HasValue ? x.DoID.Value : 0, Polazak = new DateTime(od.Year, od.Month, od.Day, od.Hour, od.Minute, 0).AddMinutes(1)
            });
        }

        private void IzmeniTask()
        {
            ZadatakPlana z = IzabranZadatak;
            if (z == null) { EkranOP.Poruka(this, "Izabrati task u tekstu plana ili u spisku poslova."); return; }
            if (!MozeIzmena()) return;
            UnosZadatka n = TmpIzmene.Unos(z);
            if (z.Trajanje != null && z.Trajanje.Opis == "upisao korisnik" || z.Vrsta == VrstaZadatka.Manevra) n.TrajanjeMin = z.TrajanjeMin;
            MestoOsoblja m = plan.Osoblje.FirstOrDefault(o => o.ZadatakRB == z.RB && o.Izvor == IzvorOsobe.Rucno && o.Uloga == PonudaOsoblja.UlogaMasinovodja);
            n.MasinovodjaID = m == null ? null : m.DeSifra;
            Uredi(n);
        }

        private void Uredi(UnosZadatka n)
        {
            using (var d = new DijalogTmpZadatak(ulaz, plan, n, stanice))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                UnosZadatka u = d.Unos;
                List<IzuzetakPlana> skini = null;
                if (u.Prevoz != null)
                {
                    PrevozPosla q = ulaz.Prevozi.First(y => y.Kljuc == u.Prevoz);
                    // Ručno dodat prevoz vraća u plan posao koji je ranije bio uklonjen ili izostavljen.
                    skini = (u.Vrsta == VrstaZadatka.Manevra ? new[] { "MANEVRA" } : new[] { "POSAO", "ZADATAK" }).Select(v => new IzuzetakPlana { Vrsta = v, Izvor = q.Izvor, JobID = q.JobID, Grupa = q.Grupa }).ToList();
                }
                TmpIzmene i = new TmpIzmene(planer);
                var _ = Primeni((u.RB.HasValue ? "Izmenjen" : "Dodat") + " task: " + VrstaZadatka.Naziv(u.Vrsta).ToLowerInvariant() + " " + Naziv(u.OdID) + (u.DoID != u.OdID ? " – " + Naziv(u.DoID) : "") + (u.Prevoz == null ? "" : ", posao " + ulaz.Prevozi.Where(y => y.Kljuc == u.Prevoz).Select(y => y.Prikaz).FirstOrDefault()), p => i.Upisi(p, u), skini, trazeno: u.Polazak);
            }
        }

        private void UkloniTask()
        {
            ZadatakPlana z = IzabranZadatak;
            if (z == null) { EkranOP.Poruka(this, "Izabrati task u tekstu plana ili u spisku poslova."); return; }
            if (!MozeIzmena()) return;
            if (!EkranOP.Potvrdi(this, "Ukloniti task " + OpisKratko(z) + "?\n\nUklonjen task se ne vraća ni kad se plan napravi ponovo, dok se posao ne vrati u plan.")) return;
            TmpIzmene i = new TmpIzmene(planer);
            var _ = Primeni("Uklonjen task: " + OpisKratko(z), p => i.Ukloni(p, z.RB));
        }

        private void ZakljucajTask()
        {
            ZadatakPlana z = IzabranZadatak;
            if (z == null) { EkranOP.Poruka(this, "Izabrati task u tekstu plana ili u spisku poslova."); return; }
            TmpIzmene i = new TmpIzmene(planer);
            var _ = Primeni((z.Zakljucan ? "Otključan" : "Zaključan") + " task: " + OpisKratko(z), p => i.Zakljucaj(p, z.RB, !z.Zakljucan), preracun: false);
        }

        private void IzostaviPosao()
        {
            PrevozPosla x = IzabranPrevoz;
            if (x == null) { EkranOP.Poruka(this, "Izabrati posao u spisku poslova."); return; }
            if (!MozeIzmena()) return;
            TmpIzmene i = new TmpIzmene(planer);
            Task t;
            if (ulaz.Izuzet(x))
                t = Primeni("Posao " + x.Prikaz + " vraćen u plan", p => new IshodIzmene(), new[] { "POSAO", "ZADATAK" }.Select(v => new IzuzetakPlana { Vrsta = v, Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa }).ToList());
            else if (EkranOP.Potvrdi(this, "Izostaviti posao " + DijalogTmpZadatak.OpisPosla(x, ulaz) + " iz plana?\n\nNjegovi taskovi se uklanjaju i ne vraćaju se dok se posao ne vrati u plan."))
                t = Primeni("Izostavljen posao " + x.Prikaz, p => i.Izostavi(p, x.JobID, x.Grupa, x.Izvor));
        }

        private string OpisKratko(ZadatakPlana z)
        {
            string p = string.Join(", ", z.Poslovi.Select(j => j.Prikaz));
            return VrstaZadatka.Naziv(z.Vrsta).ToLowerInvariant() + " " + Naziv(z.OdID) + (z.DoID != z.OdID ? " – " + Naziv(z.DoID) : "") + (p.Length > 0 ? " (posao " + p + ")" : "");
        }

        // ---------- tekst ----------

        private void NapomenaLokomotive()
        {
            if (!izabranaLok.HasValue || !MozeIzmena()) return;
            LokomotivaPlana l = plan.Lok(izabranaLok.Value);
            if (l == null) return;
            using (var d = new MaliDijalog("Napomena za " + l.Oznaka))
            {
                TextBox t = d.Tekst("Rečenica na kraju pasusa (prazno briše napomenu)");
                t.Text = l.Napomena ?? "";
                t.MaxLength = 1000;
                if (!d.Prikazi(this)) return;
                string n = t.Text.Trim();
                var _ = Primeni("Napomena za " + l.Oznaka, p => { p.Lok(l.ID).Napomena = n.Length == 0 ? null : n; return new IshodIzmene(); }, preracun: false);
            }
        }

        private void IspraviGenitiv()
        {
            if (ulaz == null) return;
            ZadatakPlana z = IzabranZadatak;
            using (var d = new DijalogStanica("Naziv stanice u tekstu plana", "Stanica", stanice, z == null ? (int?)null : z.DoID, "Oblik posle „do“ i „iz“ (genitiv)", id => Genitiv(id)))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                int st = d.StanicaID.Value;
                string naziv = Naziv(st), g = d.Tekst;
                var _ = Radi("Čuvanje naziva…", () => { TmpPlanUlazRepo.SacuvajGenitiv(st, naziv, g); return true; }, x => { genitivi[st] = g; PrikaziTekst(); });
            }
        }

        // ---------- pozicija lokomotive ----------

        private void PostaviPoziciju()
        {
            LokomotivaPlana l = ulaz == null || !izabranaLok.HasValue ? null : ulaz.Lokomotive.FirstOrDefault(x => x.ID == izabranaLok.Value);
            if (l == null) { EkranOP.Poruka(this, "Izabrati lokomotivu u spisku."); return; }
            using (var d = new DijalogStanica("Trenutna stanica za " + l.Oznaka, "Stanica u kojoj je lokomotiva (važi " + ulaz.Parametri.RucnaPozicijaH.ToString("0") + " h)", stanice, l.StanicaID, null, null))
                if (d.ShowDialog(this) == DialogResult.OK) { int st = d.StanicaID.Value; double h = ulaz.Parametri.RucnaPozicijaH; var _ = PromeniPoziciju(l, () => TmpPlanRepo.PostaviPoziciju(l.ID, st, h), "Ručna pozicija " + l.Oznaka + ": " + Naziv(st)); }
        }

        private void VratiNaGps()
        {
            LokomotivaPlana l = ulaz == null || !izabranaLok.HasValue ? null : ulaz.Lokomotive.FirstOrDefault(x => x.ID == izabranaLok.Value);
            if (l == null) { EkranOP.Poruka(this, "Izabrati lokomotivu u spisku."); return; }
            if (l.IzvorPozicije != "RUCNO") { EkranOP.Poruka(this, l.Oznaka + " nema ručno upisanu poziciju."); return; }
            var _ = PromeniPoziciju(l, () => TmpPlanRepo.UkloniPoziciju(l.ID), "Pozicija " + l.Oznaka + " vraćena na GPS");
        }

        // Nova pozicija (lokomotive, a bez nje automobila) menja i plan koji je u izradi; potvrđen i istekao plan ostaju kakvi su, a pozicija važi za sledeći.
        private async Task PromeniPoziciju(LokomotivaPlana l, Action upis, string opis)
        {
            int dana = DanaUnazad;
            PlanTmp stari = plan;
            bool menja = stari != null && !stari.Potvrdjen && stari.Do > DateTime.Now;
            await Radi("Čuvanje pozicije i preračun…", () =>
            {
                upis();
                Ucitano r = Citaj(dana, false, 0, stari == null ? (double?)null : PeriodUlaza(stari));
                if (!menja) { r.Plan = stari; PostaviVozove(r); return r; }
                r.Plan = stari.Kopija();
                PostaviVozove(r);
                int i = l == null ? -1 : r.Plan.Lokomotive.FindIndex(x => x.ID == l.ID);
                LokomotivaPlana n = l == null ? null : r.Ulaz.Lokomotive.FirstOrDefault(x => x.ID == l.ID);
                if (n != null)
                {
                    LokomotivaPlana k = n.Kopija();
                    if (i >= 0) { k.Napomena = r.Plan.Lokomotive[i].Napomena; r.Plan.Lokomotive[i] = k; } else r.Plan.Lokomotive.Add(k);
                }
                r.Planer.Preracunaj(r.Plan);
                TmpPlanRepo.Sacuvaj(r.Plan, opis);
                return r;
            }, r =>
            {
                r.Verzije = null;
                Preuzmi(r);
                if (menja) Zapamti(stari, opis, null);
                Prikazi(r.Plan);
            });
        }

        // ---------- isključivanje lokomotive iz plana ----------

        // Lokomotive promenjene u poslednje 2 s i kakve su bile pre toga: više izmena zaredom pokreće jedan račun.
        private readonly Dictionary<int, bool> promenjeneLok = new Dictionary<int, bool>();
        private readonly Timer kasniLok = new Timer { Interval = 2000 };

        private void PromeniUPlanu(bool saRazlogom)
        {
            LokomotivaPlana l = ulaz == null || !izabranaLok.HasValue ? null : ulaz.Lokomotive.FirstOrDefault(x => x.ID == izabranaLok.Value);
            if (l == null) { EkranOP.Poruka(this, "Izabrati lokomotivu u spisku."); return; }
            if (!l.Iskljucena && !l.UPlanu && !saRazlogom) { EkranOP.Poruka(this, l.Oznaka + " nije u planu: " + l.Razlog + "."); return; }
            string razlog = null;
            if (!l.Iskljucena)
            {
                List<ZadatakPlana> vezani = plan == null ? new List<ZadatakPlana>() : plan.ZaLok(l.ID).Where(z => z.Fiksan && z.Dolazak > DateTime.Now).ToList();
                if (vezani.Count > 0 && !EkranOP.Potvrdi(this, l.Oznaka + " ima zaključane ili ručne taskove:\n\n" + string.Join("\n", vezani.Take(15).Select(z => "• " + OpisKratko(z) + ", " + z.Polazak.ToString("dd.MM. HH:mm") + (z.Zakljucan ? " (zaključan)" : " (ručni)")))
                    + (vezani.Count > 15 ? "\n… i još " + (vezani.Count - 15) : "") + "\n\nU novoj verziji se oslobađaju, a poslovi se vraćaju u raspored. Isključiti lokomotivu?")) return;
                if (saRazlogom)
                    using (var d = new MaliDijalog("Isključi " + l.Oznaka + " iz plana"))
                    {
                        TextBox t = d.Tekst("Razlog (nije obavezan)");
                        t.MaxLength = 200;
                        if (!d.Prikazi(this)) return;
                        razlog = t.Text;
                    }
            }
            kasniLok.Stop();
            bool iskljuci = !l.Iskljucena;
            string ko = null;
            if (!EkranOP.Izvrsi(this, () => { if (iskljuci) ko = TmpPlanRepo.IskljuciLokomotivu(l.ID, l.Oznaka, razlog); else TmpPlanRepo.VratiLokomotivu(l.ID, l.Oznaka); })) { if (promenjeneLok.Count > 0) kasniLok.Start(); return; }
            if (!promenjeneLok.ContainsKey(l.ID)) promenjeneLok[l.ID] = !iskljuci;
            if (iskljuci) l.Iskljuci(ko, DateTime.Now, razlog);
            else { l.Iskljucena = false; l.UPlanu = true; l.Razlog = null; }
            // Verzija koja je u izradi pokazuje oznaku i kad nema novog računa; potvrđena se ne menja.
            LokomotivaPlana up = plan == null || plan.Potvrdjen ? null : plan.Lok(l.ID);
            if (up != null && !plan.ZaLok(l.ID).Any(z => !z.Stajanje)) { up.Iskljucena = l.Iskljucena; up.UPlanu = l.UPlanu; up.Razlog = l.Razlog; }
            PrikaziLokomotive();
            PrikaziTekst();
            lblStanje.Text = l.Oznaka + (iskljuci ? " je isključena iz plana." : " je vraćena u plan.");
            kasniLok.Start();
        }

        // Nov račun treba kad isključena lokomotiva ima zadatke ili kad je lokomotiva vraćena; isključenje i vraćanje u istom potezu ne menja ništa.
        private void PrimeniPromeneLokomotiva()
        {
            kasniLok.Stop();
            bool auti = TrazePlanAuti();
            List<LokomotivaPlana> l = promenjeneLok.Where(x => ulaz != null && ulaz.Lokomotive.Any(q => q.ID == x.Key && q.Iskljucena != x.Value)).Select(x => ulaz.Lokomotive.First(q => q.ID == x.Key)).ToList();
            promenjeneLok.Clear();
            if ((l.Count == 0 && !auti) || (plan == null && !racun)) return;
            if (racun || auti || l.Any(x => !x.Iskljucena || plan.ZaLok(x.ID).Any(z => !z.Stajanje))) ZatraziPlan();
        }

        // ---------- CIM poslovi ----------

        // „CIM poslovi (test)“ nema javni izbor posla, a ta forma se ne menja: posle prvog učitavanja liste poziva se njena postojeća radnja „otvori posao“.
        private void OtvoriCim()
        {
            if (izvor != IzvorPlana.Cim) return;
            int? id = IzabranJob;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izabrati posao u spisku poslova."); return; }
            var f = new frmTmpJobs();
            if (!f.Pravo) { f.Dispose(); return; }
            f.Show();
            var t = new Timer { Interval = 250 };
            int pokusaja = 0;
            t.Tick += (s, e) =>
            {
                if (f.IsDisposed) { t.Dispose(); return; }
                if (EkranOP.UcitavaSe(f) && ++pokusaja < 120) return;
                t.Dispose();
                MethodInfo m = typeof(frmTmpJobs).GetMethod("OtvoriPosao", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
                if (m != null) m.Invoke(f, new object[] { id.Value });
                else EkranOP.Poruka(f, "Potražiti posao " + id.Value + " u polju za pretragu.");
            };
            t.Start();
        }
    }
}
