using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Kako se količina stavke računa iz Joba, po jedinici mere stavke porudžbenice (docs/FAKTURA_IZ_PORUDZBINE.md, 4.3).
    // Vrednost je i broj u parametru FAKTURA_KOL_JM_<JM> (OP_074), pa se pravilo menja bez prevođenja.
    internal enum NacinKolicine
    {
        PoJobu = 1,         // 1 po Jobu (ili po pravcu kad je stavka ponude razdvojena po pravcu)
        BrojKola = 2,
        BrutoT = 3,
        SatiManevre = 4
    }

    // Obračun fakture iz stavke porudžbenice (docs/FAKTURA_IZ_PORUDZBINE.md, 3.1–3.6). Čista pravila, bez baze:
    // ponavljaju ono što Largo radi pri uvozu porudžbenice u fakturu i pri preračunu (Faktura.bdf, generatetaxes.lib.sam).
    internal static class FakturaObracun
    {
        internal const string Dinar = "RSD";
        internal const string Evro = "EUR";
        internal const string KljucNacinaPrefiks = "FAKTURA_KOL_JM_";

        internal static string KljucNacina(string jm)
        {
            return KljucNacinaPrefiks + (jm ?? "").Trim().ToUpperInvariant();
        }

        // Bez parametra: VOZ 1 po Jobu, VAG broj kola, T bruto u tonama, SAT trajanje manevre, ostalo 1.
        internal static NacinKolicine PodrazumevaniNacin(string jm)
        {
            switch ((jm ?? "").Trim().ToUpperInvariant())
            {
                case "VAG": return NacinKolicine.BrojKola;
                case "T": return NacinKolicine.BrutoT;
                case "SAT": return NacinKolicine.SatiManevre;
                default: return NacinKolicine.PoJobu;
            }
        }

        internal static NacinKolicine Nacin(string jm, decimal? parametar)
        {
            if (parametar.HasValue && Enum.IsDefined(typeof(NacinKolicine), (int)parametar.Value) && parametar.Value == Math.Truncate(parametar.Value))
                return (NacinKolicine)(int)parametar.Value;
            return PodrazumevaniNacin(jm);
        }

        internal static decimal Kolicina(NacinKolicine nacin, int brojKola, decimal brutoT, int minutaManevre)
        {
            switch (nacin)
            {
                case NacinKolicine.BrojKola: return brojKola;
                case NacinKolicine.BrutoT: return Zaokruzi(brutoT, 3);
                case NacinKolicine.SatiManevre: return Zaokruzi(minutaManevre / 60m, 2);
                default: return 1m;
            }
        }

        // Modul fakture po državi platioca, ne po porudžbenici: u 2026. su sve fakture partnera iz Srbije DOMA (792 u RSD, 1 u EUR),
        // a svih ostalih INO; 221 DOMA faktura je napravljena iz INO porudžbenice. Bez države važi modul porudžbenice.
        internal static string Modul(string drzavaPlatioca, string modulPorudzbenice)
        {
            string d = (drzavaPlatioca ?? "").Trim().ToUpperInvariant();
            if (d.Length == 0) return (modulPorudzbenice ?? "").Trim().ToUpperInvariant();
            return d == "SRB" || d == "RS" ? "DOMA" : "INO";
        }

        // DOMA faktura je uvek u dinarima; INO ostaje u valuti porudžbenice (3.4).
        internal static string ValutaFakture(string modul, string valutaPorudzbenice)
        {
            string v = (valutaPorudzbenice ?? "").Trim().ToUpperInvariant();
            return JeDoma(modul) ? Dinar : (v.Length > 0 ? v : Evro);
        }

        internal static bool JeDoma(string modul)
        {
            return (modul ?? "").Trim().Equals("DOMA", StringComparison.OrdinalIgnoreCase);
        }

        // Treba li kurs: DOMA faktura iz porudžbenice u stranoj valuti.
        internal static bool TrebaKurs(string modul, string valutaPorudzbenice)
        {
            string v = (valutaPorudzbenice ?? "").Trim().ToUpperInvariant();
            return JeDoma(modul) && v.Length > 0 && v != Dinar;
        }

        // Cena u valuti fakture: preračun srednjim kursom na datum fakture, na 2 decimale (5.180,00 EUR × 117,7042 = 609.707,76 RSD).
        internal static decimal CenaFakture(decimal cenaPorudzbenice, decimal kurs, bool preracun)
        {
            return preracun ? Zaokruzi(cenaPorudzbenice * kurs, 2) : cenaPorudzbenice;
        }

        // Iznosi stavke usluge: osnovica = količina × cena × (1 − rabat), PDV = osnovica × stopa, sve na 2 decimale.
        // osnovicaRsd (FaPNetZnObrVal): za dinarsku fakturu osnovica, za deviznu osnovica × kurs na 4 decimale.
        internal static void Izracunaj(FakturaStavka s, decimal kursZaDinare)
        {
            decimal bruto = Zaokruzi(s.Kolicina * s.Cena, 2);
            s.Osnovica = Zaokruzi(s.Kolicina * s.Cena * (1m - s.Rabat / 100m), 2);
            s.Popust = bruto - s.Osnovica;
            s.Pdv = Zaokruzi(s.Osnovica * s.Stopa / 100m, 2);
            s.Ukupno = s.Osnovica + s.Pdv;
            s.OsnovicaRsd = kursZaDinare == 1m ? s.Osnovica : Zaokruzi(s.Osnovica * kursZaDinare, 4);
        }

        // Stavka poreza za svaku upotrebljenu šifru, redom prve pojave (kao generatetaxes u Largu), i kad je porez 0%.
        internal static List<FakturaPorez> Porezi(IEnumerable<FakturaStavka> stavke, IDictionary<int, string> naziviPoreza)
        {
            var rez = new List<FakturaPorez>();
            foreach (FakturaStavka s in stavke)
            {
                FakturaPorez p = rez.FirstOrDefault(x => x.DavZapSt == s.DavZapSt);
                if (p == null)
                {
                    string naziv;
                    naziviPoreza.TryGetValue(s.DavZapSt, out naziv);
                    p = new FakturaPorez { DavZapSt = s.DavZapSt, Stopa = s.Stopa, Naziv = NazivPoreza(naziv ?? s.DavZapSt.ToString(), s.Stopa) };
                    rez.Add(p);
                }
                p.Osnovica += s.Osnovica;
                p.Iznos += s.Pdv;
            }
            return rez;
        }

        // „PDV PO STOPI OD 20% [20,0000%]“, „CLAN 24 STAV 1 TACKA 8 [0,0000%]“.
        internal static string NazivPoreza(string davNaziv, decimal stopa)
        {
            return (davNaziv ?? "").Trim() + " [" + stopa.ToString("0.0000", CultureInfo.InvariantCulture).Replace('.', ',') + "%]";
        }

        // Ponuđena šifra PDV-a (3.5): sa poslednje fakture iste stavke porudžbenice, pa istog artikla i platioca; inače nema.
        internal static int? PredlogPdv(int? poStavci, int? poArtiklu)
        {
            if (poStavci.HasValue && poStavci.Value > 0) return poStavci;
            if (poArtiklu.HasValue && poArtiklu.Value > 0) return poArtiklu;
            return null;
        }

        // Broj fakture: godina × 10000 + redni broj u godini, zajednički za DOMA i INO (3.1).
        internal static int SledeciBroj(int godina, int najveciUGodini)
        {
            int prvi = godina * 10000;
            int broj = Math.Max(najveciUGodini, prvi) + 1;
            if (broj > prvi + 9999) throw new InvalidOperationException("U " + godina + ". godini nema slobodnog broja fakture (" + prvi + "–" + (prvi + 9999) + ").");
            return broj;
        }

        internal static string TekstKursa(decimal kurs)
        {
            return "Srednji kurs EUR na dan ispostavljanja racuna iznosi: 1 EUR = " + kurs.ToString("0.0000", CultureInfo.InvariantCulture).Replace('.', ',') + " RSD";
        }

        // Iznosi stavki, porezi i datum valute predloga.
        internal static void Popuni(FakturaPredlog p, IDictionary<int, string> naziviPoreza)
        {
            decimal kursZaDinare = JeDoma(p.Modul) ? 1m : p.Kurs;
            foreach (FakturaStavka s in p.Stavke)
            {
                s.Cena = CenaFakture(s.CenaPorudzbenice, p.Kurs, p.Preracunato);
                Izracunaj(s, kursZaDinare);
            }
            p.Porezi.Clear();
            p.Porezi.AddRange(Porezi(p.Stavke, naziviPoreza));
            p.DatumValute = p.DatumFakture.Date.AddDays(p.DanaDoPlacanja);
        }

        // Količina preko naručene je upozorenje, ne zabrana: porudžbenice su okvirne (3.7).
        internal static string UpozorenjeKolicine(FakturaStavka s)
        {
            if (s.Naruceno <= 0m || s.Fakturisano + s.Kolicina <= s.Naruceno) return null;
            return "Stavka " + s.NaStNar + "/" + s.NaPStPos + " (" + s.Naziv + "): fakturisano će biti " + Broj(s.Fakturisano + s.Kolicina)
                + ", a naručeno je " + Broj(s.Naruceno) + " – porudžbenica je okvirna, upis je dozvoljen.";
        }

        internal static decimal Zaokruzi(decimal v, int decimala)
        {
            return Math.Round(v, decimala, MidpointRounding.AwayFromZero);
        }

        private static string Broj(decimal v)
        {
            return v.ToString("#,##0.####", CultureInfo.CurrentCulture);
        }
    }
}
