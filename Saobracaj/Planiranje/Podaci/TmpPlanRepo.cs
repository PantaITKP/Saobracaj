using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Čuvanje operativnog plana: samo tabele planiranje.tmpPlan... (OP_950). Plan je predlog; ništa se ne upisuje u OP_* ni u tabele agenta.
    internal static class TmpPlanRepo
    {
        private const string Izmenjen = "Plan je u međuvremenu izmenjen sa drugog mesta. Učitati ga ponovo iz spiska verzija.";
        private static readonly string[] Delovi = { "tmpPlanLokomotiva", "tmpPlanZadatak", "tmpPlanZadatakTrasa", "tmpPlanZadatakLok", "tmpPlanZadatakJob", "tmpPlanOsoblje", "tmpPlanProblem", "tmpPlanSpoj", "tmpPlanAutomobil", "tmpPlanVoznja", "tmpPlanVoznjaStanica", "tmpPlanVoznjaPutnik", "tmpPlanPutovanje" };

        private static string Txt(DataRow r, string k) { return r.IsNull(k) ? null : Convert.ToString(r[k]).Trim(); }

        internal static bool ImaTabele()
        {
            using (SqlConnection c = Db.Open()) return !Db.Table(c, null, "SELECT CASE WHEN OBJECT_ID(N'planiranje.tmpPlanVremeVoznje2', N'U') IS NULL THEN NULL ELSE OBJECT_ID(N'planiranje.tmpPlanOperatikaPojam', N'U') END AS a").Rows[0].IsNull("a");
        }

        // CheckConstraints je obavezan: bez njega upis traži pravo ALTER, koje nalog aplikacije nema.
        internal static void Upisi(SqlConnection c, SqlTransaction tx, string tabela, DataTable t)
        {
            if (t.Rows.Count == 0) return;
            using (var b = new SqlBulkCopy(c, SqlBulkCopyOptions.CheckConstraints, tx) { DestinationTableName = "planiranje." + tabela, BulkCopyTimeout = 60 })
            {
                foreach (DataColumn k in t.Columns) b.ColumnMappings.Add(k.ColumnName, k.ColumnName);
                b.WriteToServer(t);
            }
        }

        private static DataTable Tabela(string kolone)
        {
            var t = new DataTable();
            foreach (string k in kolone.Split(','))
            {
                string[] d = k.Trim().Split(':');
                Type tip = d.Length == 1 ? typeof(string) : d[1] == "i" ? typeof(int) : d[1] == "f" ? typeof(double) : d[1] == "d" ? typeof(decimal) : d[1] == "b" ? typeof(bool) : typeof(DateTime);
                t.Columns.Add(d[0], tip);
            }
            return t;
        }

        private static string Skrati(string s, int n) { return s == null || s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (SqlCommand cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
        }

        // Verzije su posebne za svaki izvor plana.
        internal static DataTable Verzije(string izvor)
        {
            using (SqlConnection c = Db.Open())
                return Db.Table(c, null, "SELECT TOP 200 ID, Verzija, Status, Kreirano, Kreirao, Isplanirano, Poslova, DATEDIFF(minute, PeriodOd, PeriodDo) / 60 AS PeriodH, Napomena FROM planiranje.tmpPlan WHERE Izvor = @i ORDER BY Verzija DESC", "@i", izvor);
        }

        // Nov plan dobija sledeću verziju; postojeći nacrt se prepisuje uz proveru RowVer. Potvrđen plan se ne menja.
        // Izuzeci (uklonjeno, izostavljeno) idu u istu transakciju, da se plan i izuzeci ne raziđu. Račun prekinut izmenom perioda ili lokomotive (odustani) ne ostavlja verziju.
        internal static void Sacuvaj(PlanTmp p, string dogadjaj, IEnumerable<IzuzetakPlana> uneti = null, IEnumerable<IzuzetakPlana> skinuti = null, Func<bool> odustani = null)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                try
                {
                    MerePlana m = p.Mere;
                    object[] mere =
                    {
                        "@rk", m.ReziKm, "@vk", m.VozKm, "@po", m.Prevoza, "@is", m.Isplanirano, "@ka", (decimal)Math.Round(m.KasnjenjeH, 1), "@bl", m.Lokomotiva, "@ne", m.Nepopunjeno, "@tr", (decimal)Math.Round(m.RacunS, 1), "@cm", m.CekaMasinovodju, "@sm", m.Smenjivanja, "@k", PlaniranjeDb.Korisnik,
                        "@np", m.NaPoziv, "@bp", m.BezPovratka, "@au", m.Automobila, "@ak", (decimal)Math.Round(m.AutoKm, 1), "@sa", m.SvojAuto
                    };
                    int id = p.ID;
                    DataTable t;
                    if (id == 0)
                        t = Db.Table(c, tx, "DECLARE @v int; SELECT @v = ISNULL(MAX(Verzija), 0) + 1 FROM planiranje.tmpPlan WITH (UPDLOCK, HOLDLOCK) WHERE Izvor = @iz; " +
                            "INSERT planiranje.tmpPlan (Izvor, Verzija, PeriodOd, PeriodDo, DanaUnazad, ReziKm, VozKm, Poslova, Isplanirano, KasnjenjeH, BrojLokomotiva, Nepopunjeno, TrajanjeRacunaS, CekaMasinovodju, Smenjivanja, Kreirao, NaPozivKadMoze, BezPovratka, Automobila, AutoKm, SvojAuto) " +
                            "VALUES (@iz, @v, @od, @do, @du, @rk, @vk, @po, @is, @ka, @bl, @ne, @tr, @cm, @sm, @k, @np, @bp, @au, @ak, @sa); SELECT ID, Verzija, Kreirao, Kreirano, RowVer FROM planiranje.tmpPlan WHERE ID = SCOPE_IDENTITY();",
                            new object[] { "@iz", p.Izvor, "@od", p.Od, "@do", p.Do, "@du", p.DanaUnazad }.Concat(mere).ToArray());
                    else
                        t = Db.Table(c, tx, "UPDATE planiranje.tmpPlan SET PeriodDo = @do, ReziKm = @rk, VozKm = @vk, Poslova = @po, Isplanirano = @is, KasnjenjeH = @ka, BrojLokomotiva = @bl, Nepopunjeno = @ne, TrajanjeRacunaS = @tr, CekaMasinovodju = @cm, Smenjivanja = @sm, NaPozivKadMoze = @np, BezPovratka = @bp, Automobila = @au, AutoKm = @ak, SvojAuto = @sa, Izmenio = @k, Izmenjeno = GETDATE() " +
                            "WHERE ID = @id AND RowVer = @rv AND Status = N'NACRT'; IF @@ROWCOUNT = 1 SELECT ID, Verzija, Kreirao, Kreirano, RowVer FROM planiranje.tmpPlan WHERE ID = @id;",
                            new object[] { "@id", id, "@rv", p.RowVer, "@do", p.Do }.Concat(mere).ToArray());
                    if (t.Rows.Count == 0) throw new DBConcurrencyException(Izmenjen);
                    DataRow g = t.Rows[0];
                    id = Convert.ToInt32(g["ID"]);
                    if (p.ID != 0) foreach (string x in Delovi) Izvrsi(c, tx, "DELETE FROM planiranje." + x + " WHERE PlanID = @id", "@id", id);
                    UpisiDelove(c, tx, id, p);
                    foreach (IzuzetakPlana x in skinuti ?? new IzuzetakPlana[0]) PostaviIzuzetak(c, tx, x, false);
                    foreach (IzuzetakPlana x in uneti ?? new IzuzetakPlana[0]) PostaviIzuzetak(c, tx, x, true);
                    Dogadjaj(c, tx, id, p.ID == 0 ? "NAPRAVLJEN" : "IZMENA", dogadjaj);
                    if (odustani != null && odustani()) throw new OperationCanceledException();
                    tx.Commit();
                    p.ID = id;
                    p.Verzija = Convert.ToInt32(g["Verzija"]);
                    p.Kreirao = Txt(g, "Kreirao");
                    p.Kreirano = Convert.ToDateTime(g["Kreirano"]);
                    p.RowVer = (byte[])g["RowVer"];
                }
                catch
                {
                    if (tx.Connection != null) tx.Rollback();
                    throw;
                }
            }
        }

        private static void UpisiDelove(SqlConnection c, SqlTransaction tx, int id, PlanTmp p)
        {
            DataTable t = Tabela("PlanID:i,LokomotivaID:i,Broj,StanicaID:i,IzvorPozicije,VremePozicije:t,KmDoStanice:d,UPlanu:b,Razlog,Napomena");
            foreach (LokomotivaPlana l in p.Lokomotive) t.Rows.Add(id, l.ID, l.Broj, l.StanicaID, l.IzvorPozicije, l.VremePozicije, l.KmDoStanice, l.UPlanu, Skrati(l.UPlanu ? l.Upozorenje : l.Razlog, 300), Skrati(l.Napomena, 1000));
            Upisi(c, tx, "tmpPlanLokomotiva", t);

            t = Tabela("PlanID:i,VoziloID:i,Oznaka,Model,StanicaID:i,IzvorPozicije,VremePozicije:t,KmDoStanice:d,Lat:f,Lon:f,Brzina:d,SlobodanOd:t,UPlanu:b,Razlog");
            foreach (AutoPlana a in p.Automobili) t.Rows.Add(id, a.ID, Skrati(a.Oznaka, 60), Skrati(a.Model, 100), a.StanicaID, a.IzvorPozicije, a.VremePozicije, a.KmDoStanice, a.Lat, a.Lon, a.Brzina, a.SlobodanOd, a.UPlanu, Skrati(a.Razlog, 300));
            Upisi(c, tx, "tmpPlanAutomobil", t);

            DataTable z = Tabela("PlanID:i,RB:i,Vrsta,OdID:i,DoID:i,Polazak:t,Dolazak:t,PauzaMin:i,TrajanjeMin:i,Km:d,KmNajkrace:d,ViaID:i,MasaT:d,DozvoljenaMasaT:d,MasaOpis,DuzinaM:d,Ruta,TrajanjeNivo:i,TrajanjeUzoraka:i,TrajanjeIzbaceno:i,TrajanjeOpis,Krajnji:b,Rucno:b,Zakljucan:b,Predlog:b,ManevraOpis,Upozorenje,ZatvorMin:i,ZatvorOpis,TekstRB:i,Najranije:t,NaPoziv:b"),
                tr = Tabela("PlanID:i,ZadatakRB:i,RB:i,OdID:i,DoID:i,TrasaID:i,TrasaBroj,Km:d,ZeljeniPolazak:t"), lo = Tabela("PlanID:i,ZadatakRB:i,LokomotivaID:i,Uloga"),
                po = Tabela("PlanID:i,ZadatakRB:i,Izvor,Oznaka,JobID:i,Grupa:i,Deo:i,Delova:i,BrojKola:i,Serija,Tovareno:b,BrutoT:d,Otisak");
            foreach (ZadatakPlana x in p.Zadaci)
            {
                TrajanjeVoznje v = x.Trajanje;
                z.Rows.Add(id, x.RB, x.Vrsta, x.OdID, x.DoID, x.Polazak, x.Dolazak, x.PauzaMin, x.TrajanjeMin, x.Km, x.KmNajkrace, x.ViaID, x.MasaT, x.DozvoljenaT, Skrati(x.MasaOpis, 500), x.DuzinaM,
                    x.Deonice.Count == 0 ? null : string.Join(",", x.Deonice.Select(d => d.VezaID)), v == null ? null : (object)v.Nivo, v == null ? null : (object)v.Uzoraka, v == null ? null : (object)v.Izbaceno, v == null ? null : Skrati(v.Opis, 300),
                    x.Krajnji, x.Rucno, x.Zakljucan, x.Predlog, Skrati(x.ManevraOpis, 300), x.Upozorenja.Count == 0 ? null : Skrati(string.Join("\n", x.Upozorenja), 1000), x.ZatvorMin == 0 ? null : (object)x.ZatvorMin, Skrati(x.ZatvorOpis, 500), x.TekstRB, x.Najranije, x.NaPoziv ? (object)true : null);
                for (int i = 0; i < x.Delovi.Count; i++) { DeoPuta d = x.Delovi[i]; tr.Rows.Add(id, x.RB, i + 1, d.OdID, d.DoID, d.TrasaID, Skrati(d.TrasaBroj, 50), d.Km, d.ZeljeniPolazak); }
                foreach (LokNaZadatku l in x.Lokomotive) lo.Rows.Add(id, x.RB, l.LokomotivaID, l.Uloga);
                foreach (JobNaZadatku j in x.Poslovi) po.Rows.Add(id, x.RB, j.Izvor, Skrati(j.Oznaka, 30), j.JobID, j.Grupa, j.Deo, j.Delova, j.BrojKola, Skrati(j.Serija, 50), j.Tovareno, j.BrutoT, Skrati(j.Otisak, 400));
            }
            Upisi(c, tx, "tmpPlanZadatak", z);
            Upisi(c, tx, "tmpPlanZadatakTrasa", tr);
            Upisi(c, tx, "tmpPlanZadatakLok", lo);
            Upisi(c, tx, "tmpPlanZadatakJob", po);

            t = Tabela("PlanID:i,RB:i,ZadatakRB:i,LokomotivaID:i,Uloga,DeSifra:i,Osoba,OJStanicaID:i,UdaljenostKm:d,Korak:i,KrugKm:i,Od:t,Do:t,SmenaOd:t,SmenaDo:t,StanicaOdID:i,StanicaDoID:i,MenjaRB:i,Izvor,Razlog,ZastoPoziv");
            foreach (MestoOsoblja o in p.Osoblje)
                t.Rows.Add(id, o.RB, o.ZadatakRB, o.LokomotivaID, o.Uloga, o.DeSifra, Skrati(o.Osoba, 150), o.OJStanicaID, o.UdaljenostKm, o.Korak, o.KrugKm, o.Od, o.Do, o.SmenaOd, o.SmenaDo, o.StanicaOdID, o.StanicaDoID, o.MenjaRB, o.Izvor, Skrati(o.Razlog, 500), Skrati(o.ZastoPoziv, 1000));
            Upisi(c, tx, "tmpPlanOsoblje", t);

            t = Tabela("PlanID:i,Vrsta,Razlog,Izvor,JobID:i,Grupa:i,ZadatakRB:i,LokomotivaID:i,Opis");
            foreach (ProblemPlana x in p.Problemi) t.Rows.Add(id, x.Vrsta, Skrati(x.Razlog, 60), x.JobID.HasValue ? x.Izvor : null, x.JobID, x.Grupa, x.ZadatakRB, x.LokomotivaID, Skrati(x.Opis ?? "", 1000));
            Upisi(c, tx, "tmpPlanProblem", t);

            t = Tabela("PlanID:i,ZadatakRB:i,LokomotivaID:i,DeSifra:i,Osoba,PrugaID:i,OdID:i,DoID:i,Km:d");
            foreach (SpojPlana x in p.Spojevi) t.Rows.Add(id, x.ZadatakRB, x.LokomotivaID, x.DeSifra, Skrati(x.Osoba, 150), x.PrugaID, x.OdID, x.DoID, x.Km);
            Upisi(c, tx, "tmpPlanSpoj", t);

            t = Tabela("PlanID:i,RB:i,VoziloID:i,VlasnikID:i,Oznaka,Polazak:t,Dolazak:t,Km:d,Procena:b,Zakljucana:b,Rucno:b");
            DataTable me = Tabela("PlanID:i,VoznjaRB:i,RB:i,StanicaID:i,Dolazak:t,Polazak:t,VozacID:i,Km:d"), pu = Tabela("PlanID:i,VoznjaRB:i,DeSifra:i,Osoba,OdRB:i,DoRB:i");
            foreach (VoznjaAuta x in p.Voznje)
            {
                t.Rows.Add(id, x.RB, x.VoziloID, x.VlasnikID, Skrati(x.Oznaka, 60), x.Polazak, x.Dolazak, (decimal)Math.Round(x.Km, 1), x.Procena, x.Zakljucana, x.Rucno);
                for (int i = 0; i < x.Mesta.Count; i++) me.Rows.Add(id, x.RB, i + 1, x.Mesta[i].StanicaID, x.Mesta[i].Dolazak, x.Mesta[i].Polazak, x.Mesta[i].VozacID, (decimal)Math.Round(x.Mesta[i].Km, 1));
                foreach (PutnikVoznje q in x.Putnici) pu.Rows.Add(id, x.RB, q.DeSifra, Skrati(q.Osoba, 150), q.OdRB, q.DoRB);
            }
            Upisi(c, tx, "tmpPlanVoznja", t);
            Upisi(c, tx, "tmpPlanVoznjaStanica", me);
            Upisi(c, tx, "tmpPlanVoznjaPutnik", pu);

            t = Tabela("PlanID:i,RB:i,DeSifra:i,Osoba,Uloga,Svrha,Nacin,OdID:i,DoID:i,Polazak:t,Dolazak:t,Rok:t,VoznjaRB:i,ZadatakRB:i,LokomotivaID:i,Napomena");
            foreach (PutovanjeOsobe x in p.Putovanja) t.Rows.Add(id, x.RB, x.DeSifra, Skrati(x.Osoba, 150), x.Uloga, x.Svrha, x.Nacin, x.OdID, x.DoID, x.Polazak, x.Dolazak, x.Rok, x.VoznjaRB, x.ZadatakRB, x.LokomotivaID, Skrati(x.Napomena, 300));
            Upisi(c, tx, "tmpPlanPutovanje", t);
            if (p.Izvor == IzvorPlana.Operatika) TmpPlanOperatikaRepo.Upisi(c, tx, id, p.Operatika);
        }

        // Verzija iz baze; serije lokomotiva i deonice rute uzimaju se iz ulaza (šifarnik i mreža).
        internal static PlanTmp Ucitaj(int id, UlazPlana u)
        {
            using (SqlConnection c = Db.Open())
            {
                Func<string, List<DataRow>> citaj = s => Db.Table(c, null, s, "@id", id).Rows.Cast<DataRow>().ToList();
                DataRow g = citaj("SELECT * FROM planiranje.tmpPlan WHERE ID = @id").FirstOrDefault();
                if (g == null) throw new InvalidOperationException("Plan više ne postoji.");
                var p = new PlanTmp
                {
                    ID = id, Izvor = Txt(g, "Izvor"), Verzija = Convert.ToInt32(g["Verzija"]), Od = Convert.ToDateTime(g["PeriodOd"]), Do = Convert.ToDateTime(g["PeriodDo"]), DanaUnazad = Convert.ToInt32(g["DanaUnazad"]), Status = Txt(g, "Status"),
                    Kreirao = Txt(g, "Kreirao"), Kreirano = Convert.ToDateTime(g["Kreirano"]), Potvrdio = Txt(g, "Potvrdio"), Potvrdjeno = PlanRepo.Dat(g, "Potvrdjeno"), RowVer = (byte[])g["RowVer"]
                };
                p.Mere = new MerePlana
                {
                    ReziKm = PlanRepo.Dec(g, "ReziKm") ?? 0, VozKm = PlanRepo.Dec(g, "VozKm") ?? 0, Prevoza = PlanRepo.Ceo(g, "Poslova") ?? 0, Isplanirano = PlanRepo.Ceo(g, "Isplanirano") ?? 0, KasnjenjeH = (double)(PlanRepo.Dec(g, "KasnjenjeH") ?? 0),
                    Lokomotiva = PlanRepo.Ceo(g, "BrojLokomotiva") ?? 0, Nepopunjeno = PlanRepo.Ceo(g, "Nepopunjeno") ?? 0, RacunS = (double)(PlanRepo.Dec(g, "TrajanjeRacunaS") ?? 0), CekaMasinovodju = PlanRepo.Ceo(g, "CekaMasinovodju") ?? 0, Smenjivanja = PlanRepo.Ceo(g, "Smenjivanja") ?? 0,
                    NaPoziv = PlanRepo.Ceo(g, "NaPozivKadMoze") ?? 0, BezPovratka = PlanRepo.Ceo(g, "BezPovratka") ?? 0, Automobila = PlanRepo.Ceo(g, "Automobila") ?? 0, AutoKm = (double)(PlanRepo.Dec(g, "AutoKm") ?? 0), SvojAuto = PlanRepo.Ceo(g, "SvojAuto") ?? 0
                };
                if (p.Izvor == IzvorPlana.Operatika) p.Operatika = TmpPlanOperatikaRepo.Ucitaj(c, id);
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanLokomotiva WHERE PlanID = @id ORDER BY Broj"))
                {
                    LokomotivaPlana s = u.Lokomotive.FirstOrDefault(x => x.ID == Convert.ToInt32(r["LokomotivaID"]));
                    bool up = Convert.ToBoolean(r["UPlanu"]);
                    p.Lokomotive.Add(new LokomotivaPlana
                    {
                        ID = Convert.ToInt32(r["LokomotivaID"]), Broj = Txt(r, "Broj"), Serija = s == null ? null : s.Serija, Zauzece = s == null ? new List<Interval>() : s.Zauzece, StanicaID = PlanRepo.Ceo(r, "StanicaID"), IzvorPozicije = Txt(r, "IzvorPozicije"),
                        VremePozicije = PlanRepo.Dat(r, "VremePozicije"), KmDoStanice = PlanRepo.Dec(r, "KmDoStanice"), UPlanu = up, Iskljucena = !up && (Txt(r, "Razlog") ?? "").StartsWith(LokomotivaPlana.OznakaIskljucene), Razlog = up ? null : Txt(r, "Razlog"), Upozorenje = up ? Txt(r, "Razlog") : null, Napomena = Txt(r, "Napomena")
                    });
                }
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanAutomobil WHERE PlanID = @id ORDER BY Oznaka, VoziloID"))
                {
                    bool up = Convert.ToBoolean(r["UPlanu"]);
                    p.Automobili.Add(new AutoPlana
                    {
                        ID = Convert.ToInt32(r["VoziloID"]), Oznaka = Txt(r, "Oznaka"), Model = Txt(r, "Model"), StanicaID = PlanRepo.Ceo(r, "StanicaID"), IzvorPozicije = Txt(r, "IzvorPozicije"), VremePozicije = PlanRepo.Dat(r, "VremePozicije"), KmDoStanice = PlanRepo.Dec(r, "KmDoStanice"),
                        Lat = r.IsNull("Lat") ? (double?)null : Convert.ToDouble(r["Lat"]), Lon = r.IsNull("Lon") ? (double?)null : Convert.ToDouble(r["Lon"]), Brzina = r.IsNull("Brzina") ? (double?)null : Convert.ToDouble(r["Brzina"]),
                        SlobodanOd = PlanRepo.Dat(r, "SlobodanOd") ?? p.Od, UPlanu = up, Razlog = Txt(r, "Razlog"), Iskljucen = !up && (Txt(r, "Razlog") ?? "").StartsWith(AutoPlana.OznakaIskljucenog)
                    });
                }
                Dictionary<int, VezaMreze> veze = u.Kontekst.Veze.ToDictionary(v => v.ID);
                var poRb = new Dictionary<int, ZadatakPlana>();
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanZadatak WHERE PlanID = @id ORDER BY Polazak, Dolazak, RB"))
                {
                    var z = new ZadatakPlana
                    {
                        RB = Convert.ToInt32(r["RB"]), Vrsta = Txt(r, "Vrsta"), OdID = Convert.ToInt32(r["OdID"]), DoID = Convert.ToInt32(r["DoID"]), Polazak = Convert.ToDateTime(r["Polazak"]), Dolazak = Convert.ToDateTime(r["Dolazak"]),
                        PauzaMin = Convert.ToInt32(r["PauzaMin"]), Km = Convert.ToDecimal(r["Km"]), KmNajkrace = PlanRepo.Dec(r, "KmNajkrace"), ViaID = PlanRepo.Ceo(r, "ViaID"), MasaT = PlanRepo.Dec(r, "MasaT"), DozvoljenaT = PlanRepo.Dec(r, "DozvoljenaMasaT"),
                        MasaOpis = Txt(r, "MasaOpis"), DuzinaM = PlanRepo.Dec(r, "DuzinaM"), Krajnji = Convert.ToBoolean(r["Krajnji"]), Rucno = Convert.ToBoolean(r["Rucno"]), Zakljucan = Convert.ToBoolean(r["Zakljucan"]),
                        Predlog = Convert.ToBoolean(r["Predlog"]), ManevraOpis = Txt(r, "ManevraOpis"), Upozorenja = (Txt(r, "Upozorenje") ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList(),
                        ZatvorMin = PlanRepo.Ceo(r, "ZatvorMin") ?? 0, ZatvorOpis = Txt(r, "ZatvorOpis"), TekstRB = PlanRepo.Ceo(r, "TekstRB"), Najranije = PlanRepo.Dat(r, "Najranije"), NaPoziv = !r.IsNull("NaPoziv") && Convert.ToBoolean(r["NaPoziv"])
                    };
                    if (!r.IsNull("TrajanjeNivo")) z.Trajanje = new TrajanjeVoznje { Minuta = Convert.ToInt32(r["TrajanjeMin"]), Nivo = Convert.ToInt32(r["TrajanjeNivo"]), Uzoraka = PlanRepo.Ceo(r, "TrajanjeUzoraka") ?? 0, Izbaceno = PlanRepo.Ceo(r, "TrajanjeIzbaceno") ?? 0, Opis = Txt(r, "TrajanjeOpis") };
                    int gde = z.OdID, rb = 0;
                    foreach (string s in (Txt(r, "Ruta") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        VezaMreze v;
                        // Veza koje više nema u registru prekida crtanje rute, a ostatak plana ostaje.
                        if (!veze.TryGetValue(int.Parse(s, CultureInfo.InvariantCulture), out v) || (v.A != gde && v.B != gde)) break;
                        int dalje = v.A == gde ? v.B : v.A;
                        z.Deonice.Add(new DeonicaRute { RB = ++rb, VezaID = v.ID, OdID = gde, DoID = dalje, PrugaID = v.PrugaID, Km = v.Km, Elektrificirana = v.Elektrificirana });
                        gde = dalje;
                    }
                    p.Zadaci.Add(z);
                    poRb[z.RB] = z;
                }
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanZadatakTrasa WHERE PlanID = @id ORDER BY ZadatakRB, RB"))
                    poRb[Convert.ToInt32(r["ZadatakRB"])].Delovi.Add(new DeoPuta { OdID = Convert.ToInt32(r["OdID"]), DoID = Convert.ToInt32(r["DoID"]), TrasaID = PlanRepo.Ceo(r, "TrasaID"), TrasaBroj = Txt(r, "TrasaBroj"), Km = Convert.ToDecimal(r["Km"]), ZeljeniPolazak = PlanRepo.Dat(r, "ZeljeniPolazak") });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanZadatakLok WHERE PlanID = @id ORDER BY ID"))
                    poRb[Convert.ToInt32(r["ZadatakRB"])].Lokomotive.Add(new LokNaZadatku { LokomotivaID = Convert.ToInt32(r["LokomotivaID"]), Uloga = Txt(r, "Uloga") });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanZadatakJob WHERE PlanID = @id ORDER BY ID"))
                    poRb[Convert.ToInt32(r["ZadatakRB"])].Poslovi.Add(new JobNaZadatku
                    {
                        Izvor = Txt(r, "Izvor"), Oznaka = Txt(r, "Oznaka"), JobID = Convert.ToInt32(r["JobID"]), Grupa = Convert.ToInt32(r["Grupa"]), Deo = Convert.ToInt32(r["Deo"]), Delova = Convert.ToInt32(r["Delova"]), BrojKola = PlanRepo.Ceo(r, "BrojKola"), Serija = Txt(r, "Serija"),
                        Tovareno = r.IsNull("Tovareno") ? (bool?)null : Convert.ToBoolean(r["Tovareno"]), BrutoT = PlanRepo.Dec(r, "BrutoT"), Otisak = Txt(r, "Otisak")
                    });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanOsoblje WHERE PlanID = @id ORDER BY RB"))
                    p.Osoblje.Add(new MestoOsoblja
                    {
                        RB = Convert.ToInt32(r["RB"]), ZadatakRB = Convert.ToInt32(r["ZadatakRB"]), LokomotivaID = PlanRepo.Ceo(r, "LokomotivaID"), Uloga = Txt(r, "Uloga"), DeSifra = PlanRepo.Ceo(r, "DeSifra"), Osoba = Txt(r, "Osoba"), OJStanicaID = PlanRepo.Ceo(r, "OJStanicaID"),
                        UdaljenostKm = PlanRepo.Dec(r, "UdaljenostKm"), Korak = PlanRepo.Ceo(r, "Korak"), KrugKm = PlanRepo.Ceo(r, "KrugKm"), Od = Convert.ToDateTime(r["Od"]), Do = Convert.ToDateTime(r["Do"]), SmenaOd = PlanRepo.Dat(r, "SmenaOd"), SmenaDo = PlanRepo.Dat(r, "SmenaDo"),
                        StanicaOdID = Convert.ToInt32(r["StanicaOdID"]), StanicaDoID = Convert.ToInt32(r["StanicaDoID"]), MenjaRB = PlanRepo.Ceo(r, "MenjaRB"), Izvor = Txt(r, "Izvor"), Razlog = Txt(r, "Razlog"), ZastoPoziv = Txt(r, "ZastoPoziv")
                    });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanProblem WHERE PlanID = @id ORDER BY ID"))
                    p.Problemi.Add(new ProblemPlana { Vrsta = Txt(r, "Vrsta"), Razlog = Txt(r, "Razlog"), Izvor = Txt(r, "Izvor") ?? (r.IsNull("JobID") ? null : IzvorPlana.Cim), JobID = PlanRepo.Ceo(r, "JobID"), Grupa = PlanRepo.Ceo(r, "Grupa"), ZadatakRB = PlanRepo.Ceo(r, "ZadatakRB"), LokomotivaID = PlanRepo.Ceo(r, "LokomotivaID"), Opis = Txt(r, "Opis") });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanSpoj WHERE PlanID = @id ORDER BY ID"))
                    p.Spojevi.Add(new SpojPlana { ZadatakRB = Convert.ToInt32(r["ZadatakRB"]), LokomotivaID = PlanRepo.Ceo(r, "LokomotivaID"), DeSifra = Convert.ToInt32(r["DeSifra"]), Osoba = Txt(r, "Osoba"), PrugaID = PlanRepo.Ceo(r, "PrugaID"), OdID = Convert.ToInt32(r["OdID"]), DoID = Convert.ToInt32(r["DoID"]), Km = Convert.ToDecimal(r["Km"]) });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanVoznja WHERE PlanID = @id ORDER BY RB"))
                    p.Voznje.Add(new VoznjaAuta { RB = Convert.ToInt32(r["RB"]), VoziloID = PlanRepo.Ceo(r, "VoziloID"), VlasnikID = PlanRepo.Ceo(r, "VlasnikID"), Oznaka = Txt(r, "Oznaka"), Procena = Convert.ToBoolean(r["Procena"]), Zakljucana = Convert.ToBoolean(r["Zakljucana"]), Rucno = Convert.ToBoolean(r["Rucno"]) });
                Dictionary<int, VoznjaAuta> voznje = p.Voznje.ToDictionary(v => v.RB);
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanVoznjaStanica WHERE PlanID = @id ORDER BY VoznjaRB, RB"))
                    voznje[Convert.ToInt32(r["VoznjaRB"])].Mesta.Add(new MestoVoznje { StanicaID = Convert.ToInt32(r["StanicaID"]), Dolazak = Convert.ToDateTime(r["Dolazak"]), Polazak = Convert.ToDateTime(r["Polazak"]), VozacID = PlanRepo.Ceo(r, "VozacID"), Km = Convert.ToDouble(r["Km"]) });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanVoznjaPutnik WHERE PlanID = @id ORDER BY ID"))
                    voznje[Convert.ToInt32(r["VoznjaRB"])].Putnici.Add(new PutnikVoznje { DeSifra = Convert.ToInt32(r["DeSifra"]), Osoba = Txt(r, "Osoba"), OdRB = Convert.ToInt32(r["OdRB"]), DoRB = Convert.ToInt32(r["DoRB"]) });
                foreach (DataRow r in citaj("SELECT * FROM planiranje.tmpPlanPutovanje WHERE PlanID = @id ORDER BY RB"))
                    p.Putovanja.Add(new PutovanjeOsobe
                    {
                        RB = Convert.ToInt32(r["RB"]), DeSifra = Convert.ToInt32(r["DeSifra"]), Osoba = Txt(r, "Osoba"), Uloga = Txt(r, "Uloga"), Svrha = Txt(r, "Svrha"), Nacin = Txt(r, "Nacin"), OdID = Convert.ToInt32(r["OdID"]), DoID = Convert.ToInt32(r["DoID"]),
                        Polazak = Convert.ToDateTime(r["Polazak"]), Dolazak = Convert.ToDateTime(r["Dolazak"]), Rok = PlanRepo.Dat(r, "Rok"), VoznjaRB = PlanRepo.Ceo(r, "VoznjaRB"), ZadatakRB = PlanRepo.Ceo(r, "ZadatakRB"), LokomotivaID = PlanRepo.Ceo(r, "LokomotivaID"), Napomena = Txt(r, "Napomena")
                    });
                p.Mere.BezDolaska = p.Putovanja.Count(x => x.Nacin == NacinPuta.Nema && x.Svrha != SvrhaPuta.Povratak);
                return p;
            }
        }

        internal static void Potvrdi(PlanTmp p)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                DataTable t = Db.Table(c, tx, "UPDATE planiranje.tmpPlan SET Status = N'POTVRDJEN', Potvrdio = @k, Potvrdjeno = GETDATE() WHERE ID = @id AND RowVer = @rv AND Status = N'NACRT'; " +
                    "IF @@ROWCOUNT = 1 SELECT Potvrdio, Potvrdjeno, RowVer FROM planiranje.tmpPlan WHERE ID = @id;", "@k", PlaniranjeDb.Korisnik, "@id", p.ID, "@rv", p.RowVer);
                if (t.Rows.Count == 0) throw new DBConcurrencyException(Izmenjen);
                Dogadjaj(c, tx, p.ID, "POTVRDJEN", null);
                tx.Commit();
                p.Status = "POTVRDJEN";
                p.Potvrdio = Txt(t.Rows[0], "Potvrdio");
                p.Potvrdjeno = Convert.ToDateTime(t.Rows[0]["Potvrdjeno"]);
                p.RowVer = (byte[])t.Rows[0]["RowVer"];
            }
        }

        internal static void Dogadjaj(SqlConnection c, SqlTransaction tx, int? plan, string vrsta, string opis)
        {
            Izvrsi(c, tx, "INSERT planiranje.tmpPlanDogadjaj (PlanID, Korisnik, Vrsta, Opis) VALUES (@p, @k, @v, @o)", "@p", (object)plan, "@k", PlaniranjeDb.Korisnik, "@v", vrsta, "@o", (object)Skrati(opis, 1000));
        }

        internal static DataTable Dogadjaji(int plan)
        {
            using (SqlConnection c = Db.Open()) return Db.Table(c, null, "SELECT Vreme, Korisnik, Vrsta, Opis FROM planiranje.tmpPlanDogadjaj WHERE PlanID = @id ORDER BY ID DESC", "@id", plan);
        }

        // ---------- podaci posla za prikaz (samo čitanje) ----------

        internal static DataRow PosaoZaPrikaz(int id)
        {
            using (SqlConnection c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT j.ID, RTRIM(pl.PaNaziv) AS Platilac, RTRIM(og.PaNaziv) AS Organizator, RTRIM(so.Naziv) AS Otpravna, RTRIM(su.Naziv) AS Uputna, RTRIM(st.Opis) AS Status, j.Napomena, j.Referenca, j.VrstaPosla, " +
                    "ISNULL(j.StanjeGrupe1, N'') + N' / ' + ISNULL(j.StanjeGrupe2, N'') AS Stanje, RTRIM(pr.PaNaziv) AS PreuzimaOd, RTRIM(pd.PaNaziv) AS PredajeOperateru, RTRIM(s1.Naziv) AS Stanica1, RTRIM(s2.Naziv) AS Stanica2, RTRIM(s3.Naziv) AS Stanica3, " +
                    "CONVERT(nvarchar(16), j.ETD, 120) AS ETD, CONVERT(nvarchar(16), j.ETA1, 120) AS ETA1, CONVERT(nvarchar(16), j.ETA2, 120) AS ETA2, ISNULL(RTRIM(um1.Naziv), j.UtovarnoMesto1Tekst) AS UtovarnoMesto1, ISNULL(RTRIM(um2.Naziv), j.UtovarnoMesto2Tekst) AS UtovarnoMesto2, " +
                    "RTRIM(n1.Broj) AS NHM1, j.Bruto1, j.BrojKola1, j.SerijaKola1, j.Duzina1, j.Neto1, j.RIDBroj1, j.OMBroj1, RTRIM(n2.Broj) AS NHM2, j.Bruto2, j.BrojKola2, j.SerijaKola2, j.Duzina2, j.Neto2, j.RIDBroj2, j.OMBroj2 " +
                    "FROM planiranje.tmpJobs j LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID LEFT JOIN dbo.Partnerji og ON og.PaSifra = j.OrganizatorID LEFT JOIN dbo.Partnerji pr ON pr.PaSifra = j.PreuzimaOdID LEFT JOIN dbo.Partnerji pd ON pd.PaSifra = j.PredajeOperateruID " +
                    "LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID " +
                    "LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = j.Stanica3ID LEFT JOIN planiranje.OP_Stanice um1 ON um1.ID = j.UtovarnoMesto1ID LEFT JOIN planiranje.OP_Stanice um2 ON um2.ID = j.UtovarnoMesto2ID " +
                    "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status LEFT JOIN dbo.NHM n1 ON n1.ID = j.NHM1 LEFT JOIN dbo.NHM n2 ON n2.ID = j.NHM2 WHERE j.ID = @id", "@id", id);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }

        // ---------- ručna pozicija lokomotive ----------

        internal static void PostaviPoziciju(int lok, int stanica, double vaziH)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                Izvrsi(c, tx, "DELETE FROM planiranje.tmpPlanLokPozicija WHERE LokomotivaID = @l; INSERT planiranje.tmpPlanLokPozicija (LokomotivaID, StanicaID, Uneo, VaziDo) VALUES (@l, @s, @k, DATEADD(minute, @m, GETDATE()));",
                    "@l", lok, "@s", stanica, "@k", PlaniranjeDb.Korisnik, "@m", (int)(vaziH * 60));
                Dogadjaj(c, tx, null, "POZICIJA", "Lokomotiva " + lok + ": ručno upisana stanica " + stanica);
                tx.Commit();
            }
        }

        internal static void UkloniPoziciju(int lok)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                Izvrsi(c, tx, "DELETE FROM planiranje.tmpPlanLokPozicija WHERE LokomotivaID = @l", "@l", lok);
                Dogadjaj(c, tx, null, "POZICIJA", "Lokomotiva " + lok + ": vraćena na GPS");
                tx.Commit();
            }
        }

        // ---------- isključene lokomotive (OP_952) ----------

        internal static void PrimeniIskljucene(UlazPlana u)
        {
            using (SqlConnection c = Db.Open())
                foreach (DataRow r in Db.Table(c, null, "SELECT LokomotivaID, Razlog, Iskljucio, Iskljuceno FROM planiranje.tmpPlanLokIskljucena").Rows)
                {
                    LokomotivaPlana l = u.Lokomotive.FirstOrDefault(x => x.ID == Convert.ToInt32(r["LokomotivaID"]));
                    if (l != null) l.Iskljuci(Txt(r, "Iskljucio"), Convert.ToDateTime(r["Iskljuceno"]), Txt(r, "Razlog"));
                }
        }

        // Važi za sve naredne verzije dok je neko ne vrati; u OP_* i dbo se ništa ne menja.
        internal static string IskljuciLokomotivu(int lok, string oznaka, string razlog)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                Izvrsi(c, tx, "UPDATE planiranje.tmpPlanLokIskljucena SET Razlog = @r, Iskljucio = @k, Iskljuceno = GETDATE() WHERE LokomotivaID = @l; IF @@ROWCOUNT = 0 INSERT planiranje.tmpPlanLokIskljucena (LokomotivaID, Razlog, Iskljucio) VALUES (@l, @r, @k);",
                    "@l", lok, "@r", string.IsNullOrWhiteSpace(razlog) ? null : Skrati(razlog.Trim(), 200), "@k", PlaniranjeDb.Korisnik);
                Dogadjaj(c, tx, null, "LOK_ISKLJUCENA", "Lokomotiva " + oznaka + " isključena iz plana" + (string.IsNullOrWhiteSpace(razlog) ? "" : ": " + razlog.Trim()));
                tx.Commit();
            }
            return PlaniranjeDb.Korisnik;
        }

        internal static void VratiLokomotivu(int lok, string oznaka)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                Izvrsi(c, tx, "DELETE FROM planiranje.tmpPlanLokIskljucena WHERE LokomotivaID = @l", "@l", lok);
                Dogadjaj(c, tx, null, "LOK_VRACENA", "Lokomotiva " + oznaka + " vraćena u plan");
                tx.Commit();
            }
        }

        // ---------- izostavljeni poslovi i uklonjeni zadaci ----------

        private static void PostaviIzuzetak(SqlConnection c, SqlTransaction tx, IzuzetakPlana x, bool aktivan)
        {
            Izvrsi(c, tx, "UPDATE planiranje.tmpPlanIzuzetak SET Aktivan = @a, Uneo = @k, Uneto = GETDATE() WHERE Izvor = @i AND Vrsta = @v AND JobID = @j AND Grupa = @g; " +
                "IF @@ROWCOUNT = 0 AND @a = 1 INSERT planiranje.tmpPlanIzuzetak (Izvor, Vrsta, JobID, Grupa, Uneo) VALUES (@i, @v, @j, @g, @k);", "@i", x.Izvor, "@a", aktivan, "@k", PlaniranjeDb.Korisnik, "@v", x.Vrsta, "@j", x.JobID, "@g", x.Grupa);
        }
    }
}
