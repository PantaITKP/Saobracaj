using System;
using System.Collections.Generic;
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
    //  - Drugi pravac prebačen kasnije dopunjuje isti JOBS: popunjavaju se samo prazna polja; stanice se dopunjuju da JOBS dobije pravac 2.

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

    /// <summary>Rezultat sastavljanja: polja JOBS-a, grupa po pravcu, greške (ništa se ne upisuje) i napomene za poruku.</summary>
    public sealed class JobsIzTmpPredlog
    {
        public JobsIzTmpPolja Polja = new JobsIzTmpPolja();
        /// <summary>Pravac JOBS-a (1, 2) → grupa CIM posla.</summary>
        public Dictionary<int, int> GrupaPravca = new Dictionary<int, int>();
        /// <summary>Dopuna: grupa 1 ide ispred već prebačene grupe 2, pa dosadašnji pravac 1 postaje pravac 2 (dozvoljeno samo dok pravac 1 nije u radu).</summary>
        public bool PomeraPravac1;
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

        /// <summary>
        /// Dopuna JOBS-a koji ima jedan pravac (iz grupe <paramref name="grupaPostojeceg"/>) drugom grupom. Popunjavaju se samo prazna polja; stanice se
        /// dopunjuju da JOBS dobije pravac 2. Grupa 2 posle grupe 1: Stanica 2 = dosadašnja Stanica 3. Grupa 1 ispred grupe 2: dosadašnji pravac 1 postaje
        /// pravac 2 (PomeraPravac1) i ETD je prijem nove grupe.
        /// </summary>
        public static JobsIzTmpPredlog Dopuna(TmpPosaoZaNajavu p, SifarnikNajave s, JobsIzTmpPolja postojeci, int grupaPostojeceg, PravacIzTmp novi, StaniceGrupe stanice)
        {
            var r = new JobsIzTmpPredlog();
            if (postojeci == null || novi == null) { r.Greske.Add("nema postojećeg JOBS-a ili pravca za dopunu"); return r; }
            if (postojeci.Stanica2ID.HasValue) { r.Greske.Add("JOBS već ima oba pravca"); return r; }
            if (grupaPostojeceg == novi.Grupa) { r.Greske.Add("grupa " + novi.Grupa + " je već u JOBS-u"); return r; }
            var nz = Zaglavlje(p, s, new[] { grupaPostojeceg < novi.Grupa ? new PravacIzTmp { Grupa = grupaPostojeceg } : novi, grupaPostojeceg < novi.Grupa ? novi : new PravacIzTmp { Grupa = grupaPostojeceg } },
                new[] { stanice }, r.Napomene);
            var z = new JobsIzTmpPolja
            {
                PlatilacID = Prazno(postojeci.PlatilacID, nz.PlatilacID), TipPrevozaID = Prazno(postojeci.TipPrevozaID, novi.TipPrevozaID),
                OtpravnaID = Prazno(postojeci.OtpravnaID, nz.OtpravnaID), UputnaID = Prazno(postojeci.UputnaID, nz.UputnaID),
                PreuzimaOdID = Prazno(postojeci.PreuzimaOdID, nz.PreuzimaOdID), PredajeOperateruID = Prazno(postojeci.PredajeOperateruID, nz.PredajeOperateruID),
                ETD = postojeci.ETD, Napomena = (postojeci.Napomena ?? "").Trim().Length > 0 ? postojeci.Napomena : nz.Napomena,
            };
            if (grupaPostojeceg < novi.Grupa)
            {
                z.Stanica1ID = postojeci.Stanica1ID; z.Stanica2ID = postojeci.Stanica3ID; z.Stanica3ID = novi.Do;
                z.Roba1 = postojeci.Roba1; z.Roba2 = novi.Roba;
                r.GrupaPravca[1] = grupaPostojeceg; r.GrupaPravca[2] = novi.Grupa;
                if (novi.Od.HasValue && postojeci.Stanica3ID.HasValue && novi.Od != postojeci.Stanica3ID)
                    r.Napomene.Add("Početak pravca 2 (" + novi.NazivOd + ") nije dosadašnja stanica predaje JOBS-a – stanica 2 JOBS-a ostaje dosadašnja stanica predaje.");
            }
            else
            {
                z.Stanica1ID = novi.Od; z.Stanica2ID = postojeci.Stanica1ID; z.Stanica3ID = postojeci.Stanica3ID;
                z.Roba1 = novi.Roba; z.Roba2 = postojeci.Roba1;
                r.GrupaPravca[1] = novi.Grupa; r.GrupaPravca[2] = grupaPostojeceg;
                r.PomeraPravac1 = true;
                z.ETD = novi.Vreme ?? postojeci.ETD;
                r.Napomene.Add("Dolazak (grupa " + novi.Grupa + ") ide ispred odlaska koji je već u JOBS-u: dosadašnji pravac 1 postaje pravac 2.");
                if (novi.Do.HasValue && postojeci.Stanica1ID.HasValue && novi.Do != postojeci.Stanica1ID)
                    r.Napomene.Add("Kraj novog pravca 1 (" + novi.NazivDo + ") nije dosadašnja stanica preuzimanja JOBS-a – stanica 2 JOBS-a je dosadašnja stanica preuzimanja.");
            }
            r.Polja = z;
            Proveri(r);
            return r;
        }
    }
}
