using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Dorada mobile 009: pristup planu za zahteve zaposlenih (MobilniTurnus). Postojeće radnje repoa se ne menjaju;
    // ovde su samo čitanje dana i primena odobrenog odsustva istim putem kao SacuvajOdsustvo (PrimeniNaPlan).
    internal static partial class TurnusPlanRepo
    {
        // 023: zahtevi za odsustvo koji čekaju odluku i dodiruju [od, doIskljucivo), po radniku – samo za prikaz (generator čita OP_vOdsustvoPlan).
        // Čita se direktno, a ne iz pogleda: pogled izostavlja zahtev sa „do“ pre „od“ i zahtev koji se makar jednim danom preklapa sa kadrovskom.
        internal static Dictionary<int, List<ZahtevNaCekanju>> ZahteviNaCekanju(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od, DateTime doIskljucivo)
        {
            var d = new Dictionary<int, List<ZahtevNaCekanju>>();
            if (radnici == null || radnici.Count == 0) return d;
            int? ja = MobilniTurnus.MojDeSifra(c, tx);
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT x.Izvor, x.ID, x.DeSifra, x.Kod, x.[Od], x.[Do], x.Poslato, x.Napomena, d.DeOdobrava, RTRIM(n.DeIme) + N' ' + RTRIM(n.DePriimek) AS Nadredjeni FROM (" +
                    "SELECT N'ZAHTEV' AS Izvor, ez.ID, ez.Zaposleni AS DeSifra, CASE ez.VrstaZahtevaID WHEN 1 THEN 'SD' WHEN 2 THEN 'GO' ELSE 'OS' END AS Kod, " +
                    "CAST(ez.DatumOd AS date) AS [Od], CAST(ISNULL(ez.DatumDo, ez.DatumOd) AS date) AS [Do], CAST(ez.DatumZahteva AS datetime) AS Poslato, CAST(ez.Napomena AS nvarchar(600)) AS Napomena " +
                    "FROM dbo.EvidencijaZahteva ez WHERE ISNULL(ez.Status, 0) = 0 AND ez.DatumOd IS NOT NULL " +
                    "UNION ALL SELECT N'DOPUST', ds.ID, CAST(dz.DoSifDe AS int), 'GO', CAST(ds.VremeOd AS date), CAST(ISNULL(ds.VremeDo, ds.VremeOd) AS date), CAST(ds.DatumZahteva AS datetime), " +
                    "CAST(ds.Napomena AS nvarchar(600)) FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena WHERE ds.StatusGodmora = 1 AND ds.VremeOd IS NOT NULL" +
                    ") x LEFT JOIN dbo.Delavci d ON d.DeSifra = x.DeSifra LEFT JOIN dbo.Delavci n ON n.DeSifra = d.DeOdobrava " +
                    "WHERE x.DeSifra IN (" + Lista(deo.Select(z => z.x)) + ") AND x.[Od] < @do AND (x.[Do] >= @od OR (x.[Do] < x.[Od] AND x.[Od] >= @od))",
                    "@od", od.Date, "@do", doIskljucivo.Date).Rows)
                {
                    var o = new ZahtevNaCekanju
                    {
                        Izvor = Convert.ToString(r["Izvor"]), ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]), Kod = Convert.ToString(r["Kod"]).Trim(),
                        Od = Convert.ToDateTime(r["Od"]).Date, Do = Convert.ToDateTime(r["Do"]).Date, Poslato = r.IsNull("Poslato") ? (DateTime?)null : Convert.ToDateTime(r["Poslato"]),
                        Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]), NadredjeniNaziv = r.IsNull("Nadredjeni") ? null : Convert.ToString(r["Nadredjeni"]),
                        MogaOdluka = ja.HasValue && !r.IsNull("DeOdobrava") && Convert.ToInt32(r["DeOdobrava"]) == ja.Value
                    };
                    List<ZahtevNaCekanju> l;
                    if (!d.TryGetValue(o.DeSifra, out l)) d[o.DeSifra] = l = new List<ZahtevNaCekanju>();
                    l.Add(o);
                }
            return d;
        }

        internal static DanPlana DanRadnikaZaZahtev(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            return DanRadnika(c, tx, deSifra, dan.Date);
        }

        internal static List<DanPlana> DaniRadnikaZaZahtev(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime @do)
        {
            return Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od AND pd.Datum <= @do", "@d", deSifra, "@od", od.Date, "@do", @do.Date).OrderBy(x => x.Datum).ToList();
        }

        // Odobren zahtev za slobodan dan / godišnji (dbo.EvidencijaZahteva, Status 2). Mobile 010: odsustvo se upisuje standardnim putem –
        // red u OP_Odsustvo (SacuvajOdsustvo, istorija UNOS) sa Napomena „Zahtev #<ID>“ (veza sa zahtevom). Tako ga vide generator, preračun,
        // OP_vOdsustvo (telefon, web, izveštaji) i gantogram. Pogledi (OP_078) ne ponavljaju isto odsustvo: izvor ZAHTEV se ne prikazuje kada
        // postoji vezan red, a vezan red se ne prikazuje kada DOPUST (kadrovska) pokriva SVE njegove dane (OP_079; delimično pokriven ostaje)
        // ili kada zahtev više nije odobren.
        //  Proba: ništa se ne upisuje; vraća ručne dane (lista za potvrdu) i preklapanje sa drugim potvrđenim odsustvom (upozorenje kao OdsustvoTok).
        //  Pri probi zahtev još nije odobren, pa se odsustvo dodaje u spisak (izvor ZAHTEV, potvrđeno).
        internal static string NapomenaZahteva(int zahtevId)
        {
            return "Zahtev #" + zahtevId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // 011: „Zahtev #N“ ili „Zahtev #N <dopisani tekst>“ → N; inače null (red nije vezan za zahtev).
        internal static int? ZahtevIzNapomene(string napomena)
        {
            if (string.IsNullOrEmpty(napomena)) return null;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(napomena.Trim(), @"^Zahtev #([0-9]{1,9})(?: |$)");
            return m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : (int?)null;
        }

        // 011 (pitanje 4): veza ostaje kada napomena počinje sa „Zahtev #N“ i iza je ništa ili razmak + tekst planera.
        internal static bool NapomenaCuvaVezu(int zahtevId, string napomena)
        {
            string p = NapomenaZahteva(zahtevId), n = (napomena ?? "").Trim();
            return n == p || n.StartsWith(p + " ", StringComparison.Ordinal);
        }

        // 011 (pitanje 5): red vezan za zahtev se na Osoblju ne briše i ne menjaju mu se datumi ni vrsta.
        internal static string PorukaVezanogOdsustva(int zahtevId)
        {
            return "Odsustvo je iz zahteva #" + zahtevId + ". Menja se odlukom o zahtevu (odbij naknadno).";
        }

        // 011 (pitanje 3): vezan red čije dane DOPUST istog radnika pokriva samo delimično (pogled tada prikazuje i red zahteva i DOPUST).
        // null = nije vezan ili nije delimično pokriven; inače tekst upozorenja za Osoblje.
        internal static string UpozorenjeDelimicnogGodisnjeg(OdsustvoRadnika o, IEnumerable<OdsustvoRadnika> svaRadnika)
        {
            if (o == null || o.Izvor != "PLANIRANJE") return null;
            int? z = ZahtevIzNapomene(o.Napomena);
            if (!z.HasValue) return null;
            List<OdsustvoRadnika> dopust = svaRadnika.Where(x => x.Izvor == "DOPUST" && x.DeSifra == o.DeSifra).ToList();
            int pokriveno = 0, ukupno = 0;
            for (DateTime d = o.Od.Date; d <= o.Do.Date; d = d.AddDays(1))
            {
                ukupno++;
                DateTime dan = d;
                if (dopust.Any(x => x.Od.Date <= dan && x.Do.Date >= dan)) pokriveno++;
            }
            return pokriveno > 0 && pokriveno < ukupno ? NapomenaZahteva(z.Value) + " delimično pokriven godišnjim iz kadrovske" : null;
        }

        // ID-jevi redova OP_Odsustvo vezanih za zahtev (Napomena „Zahtev #<ID>“ ili „Zahtev #<ID> …“), isti radnik.
        internal static List<int> OdsustvaZahteva(SqlConnection c, SqlTransaction tx, int zahtevId, int deSifra)
        {
            string n = NapomenaZahteva(zahtevId);
            return Db.Table(c, tx, "SELECT ID FROM planiranje.OP_Odsustvo WHERE DeSifra = @d AND (Napomena = @n OR Napomena LIKE @p) ORDER BY ID",
                            "@d", deSifra, "@n", n, "@p", n + " %").Rows.Cast<System.Data.DataRow>().Select(r => Convert.ToInt32(r["ID"])).ToList();
        }

        internal static List<int> OdsustvaZahteva(int zahtevId, int deSifra)
        {
            using (var c = Db.Open()) return OdsustvaZahteva(c, null, zahtevId, deSifra);
        }

        // 015: upis odobrenog zahteva u evidenciju i plan (i brisanje pri naknadnom odbijanju) radi procedura planiranje.OP_OdluciZahtevOdsustva
        // (OP_080) u istoj transakciji sa odlukom i zaključavanjem dana. Ovde ostaje samo proba pre odobrenja (šta bi se promenilo).
        internal sealed class ProbaOdsustvaZahteva
        {
            internal string Preklapanje;
            internal List<RucniDanOdsustva> Rucni = new List<RucniDanOdsustva>();
            internal List<string> Smene = new List<string>();   // smene (D/N) u planu koje odsustvo ukida
        }

        internal static ProbaOdsustvaZahteva ProbaOdobrenogZahteva(int zahtevId, int deSifra, string kod, DateTime od, DateTime @do, DateTime sada)
        {
            using (var c = Db.Open())
            {
                var p = new ProbaOdsustvaZahteva();
                if (!ImaOdsustva(c, null)) throw new InvalidOperationException(PorukaSemaOdsustva);
                List<OdsustvoRadnika> sva;
                Odsustva(c, null, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
                List<int> vezani = OdsustvaZahteva(c, null, zahtevId, deSifra);
                List<OdsustvoRadnika> ostala = (sva ?? new List<OdsustvoRadnika>())
                    .Where(o => !(o.Izvor == "ZAHTEV" && o.IzvorID == zahtevId) && !(o.Izvor == "PLANIRANJE" && vezani.Contains(o.IzvorID))).ToList();
                p.Preklapanje = TurnusPlan.ProveriOdsustvo(kod, od.Date, @do.Date, null, null, ostala.Where(o => o.Izvor != "DOPUST").ToList(), null);
                var novo = new OdsustvoRadnika { Izvor = "ZAHTEV", IzvorID = zahtevId, DeSifra = deSifra, Kod = kod, Od = od.Date, Do = @do.Date, Potvrdjeno = true };
                List<OdsustvoRadnika> posle = ostala.Concat(new[] { novo }).ToList();
                foreach (var x in RucniDani(c, null, deSifra, od, @do, posle, sada).Where(z => z.Item2 != null))
                    p.Rucni.Add(new RucniDanOdsustva
                    {
                        PlanID = x.Item1.ID, Datum = x.Item1.Datum, Tekst = TurnusPlan.Tekst(x.Item1.Tip, x.Item1.PraviloTip, x.Item1.Varijanta, x.Item1.Status, x.Item1.Od, x.Item1.Do),
                        Opis = x.Item1.Status != TurnusPlan.Planirano ? TurnusPlan.NazivStatusa(x.Item1.Status) : TurnusPlan.NazivUloge(x.Item1.Uloga), NovaOznaka = x.Item2
                    });
                DateTime prvi = od.Date < sada.Date ? sada.Date : od.Date;
                foreach (DanPlana d in DaniRadnikaZaZahtev(c, null, deSifra, prvi, @do).Where(d => d.JeSmena && d.Status != TurnusPlan.Otkazano && TurnusPlan.NijePocela(d.Datum, d.Od, sada)))
                    p.Smene.Add(d.Datum.ToString("ddd dd.MM.", SrpskiIzmena) + " " + d.Tekst);
                return p;
            }
        }
    }
}
