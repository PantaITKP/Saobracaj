using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Izveštaj: porudžbenice iz Larga (dbo.Narocilo / NarociloPostav) za godinu, stara cena iz porudžbenice i nova cena po
    // našem cenovniku (najnoviji, pravila iz koda/parametara na današnji dan). Samo čitanje. Uzimaju se stavke sa jedinicom
    // mere VOZ i otpremljenom količinom > 0, svi statusi osim storniranih (ST); usluge (vuča RCH, manevrisanje, pregledači,
    // troškovi bez relacije) se izostavljaju. Pretpostavke obračuna su u koloni „Napomena“:
    //  - ruta iz naziva matičnog podatka (MpNaziv); kad on nije ruta („VANREDNI PREVOZI“), iz naziva stavke porudžbenice;
    //  - smer iz načina isporuke porudžbenice (5–10), a kad je tamo samo „železnicom“ (2), iz povezane ponude;
    //  - porudžbenica razdvaja puno-prazno u dve stavke istog artikla (A-B), a smer povratka piše u nazivu stavke (B-A, bez mase,
    //    NHM praznih kola): smer se zato uzima iz naziva stavke, a prazna stavka para se računa po NHM-u i masi pune;
    //  - masa iz Količine 2 kad je jedinica T, inače iz povezane stavke ponude (kad je i tamo T), pa iz teksta ponude;
    //  - NHM iz napomene stavke porudžbenice, inače iz stavke ponude;
    //  - bez mase (nigde) voz je prazan: svaki pravac rute je prazno u jednom pravcu; ruta sa više od tri stanice se svodi na
    //    prvu, srednju i poslednju stanicu (korisnik 30.11.2026);
    //  - obračun je isti kao u izveštaju Largo vs cenovnik (IzvestajLargoRepo.Obracunaj).
    internal static class IzvestajPorudzbeniceRepo
    {
        private sealed class Red
        {
            internal int Porudzbenica, Stavka;
            internal DateTime Datum;
            internal string Platilac, Valuta, Artikal, MpNaziv, NazivStavke, Relacija, NHM, Tekst3;
            internal int? Ponuda, Nacin;
            internal decimal? Masa, StaraCena;
            internal decimal KolOtp;
            internal bool Otpremljeno, Obrnut;   // Obrnut: smer iz naziva stavke je suprotan artiklu (povratak B-A uz artikal A-B)
            internal RutaArtikla Ruta;
            internal readonly List<string> Napomene = new List<string>();
        }

        private const string Upit =
            "SELECT n.NaStNar, n.NaDatNar, COALESCE(RTRIM(pa.PaNaziv), RTRIM(n.NaNaziv)) AS Platilac, RTRIM(n.NaValutaCene) AS Valuta, n.NaNacinDobave, " +
            "       p.NaPStPos, p.NaPSifra, RTRIM(m.MpNaziv) AS MpNaziv, RTRIM(m.MpDoNaziv) AS MpDoNaziv, RTRIM(p.NaPNaziv) AS NaPNaziv, RTRIM(p.NaPEM2) AS EM2, p.NaPKolNar2, p.NaPKolOdpr, p.NaPCenaEM, " +
            "       CAST(p.NaPOpomba AS nvarchar(255)) AS Opomba, pp.PonStPon, pp.PonNacinDobave, CAST(pp.PonOpomba3 AS nvarchar(4000)) AS Tekst3, " +
            "       CASE WHEN UPPER(RTRIM(ps.PonPEM2)) = 'T' THEN ps.PonPKol2 END AS PonMasa, l.NHM AS PonNHM " +
            "FROM dbo.Narocilo n " +
            "JOIN dbo.NarociloPostav p ON p.NaPStNar = n.NaStNar " +
            "LEFT JOIN dbo.MaticniPodatki m ON m.MpSifra = p.NaPSifra " +
            "LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = n.NaPartPlac " +
            "LEFT JOIN dbo.Ponudba pp ON RTRIM(p.NaPVrstDokRef) = 'PON' AND pp.PonStPon = p.NaPStDokRef " +
            "LEFT JOIN dbo.PonudbaPostav ps ON RTRIM(p.NaPVrstDokRef) = 'PON' AND ps.PonPPonZap = p.NaPDokZap " +
            "LEFT JOIN planiranje.OP_vPonudaLargo l ON RTRIM(p.NaPVrstDokRef) = 'PON' AND l.StavkaZap = p.NaPDokZap " +
            // Sve stavke VOZ (i bez otpreme), da bi prazna stavka našla svoj par; u izveštaj idu samo otpremljene.
            "WHERE n.NaDatNar >= @od AND n.NaDatNar < @do AND RTRIM(p.NaPEM) = 'VOZ' " +
            "  AND RTRIM(n.NaStatus) <> 'ST' AND RTRIM(p.NaPStatus) <> 'ST' " +
            "ORDER BY n.NaStNar, p.NaPStPos";

        internal static DataTable Napravi(int godina)
        {
            var k = new IzvestajLargoRepo.KontekstObracuna();
            DataTable izvor;
            using (var c = Db.Open())
                izvor = Db.Table(c, null, Upit, "@od", new DateTime(godina, 1, 1), "@do", new DateTime(godina + 1, 1, 1));

            var redovi = new List<Red>();
            int usluga = 0;
            foreach (DataRow s in izvor.Rows)
            {
                var r = new Red
                {
                    Porudzbenica = Convert.ToInt32(s["NaStNar"]),
                    Stavka = Convert.ToInt32(s["NaPStPos"]),
                    Datum = Convert.ToDateTime(s["NaDatNar"]),
                    Platilac = Tekst(s, "Platilac"),
                    Valuta = Tekst(s, "Valuta"),
                    Artikal = Tekst(s, "NaPSifra"),
                    MpNaziv = Tekst(s, "MpNaziv"),
                    NazivStavke = Tekst(s, "NaPNaziv"),
                    Tekst3 = Tekst(s, "Tekst3"),
                    Ponuda = s.IsNull("PonStPon") ? (int?)null : Convert.ToInt32(s["PonStPon"]),
                    StaraCena = s.IsNull("NaPCenaEM") ? (decimal?)null : Math.Round(Convert.ToDecimal(s["NaPCenaEM"]), 2),
                    KolOtp = s.IsNull("NaPKolOdpr") ? 0 : Convert.ToDecimal(s["NaPKolOdpr"])
                };
                r.Otpremljeno = r.KolOtp > 0;
                if (JeUsluga(r.MpNaziv, r.NazivStavke)) { if (r.Otpremljeno) usluga++; continue; }

                // Ruta: iz matičnog podatka (naziv, pa dodatni naziv kad je naziv skraćen: „DIMITROVG. GR-…“).
                var nMp = new List<string>();
                string mpDoNaziv = Tekst(s, "MpDoNaziv");
                RutaArtikla ruta = k.Ruta(r.MpNaziv, nMp);
                r.Relacija = r.MpNaziv;
                if (!ruta.Cela && mpDoNaziv.Contains("-") && mpDoNaziv != r.MpNaziv)
                {
                    var nDo = new List<string>();
                    RutaArtikla izDodatnog = k.Ruta(mpDoNaziv, nDo);
                    if (izDodatnog.Cela) { ruta = izDodatnog; nMp = nDo; r.Relacija = mpDoNaziv; r.Napomene.Add("ruta iz dodatnog naziva artikla"); }
                }
                var nSt = new List<string>();
                RutaArtikla izStavke = r.NazivStavke.Contains("-") && r.NazivStavke != r.Relacija ? k.Ruta(r.NazivStavke, nSt) : null;
                if (!ruta.Cela && izStavke != null && (izStavke.Cela || !r.MpNaziv.Contains("-")))
                {
                    // Matični podatak nije ruta („VANREDNI PREVOZI“) ili nije prepoznat: naziv stavke.
                    ruta = izStavke; nMp = nSt; r.Relacija = r.NazivStavke;
                    r.Napomene.Add("ruta iz naziva stavke (artikal „" + r.MpNaziv + "“)");
                }
                else if (ruta.Cela && izStavke != null && izStavke.Cela && Obrnuta(ruta, izStavke))
                {
                    // Razdvojeno puno-prazno u porudžbenici: obe stavke imaju isti artikal A-B, a povratak piše samo u nazivu stavke (B-A).
                    ruta = izStavke; nMp = nSt; r.Relacija = r.NazivStavke; r.Obrnut = true;
                    r.Napomene.Add("smer iz naziva stavke (artikal „" + r.MpNaziv + "“)");
                }
                r.Napomene.AddRange(nMp);
                r.Ruta = ruta.Cela && ruta.Stanice.Count > 3 ? PrvaSrednjaPoslednja(k, ruta, r.Napomene) : ruta;

                // Smer: način isporuke porudžbenice, a kad on ne kaže puno/prazno, način iz ponude.
                int? nacinNar = s.IsNull("NaNacinDobave") ? (int?)null : Convert.ToInt32(s["NaNacinDobave"]);
                int? nacinPon = s.IsNull("PonNacinDobave") ? (int?)null : Convert.ToInt32(s["PonNacinDobave"]);
                if (ImaSmer(nacinNar)) r.Nacin = nacinNar;
                else if (ImaSmer(nacinPon)) { r.Nacin = nacinPon; r.Napomene.Add("smer iz ponude " + r.Ponuda); }
                else r.Nacin = nacinNar;

                // Masa: Količina 2 u tonama, inače iz stavke ponude (tekst ponude proverava obračun).
                decimal kol2 = s.IsNull("NaPKolNar2") ? 0 : Convert.ToDecimal(s["NaPKolNar2"]);
                decimal ponMasa = s.IsNull("PonMasa") ? 0 : Convert.ToDecimal(s["PonMasa"]);
                if (string.Equals(Tekst(s, "EM2"), "T", StringComparison.OrdinalIgnoreCase) && kol2 > 0) r.Masa = kol2;
                else if (ponMasa > 0) { r.Masa = ponMasa; r.Napomene.Add("masa iz ponude"); }

                r.NHM = NhmIzNapomene(Tekst(s, "Opomba"));
                if (string.IsNullOrEmpty(r.NHM) && !string.IsNullOrEmpty(Tekst(s, "PonNHM"))) { r.NHM = Tekst(s, "PonNHM"); r.Napomene.Add("NHM iz ponude"); }
                redovi.Add(r);
            }

            Dictionary<Red, Tuple<int, Red>> parovi = IzvestajLargoRepo.Parovi(redovi, r => r.Porudzbenica, r => r.Stavka, r => r.Ruta, r => r.Masa);
            // Prazna stavka para (bez mase, NHM praznih kola 9922) računa se po robi pune stavke, da delovi daju cenu celog prevoza.
            foreach (KeyValuePair<Red, Tuple<int, Red>> p in parovi)
            {
                Red r = p.Key, drugi = p.Value.Item2;
                if ((r.Masa ?? 0) <= 0 && (drugi.Masa ?? 0) > 0 && !string.IsNullOrEmpty(drugi.NHM) && drugi.NHM != r.NHM)
                {
                    r.Napomene.Add("NHM " + (string.IsNullOrEmpty(r.NHM) ? "prazno" : r.NHM) + " zamenjen NHM-om pune stavke para");
                    r.NHM = drugi.NHM;
                }
            }

            var t = new DataTable("Porudzbenice");
            t.Columns.Add("Porudžbenica", typeof(int));
            t.Columns.Add("Datum", typeof(DateTime));
            t.Columns.Add("Platilac", typeof(string));
            t.Columns.Add("Stavka", typeof(int));
            t.Columns.Add("Ponuda", typeof(int));
            t.Columns.Add("Artikal", typeof(string));
            t.Columns.Add("Ruta", typeof(string));
            t.Columns.Add("NHM", typeof(string));
            t.Columns.Add("Masa t", typeof(decimal));
            t.Columns.Add("Km", typeof(decimal));
            t.Columns.Add("Osnova km", typeof(string));
            t.Columns.Add("Slučaj", typeof(string));
            t.Columns.Add("Koef.", typeof(decimal));
            t.Columns.Add("Kol. otp.", typeof(decimal));
            t.Columns.Add("Stara cena", typeof(decimal));
            t.Columns.Add("Nova cena", typeof(decimal));
            t.Columns.Add("Razlika", typeof(decimal));
            t.Columns.Add("Razlika %", typeof(decimal));
            t.Columns.Add("Valuta", typeof(string));
            t.Columns.Add("Napomena", typeof(string));

            foreach (Red r in redovi.Where(x => x.Otpremljeno).OrderBy(x => x.Platilac).ThenBy(x => x.Porudzbenica).ThenBy(x => x.Stavka))
            {
                Tuple<int, Red> par;
                parovi.TryGetValue(r, out par);
                // Prvi pravac para je smer artikla (A-B), povratak je stavka sa obrnutim smerom u nazivu; inače redosled stavki.
                int deo = par == null ? 0 : (r.Obrnut != par.Item2.Obrnut ? (r.Obrnut ? 2 : 1) : par.Item1);
                decimal? masaPara = par == null ? null : par.Item2.Masa;
                // Bez mase (ni u porudžbenici, ni u ponudi, ni u paru, ni u tekstu ponude): voz je prazan (korisnik 30.11.2026),
                // pa se svaki pravac rute računa kao prazno u jednom pravcu.
                bool bezMase = (r.Masa ?? 0) <= 0 && (masaPara ?? 0) <= 0 && IzvestajLargoRepo.MaseIzTeksta(r.Tekst3).Count != 1;
                IzvestajLargoRepo.ObracunStavke o = bezMase && r.Ruta.Cela && r.Nacin != 6
                    ? Prazan(k, r)
                    : IzvestajLargoRepo.Obracunaj(k, r.Relacija, r.Ruta, r.Masa, r.Nacin, r.Tekst3, r.NHM, DateTime.Today, deo, masaPara, r.Napomene);

                decimal? razlika = null, procenat = null;
                if (r.StaraCena.HasValue && o.Cena.HasValue)
                {
                    if (!string.Equals(r.Valuta, "EUR", StringComparison.OrdinalIgnoreCase)) r.Napomene.Add("valuta nije EUR, razlika se ne računa");
                    else
                    {
                        razlika = o.Cena.Value - r.StaraCena.Value;
                        if (r.StaraCena.Value != 0) procenat = Math.Round(razlika.Value / r.StaraCena.Value * 100m, 1);
                    }
                }
                t.Rows.Add(r.Porudzbenica, r.Datum, r.Platilac, r.Stavka, (object)r.Ponuda ?? DBNull.Value, r.Artikal + " " + r.MpNaziv, r.Relacija, r.NHM,
                    (object)o.Masa ?? DBNull.Value, (object)o.Km ?? DBNull.Value, IzvestajLargoRepo.Osnova(o.Osnova), (object)o.SlucajTekst ?? DBNull.Value,
                    (object)o.Koeficijent ?? DBNull.Value, r.KolOtp, (object)r.StaraCena ?? DBNull.Value, (object)o.Cena ?? DBNull.Value,
                    (object)razlika ?? DBNull.Value, (object)procenat ?? DBNull.Value, r.Valuta, string.Join("; ", r.Napomene));
            }
            DodajRezime(t, godina, usluga);
            return t;
        }

        // Rezime na dnu: ukupno, pa po platiocu zbir starih i novih cena stavki koje imaju obe (EUR), razlika i procenat.
        private static void DodajRezime(DataTable t, int godina, int usluga)
        {
            List<DataRow> stavke = t.Rows.Cast<DataRow>().ToList();
            List<DataRow> uporedive = stavke.Where(r => !r.IsNull("Razlika")).ToList();
            Action<string, List<DataRow>, string> red = (platilac, g, opis) =>
            {
                decimal stara = g.Sum(r => Convert.ToDecimal(r["Stara cena"])), nova = g.Sum(r => Convert.ToDecimal(r["Nova cena"]));
                t.Rows.Add(DBNull.Value, DBNull.Value, platilac, g.Count, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                    DBNull.Value, DBNull.Value, DBNull.Value, g.Sum(r => Convert.ToDecimal(r["Kol. otp."])), stara, nova, nova - stara, stara != 0 ? (object)Math.Round((nova - stara) / stara * 100m, 1) : DBNull.Value,
                    "EUR", opis);
            };
            red("REZIME", uporedive, "porudžbenice " + godina + ", jedinica VOZ, otpremljeno > 0, bez storniranih: stavki " + stavke.Count
                + "; sa novom cenom " + stavke.Count(r => !r.IsNull("Nova cena")) + "; uporedivo " + uporedive.Count
                + "; izostavljeno usluga " + usluga + "; cene i razlika su zbir cena uporedivih stavki");
            foreach (var g in uporedive.GroupBy(r => Convert.ToString(r["Platilac"]))
                         .OrderByDescending(x => x.Sum(r => Convert.ToDecimal(r["Razlika"]))).ThenBy(x => x.Key))
            {
                int ukupno = stavke.Count(r => Convert.ToString(r["Platilac"]) == g.Key);
                red(g.Key, g.ToList(), "rezime platioca: " + g.Count() + " uporedivih od " + ukupno + " stavki");
            }
        }

        // Stavka bez mase: prazan voz. Svaki pravac rute (A-B, pa B-C kod tri stanice) je prazno u jednom pravcu (1/2 cene za 1600 t);
        // cena je zbir pravaca, km je zbir km.
        private static IzvestajLargoRepo.ObracunStavke Prazan(IzvestajLargoRepo.KontekstObracuna k, Red r)
        {
            r.Napomene.Add("bez mase: računato kao prazan voz");
            var ukupno = new IzvestajLargoRepo.ObracunStavke();
            bool sveCene = true;
            for (int i = 0; i + 1 < r.Ruta.Stanice.Count; i++)
            {
                var pravac = new RutaArtikla();
                pravac.Stanice.Add(r.Ruta.Stanice[i]);
                pravac.Stanice.Add(r.Ruta.Stanice[i + 1]);
                IzvestajLargoRepo.ObracunStavke o = IzvestajLargoRepo.Obracunaj(k, r.Relacija, pravac, null, 6, null, r.NHM, DateTime.Today, 0, null, r.Napomene);
                ukupno.Km = (ukupno.Km ?? 0) + (o.Km ?? 0);
                ukupno.Osnova = ukupno.Osnova == null || ukupno.Osnova == o.Osnova ? o.Osnova : PonudaStavkaOP.OsnovMrezni;
                ukupno.Koeficijent = o.Koeficijent;
                if (o.Cena.HasValue) ukupno.Cena = (ukupno.Cena ?? 0) + o.Cena.Value; else sveCene = false;
            }
            if (!sveCene) ukupno.Cena = null;
            ukupno.SlucajTekst = r.Ruta.Stanice.Count > 2 ? "prazno, oba pravca" : CenovnikObracun.OpisSlucaja(SlucajPrevoza.JedanPravacPrazno);
            return ukupno;
        }

        // Ruta sa više od tri stanice: prva, srednja i poslednja (korisnik 30.11.2026). Kod parnog broja stanica srednje su dve,
        // pa se uzima ona dalja od prve stanice po mreži (okretna stanica).
        private static RutaArtikla PrvaSrednjaPoslednja(IzvestajLargoRepo.KontekstObracuna k, RutaArtikla ruta, List<string> napomene)
        {
            int n = ruta.Stanice.Count, srednja = n / 2;
            if (n % 2 == 0)
            {
                Func<int, decimal> km = i =>
                {
                    var p = new RutaArtikla();
                    p.Stanice.Add(ruta.Stanice[0]);
                    p.Stanice.Add(ruta.Stanice[i]);
                    FaktureRuta.Km(p, k.Obr.Mreza, k.Obr.Kom);
                    return p.KmMreza ?? 0;
                };
                if (km(n / 2 - 1) > km(n / 2)) srednja = n / 2 - 1;
            }
            var kraca = new RutaArtikla();
            kraca.Stanice.Add(ruta.Stanice[0]);
            kraca.Stanice.Add(ruta.Stanice[srednja]);
            kraca.Stanice.Add(ruta.Stanice[n - 1]);
            napomene.Add("ruta od " + n + " stanica svedena na prvu, srednju i poslednju: " + string.Join(" – ", kraca.Stanice.Select(x => x.Naziv)));
            return kraca;
        }

        // Iste stanice obrnutim redom (A-B prema B-A); ruta A-B-A obrnuta je ista, pa se ne računa.
        private static bool Obrnuta(RutaArtikla a, RutaArtikla b)
        {
            if (a.Stanice.Count != b.Stanice.Count) return false;
            bool ista = true, obrnuta = true;
            for (int i = 0; i < a.Stanice.Count; i++)
            {
                if (a.Stanice[i].ID != b.Stanice[i].ID) ista = false;
                if (a.Stanice[i].ID != b.Stanice[a.Stanice.Count - 1 - i].ID) obrnuta = false;
            }
            return obrnuta && !ista;
        }

        private static bool ImaSmer(int? nacin)
        {
            return nacin.HasValue && nacin.Value >= 5 && nacin.Value <= 10;
        }

        // Usluga: vuča voza (RCH) ili ni naziv artikla ni naziv stavke nemaju relaciju („USLUGA MANEVRISANJA“, „costs for issuing T2L“).
        private static bool JeUsluga(string mpNaziv, string nazivStavke)
        {
            Func<string, bool> vuca = n =>
            {
                string u = (n ?? "").Trim().ToUpperInvariant();
                return u.StartsWith("RCH ") || u.Contains("VUČA VOZA") || u.Contains("VUCA VOZA") || u.Contains("TRACTION");
            };
            return vuca(mpNaziv) || vuca(nazivStavke) || (!(mpNaziv ?? "").Contains("-") && !(nazivStavke ?? "").Contains("-"));
        }

        // „NHM: 2523“, „NHM 9931 00/9941 00“ → cifre posle reči NHM (razmaci, tačke, crte i dvotačka se izbacuju), kao pogled OP_vPonudaLargo.
        internal static string NhmIzNapomene(string napomena)
        {
            if (string.IsNullOrEmpty(napomena)) return "";
            int i = napomena.IndexOf("NHM", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            string deo = napomena.Substring(i + 3, Math.Min(60, napomena.Length - i - 3)).Replace(":", "").Replace("-", "").Replace(".", "").Replace(" ", "");
            return new string(deo.TakeWhile(char.IsDigit).ToArray());
        }

        private static string Tekst(DataRow r, string k)
        {
            return r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k]).Trim() : "";
        }
    }
}
