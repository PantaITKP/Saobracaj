using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.3.0 (G1, tačka 4): pravila provere domaćeg tovarnog lista K501 (Srbija Kargo) – umesto pravila CIM-a. Rubrike K501 su mapirane na rubrike
    /// CIM-a (pošiljalac r10 → R1, primalac r16 → R4, otpravna r12 → R16, uputna r30 → R10, izjave r27 → R7, kola r21/22 → R18, roba r40 → R21,
    /// NHM r42 → R24, masa r24/r41 → R25); nalazi nose brojeve rubrika K501.
    /// Odluke (otvorena pitanja, podrazumevano): K27 bez platioca je GREŠKA uvek (i na radnoj verziji); r27 prihvata bilo koji tekst koji imenuje
    /// platioca uz reči „platilac / plaća / prevozni troškovi“ – „KP UIC 3212“ je prevoznik, ne platilac; r42 – NHM (4–8 cifara) ili domaća klasifikacija.
    /// </summary>
    internal static class K501Provera
    {
        public static bool JeK501(CimList c) => c != null && (c.Sablon == Citanje.K501Citac.Sablon || c.Sablon == "ZS-DOMACI" || c.Obrazac == "K501");

        private static Nalaz N(string pravilo, string rubrika, string tezina, string tekst, string vrednost = "", bool interno = false) =>
            new Nalaz { Pravilo = pravilo, Rubrika = rubrika, Tezina = tezina, TezinaPravila = tezina, Tekst = tekst, Uputstvo = tekst, Vrednost = vrednost ?? "", SamoInterno = interno, Kljuc = "k501|" + pravilo };

        private static string K(string s) => " " + TekstUtil.Kljuc(Citanje.K501Citac.Latinica(s ?? "")) + " ";

        /// <summary>Platilac iz r27: tekst posle „platilac (prevoznih troškova) / plaća“ do tačke ili kraja reda; null kada platilac nije naveden.</summary>
        internal static string Platilac(string r27)
        {
            var t = Citanje.K501Citac.Latinica(r27 ?? "");
            var m = Regex.Match(t, @"(?i)(?:platilac(?:\s+prevoznih\s+tro[sš]kova)?|prevozne\s+tro[sš]kove\s+pla[cć]a|tro[sš]kove\s+pla[cć]a|pla[cć]a)\s*[:\-]?\s*(?<n>[^\n.;]+(?:d\.?\s?o\.?\s?o\.?|a\.?\s?d\.?)?[^\n.;]*)");
            if (!m.Success) return null;
            var n = Regex.Replace(m.Groups["n"].Value, @"\s+", " ").Trim(' ', ',', ':');
            return n.Length >= 3 ? n : null;
        }

        public static List<Nalaz> Proveri(CimList c, bool en)
        {
            var l = new List<Nalaz>();
            // K27 – platilac za Kombinovani prevoz u r27 (obavezno, pravilo KP)
            var r27 = c.R7?.Tekst ?? "";
            var pl = Platilac(r27);
            if (pl == null)
                l.Add(N("K27", "27", Tezina.Greska, "Rubrika 27 (Izjave): nije naveden platilac prevoznih troškova za Kombinovani prevoz – upisati „Platilac prevoznih troškova: <naziv>“"
                    + (Regex.IsMatch(K(r27), @" (kp|uic 3212|kombinovani prevoz) ") ? " (KP / UIC 3212 je prevoznik, ne platilac)" : "") + ".", r27));
            // KSRB – samo unutrašnji saobraćaj: šifre stanica 72…
            foreach (var (rub, sifra) in new[] { ("12", c.R16?.SifraStanice), ("30", c.R10?.SifraStanice) })
            {
                var cif = Regex.Replace(sifra ?? "", @"\D", "");
                if (cif.Length >= 7 && !cif.StartsWith("72"))
                    l.Add(N("KSRB", rub, Tezina.Greska, "K501 se koristi samo za unutrašnji saobraćaj – stanica u r" + rub + " (šifra " + sifra + ") nije u Srbiji.", sifra));
            }
            // K10 / K16 – pošiljalac i primalac
            if (string.IsNullOrWhiteSpace(c.R1?.Naziv)) l.Add(N("K10", "10", Tezina.Greska, "Rubrika 10: pošiljalac (naziv, adresa, PIB) nije upisan."));
            else if (!Regex.IsMatch(K(c.R1.Tekst + " " + c.R1.Adresa), @" pib ")) l.Add(N("K10", "10", Tezina.Info, "Rubrika 10: PIB pošiljaoca nije upisan (poželjan).", c.R1.Naziv, true));
            if (string.IsNullOrWhiteSpace(c.R4?.Naziv)) l.Add(N("K16", "16", Tezina.Greska, "Rubrika 16: primalac (naziv, adresa, PIB) nije upisan."));
            else if (!Regex.IsMatch(K(c.R4.Tekst + " " + c.R4.Adresa), @" pib ")) l.Add(N("K16", "16", Tezina.Info, "Rubrika 16: PIB primaoca nije upisan (poželjan).", c.R4.Naziv, true));
            // K12 / K30 – nazivi stanica (šifre upisuje železnica – njihov izostanak nije greška)
            if (string.IsNullOrWhiteSpace(c.R16?.Mesto)) l.Add(N("K12", "12", Tezina.Greska, "Rubrika 12: naziv otpravne stanice nije upisan."));
            if (string.IsNullOrWhiteSpace(c.R10?.Stanica)) l.Add(N("K30", "30", Tezina.Greska, "Rubrika 30: naziv uputne stanice nije upisan."));
            // K22 – brojevi kola (UIC, kontrolna cifra, bez duplikata)
            var kola = (c.R18?.Stavke ?? new List<SifraTekst>()).Select(x => Regex.Replace((x.Sifra ?? "") + (x.Tekst ?? ""), @"\D", "")).Where(x => x.Length > 0).ToList();
            if (kola.Count == 0 && string.IsNullOrWhiteSpace(c.R18?.Tekst))
                l.Add(N("K22", "22", Tezina.Greska, "Rubrike 21–22: serija i broj kola nisu upisani (ili nije priložen spisak kola)."));
            foreach (var k in kola.Where(x => x.Length != 12 || !Baza.BrojKolaUic.KontrolnaIspravna(x)))
                l.Add(N("K22", "22", Tezina.Greska, "Rubrika 22: broj kola „" + k + "“ nije ispravan UIC broj (12 cifara, kontrolna cifra).", k));
            if (kola.Count != kola.Distinct().Count()) l.Add(N("K22", "22", Tezina.Greska, "Rubrika 22: isti broj kola je upisan više puta."));
            // K24 / K41 – tara i masa robe; prazna kola: neto 0, bruto = tara
            var prazna = Regex.IsMatch(K(c.R21?.Tekst + " " + c.R24?.Tekst), @" (prazn\w*|9921|9922) ");
            var (tara, neto, _, _) = Baza.PosaoIzDokumenata.Mase(c);
            if (!(tara > 0)) l.Add(N("K24", "24", prazna ? Tezina.Greska : Tezina.Upozorenje, "Rubrika 24: sopstvena masa kola (tara) nije upisana" + (prazna ? " – za prazna kola masa je tara." : ".")));
            if (!prazna && !(neto > 0)) l.Add(N("K41", "41", Tezina.Greska, "Rubrika 41: masa robe u kg nije upisana – bez mase pošiljka se ne prima (čl. 63–64 ZUPŽS)."));
            // K40 – roba; RID → UN broj
            if (string.IsNullOrWhiteSpace(c.R21?.Tekst)) l.Add(N("K40", "40", Tezina.Greska, "Rubrika 40: naznačenje vrste robe nije upisano."));
            else if (Regex.IsMatch(K(c.R21.Tekst), @" rid (da|x) ") && (c.R21.UnBrojevi?.Count ?? 0) == 0)
                l.Add(N("K40", "40", Tezina.Greska, "Rubrika 40: označen je RID, a nije upisan UN broj i podaci RID-a (naziv, klasa)."));
            // K42 – NHM / klasifikacija
            if ((c.R24?.Stavke?.Count ?? 0) == 0) l.Add(N("K42", "42", Tezina.Upozorenje, "Rubrika 42: pozicija iz klasifikacije (NHM) nije upisana."));
            // K44 – izjava o plaćanju (uz r27)
            if (!Regex.IsMatch(K(r27), @" (franko|izjava o placanju|placanje) ") && pl != null)
                l.Add(N("K44", "44", Tezina.Info, "Rubrika 44: izjava o plaćanju (1–4) nije pročitana – proveriti da je u skladu sa r27.", "", true));
            // K66 – žig otpravne stanice (pravilo pečata): bez žiga je radna verzija
            l.Add(N("K66", "66", Tezina.Info, "Radna verzija K501 – bez žiga otpravne stanice (r66); posle overe nedostaci se smatraju greškom.", "", true));
            return l;
        }
    }
}
