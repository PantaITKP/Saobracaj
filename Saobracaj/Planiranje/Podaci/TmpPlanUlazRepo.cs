using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Čitanje svega što traži operativni plan iz tmpJobs („tmpJOBS“). Tabele agenta se samo čitaju, sa NOLOCK, da agent ne čeka.
    // Upisuje se jedino u tmpPlanVremeVoznje2 i tmpPlanNazivStanice (keš). GPS servis pri čitanju sam osvežava OP_LokomotivaGps, kao i na ostalim ekranima.
    internal static class TmpPlanUlazRepo
    {
        // Najduži period (2 dana) i vožnja, smena i odmor posle njega.
        private const int DanaUnapred = 5;

        private static string Txt(DataRow r, string k)
        {
            return r.IsNull(k) ? null : Convert.ToString(r[k]).Trim();
        }

        internal static TmpParametri Parametri(SqlConnection c)
        {
            var p = new TmpParametri();
            foreach (DataRow r in Db.Table(c, null, "SELECT Kljuc, Vrednost FROM planiranje.tmpPlanParametar").Rows) p.Vrednosti[Txt(r, "Kljuc")] = Convert.ToDecimal(r["Vrednost"]);
            return p;
        }

        // Sve se čita za najduži period (48 h) i vožnju posle njega; koliko se zaista planira bira UlazPlana.PostaviPeriod.
        internal static UlazPlana Ucitaj(DateTime sada, int? danaUnazad = null, Action<int, string> napredak = null, Func<List<PozicijaLokomotive>> citajGps = null, double? sati = null, Func<List<PozicijaLokomotive>> citajVozila = null, string izvor = IzvorPlana.Cim)
        {
            Action<int, string> javi = napredak ?? ((n, s) => { });
            var u = new UlazPlana { Izvor = izvor, Sada = new DateTime(sada.Year, sada.Month, sada.Day, sada.Hour, sada.Minute, 0) };
            // GPS servis i turnusi su spori, pa se čitaju uporedo sa ostalim.
            Task<List<PozicijaLokomotive>> gps = Task.Run(citajGps ?? GpsLokomotive.Ucitaj), vozila = Task.Run(citajVozila ?? GpsLokomotive.UcitajVozila);
            javi(1, "Mreža i šifarnici…");
            u.Kontekst = PlanRepo.Ucitaj(u.Sada.Date.AddDays(-1), u.Sada.Date.AddDays(DanaUnapred));
            Task<OsobljeUlaz> osoblje = Task.Run(() => Osoblje(u));
            Task<List<TrasaZaRutu>> trase = Task.Run(() => TraseRepo.IzRedaVoznje(u.Sada.Date));
            Task<PuteviAuta> putevi;
            using (SqlConnection c = Db.Open())
            {
                u.Parametri = Parametri(c);
                putevi = Task.Run(() => TmpPlanAutoRepo.Putevi(u.Parametri));
                int dana = danaUnazad ?? u.Parametri.PeriodDana;
                foreach (DataRow r in Db.Table(c, null, "SELECT ID FROM planiranje.OP_Stanice WHERE VrstaMesta IN (N'stanica', N'ukrsnica', N'STO')").Rows) u.MestaZaStajanje.Add(Convert.ToInt32(r["ID"]));
                foreach (DataRow r in Db.Table(c, null, "SELECT ID FROM planiranje.OP_Stanice WHERE VrstaMesta = N'stanica'").Rows) u.MestaSmene.Add(Convert.ToInt32(r["ID"]));
                javi(3, "Poslovi…");
                u.PoslednjihDana = dana;
                if (izvor == IzvorPlana.Cim) u.Poslovi = Poslovi(c, u.Sada.AddDays(-dana), u.Sada.AddHours(UlazPlana.NajduziPeriodH));
                if (izvor != IzvorPlana.Cim) u.StaniceNajava = TmpPlanNajavaRepo.Stanice(c);
                if (izvor == IzvorPlana.Najava) u.Najave = TmpPlanNajavaRepo.Najave(c, u.Sada.AddDays(-dana), u.Sada.AddHours(UlazPlana.NajduziPeriodH));
                foreach (DataRow r in Db.Table(c, null, "SELECT Vrsta, JobID, Grupa FROM planiranje.tmpPlanIzuzetak WHERE Aktivan = 1 AND Izvor = @i", "@i", izvor).Rows)
                    u.Izuzeci.Add(new IzuzetakPlana { Izvor = izvor, Vrsta = Txt(r, "Vrsta"), JobID = Convert.ToInt32(r["JobID"]), Grupa = Convert.ToInt32(r["Grupa"]) });
                javi(4, "Lokomotive…");
                u.Lokomotive = Lokomotive(c, u);
            }
            javi(5, "Trajanja vožnji…");
            u.Vremena = Vremena(u);
            javi(6, "Trase i turnusi…");
            u.Trase = trase.GetAwaiter().GetResult();
            u.Osoblje = osoblje.GetAwaiter().GetResult();
            javi(8, "GPS pozicije…");
            Pozicije(u, () => gps.GetAwaiter().GetResult());
            u.Putevi = putevi.GetAwaiter().GetResult();
            TmpPlanAutoRepo.Automobili(u, () => vozila.GetAwaiter().GetResult());
            u.PostaviPeriod(sati ?? u.Parametri.HorizontH);
            TmpPlanRepo.PrimeniIskljucene(u);
            return u;
        }

        // Samo telegrami, za proveru na otvorenoj formi; isti izbor kao u PlanRepo.
        internal static List<TelegramOP> Telegrami(DateTime od, DateTime doV)
        {
            const string sql = "SELECT t.TelegramID, t.BrojTelegrama, t.Vrsta, t.Kolosek, t.VaziOd, t.VaziDo, t.TrajeOd, t.TrajeDo, t.Napomena, " +
                "(SELECT TOP 1 p.ID FROM planiranje.OP_Pruga p JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID WHERE p.IzvorniID = t.IzvornaPrugaID AND v.Status = N'VAZECA' ORDER BY p.ID) AS PrugaID, " +
                "(SELECT TOP 1 COALESCE(s.DuplikatOd, s.ID) FROM planiranje.OP_Stanice s WHERE s.IzvorniID = t.IzvornaStanicaOdID ORDER BY s.ID) AS OdID, " +
                "(SELECT TOP 1 COALESCE(s.DuplikatOd, s.ID) FROM planiranje.OP_Stanice s WHERE s.IzvorniID = t.IzvornaStanicaDoID ORDER BY s.ID) AS DoID " +
                "FROM planiranje.OP_vTelegram t WHERE t.Aktivan = 1 AND t.VaziOd <= @do AND (t.VaziDo IS NULL OR t.VaziDo >= @od)";
            using (SqlConnection c = Db.Open())
                return Db.Table(c, null, sql, "@od", od, "@do", doV).Rows.Cast<DataRow>().Select(r => new TelegramOP
                {
                    ID = Convert.ToInt32(r["TelegramID"]), Broj = Txt(r, "BrojTelegrama"), PrugaID = PlanRepo.Ceo(r, "PrugaID"), OdID = PlanRepo.Ceo(r, "OdID"), DoID = PlanRepo.Ceo(r, "DoID"), Vrsta = Txt(r, "Vrsta"), Kolosek = Txt(r, "Kolosek"),
                    VaziOd = Convert.ToDateTime(r["VaziOd"]), VaziDo = PlanRepo.Dat(r, "VaziDo"), TrajeOd = r.IsNull("TrajeOd") ? (TimeSpan?)null : (TimeSpan)r["TrajeOd"], TrajeDo = r.IsNull("TrajeDo") ? (TimeSpan?)null : (TimeSpan)r["TrajeDo"], Napomena = Txt(r, "Napomena")
                }).ToList();
        }

        // ---------- poslovi ----------

        internal static List<PosaoTmp> Poslovi(SqlConnection c, DateTime od, DateTime doV)
        {
            const string uslov = "j.PripojenPoslu IS NULL AND (j.Izvor = 'Agent' OR j.Napomena LIKE @rucno) AND (j.Kreirano >= @od OR j.ETA1 BETWEEN @od AND @do OR j.ETA2 BETWEEN @od AND @do OR j.ETD BETWEEN @od AND @do)";
            object[] p = { "@od", od, "@do", doV, "@rucno", Common.TmpJobsNovi.OznakaLike };
            Func<string, string> st = k => "(SELECT ISNULL(s.DuplikatOd, s.ID) FROM planiranje.OP_Stanice s WHERE s.ID = j." + k + ")";
            Func<int, string> um = g => "ISNULL(NULLIF(RTRIM(j.UtovarnoMesto" + g + "Tekst), N''), (SELECT s.Naziv FROM planiranje.OP_Stanice s WHERE s.ID = j.UtovarnoMesto" + g + "ID)) AS UM" + g;
            var l = new Dictionary<int, PosaoTmp>();
            foreach (DataRow r in Db.Table(c, null, "SELECT j.ID, j.VrstaPosla, j.StanjeGrupe1, j.StanjeGrupe2, " + st("Stanica1ID") + " AS S1, " + st("Stanica2ID") + " AS S2, " + st("Stanica3ID") + " AS S3, " +
                "j.ETA1, j.ETA2, j.ETD, j.Bruto1, j.Bruto2, j.Neto1, j.Neto2, j.Duzina1, j.Duzina2, j.BrojKola1, j.BrojKola2, j.SerijaKola1, j.SerijaKola2, j.Kreirano, " + um(1) + ", " + um(2) + ", " +
                "CASE WHEN j.Napomena LIKE @rucno THEN 1 ELSE 0 END AS Rucno FROM planiranje.tmpJobs j WITH (NOLOCK) WHERE " + uslov, p).Rows)
            {
                var j = new PosaoTmp
                {
                    ID = Convert.ToInt32(r["ID"]), Vrsta = Txt(r, "VrstaPosla"), Stanje = new[] { Txt(r, "StanjeGrupe1"), Txt(r, "StanjeGrupe2") },
                    S1 = PlanRepo.Ceo(r, "S1"), S2 = PlanRepo.Ceo(r, "S2"), S3 = PlanRepo.Ceo(r, "S3"), ETA1 = PlanRepo.Dat(r, "ETA1"), ETA2 = PlanRepo.Dat(r, "ETA2"), ETD = PlanRepo.Dat(r, "ETD"),
                    Bruto = new[] { PlanRepo.Dec(r, "Bruto1"), PlanRepo.Dec(r, "Bruto2") }, Neto = new[] { PlanRepo.Dec(r, "Neto1"), PlanRepo.Dec(r, "Neto2") },
                    Duzina = new[] { PlanRepo.Dec(r, "Duzina1"), PlanRepo.Dec(r, "Duzina2") }, BrojKola = new[] { PlanRepo.Ceo(r, "BrojKola1"), PlanRepo.Ceo(r, "BrojKola2") },
                    Serija = new[] { Txt(r, "SerijaKola1"), Txt(r, "SerijaKola2") }, UtovarnoMesto = new[] { Txt(r, "UM1"), Txt(r, "UM2") },
                    Kreirano = Convert.ToDateTime(r["Kreirano"]), RucnoUnet = Convert.ToInt32(r["Rucno"]) == 1
                };
                l[j.ID] = j;
            }
            foreach (DataRow r in Db.Table(c, null, "SELECT t.JobID, t.Grupa, s.RB, s.BrojKola, s.Serija, s.Tara, s.Neto, s.Duzina, s.BrojOsovina FROM planiranje.tmpTeretnica t WITH (NOLOCK) " +
                "JOIN planiranje.tmpTeretnicaStavke s WITH (NOLOCK) ON s.BrojTeretnice = t.ID JOIN planiranje.tmpJobs j WITH (NOLOCK) ON j.ID = t.JobID " +
                "WHERE t.Zamenjena = 0 AND t.Grupa IN (1, 2) AND ISNULL(s.Otkacena, 0) = 0 AND " + uslov + " ORDER BY t.JobID, t.Grupa, t.ID, s.RB", p).Rows)
            {
                PosaoTmp j;
                if (!l.TryGetValue(Convert.ToInt32(r["JobID"]), out j)) continue;
                List<KolaTeretnice> kola = j.Kola[Convert.ToInt32(r["Grupa"]) - 1];
                decimal? tara = PlanRepo.Dec(r, "Tara"), osovina = PlanRepo.Dec(r, "BrojOsovina");
                kola.Add(new KolaTeretnice { RB = kola.Count + 1, Broj = Txt(r, "BrojKola"), Serija = Txt(r, "Serija"), Tara = tara > 0 ? tara : null, Neto = PlanRepo.Dec(r, "Neto"), Duzina = PlanRepo.Dec(r, "Duzina"), Osovina = osovina > 0 ? (int?)osovina : null });
            }
            return l.Values.ToList();
        }

        // ---------- lokomotive ----------

        private static List<LokomotivaPlana> Lokomotive(SqlConnection c, UlazPlana u)
        {
            var bezMasinovodje = new HashSet<int>(u.Kontekst.Lokomotive.Where(q => q.SerijaID.HasValue && q.BezMasinovodje).Select(q => q.SerijaID.Value));
            var serije = new Dictionary<int, SerijaLok>();
            foreach (DataRow r in Db.Table(c, null, "SELECT ID, Oznaka, VrstaVuce, MasaT, MasaPoOsovini, VmaxKmh, DuzinaM FROM planiranje.OP_SerijeLokomotiva").Rows)
            {
                int id = Convert.ToInt32(r["ID"]);
                serije[id] = new SerijaLok
                {
                    ID = id, Oznaka = Txt(r, "Oznaka"), Elektro = Txt(r, "VrstaVuce") == "E", MasaT = PlanRepo.Dec(r, "MasaT"), MasaPoOsovini = PlanRepo.Dec(r, "MasaPoOsovini"),
                    VmaxKmh = PlanRepo.Dec(r, "VmaxKmh"), DuzinaM = PlanRepo.Dec(r, "DuzinaM"), BezMasinovodje = bezMasinovodje.Contains(id)
                };
            }
            if (TabliceOpterecenjaRepo.ImaTabelu(c))
                foreach (var g in Db.Table(c, null, "SELECT SerijaID, Podserija, TipTablice, UsponPromil, BrzinaKmh, OpterecenjeT, Status FROM planiranje.OP_TabliceOpterecenja WHERE SerijaID IS NOT NULL").Rows.Cast<DataRow>().GroupBy(r => Convert.ToInt32(r["SerijaID"])))
                {
                    SerijaLok s;
                    if (!serije.TryGetValue(g.Key, out s)) continue;
                    // Kao TabliceOpterecenjaRepo.MaxOpterecenje: osnovna serija, a kad postoji samo jedna podserija – ona.
                    List<string> podserije = g.Select(r => Txt(r, "Podserija") ?? "").Distinct().ToList();
                    string pod = !podserije.Contains("") && podserije.Count == 1 ? podserije[0] : "";
                    List<DataRow> redovi = g.Where(r => (Txt(r, "Podserija") ?? "") == pod).ToList();
                    s.Tablica = TabliceOpterecenjaRepo.Tacke(redovi);
                    s.StatusTablice = new[] { "Privremeno", "Procena", "Kopija", "Original" }.FirstOrDefault(x => redovi.Any(r => Txt(r, "Status") == x));
                }
            var napomene = new Dictionary<int, string>();
            foreach (DataRow r in Db.Table(c, null, "SELECT LokomotivaID, Napomena FROM planiranje.tmpPlanLokomotiva WHERE Napomena IS NOT NULL AND PlanID = (SELECT MAX(ID) FROM planiranje.tmpPlan WHERE Izvor = @i)", "@i", u.Izvor).Rows)
                napomene[Convert.ToInt32(r["LokomotivaID"])] = Txt(r, "Napomena");

            var l = new List<LokomotivaPlana>();
            foreach (LokomotivaOP o in u.Kontekst.Lokomotive)
            {
                SerijaLok s = null;
                if (o.SerijaID.HasValue) serije.TryGetValue(o.SerijaID.Value, out s);
                var x = new LokomotivaPlana { ID = o.ID, Broj = o.Broj, Serija = s };
                string n;
                if (napomene.TryGetValue(o.ID, out n)) x.Napomena = n;
                if (!o.UPlaniranju) Van(x, "nije u planiranju" + (string.IsNullOrEmpty(StatusLokomotive.Naziv(o.StatusPlana)) ? "" : " (" + StatusLokomotive.Naziv(o.StatusPlana).ToLower() + ")"));
                else if (s == null) Van(x, "nije upisana serija");
                else if (s.BezMasinovodje) Van(x, "nijedan aktivni mašinovođa ne zna seriju " + s.Oznaka);
                // Servis i namenska zauzetost; OP_Posao i OP_Task su test podaci.
                foreach (ZauzetostLok z in u.Kontekst.Kalendar.Where(q => q.LokomotivaID == o.ID && !q.PosaoID.HasValue && q.Do > u.Sada && q.Od < u.Sada.AddDays(DanaUnapred)))
                    x.Zauzece.Add(new Interval { Od = z.Od, Do = z.Do, Opis = ((z.Vrsta ?? "").ToLower().Replace('_', ' ') + " " + (z.Projekat ?? z.Napomena ?? "")).Trim() });
                l.Add(x);
            }
            return l;
        }

        private static void Van(LokomotivaPlana l, string razlog) { l.UPlanu = false; l.Razlog = razlog; }

        // Redosled izvora (odeljak 5.2 zahteva): ručno uneta stanica, GPS, pa trenutna i matična stanica iz šifarnika uz upozorenje.
        internal static void Pozicije(UlazPlana u, Func<List<PozicijaLokomotive>> citaj)
        {
            var rucne = new Dictionary<int, DataRow>();
            using (SqlConnection c = Db.Open())
                foreach (DataRow r in Db.Table(c, null, "SELECT LokomotivaID, StanicaID, Uneto FROM planiranje.tmpPlanLokPozicija WHERE VaziDo > @sada", "@sada", u.Sada).Rows) rucne[Convert.ToInt32(r["LokomotivaID"])] = r;
            string gpsGreska = null;
            List<PozicijaLokomotive> tacke;
            try { tacke = citaj(); }
            catch (Exception ex) { tacke = GpsBaza.Poslednje(); gpsGreska = ex.Message; }
            List<GpsLokacija> gps = tacke.Where(t => t.ImaPoziciju).Select(t => new GpsLokacija { Oznaka = t.Oznaka, Lat = t.Lat.Value, Lon = t.Lon.Value, Vreme = t.Vreme }).ToList();
            Dictionary<int, double[]> koordinate = StaniceRepo.Koordinate();
            Func<IEnumerable<VezaMreze>, HashSet<int>> stanice = veze => new HashSet<int>(veze.Where(v => !v.KiM).SelectMany(v => new[] { v.A, v.B }).Where(x => u.MestaZaStajanje.Count == 0 || u.MestaZaStajanje.Contains(x)));
            HashSet<int> sve = stanice(u.Kontekst.Veze), podMrezom = stanice(u.Kontekst.Veze.Where(v => v.Elektrificirana == true));
            Func<bool, Dictionary<int, GpsLokacija>> povezi = elektro => GpsLokacije.Povezi(u.Kontekst.Lokomotive.Where(o => (o.Vuca == "E") == elektro).ToList(),
                gps.Select(g => new GpsLokacija { Oznaka = g.Oznaka, Lat = g.Lat, Lon = g.Lon, Vreme = g.Vreme }), koordinate, elektro ? podMrezom : sve);
            Dictionary<int, GpsLokacija> e = povezi(true), d = povezi(false);
            foreach (LokomotivaPlana l in u.Lokomotive)
            {
                LokomotivaOP o = u.Kontekst.Lokomotive.First(x => x.ID == l.ID);
                l.StanicaID = null;
                l.KmDoStanice = null;
                l.VremePozicije = null;
                l.IzvorPozicije = l.Upozorenje = null;
                DataRow r;
                GpsLokacija g;
                if (rucne.TryGetValue(l.ID, out r))
                {
                    l.StanicaID = Convert.ToInt32(r["StanicaID"]);
                    l.VremePozicije = Convert.ToDateTime(r["Uneto"]);
                    l.IzvorPozicije = "RUCNO";
                }
                else if ((e.TryGetValue(l.ID, out g) || d.TryGetValue(l.ID, out g)) && g.StanicaID.HasValue)
                {
                    l.StanicaID = g.StanicaID;
                    l.VremePozicije = g.Vreme;
                    l.KmDoStanice = g.KmDoStanice.HasValue ? Math.Round((decimal)g.KmDoStanice.Value, 1) : (decimal?)null;
                    l.IzvorPozicije = "GPS";
                    double h = g.Vreme.HasValue ? (u.Sada - g.Vreme.Value).TotalHours : 0;
                    if (h > 24) l.Upozorenje = "GPS pozicija je stara " + (h >= 48 ? (h / 24).ToString("0") + " dana" : h.ToString("0") + " h") + "; proveriti gde je lokomotiva.";
                    // Mreža ima samo pruge u Srbiji i granične stanice: velika udaljenost znači da je lokomotiva van nje.
                    if (l.KmDoStanice > u.Parametri.MaxReziKm && l.UPlanu) Van(l, "po GPS-u je " + l.KmDoStanice.Value.ToString("0") + " km od najbliže stanice mreže");
                }
                else
                {
                    l.StanicaID = o.LokacijaStanicaID ?? o.TrenutnaStanicaID ?? o.MaticnaStanicaID;
                    l.IzvorPozicije = !l.StanicaID.HasValue ? null : o.LokacijaStanicaID.HasValue || o.TrenutnaStanicaID.HasValue ? "TRENUTNA" : "MATICNA";
                    if (l.StanicaID.HasValue) l.Upozorenje = "nema GPS pozicije" + (gpsGreska == null ? "" : " (servis ne odgovara)") + ", uzeta je " + (l.IzvorPozicije == "TRENUTNA" ? "trenutna" : "matična") + " stanica iz šifarnika.";
                }
                if (!l.StanicaID.HasValue && l.UPlanu) Van(l, "pozicija nije poznata: nema GPS-a ni upisane stanice");
                else if (l.StanicaID.HasValue && l.UPlanu && l.Serija != null && l.Serija.Elektro && !podMrezom.Contains(l.StanicaID.Value))
                    l.Upozorenje = (l.Upozorenje == null ? "" : l.Upozorenje + " ") + "električna lokomotiva je u stanici bez kontaktne mreže.";
            }
            if (gpsGreska != null && u.Lokomotive.Count > 0) u.Napomene.Add("GPS servis nije odgovorio, korišćene su poslednje sačuvane pozicije.");
        }

        // ---------- trajanja vožnji ----------

        internal static List<PrevozIstorije> Istorija(SqlConnection c)
        {
            // Stanice u RadniNalogTrase su dbo.stanice.ID; trasa se sa ponudom ruta vezuje preko broja voza.
            var l = new List<PrevozIstorije>();
            var stanice = new Dictionary<int, int>();
            foreach (DataRow r in Db.Table(c, null, "SELECT IzvorniID, ID, ISNULL(DuplikatOd, ID) AS Glavna FROM planiranje.OP_Stanice WHERE IzvorniID IS NOT NULL ORDER BY ID").Rows)
                if (!stanice.ContainsKey(Convert.ToInt32(r["IzvorniID"]))) stanice[Convert.ToInt32(r["IzvorniID"])] = Convert.ToInt32(r["Glavna"]);
            foreach (DataRow r in Db.Table(c, null, "SELECT t.Voz, n.StanicaOd, n.StanicaDo, n.DatumPolaskaReal, n.DatumDolaskaReal, n.Rezi FROM dbo.RadniNalogTrase n WITH (NOLOCK) LEFT JOIN dbo.Trase t WITH (NOLOCK) ON t.ID = n.IDTrase " +
                "WHERE n.StanicaOd IS NOT NULL AND n.StanicaDo IS NOT NULL AND n.DatumPolaskaReal > '19010101' AND n.DatumDolaskaReal > '19010101'").Rows)
            {
                int od, doS;
                if (!stanice.TryGetValue(Convert.ToInt32(r["StanicaOd"]), out od) || !stanice.TryGetValue(Convert.ToInt32(r["StanicaDo"]), out doS)) continue;
                l.Add(new PrevozIstorije { Trasa = Txt(r, "Voz"), OdID = od, DoID = doS, Rezi = !r.IsNull("Rezi") && Convert.ToInt32(r["Rezi"]) == 1, Polazak = PlanRepo.Dat(r, "DatumPolaskaReal"), Dolazak = PlanRepo.Dat(r, "DatumDolaskaReal") });
            }
            return l;
        }

        private static List<VremeVoznje> IzKesa(SqlConnection c, DateTime dan)
        {
            return Db.Table(c, null, "SELECT Vrsta, TrasaBroj, OdID, DoID, PrugaID, Rezi, Vrednost, Koriscenih, Izbacenih FROM planiranje.tmpPlanVremeVoznje2 WHERE Osvezeno >= @d", "@d", dan).Rows.Cast<DataRow>().Select(r => new VremeVoznje
            {
                Vrsta = Txt(r, "Vrsta"), Trasa = Txt(r, "TrasaBroj") ?? "", OdID = Convert.ToInt32(r["OdID"]), DoID = Convert.ToInt32(r["DoID"]), PrugaID = Convert.ToInt32(r["PrugaID"]), Rezi = Convert.ToBoolean(r["Rezi"]),
                Vrednost = Convert.ToDecimal(r["Vrednost"]), Koriscenih = Convert.ToInt32(r["Koriscenih"]), Izbacenih = Convert.ToInt32(r["Izbacenih"])
            }).ToList();
        }

        // Stara tabela tmpPlanVremeVoznje ostaje ranijoj verziji aplikacije (druga pravila za iste ključeve).
        // Proseci se računaju najviše jednom dnevno; ko prvi pravi plan tog dana, osvežava ih za sve.
        internal static List<VremeVoznje> Vremena(UlazPlana u, bool ponovo = false)
        {
            using (SqlConnection c = Db.Open())
            {
                List<VremeVoznje> l = ponovo ? new List<VremeVoznje>() : IzKesa(c, u.Sada.Date < DateTime.Today ? u.Sada.Date : DateTime.Today);
                if (l.Count > 0) return l;
                var mreza = new TmpMreza(u.Kontekst, new List<TrasaZaRutu>(), new List<VremeVoznje>(), u.Parametri);
                l = TmpTrajanja.Izracunaj(Istorija(c), u.Parametri, (a, b) => mreza.Km(a, b), u.Kontekst, u.Sada, mreza.Racunato);
                var t = new DataTable();
                foreach (var k in new[] { Tuple.Create("Vrsta", typeof(string)), Tuple.Create("TrasaBroj", typeof(string)), Tuple.Create("OdID", typeof(int)), Tuple.Create("DoID", typeof(int)), Tuple.Create("PrugaID", typeof(int)), Tuple.Create("Rezi", typeof(bool)),
                    Tuple.Create("Vrednost", typeof(decimal)), Tuple.Create("Nivo", typeof(int)), Tuple.Create("Koriscenih", typeof(int)), Tuple.Create("Izbacenih", typeof(int)), Tuple.Create("Osvezeno", typeof(DateTime)) }) t.Columns.Add(k.Item1, k.Item2);
                foreach (VremeVoznje v in l) t.Rows.Add(v.Vrsta, v.Trasa, v.OdID, v.DoID, v.PrugaID, v.Rezi, v.Vrednost, v.Nivo, v.Koriscenih, v.Izbacenih, u.Sada);
                using (SqlTransaction tx = c.BeginTransaction())
                {
                    using (SqlCommand cmd = Db.Command(c, tx, "DELETE FROM planiranje.tmpPlanVremeVoznje2 WITH (TABLOCKX)")) cmd.ExecuteNonQuery();
                    TmpPlanRepo.Upisi(c, tx, "tmpPlanVremeVoznje2", t);
                    tx.Commit();
                }
                return l;
            }
        }

        // ---------- osoblje ----------

        private static OsobljeUlaz Osoblje(UlazPlana u)
        {
            DateTime od = u.Sada.Date.AddDays(-1), doV = u.Sada.Date.AddDays(DanaUnapred);
            var o = new OsobljeUlaz { Kontekst = ZadatakRepo.Kontekst(u.Kontekst, od, doV) };
            o.Pravila = TaskVrsteRepo.Ucitaj() ?? new PravilaOsoblja();
            o.OdmorPosleSmeneH = (double)(u.Kontekst.Parametar("ODMOR_POSLE_SMENE_H", u.Sada, null, null, null, 12m));
            Dictionary<int, OsobaPlan> osobe = o.Kontekst.Osobe.ToDictionary(x => x.DeSifra);
            using (SqlConnection c = Db.Open())
            {
                var maticnaOJ = new Dictionary<int, int?>();
                foreach (DataRow r in Db.Table(c, null, "SELECT DeSifra, OJStanicaID FROM planiranje.OP_OsobljePlan").Rows) maticnaOJ[Convert.ToInt32(r["DeSifra"])] = PlanRepo.Ceo(r, "OJStanicaID");
                Func<int, int?, DateTime, int?> oj = (d, izPlana, dan) => izPlana ?? (maticnaOJ.ContainsKey(d) ? maticnaOJ[d] : null) ?? osobe[d].PolaznaNa(dan);
                foreach (DataRow r in Db.Table(c, null, "SELECT s.DeSifra, s.Datum, s.Od, s.Do, p.OJStanicaID, p.Odsustvo FROM planiranje.OP_Smena s LEFT JOIN planiranje.OP_TurnusPlanDan p ON p.DeSifra = s.DeSifra AND p.Datum = s.Datum " +
                    "WHERE s.Od IS NOT NULL AND s.Do IS NOT NULL AND s.Do > @od AND s.Od < @do", "@od", u.Sada, "@do", doV).Rows)
                {
                    int d = Convert.ToInt32(r["DeSifra"]);
                    if (!osobe.ContainsKey(d) || !string.IsNullOrEmpty(Txt(r, "Odsustvo"))) continue;
                    o.Radnici.Add(new RadnikTmp { Osoba = osobe[d], OJ = oj(d, PlanRepo.Ceo(r, "OJStanicaID"), Convert.ToDateTime(r["Datum"])), Od = Convert.ToDateTime(r["Od"]), Do = Convert.ToDateTime(r["Do"]) });
                }
                var dani = Db.Table(c, null, "SELECT v.DeSifra, v.Datum, v.VrstaTurnusa, v.SatiRadaU24h, v.MinOdmorPosleH, v.Odsustvo, v.UPerioduDezurstva, p.OJStanicaID FROM planiranje.OP_vTurnusZaposlenogDan v " +
                    "LEFT JOIN planiranje.OP_TurnusPlanDan p ON p.DeSifra = v.DeSifra AND p.Datum = v.Datum WHERE v.Datum >= @od AND v.Datum < @do AND v.VrstaTurnusa IN ('NaPoziv', 'Dezurstvo24h')", "@od", u.Sada.Date, "@do", doV).Rows.Cast<DataRow>()
                    .Where(r => osobe.ContainsKey(Convert.ToInt32(r["DeSifra"])) && string.IsNullOrEmpty(Txt(r, "Odsustvo")) && (Txt(r, "VrstaTurnusa") == "NaPoziv" || (!r.IsNull("UPerioduDezurstva") && Convert.ToBoolean(r["UPerioduDezurstva"]))));
                foreach (var g in dani.GroupBy(r => new { D = Convert.ToInt32(r["DeSifra"]), V = Txt(r, "VrstaTurnusa") }))
                {
                    RadnikTmp pre = null;
                    foreach (DataRow r in g.OrderBy(x => Convert.ToDateTime(x["Datum"])))
                    {
                        DateTime dan = Convert.ToDateTime(r["Datum"]);
                        int? st = oj(g.Key.D, PlanRepo.Ceo(r, "OJStanicaID"), dan);
                        if (pre != null && pre.Do == dan && pre.OJ == st) { pre.Do = dan.AddDays(1); continue; }
                        pre = new RadnikTmp
                        {
                            Osoba = osobe[g.Key.D], OJ = st, Izvor = g.Key.V == "NaPoziv" ? IzvorOsobe.NaPoziv : IzvorOsobe.Dezurstvo, Od = dan, Do = dan.AddDays(1),
                            SatiU24h = PlanRepo.Dec(r, "SatiRadaU24h") ?? 0, MinOdmorH = PlanRepo.Dec(r, "MinOdmorPosleH") ?? 0
                        };
                        o.Radnici.Add(pre);
                    }
                }
                o.Prijave = TurnusVrsteRepo.Prijave(c, null, o.Radnici.Where(x => !x.Redovni).Select(x => x.Osoba.DeSifra).Distinct().ToList(), u.Sada.Date.AddDays(-3), u.Sada);
            }
            return o;
        }

        // ---------- nazivi stanica ----------

        // Genitiv svake stanice; nove stanice se dopunjuju pravilima (TmpGenitiv), a ručno ispravljene se ne diraju.
        internal static Dictionary<int, string> Genitivi()
        {
            var d = new Dictionary<int, string>();
            using (SqlConnection c = Db.Open())
            {
                var nove = new List<Tuple<int, string, bool>>();
                foreach (DataRow r in Db.Table(c, null, "SELECT s.ID, s.Naziv, g.Naziv AS Stari, g.Genitiv, g.Rucno FROM planiranje.OP_Stanice s LEFT JOIN planiranje.tmpPlanNazivStanice g ON g.StanicaID = s.ID WHERE s.Naziv IS NOT NULL").Rows)
                {
                    int id = Convert.ToInt32(r["ID"]);
                    string naziv = Txt(r, "Naziv"), g = Txt(r, "Genitiv"), pravilo = TmpGenitiv.Od(naziv);
                    bool rucno = !r.IsNull("Rucno") && Convert.ToBoolean(r["Rucno"]);
                    if (!rucno && (g != pravilo || Txt(r, "Stari") != naziv)) { nove.Add(Tuple.Create(id, naziv, g != null)); g = pravilo; }
                    d[id] = g;
                }
                if (nove.Count == 0) return d;
                using (SqlTransaction tx = c.BeginTransaction())
                {
                    foreach (var n in nove)
                        using (SqlCommand cmd = Db.Command(c, tx, "UPDATE planiranje.tmpPlanNazivStanice SET Naziv = @n, Genitiv = @g WHERE StanicaID = @id AND Rucno = 0; " +
                            "IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanNazivStanice WHERE StanicaID = @id) INSERT planiranje.tmpPlanNazivStanice (StanicaID, Naziv, Genitiv) VALUES (@id, @n, @g);", "@id", n.Item1, "@n", n.Item2, "@g", d[n.Item1]))
                            cmd.ExecuteNonQuery();
                    tx.Commit();
                }
            }
            return d;
        }

        internal static void SacuvajGenitiv(int stanica, string naziv, string genitiv)
        {
            using (SqlConnection c = Db.Open())
            using (SqlCommand cmd = Db.Command(c, null, "UPDATE planiranje.tmpPlanNazivStanice SET Genitiv = @g, Rucno = 1, Izmenio = @k, Izmenjeno = GETDATE() WHERE StanicaID = @id; " +
                "IF @@ROWCOUNT = 0 INSERT planiranje.tmpPlanNazivStanice (StanicaID, Naziv, Genitiv, Rucno, Izmenio, Izmenjeno) VALUES (@id, @n, @g, 1, @k, GETDATE());", "@id", stanica, "@n", naziv, "@g", genitiv.Trim(), "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }
    }
}
