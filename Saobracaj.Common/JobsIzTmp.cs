using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Common
{
    // „Prebaci u JOBS“ (zahtev 005, 31.12.2026): pravila prenosa CIM posla agenta (planiranje.tmpJobs) u planiranje.OP_Jobs, bez baze i WinForms-a.
    //  - Jedan CIM posao = jedan JOBS sa jednim ili dva pravca. Pravac JOBS-a je deo puta koji vozi KP za grupu posla (NajavaIzTmpStanice.DeoPutaSlotovi):
    //    grupa 1 = Stanica 1 → Stanica 2, grupa 2 = Stanica 2 → Stanica 3, tranzit i domaći = Stanica 1 → Stanica 3.
    //  - Šifarnici nisu isti: tmpJobs čuva planiranje.OP_Stanice.ID i planiranje.tmpNHM.ID, a OP_Jobs dbo.stanice.ID i dbo.NHM.ID. Stanice se zato biraju
    //    iz dbo.Stanice (NajavaIzTmpStanice, korisnik ih potvrđuje), a roba se prevodi kao za najavu (NajavaIzTmp.Predlog / MapirajNhm).
    //    Partneri (dbo.Partnerji.PaSifra) i tip prevoza (dbo.TipSaobPrevoza) su isti šifarnik.
    //  - Pošiljalac i primalac se ne prenose (O1). Bez stanice preuzimanja (1) i predaje (3) nema prebacivanja.
    //  - Zahtev 007: dopuna postojećeg JOBS-a (isti CIM posao ili JOBS koji korisnik izabere) – svaka grupa ide na pravac koji korisnik izabere (NaPravce).

    /// <summary>Roba jednog pravca JOBS-a (kolone NHM1, Bruto1 … OMBroj1 / …2).</summary>
    public sealed class RobaIzTmp
    {
        public int? NHM, BrojKola;
        public decimal? Bruto, Neto, Duzina;
        public string SerijaKola, RIDBroj, OMBroj;
    }

    /// <summary>Jedan pravac JOBS-a iz jedne grupe CIM posla: stanice iz dbo.stanice, roba i vreme prijema.</summary>
    public sealed class PravacIzTmp
    {
        public int Grupa;
        public int? Od, Do;
        public string NazivOd = "", NazivDo = "";
        public RobaIzTmp Roba = new RobaIzTmp();
        /// <summary>ETD pravca: predviđeno primanje grupe 1 (tranzit, domaći), za grupu 2 poslednji ETD te grupe; null kada ga nema.</summary>
        public DateTime? Vreme;
        public int? TipPrevozaID;
    }

    /// <summary>Polja JOBS-a koja prebacivanje puni (novi JOBS) ili dopunjuje (postojeći). Roba2 = null: JOBS ima jedan pravac.</summary>
    public sealed class JobsIzTmpPolja
    {
        public int? PlatilacID, TipPrevozaID, OtpravnaID, UputnaID, PreuzimaOdID, PredajeOperateruID;
        public int? Stanica1ID, Stanica2ID, Stanica3ID;
        public DateTime? ETD;
        public string Napomena;
        public RobaIzTmp Roba1 = new RobaIzTmp(), Roba2;
    }

    /// <summary>Jedno polje JOBS-a koje dopuna menja: pravac (0 = zaglavlje), naziv, sada i novo.</summary>
    public sealed class RazlikaPolja
    {
        public int Pravac;
        public string Polje = "", Staro = "", Novo = "";
        public override string ToString() => (Pravac == 0 ? "" : "Pravac " + Pravac + " · ") + Polje + ": " + (Staro.Length > 0 ? Staro : "(prazno)") + " → " + (Novo.Length > 0 ? Novo : "(prazno)");
    }

    /// <summary>Rezultat sastavljanja: polja JOBS-a, grupa po pravcu, greške (ništa se ne upisuje) i napomene za poruku.</summary>
    public sealed class JobsIzTmpPredlog
    {
        public JobsIzTmpPolja Polja = new JobsIzTmpPolja();
        /// <summary>Pravac JOBS-a (1, 2) → grupa CIM posla.</summary>
        public Dictionary<int, int> GrupaPravca = new Dictionary<int, int>();
        /// <summary>Dopuna (007): JOBS sa jednim pravcem dobija pravac 2 – dosadašnja stanica predaje postaje stanica 2 (korisnik potvrđuje).</summary>
        public bool DodajePravac2;
        /// <summary>Dopuna (007): polje sada → novo (pravac 0 = zaglavlje), za prikaz pre upisa i LOG.</summary>
        public List<RazlikaPolja> Razlike = new List<RazlikaPolja>();
        public List<string> Greske = new List<string>();
        public List<string> Napomene = new List<string>();
    }

    public static class JobsIzTmp
    {
        public const string NatpisS1 = "JOBS stanica preuzimanja (1)", NatpisS2 = "JOBS stanica istovara (2)", NatpisS3 = "JOBS stanica predaje (3)";
        public const string NatpisOtpravna = "JOBS otpravna", NatpisUputna = "JOBS uputna";

        private static void Dodaj(IzborStanice iz, string koristi)
        {
            if (iz == null) return;
            if (!(iz.Koristi ?? "").Contains(koristi)) iz.Koristi = (iz.Koristi ?? "").Length > 0 ? iz.Koristi + ", " + koristi : koristi;
        }

        private static int? OpPosla(TmpPosaoZaNajavu p, string slot)
        {
            switch (slot)
            {
                case NajavaIzTmpStanice.Otpravna: return p.OtpravnaID;
                case NajavaIzTmpStanice.Uputna: return p.UputnaID;
                case NajavaIzTmpStanice.Stanica1: return p.Stanica1ID;
                case NajavaIzTmpStanice.Stanica2: return p.Stanica2ID;
                case NajavaIzTmpStanice.Stanica3: return p.Stanica3ID;
                default: return null;
            }
        }

        // Mesto posla koje predlog stanica grupe nema (npr. domaći bez teretnice nema Stanicu 1) – bira se istim pravilom (šifra, naziv, praksa).
        private static IzborStanice Obezbedi(StaniceGrupe st, string slot, TmpPosaoZaNajavu p, SifarnikNajave s, bool obavezna)
        {
            var iz = st.Slot(slot);
            if (iz != null) return iz;
            iz = NajavaIzTmpStanice.Izaberi(slot, OpPosla(p, slot), p, s, st.Slotovi.Where(x => x.ID.HasValue).Select(x => x.ID.Value));
            iz.Obavezna = obavezna;
            st.Slotovi.Add(iz);
            return iz;
        }

        /// <summary>
        /// Stanice grupe za JOBS: mesta od / do dela puta KP su obavezna (stanice JOBS-a), stanice teretnice ostaju obavezne, a stanice koje traži
        /// samo najava (granične, otpravna i uputna lista) nisu – na JOBS-u se upisuju kada su izabrane. Predlog se menja na mestu (potvrda ga prikazuje).
        /// </summary>
        public static void PripremiStanice(TmpPosaoZaNajavu p, int g, SifarnikNajave s, StaniceGrupe st, bool prviPravac, bool poslednjiPravac)
        {
            string od, @do;
            NajavaIzTmpStanice.DeoPutaSlotovi(p, g, null, out od, out @do);
            foreach (var iz in st.Slotovi) iz.Obavezna = iz.Slot == od || iz.Slot == @do || (iz.Koristi ?? "").Contains("teretnica");
            foreach (var iz in st.UvoznaTeretnice.Values) iz.Obavezna = true;
            var a = Obezbedi(st, od, p, s, true);
            var b = Obezbedi(st, @do, p, s, true);
            a.Obavezna = b.Obavezna = true;
            Dodaj(a, prviPravac ? NatpisS1 : NatpisS2);
            Dodaj(b, poslednjiPravac ? NatpisS3 : NatpisS2);
            // otpravna i uputna lista JOBS-a (nisu obavezne): otpravna uz prvi pravac, uputna uz poslednji
            if (prviPravac) Dodaj(Obezbedi(st, NajavaIzTmpStanice.Otpravna, p, s, false), NatpisOtpravna);
            if (poslednjiPravac) Dodaj(Obezbedi(st, NajavaIzTmpStanice.Uputna, p, s, false), NatpisUputna);
        }

        /// <summary>Pravac JOBS-a iz grupe g: stanice od / do iz izbora stanica grupe, roba iz predloga najave iste grupe (isto prevođenje NHM, serije, RID / OM).</summary>
        public static PravacIzTmp Pravac(TmpPosaoZaNajavu p, int g, StaniceGrupe st, PredlogNajave n)
        {
            string od, @do;
            NajavaIzTmpStanice.DeoPutaSlotovi(p, g, null, out od, out @do);
            var a = st?.Slot(od);
            var b = st?.Slot(@do);
            var r = new PravacIzTmp
            {
                Grupa = g,
                Od = a?.ID, Do = b?.ID, NazivOd = a?.ID != null ? a.Opis : "", NazivDo = b?.ID != null ? b.Opis : "",
                TipPrevozaID = n != null && n.TipPrevoza > 0 ? n.TipPrevoza : (int?)null,
            };
            if (n != null)
            {
                r.Roba.NHM = n.RobaNHM > 0 ? n.RobaNHM : (int?)null;
                r.Roba.Bruto = n.Tezina > 0m ? n.Tezina : (decimal?)null;
                r.Roba.Neto = n.NetoTezinaM > 0m ? n.NetoTezinaM : (decimal?)null;
                r.Roba.Duzina = n.Duzina > 0m ? n.Duzina : (decimal?)null;
                r.Roba.BrojKola = n.BrojKola > 0 ? n.BrojKola : (int?)null;
                r.Roba.SerijaKola = (n.SerijaVagona ?? "").Trim().Length > 0 ? n.SerijaVagona.Trim() : null;
                // kao prenos najave u JOBS: RID broj = Najava.OnBroj, OM broj = Najava.RIDBroj
                r.Roba.RIDBroj = (n.OnBroj ?? "").Trim().Length > 0 ? n.OnBroj.Trim() : null;
                r.Roba.OMBroj = (n.RidBroj ?? "").Trim().Length > 0 ? n.RidBroj.Trim() : null;
            }
            bool prijem = g == 1 || NajavaIzTmp.JeTranzit(p) || NajavaIzTmp.JeDomaci(p);
            if (prijem) r.Vreme = n != null && n.PredvidjenoPrimanje > NajavaIzTmp.PrazanDatum ? n.PredvidjenoPrimanje : (DateTime?)null;
            else
            {
                var etd = p.Dogadjaji.Where(x => (x.Tip ?? "").Trim().ToUpperInvariant() == "ETD" && x.Vreme.HasValue && (!x.Grupa.HasValue || x.Grupa.Value == 2))
                    .OrderByDescending(x => x.ID).FirstOrDefault();
                r.Vreme = etd?.Vreme;
            }
            return r;
        }

        private static int? Partner(int? id, SifarnikNajave s, string natpis, List<string> napomene)
        {
            if (!id.HasValue) return null;
            if (s != null && !s.Partneri.ContainsKey(id.Value)) { napomene.Add(natpis + ": partner " + id.Value + " ne postoji u šifarniku – nije upisan."); return null; }
            return id;
        }

        private static bool ImaGrupu2(TmpPosaoZaNajavu p) => p.Stanje(2) == "STIGLA" || p.Stanje(2) == "CEKA";

        /// <summary>Polja zaglavlja iz posla za izabrane pravce (redom grupa).</summary>
        private static JobsIzTmpPolja Zaglavlje(TmpPosaoZaNajavu p, SifarnikNajave s, IList<PravacIzTmp> pravci, IList<StaniceGrupe> stanice, List<string> napomene)
        {
            bool tranzit = NajavaIzTmp.JeTranzit(p), domaci = NajavaIzTmp.JeDomaci(p);
            int prva = pravci.First().Grupa, poslednja = pravci.Last().Grupa;
            var z = new JobsIzTmpPolja
            {
                PlatilacID = Partner(p.PlatilacID, s, "Platilac", napomene),
                TipPrevozaID = pravci.First().TipPrevozaID,
                ETD = pravci.First().Vreme,
                Napomena = "Iz CIM posla " + p.ID + ((p.Referenca ?? "").Trim().Length > 0 ? " (ref. " + p.Referenca.Trim() + ")" : ""),
            };
            // O4: „Preuzima od“ na prijemu prvog pravca, „Predaje operateru“ na predaji poslednjeg pravca
            int? preuzima = tranzit || domaci || prva == 1 || p.Stanje(1) != "STIGLA" ? p.PreuzimaOdID : null;
            int? predaje;
            if (domaci) predaje = p.PredajeOperateruID ?? p.PredajePartneruID;
            else if (tranzit || poslednja == 2) predaje = p.PredajeOperateruID;
            else predaje = p.PredajePartneruID ?? (ImaGrupu2(p) ? null : p.PredajeOperateruID);
            z.PreuzimaOdID = Partner(preuzima, s, "Preuzima od", napomene);
            z.PredajeOperateruID = Partner(predaje, s, "Predaje operateru", napomene);
            z.OtpravnaID = stanice.Select(x => x?.Slot(NajavaIzTmpStanice.Otpravna)?.ID).FirstOrDefault(x => x.HasValue);
            z.UputnaID = stanice.Select(x => x?.Slot(NajavaIzTmpStanice.Uputna)?.ID).LastOrDefault(x => x.HasValue);
            return z;
        }

        private static void Proveri(JobsIzTmpPredlog r)
        {
            var z = r.Polja;
            if (!z.Stanica1ID.HasValue) r.Greske.Add("nije izabrana stanica preuzimanja (1)");
            if (!z.Stanica3ID.HasValue) r.Greske.Add("nije izabrana stanica predaje (3)");
            if (!z.Stanica1ID.HasValue || !z.Stanica3ID.HasValue) return;
            if (!z.Stanica2ID.HasValue && z.Stanica1ID == z.Stanica3ID) r.Greske.Add("stanica preuzimanja i stanica predaje su iste (" + z.Stanica1ID + ")");
            if (z.Stanica2ID.HasValue && (z.Stanica2ID == z.Stanica1ID || z.Stanica2ID == z.Stanica3ID))
                r.Greske.Add("stanica istovara (2) mora biti različita od stanice preuzimanja i stanice predaje (" + z.Stanica1ID + " / " + z.Stanica2ID + " / " + z.Stanica3ID + ")");
        }

        /// <summary>
        /// Novi JOBS iz izabranih grupa (jedna ili dve, redom grupa). Dva pravca: Stanica 2 = kraj pravca 1; kada se početak pravca 2 razlikuje, to je napomena.
        /// </summary>
        public static JobsIzTmpPredlog Novi(TmpPosaoZaNajavu p, SifarnikNajave s, IList<PravacIzTmp> pravci, IList<StaniceGrupe> stanice)
        {
            var r = new JobsIzTmpPredlog();
            var l = (pravci ?? new List<PravacIzTmp>()).OrderBy(x => x.Grupa).ToList();
            if (l.Count == 0 || l.Count > 2) { r.Greske.Add("JOBS ima jedan ili dva pravca, izabrano: " + l.Count); return r; }
            r.Polja = Zaglavlje(p, s, l, stanice ?? new List<StaniceGrupe>(), r.Napomene);
            r.Polja.Stanica1ID = l[0].Od;
            r.Polja.Roba1 = l[0].Roba;
            r.GrupaPravca[1] = l[0].Grupa;
            if (l.Count == 1) r.Polja.Stanica3ID = l[0].Do;
            else
            {
                r.Polja.Stanica2ID = l[0].Do;
                r.Polja.Stanica3ID = l[1].Do;
                r.Polja.Roba2 = l[1].Roba;
                r.GrupaPravca[2] = l[1].Grupa;
                if (l[1].Od.HasValue && l[0].Do.HasValue && l[1].Od != l[0].Do)
                    r.Napomene.Add("Kraj pravca 1 (" + l[0].NazivDo + ") i početak pravca 2 (" + l[1].NazivOd + ") se razlikuju – stanica 2 JOBS-a je " + l[0].NazivDo + ".");
            }
            Proveri(r);
            return r;
        }

        private static int? Prazno(int? staro, int? novo) => staro ?? novo;

        private static RobaIzTmp Spoji(RobaIzTmp stara, RobaIzTmp nova)
        {
            stara = stara ?? new RobaIzTmp();
            nova = nova ?? new RobaIzTmp();
            Func<string, string> t = x => string.IsNullOrWhiteSpace(x) ? null : x.Trim();
            return new RobaIzTmp
            {
                NHM = nova.NHM ?? stara.NHM, Bruto = nova.Bruto ?? stara.Bruto, BrojKola = nova.BrojKola ?? stara.BrojKola, SerijaKola = t(nova.SerijaKola) ?? stara.SerijaKola,
                Duzina = nova.Duzina ?? stara.Duzina, Neto = nova.Neto ?? stara.Neto, RIDBroj = t(nova.RIDBroj) ?? stara.RIDBroj, OMBroj = t(nova.OMBroj) ?? stara.OMBroj,
            };
        }

        private static string V(object x)
        {
            if (x == null) return "";
            if (x is decimal d) return d.ToString("0.###", CultureInfo.InvariantCulture);
            if (x is DateTime t) return t.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            return Convert.ToString(x, CultureInfo.InvariantCulture).Trim();
        }

        private static void Razlika(JobsIzTmpPredlog r, int pravac, string polje, object staro, object novo)
        {
            string s = V(staro), n = V(novo);
            if (s != n) r.Razlike.Add(new RazlikaPolja { Pravac = pravac, Polje = polje, Staro = s, Novo = n });
        }

        private static void RazlikeRobe(JobsIzTmpPredlog r, int pravac, RobaIzTmp a, RobaIzTmp b)
        {
            a = a ?? new RobaIzTmp(); b = b ?? new RobaIzTmp();
            Razlika(r, pravac, "NHM", a.NHM, b.NHM); Razlika(r, pravac, "Bruto", a.Bruto, b.Bruto); Razlika(r, pravac, "Broj kola", a.BrojKola, b.BrojKola);
            Razlika(r, pravac, "Serija kola", a.SerijaKola, b.SerijaKola); Razlika(r, pravac, "Dužina", a.Duzina, b.Duzina); Razlika(r, pravac, "Neto", a.Neto, b.Neto);
            Razlika(r, pravac, "RID broj", a.RIDBroj, b.RIDBroj); Razlika(r, pravac, "OM broj", a.OMBroj, b.OMBroj);
        }

        /// <summary>
        /// Zahtev 007: dopuna postojećeg JOBS-a – svaka grupa CIM posla ide na pravac koji je korisnik izabrao (grupa 1 može na pravac 2).
        /// Roba izabranog pravca: neprazna vrednost iz CIM-a zamenjuje postojeću, prazna ne briše; drugi pravac se ne menja. Zaglavlje (platilac, stanice,
        /// ETD …) se popunjava samo gde je prazno. JOBS sa jednim pravcem i izabran pravac 2: dosadašnja stanica predaje postaje stanica 2, a kraj CIM pravca
        /// stanica predaje (DodajePravac2). Razlike (sada → novo) su za prikaz pre upisa i za LOG.
        /// </summary>
        /// <param name="naPravac">Pravac JOBS-a (1, 2) → pravac iz grupe CIM posla.</param>
        public static JobsIzTmpPredlog NaPravce(TmpPosaoZaNajavu p, SifarnikNajave s, JobsIzTmpPolja postojeci, IDictionary<int, PravacIzTmp> naPravac, IList<StaniceGrupe> stanice)
        {
            var r = new JobsIzTmpPredlog();
            if (postojeci == null || naPravac == null || naPravac.Count == 0) { r.Greske.Add("nema JOBS-a ili pravca za dopunu"); return r; }
            if (naPravac.Keys.Any(k => k != 1 && k != 2)) { r.Greske.Add("pravac JOBS-a je 1 ili 2"); return r; }
            var nz = Zaglavlje(p, s, naPravac.OrderBy(x => x.Key).Select(x => x.Value).ToList(), stanice ?? new List<StaniceGrupe>(), r.Napomene);
            var z = new JobsIzTmpPolja
            {
                PlatilacID = Prazno(postojeci.PlatilacID, nz.PlatilacID), TipPrevozaID = Prazno(postojeci.TipPrevozaID, nz.TipPrevozaID),
                OtpravnaID = Prazno(postojeci.OtpravnaID, nz.OtpravnaID), UputnaID = Prazno(postojeci.UputnaID, nz.UputnaID),
                PreuzimaOdID = Prazno(postojeci.PreuzimaOdID, nz.PreuzimaOdID), PredajeOperateruID = Prazno(postojeci.PredajeOperateruID, nz.PredajeOperateruID),
                ETD = postojeci.ETD ?? (naPravac.ContainsKey(1) ? naPravac[1].Vreme : null),
                Napomena = (postojeci.Napomena ?? "").Trim().Length > 0 ? postojeci.Napomena : nz.Napomena,
                Stanica1ID = postojeci.Stanica1ID, Stanica2ID = postojeci.Stanica2ID, Stanica3ID = postojeci.Stanica3ID,
                Roba1 = postojeci.Roba1 ?? new RobaIzTmp(), Roba2 = postojeci.Roba2,
            };
            foreach (var kv in naPravac) r.GrupaPravca[kv.Key] = kv.Value.Grupa;
            if (naPravac.ContainsKey(1)) z.Roba1 = Spoji(postojeci.Roba1, naPravac[1].Roba);
            if (naPravac.ContainsKey(2))
            {
                var n = naPravac[2];
                if (postojeci.Stanica2ID.HasValue) z.Roba2 = Spoji(postojeci.Roba2, n.Roba);
                else
                {
                    // JOBS sa jednim pravcem dobija pravac 2: stara stanica predaje → stanica 2, kraj CIM pravca → stanica predaje
                    r.DodajePravac2 = true;
                    z.Stanica2ID = postojeci.Stanica3ID;
                    z.Stanica3ID = n.Do;
                    z.Roba2 = n.Roba;
                    r.Napomene.Add("JOBS dobija pravac 2: dosadašnja stanica predaje postaje stanica 2, a nova stanica predaje je " + (n.NazivDo.Length > 0 ? n.NazivDo : "kraj CIM pravca") + ".");
                    if (n.Od.HasValue && postojeci.Stanica3ID.HasValue && n.Od != postojeci.Stanica3ID)
                        r.Napomene.Add("Početak CIM pravca (" + n.NazivOd + ") nije dosadašnja stanica predaje JOBS-a – stanica 2 JOBS-a ostaje dosadašnja stanica predaje.");
                }
            }
            foreach (var kv in naPravac)
            {
                int? od = kv.Key == 1 ? z.Stanica1ID : z.Stanica2ID, @do = kv.Key == 1 ? (z.Stanica2ID ?? z.Stanica3ID) : z.Stanica3ID;
                if (kv.Value.Od.HasValue && kv.Value.Do.HasValue && (kv.Value.Od != od || kv.Value.Do != @do) && !(kv.Key == 2 && r.DodajePravac2))
                    r.Napomene.Add("Pravac " + kv.Key + " JOBS-a ima druge stanice nego CIM " + NajavaIzTmp.OpisGrupe(p, kv.Value.Grupa) + " (" + kv.Value.NazivOd + " → " + kv.Value.NazivDo + ") – stanice JOBS-a se ne menjaju.");
            }
            Razlika(r, 0, "Platilac", postojeci.PlatilacID, z.PlatilacID); Razlika(r, 0, "Tip prevoza", postojeci.TipPrevozaID, z.TipPrevozaID);
            Razlika(r, 0, "Otpravna", postojeci.OtpravnaID, z.OtpravnaID); Razlika(r, 0, "Uputna", postojeci.UputnaID, z.UputnaID);
            Razlika(r, 0, "Preuzima od", postojeci.PreuzimaOdID, z.PreuzimaOdID); Razlika(r, 0, "Predaje operateru", postojeci.PredajeOperateruID, z.PredajeOperateruID);
            Razlika(r, 0, "ETD", postojeci.ETD, z.ETD); Razlika(r, 0, "Napomena", postojeci.Napomena, z.Napomena);
            Razlika(r, 0, "Stanica 2", postojeci.Stanica2ID, z.Stanica2ID); Razlika(r, 0, "Stanica 3", postojeci.Stanica3ID, z.Stanica3ID);
            RazlikeRobe(r, 1, postojeci.Roba1, z.Roba1);
            RazlikeRobe(r, 2, postojeci.Stanica2ID.HasValue ? postojeci.Roba2 : null, z.Roba2);
            r.Polja = z;
            Proveri(r);
            return r;
        }
    }

    /// <summary>Postojeći JOBS kao kandidat za dopunu CIM posla (zahtev 007).</summary>
    public sealed class KandidatJobs
    {
        public int ID;
        public int? PlatilacID, Stanica1ID, Stanica2ID, Stanica3ID, Kola1, Kola2;
        public decimal? Bruto1, Bruto2;
        public DateTime? ETD;
        public string Platilac = "", Relacija = "";
        /// <summary>Brojevi kola (samo cifre) iz teretnica JOBS-a.</summary>
        public HashSet<string> BrojeviKola = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Reference i ključevi pošiljke CIM poslova vezanih za JOBS i broj izvorne najave.</summary>
        public HashSet<string> Reference = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int Bodovi;
        public List<string> Zasto = new List<string>();
        public int Status;
        public int BrojPravaca => Stanica2ID.HasValue ? 2 : 1;
    }

    /// <summary>Podaci CIM posla za traženje kandidata: brojevi kola teretnica, referenca i ključ pošiljke, relacije (dbo.stanice), platilac, ETD.</summary>
    public sealed class CimZaKandidate
    {
        public HashSet<string> BrojeviKola = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Reference = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public List<Tuple<int, int>> Relacije = new List<Tuple<int, int>>();
        public int? PlatilacID;
        public DateTime? ETD;
    }

    public static class KandidatiJobs
    {
        public const int Jak = 100, Srednji = 10, Slab = 1, DanaEtd = 7;

        private static IEnumerable<Tuple<int, int>> Pravci(KandidatJobs k)
        {
            if (!k.Stanica1ID.HasValue || !k.Stanica3ID.HasValue) yield break;
            if (k.Stanica2ID.HasValue) { yield return Tuple.Create(k.Stanica1ID.Value, k.Stanica2ID.Value); yield return Tuple.Create(k.Stanica2ID.Value, k.Stanica3ID.Value); }
            else yield return Tuple.Create(k.Stanica1ID.Value, k.Stanica3ID.Value);
        }

        /// <summary>
        /// Kandidati po jačini: isti brojevi kola i ista referenca / ključ pošiljke (jak), iste stanice pravca i u obrnutom smeru (srednji), isti platilac i ETD ± 7 dana
        /// (slab). Vraća samo JOBS-ove sa bar jednim znakom, najjači prvi.
        /// </summary>
        public static List<KandidatJobs> Oceni(IEnumerable<KandidatJobs> svi, CimZaKandidate cim)
        {
            var l = new List<KandidatJobs>();
            foreach (var k in svi ?? Enumerable.Empty<KandidatJobs>())
            {
                k.Bodovi = 0; k.Zasto.Clear();
                int kola = k.BrojeviKola.Count(cim.BrojeviKola.Contains);
                if (kola > 0) { k.Bodovi += Jak; k.Zasto.Add("ista kola (" + kola + ")"); }
                var refs = k.Reference.Where(cim.Reference.Contains).ToList();
                if (refs.Count > 0) { k.Bodovi += Jak; k.Zasto.Add("ista referenca / ključ (" + string.Join(", ", refs.Take(2)) + ")"); }
                var pravci = Pravci(k).ToList();
                if (cim.Relacije.Any(rc => pravci.Any(pj => pj.Item1 == rc.Item1 && pj.Item2 == rc.Item2))) { k.Bodovi += Srednji; k.Zasto.Add("iste stanice"); }
                else if (cim.Relacije.Any(rc => pravci.Any(pj => pj.Item1 == rc.Item2 && pj.Item2 == rc.Item1))) { k.Bodovi += Srednji; k.Zasto.Add("iste stanice, obrnut smer (povratak)"); }
                if (cim.PlatilacID.HasValue && k.PlatilacID == cim.PlatilacID && cim.ETD.HasValue && k.ETD.HasValue && Math.Abs((k.ETD.Value - cim.ETD.Value).TotalDays) <= DanaEtd)
                { k.Bodovi += Slab; k.Zasto.Add("isti platilac, ETD ± " + DanaEtd + " dana"); }
                if (k.Bodovi > 0) l.Add(k);
            }
            return l.OrderByDescending(x => x.Bodovi).ThenByDescending(x => x.ID).ToList();
        }
    }
}
