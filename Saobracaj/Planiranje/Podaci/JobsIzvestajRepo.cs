using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Podaci jednog pravca JOBS-a za štampu i mejl (migracija Najave → JOBS, 003 faze C i D).
    // Sve je samo iz izabranog pravca; pošiljalac i primalac se ne upisuju (O1), pa ostaju prazni.
    internal sealed class PravacIzvestaja
    {
        internal int JobID;
        internal int Pravac;
        internal int BrojPravaca;
        internal string Oznaka;            // „Naš broj i znak“: šifra posla, sa dva pravca i broj pravca (12345-2)
        internal string Voz;
        internal string Od, Do;
        internal string PrevozniPut;
        internal string NHM;
        internal decimal? Bruto, Duzina;
        internal int? BrojKola;
        internal string RIDBroj;
        internal string Status;
        internal string Napomena;
        internal DateTime? Prijem;         // najraniji ATD taskova pravca (O2)
        internal DateTime? Predaja;        // najkasniji ETA taskova pravca (O2)
        // Prevoznik (O4): „Preuzima od“ samo na prijemu pravca 1, „Predaje operateru“ samo na predaji poslednjeg pravca.
        internal string PreuzimaOd, PreuzimaOdUIC;
        internal string PredajeOperateru, PredajeOperateruUIC, PredajeOperateruEmail;
        internal string PlatilacEmail;
        internal List<string> Upozorenja = new List<string>();

        internal bool Poslednji { get { return Pravac == BrojPravaca; } }
    }

    internal static class JobsIzvestajRepo
    {
        // Broj pravaca posla (1 ili 2) iz OP_Jobs.Stanica2ID.
        internal static int BrojPravaca(int jobId)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT Stanica2ID FROM planiranje.OP_Jobs WHERE ID = @j", "@j", jobId);
                if (t.Rows.Count == 0) throw new InvalidOperationException("Posao " + jobId + " više ne postoji.");
                return t.Rows[0].IsNull("Stanica2ID") ? 1 : 2;
            }
        }

        internal static PravacIzvestaja Pravac(int jobId, int pravac)
        {
            using (var c = Db.Open())
            {
                DataTable jt = Db.Table(c, null,
                    "SELECT j.*, RTRIM(st.Opis) AS StatusNaziv, " +
                    "RTRIM(po.PaNaziv) AS PoNaziv, RTRIM(po.UIC) AS PoUIC, RTRIM(pr.PaNaziv) AS PrNaziv, RTRIM(pr.UIC) AS PrUIC, RTRIM(pr.PaEMail) AS PrEmail, " +
                    "RTRIM(pl.PaEMail) AS PlEmail, RTRIM(s1.Opis) AS S1, RTRIM(s2.Opis) AS S2, RTRIM(s3.Opis) AS S3, " +
                    "RTRIM(n1.Broj) AS NHMBroj1, RTRIM(n2.Broj) AS NHMBroj2 " +
                    "FROM planiranje.OP_Jobs j " +
                    "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status " +
                    "LEFT JOIN dbo.Partnerji po ON po.PaSifra = j.PreuzimaOdID LEFT JOIN dbo.Partnerji pr ON pr.PaSifra = j.PredajeOperateruID " +
                    "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                    "LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN dbo.stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID " +
                    "LEFT JOIN dbo.NHM n1 ON n1.ID = j.NHM1 LEFT JOIN dbo.NHM n2 ON n2.ID = j.NHM2 " +
                    "WHERE j.ID = @j", "@j", jobId);
                if (jt.Rows.Count == 0) throw new InvalidOperationException("Posao " + jobId + " više ne postoji.");
                DataRow j = jt.Rows[0];
                Func<string, string> txt = k => j.IsNull(k) ? null : Convert.ToString(j[k]).Trim();
                Func<string, decimal?> dec = k => j.IsNull(k) ? (decimal?)null : Convert.ToDecimal(j[k]);
                int broj = j.IsNull("Stanica2ID") ? 1 : 2;
                if (pravac < 1 || pravac > broj) throw new InvalidOperationException("Posao " + jobId + " nema pravac " + pravac + ".");
                string i = pravac.ToString(CultureInfo.InvariantCulture);
                var p = new PravacIzvestaja
                {
                    JobID = jobId, Pravac = pravac, BrojPravaca = broj,
                    Oznaka = broj == 1 ? jobId.ToString(CultureInfo.InvariantCulture) : jobId + "-" + pravac,
                    Od = pravac == 1 ? txt("S1") : txt("S2"),
                    Do = pravac == 1 ? (broj == 2 ? txt("S2") : txt("S3")) : txt("S3"),
                    NHM = txt("NHMBroj" + i), Bruto = dec("Bruto" + i), Duzina = dec("Duzina" + i),
                    BrojKola = j.IsNull("BrojKola" + i) ? (int?)null : Convert.ToInt32(j["BrojKola" + i]),
                    RIDBroj = txt("RIDBroj" + i), Status = txt("StatusNaziv"), Napomena = txt("Napomena"),
                    PlatilacEmail = txt("PlEmail")
                };
                p.PrevozniPut = (p.Od ?? "") + " – " + (p.Do ?? "");
                if (pravac == 1) { p.PreuzimaOd = txt("PoNaziv"); p.PreuzimaOdUIC = txt("PoUIC"); }
                if (p.Poslednji) { p.PredajeOperateru = txt("PrNaziv"); p.PredajeOperateruUIC = txt("PrUIC"); p.PredajeOperateruEmail = txt("PrEmail"); }

                // Posao pravca i njegovi taskovi (bez storniranih): vremena i broj voza.
                DataTable posao = Db.Table(c, null,
                    "SELECT TOP 1 p.ID, RTRIM(tr.BrojVoza) AS Voz FROM planiranje.OP_Posao p LEFT JOIN planiranje.OP_Trase tr ON tr.ID = p.TrasaID " +
                    "WHERE p.NajavaID = @j AND p.RBDeonice = @r AND p.Status <> N'OTKAZAN' ORDER BY p.ID DESC", "@j", jobId, "@r", pravac);
                if (posao.Rows.Count == 0)
                {
                    p.Upozorenja.Add("Pravac " + pravac + " nema posao u planu, pa nema vremena ni broja voza.");
                    return p;
                }
                int posaoId = Convert.ToInt32(posao.Rows[0]["ID"]);
                p.Voz = posao.Rows[0].IsNull("Voz") ? null : Convert.ToString(posao.Rows[0]["Voz"]);
                DataRow v = Db.Table(c, null,
                    "SELECT COUNT(DISTINCT t.ID) AS Taskova, MIN(t.ATD) AS Prijem, MAX(t.ETA) AS Predaja FROM planiranje.OP_TaskNajava tn " +
                    "JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = @p AND t.Status <> N'STORNIRAN'", "@p", posaoId).Rows[0];
                if (Convert.ToInt32(v["Taskova"]) == 0) p.Upozorenja.Add("Pravac " + pravac + " nema taskove, pa vreme prijema i predaje ostaje prazno.");
                else
                {
                    p.Prijem = v.IsNull("Prijem") ? (DateTime?)null : Convert.ToDateTime(v["Prijem"]);
                    p.Predaja = v.IsNull("Predaja") ? (DateTime?)null : Convert.ToDateTime(v["Predaja"]);
                    if (!p.Prijem.HasValue) p.Upozorenja.Add("Pravac " + pravac + ": nijedan task nema stvarni polazak (ATD), pa je vreme prijema prazno.");
                    if (!p.Predaja.HasValue) p.Upozorenja.Add("Pravac " + pravac + ": nijedan task nema ETA, pa je vreme predaje prazno.");
                }
                // Ruta se bira na tasku: bez trase na poslu voz je prva trasa na ruti najranijeg taska pravca.
                if (p.Voz == null)
                {
                    DataTable t = Db.Table(c, null,
                        "SELECT TOP 1 RTRIM(tr.BrojVoza) AS Voz FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
                        "JOIN planiranje.OP_TaskStanica s ON s.TaskID = t.ID JOIN planiranje.OP_Trase tr ON tr.ID = s.TrasaID " +
                        "WHERE tn.PosaoID = @p AND t.Status <> N'STORNIRAN' ORDER BY COALESCE(t.ATD, t.ETD), t.ID, s.RB", "@p", posaoId);
                    if (t.Rows.Count > 0) p.Voz = Convert.ToString(t.Rows[0]["Voz"]);
                }
                if (string.IsNullOrEmpty(p.Voz)) p.Upozorenja.Add("Pravac " + pravac + " nema trasu (broj voza): izaberite rutu i trase na tasku.");
                return p;
            }
        }

        // Excel kašnjenja (O8 – kao do sada): status 3 se meri od trenutka kad je posao dobio status 3, statusi 2, 4 i 5 od stvarnog
        // prijema (najraniji ATD); posao sa statusom 2, 4 ili 5 bez stvarnog prijema se ne prikazuje. Kolone su kao u starom izveštaju.
        internal static DataTable Kasnjenja(DateTime sada)
        {
            DataTable poslovi;
            var status3 = new Dictionary<int, DateTime>();
            using (var c = Db.Open())
            {
                poslovi = Db.Table(c, null,
                    "SELECT j.ID, j.Status, RTRIM(st.Opis) AS StatusNaziv, j.Kreirano, j.IzvornaNajavaID, j.ETD, j.Bruto1, j.BrojKola1, " +
                    "RTRIM(COALESCE(ot.Opis, s1.Opis)) AS Otpravna, RTRIM(COALESCE(up.Opis, s3.Opis)) AS Uputna, RTRIM(pl.PaNaziv) AS Platilac, " +
                    "x.Prijem, x.Predaja, x.StvarnaPredaja " +
                    "FROM planiranje.OP_Jobs j " +
                    "OUTER APPLY (SELECT MIN(t.ATD) AS Prijem, MAX(t.ETA) AS Predaja, MAX(t.ATA) AS StvarnaPredaja FROM planiranje.OP_TaskNajava tn " +
                    "  JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.NajavaID = j.ID AND t.Status <> N'STORNIRAN') x " +
                    "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status " +
                    "LEFT JOIN dbo.stanice ot ON ot.ID = j.OtpravnaID LEFT JOIN dbo.stanice up ON up.ID = j.UputnaID " +
                    "LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID " +
                    "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                    "WHERE j.Status IN (2, 3, 4, 5)");
                List<DataRow> u3 = poslovi.Rows.Cast<DataRow>().Where(r => Convert.ToInt32(r["Status"]) == 3).ToList();
                if (u3.Count > 0)
                {
                    string ids = string.Join(",", u3.Select(r => Convert.ToInt32(r["ID"])));
                    // Promena statusa u LOG-u JOBS-a: deo „Status: x → 3“ u opisu izmene (JobsRepo.Sacuvaj).
                    foreach (DataRow r in Db.Table(c, null,
                        "SELECT JobID, Vreme, Opis FROM planiranje.OP_JobsLog WHERE Akcija = N'IZMENA' AND JobID IN (" + ids + ") ORDER BY Vreme, ID").Rows)
                    {
                        int id = Convert.ToInt32(r["JobID"]);
                        if (status3.ContainsKey(id)) continue;
                        if (Convert.ToString(r["Opis"]).Split(new[] { "; " }, StringSplitOptions.None)
                            .Any(d => d.StartsWith("Status: ", StringComparison.Ordinal) && d.EndsWith(" → 3", StringComparison.Ordinal)))
                            status3[id] = Convert.ToDateTime(r["Vreme"]);
                    }
                    // Bez promene u LOG-u posao je u statusu 3 od nastanka: preneta najava po svom LOG-u (dbo.NajavaLog, samo čitanje), inače od upisa posla.
                    List<int> najave = u3.Where(r => !status3.ContainsKey(Convert.ToInt32(r["ID"])) && !r.IsNull("IzvornaNajavaID"))
                        .Select(r => Convert.ToInt32(r["IzvornaNajavaID"])).Distinct().ToList();
                    var izNajave = new Dictionary<int, DateTime>();
                    if (najave.Count > 0 && !Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.NajavaLog', N'U') AS t").Rows[0].IsNull("t"))
                        foreach (DataRow r in Db.Table(c, null,
                            "SELECT ID, MIN(Datum) AS Datum FROM dbo.NajavaLog WHERE Status = 3 AND ID IN (" + string.Join(",", najave) + ") GROUP BY ID").Rows)
                            izNajave[Convert.ToInt32(r["ID"])] = Convert.ToDateTime(r["Datum"]);
                    foreach (DataRow r in u3)
                    {
                        int id = Convert.ToInt32(r["ID"]);
                        if (status3.ContainsKey(id)) continue;
                        DateTime d;
                        status3[id] = !r.IsNull("IzvornaNajavaID") && izNajave.TryGetValue(Convert.ToInt32(r["IzvornaNajavaID"]), out d) ? d : Convert.ToDateTime(r["Kreirano"]);
                    }
                }
            }

            var t = new DataTable();
            foreach (string k in new[] { "Broj JOBS", "Trenutna", "Posiljalac", "Primalac", "Uputna", "Otpravna", "Predvidjeno Primanje", "Stvarno Primanje",
                "Predvidjena Predaja", "Stvarna Predaja", "Status", "Bruto", "Broj kola", "Platilac", "Kasnjenje (dani:sati:minuti)" })
                t.Columns.Add(k);
            Func<DataRow, string, string> vreme = (r, k) => r.IsNull(k) ? "" : Convert.ToDateTime(r[k]).ToString("dd.MM.yyyy HH:mm");
            foreach (DataRow r in poslovi.Rows.Cast<DataRow>().OrderBy(r => Convert.ToInt32(r["Status"])).ThenBy(r => Convert.ToInt32(r["ID"])))
            {
                int id = Convert.ToInt32(r["ID"]), status = Convert.ToInt32(r["Status"]);
                DateTime? od = status == 3 ? status3[id] : r.IsNull("Prijem") ? (DateTime?)null : Convert.ToDateTime(r["Prijem"]);
                if (!od.HasValue) continue;
                t.Rows.Add(id, "", "", "", r["Uputna"], r["Otpravna"], vreme(r, "ETD"), vreme(r, "Prijem"), vreme(r, "Predaja"), vreme(r, "StvarnaPredaja"),
                    r["StatusNaziv"], r.IsNull("Bruto1") ? "" : Convert.ToDecimal(r["Bruto1"]).ToString("0.###"), r["BrojKola1"], r["Platilac"],
                    Kasnjenje(od.Value, sada));
            }
            return t;
        }

        // Kao stari izveštaj: dani:sati:minuti od trenutka do sada, bez vodećih nula.
        internal static string Kasnjenje(DateTime od, DateTime sada)
        {
            long s = (long)Math.Floor((sada - od).TotalSeconds);
            return (s / 86400) + ":" + (s / 3600 % 24) + ":" + (s / 60 % 60);
        }

        // LOG svih poslova: poslednjih n zapisa.
        internal static DataTable LogSvih(int n)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT TOP (@n) Vreme, JobID AS Posao, Korisnik, Akcija, Opis FROM planiranje.OP_JobsLog ORDER BY Vreme DESC, ID DESC", "@n", n);
        }

        // Dokumentacija posla za priloge mejla: samo fajlovi koji postoje na disku (JOBS i izvorna najava).
        internal static DataTable PriloziPosla(int jobId)
        {
            DataTable t = JobsDokumentaRepo.Ucitaj(jobId).Lista;
            DataTable rez = t.Clone();
            foreach (DataRow r in t.Rows)
            {
                string put = Convert.ToString(r["Putanja"]);
                if (!string.IsNullOrWhiteSpace(put) && System.IO.File.Exists(put)) rez.ImportRow(r);
            }
            return rez;
        }
    }
}
