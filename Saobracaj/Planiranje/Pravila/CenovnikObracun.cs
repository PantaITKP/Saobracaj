using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Cena po cenovniku (SPECIFIKACIJA_PONUDE.md, odeljak 5). Čiste funkcije, bez pristupa bazi:
    // cenovnik i koeficijent učitava pozivalac.
    internal static class CenovnikObracun
    {
        // Koeficijenti (odluka korisnika 26.11.2026): cena iz cenovnika je cena za puno-prazno ili prazno-puno (1/1);
        // jedan pravac puno 2/3, jedan pravac prazno 1/2, puno-puno 4/3. Vrednosti su u parametrima; bez parametra važi PraviloKoeficijenta.
        internal const string KljucPunoJedanPravac = "PONUDA_KOEF_PUNO_JEDAN_PRAVAC";
        internal const string KljucPraznoJedanPravac = "PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC";
        internal const string KljucPunoPrazno = "PONUDA_KOEF_PUNO_PRAZNO";
        internal const string KljucPunoPuno = "PONUDA_KOEF_PUNO_PUNO";
        // Pravilo 28.11.2026 (OP_043): prazno u jednom pravcu je 1/2 cene za 1600 t; razdvojeno puno-prazno je 2/3 za pun i 1/3 za prazan pravac.
        internal const string KljucMasaPrazno = "PONUDA_MASA_PRAZNO_T";
        internal const string KljucRazdvojenoPuno = "PONUDA_KOEF_RAZDVOJENO_PUNO";
        internal const string KljucRazdvojenoPrazno = "PONUDA_KOEF_RAZDVOJENO_PRAZNO";
        internal const int PodrazumevanaMasaPrazno = 1600;
        internal static readonly string[] KljuceviKoeficijenata = { KljucPunoJedanPravac, KljucPraznoJedanPravac, KljucPunoPrazno, KljucPunoPuno, KljucRazdvojenoPuno, KljucRazdvojenoPrazno, KljucMasaPrazno };

        internal const string PorukaPraznoPrazno = "Prazno-prazno ne postoji: u dva pravca bar jedan pravac mora biti pun.";

        // Pravila cene (korisnik 26. i 28.11.2026), kad parametar nije upisan u bazi (OP_034, OP_037, OP_043):
        // jedan pravac puno 2/3; puno-prazno (dva pravca) 1/1; prazno u jednom pravcu 1/2 cene za 1600 t; puno-puno 2/3 po pravcu (4/3);
        // razdvojeno puno-prazno: pun pravac 2/3, prazan 1/3. Parametar u bazi ima prednost (vrednost se menja bez prevođenja).
        internal static decimal? PraviloKoeficijenta(SlucajPrevoza s)
        {
            switch (s)
            {
                case SlucajPrevoza.JedanPravacPuno: return 2m / 3m;
                case SlucajPrevoza.JedanPravacPrazno: return 0.5m;
                case SlucajPrevoza.DvaPravcaPunoPrazno: return 1m;
                case SlucajPrevoza.DvaPravcaPunoPuno: return 4m / 3m;
                default: return null;
            }
        }

        internal static decimal PraviloUdela(bool puno)
        {
            return puno ? 2m / 3m : 1m / 3m;
        }

        // Razdvajanje puno od praznog ima smisla samo za dva pravca kad je jedan pun, a drugi prazan.
        internal static bool MozeRazdvojiti(SlucajPrevoza s)
        {
            return s == SlucajPrevoza.DvaPravcaPunoPrazno;
        }

        internal static SlucajPrevoza Slucaj(bool dvaPravca, bool pravac1Puno, bool pravac2Puno)
        {
            if (!dvaPravca) return pravac1Puno ? SlucajPrevoza.JedanPravacPuno : SlucajPrevoza.JedanPravacPrazno;
            if (pravac1Puno && pravac2Puno) return SlucajPrevoza.DvaPravcaPunoPuno;
            if (pravac1Puno || pravac2Puno) return SlucajPrevoza.DvaPravcaPunoPrazno;
            return SlucajPrevoza.DvaPravcaPraznoPrazno;
        }

        // Parametar koeficijenta za slučaj; prazno-prazno ne postoji (korisnik 28.11.2026), pa nema ni koeficijent.
        internal static string KljucKoeficijenta(SlucajPrevoza s)
        {
            switch (s)
            {
                case SlucajPrevoza.JedanPravacPuno: return KljucPunoJedanPravac;
                case SlucajPrevoza.JedanPravacPrazno: return KljucPraznoJedanPravac;
                case SlucajPrevoza.DvaPravcaPunoPrazno: return KljucPunoPrazno;
                case SlucajPrevoza.DvaPravcaPunoPuno: return KljucPunoPuno;
                default: return null;
            }
        }

        internal static string OpisSlucaja(SlucajPrevoza s)
        {
            switch (s)
            {
                case SlucajPrevoza.JedanPravacPuno: return "jedan pravac, puno";
                case SlucajPrevoza.JedanPravacPrazno: return "jedan pravac, prazno";
                case SlucajPrevoza.DvaPravcaPunoPrazno: return "dva pravca, puno-prazno";
                case SlucajPrevoza.DvaPravcaPunoPuno: return "dva pravca, puno-puno";
                default: return "dva pravca, prazno-prazno";
            }
        }

        // Km koji ulazi u cenu: kod dva pravca prvi pravac (Km1), dok korisnik ne odluči drugačije (odeljak 5.3).
        internal static decimal? KmZaCenu(decimal? km1, decimal? km2, bool dvaPravca)
        {
            return km1;
        }

        // Km izabrane osnove (DORADA_KOMERCIJALNI_KM.md, pravilo 4.5): mrežni ili komercijalni, po istom pravilu pravca.
        internal static decimal? KmZaCenu(string osnov, decimal? km1, decimal? km2, decimal? kmKom1, decimal? kmKom2, bool dvaPravca)
        {
            return osnov == PonudaStavkaOP.OsnovKomercijalni ? KmZaCenu(kmKom1, kmKom2, dvaPravca) : KmZaCenu(km1, km2, dvaPravca);
        }

        internal static string OpisOsnove(string osnov)
        {
            return osnov == PonudaStavkaOP.OsnovKomercijalni ? "komercijalni km" : "mrežni km";
        }

        // Cena iz km izabrane osnove. Pravilo 4.6: za komercijalnu osnovu bez komercijalnog km cena se ne računa
        // i nikad se tiho ne prelazi na mrežni km; korisnik bira mrežni km ili unosi ručnu cenu.
        internal static ObracunCene IzracunajPoOsnovi(string osnov, decimal? km, string razlogBezKm, int masaT, CenovnikPodaci cenovnik, SlucajPrevoza slucaj, decimal? koeficijent,
            int? masaZaCenu = null, string opisDela = null)
        {
            if (osnov == PonudaStavkaOP.OsnovKomercijalni && !km.HasValue)
                return new ObracunCene
                {
                    MasaT = masaT,
                    Greska = "Nema komercijalnog rastojanja za ovu relaciju" + (string.IsNullOrEmpty(razlogBezKm) ? "" : " (" + razlogBezKm + ")")
                        + ": izaberite mrežni km ili unesite ručnu cenu."
                };
            return Izracunaj(km, masaT, cenovnik, slucaj, koeficijent, OpisOsnove(osnov), masaZaCenu, opisDela);
        }

        // koeficijent: vrednost parametra za slučaj, ili null kad parametar nije upisan.
        // opisKm: koji je km (mrežni ili komercijalni), samo za objašnjenje.
        // masaZaCenu: masa po kojoj se čita cenovnik kad nije bruto (prazno u jednom pravcu: 1600 t); opisDela: razdvojeni deo, za objašnjenje.
        internal static ObracunCene Izracunaj(decimal? km, int masaT, CenovnikPodaci cenovnik, SlucajPrevoza slucaj, decimal? koeficijent, string opisKm = null,
            int? masaZaCenu = null, string opisDela = null)
        {
            var o = new ObracunCene { Km = km, MasaT = masaT, MasaZaCenu = masaZaCenu, OpisDela = opisDela };
            // Prazno-prazno ne postoji kao slučaj (korisnik 28.11.2026): bar jedan pravac je pun.
            if (slucaj == SlucajPrevoza.DvaPravcaPraznoPrazno)
            {
                o.Greska = PorukaPraznoPrazno;
                return o;
            }
            // Km za cenu se pamti i kad cenovnika nema, da stavka ima km po kojem će se računati.
            if (km.HasValue && km.Value >= 0) o.KmZaCenu = (int)Math.Ceiling(km.Value);
            if (cenovnik == null || cenovnik.Redovi.Count == 0)
            {
                o.Greska = "Nema cenovnika za ovu vrstu robe.";
                return o;
            }
            o.CenovnikID = cenovnik.ID;
            o.Cenovnik = cenovnik.Naziv;
            o.Valuta = cenovnik.Valuta;

            // 1. Km → pojas („do 50“ važi za 0–50, dalje pojasi od 10 km).
            if (!km.HasValue)
            {
                o.Greska = "Km nije poznat: stanice nisu povezane u mreži.";
                return o;
            }
            if (km.Value < 0)
            {
                o.Greska = "Km ne može biti negativan.";
                return o;
            }
            int kmZaCenu = (int)Math.Ceiling(km.Value);
            o.KmZaCenu = kmZaCenu;
            CenovnikRed pojas = cenovnik.Redovi.Where(r => r.KmOd <= kmZaCenu && kmZaCenu <= r.KmDo).OrderBy(r => r.KmOd).FirstOrDefault();
            if (pojas == null)
            {
                o.Greska = "Nema pojasa za " + kmZaCenu + " km (cenovnik ide do " + cenovnik.Redovi.Max(r => r.KmDo) + " km).";
                return o;
            }
            o.KmOd = pojas.KmOd;
            o.KmDo = pojas.KmDo;

            // 2. Masa: ispod najmanjeg stepenika važi njegova cena, između linearno, iznad najvećeg proporcionalni nastavak
            //    poslednja dva stepenika (korisnik 30.11.2026: 2500 t iz 2000 i 2400 t), uz upozorenje.
            //    Prazno u jednom pravcu ne zavisi od bruta: čita se cena za masaZaCenu (1600 t).
            if (masaT <= 0 && !masaZaCenu.HasValue)
            {
                o.Greska = "Bruto masa mora biti veća od nule.";
                return o;
            }
            masaT = masaZaCenu ?? masaT;
            int[] stepenici = cenovnik.Redovi.Select(r => r.MasaT).Distinct().OrderBy(m => m).ToArray();
            int najmanja = stepenici[0], najveca = stepenici[stepenici.Length - 1];
            int m0, m1;
            if (masaT > najveca)
            {
                if (stepenici.Length < 2)
                {
                    o.Greska = "Masa " + masaT + " t je iznad " + najveca + " t, a cenovnik ima samo jedan stepenik mase: cena ne postoji.";
                    return o;
                }
                m0 = stepenici[stepenici.Length - 2];
                m1 = najveca;
                o.Upozorenja.Add("Masa " + masaT + " t je iznad " + najveca + " t: cena je proporcionalni nastavak stepenika " + m0 + " i " + m1 + " t.");
            }
            else if (masaT <= najmanja) m0 = m1 = najmanja;
            else
            {
                m0 = stepenici.Last(m => m <= masaT);
                m1 = stepenici.First(m => m >= masaT);
            }

            // 3. Rupa u cenovniku se ne popunjava tiho.
            decimal? c0 = Cena(cenovnik, pojas.KmOd, m0), c1 = Cena(cenovnik, pojas.KmOd, m1);
            if (!c0.HasValue || !c1.HasValue)
            {
                int bez = !c0.HasValue ? m0 : m1;
                o.Greska = "U cenovniku nema cene za pojas " + pojas.Pojas + " km i " + bez + " t (rupa); unesite ručnu cenu.";
                return o;
            }
            decimal osnovna = m0 == m1 ? c0.Value : c0.Value + (c1.Value - c0.Value) * (masaT - m0) / (m1 - m0);
            o.OsnovnaCena = osnovna;

            // 4. Koeficijent iz parametara; dok nije upisan, važi osnovna cena uz upozorenje.
            decimal k;
            if (koeficijent.HasValue) k = Tacan(koeficijent.Value);
            else
            {
                k = 1;
                o.Upozorenja.Add("Koeficijent nije definisan (" + OpisSlucaja(slucaj) + "): prikazana je osnovna cena.");
            }
            o.Koeficijent = k;

            // 5. Zaokruživanje samo na kraju.
            o.Cena = Math.Round(osnovna * k, 0, MidpointRounding.AwayFromZero);
            o.Objasnjenje = Objasnjenje(o, cenovnik, m0, m1, c0.Value, c1.Value, slucaj, opisKm);
            return o;
        }

        private static decimal? Cena(CenovnikPodaci c, int kmOd, int masa)
        {
            CenovnikRed r = c.Redovi.FirstOrDefault(x => x.KmOd == kmOd && x.MasaT == masa);
            return r == null ? null : r.Cena;
        }

        private static string Objasnjenje(ObracunCene o, CenovnikPodaci c, int m0, int m1, decimal c0, decimal c1, SlucajPrevoza slucaj, string opisKm)
        {
            var d = new List<string>();
            d.Add(c.Naziv + " (važi od " + c.VaziOd.ToString("dd.MM.yyyy", CultureInfo.CurrentCulture) + ")");
            d.Add(Broj(o.Km.Value, 1) + " km" + (opisKm == null ? "" : " (" + opisKm + ")") + " → pojas " + o.Pojas);
            int masa = o.MasaZaCenu ?? o.MasaT;
            string pre = o.MasaZaCenu.HasValue ? "prazno: cena za " : "";
            if (m0 == m1)
                d.Add(pre + masa + " t" + (masa < m0 ? " (ispod " + m0 + " t važi cena za " + m0 + " t)" : "") + " = " + Broj(c0, 2));
            else
                d.Add(pre + masa + " t " + (masa > m1 ? "proporcionalno iznad" : "između") + " " + m0 + " t (" + Broj(c0, 2) + ") i " + m1 + " t (" + Broj(c1, 2) + ") = " + Broj(o.OsnovnaCena.Value, 2));
            d.Add("× " + TekstKoeficijenta(o.Koeficijent.Value) + " (" + OpisSlucaja(slucaj) + (o.OpisDela != null ? ", " + o.OpisDela : "") + ")");
            d.Add(KrajObjasnjenja(o.Cena.Value, c.Valuta));
            return string.Join("; ", d);
        }

        private static string KrajObjasnjenja(decimal cena, string valuta)
        {
            return "= " + Broj(cena, 0) + " " + valuta;
        }

        // Razdvojeno puno-prazno (pravilo 28.11.2026, OP_043): deo je udeo (2/3 za pun, 1/3 za prazan pravac) koeficijenta
        // puno-prazno, pa delovi zajedno daju cenu cele stavke i kad se taj koeficijent promeni. Delovi se ne zaokružuju
        // nezavisno: prazan deo je zaokružena cela cena minus zaokružen pun deo (inače 9.528 + 4.764 = 14.292 umesto 14.291).
        // obracun(koeficijent, opisDela) računa jednu stavku; rezultat je [pravac 1, pravac 2].
        internal static ObracunCene[] Razdvoji(Func<decimal?, string, ObracunCene> obracun, decimal? koefCeo, decimal? udeoPun, decimal? udeoPrazan, bool pravac1Puno)
        {
            ObracunCene ceo = obracun(koefCeo, null);
            var delovi = new ObracunCene[2];
            for (int pr = 1; pr <= 2; pr++)
            {
                bool puno = pr == 1 ? pravac1Puno : !pravac1Puno;
                decimal? udeo = puno ? udeoPun : udeoPrazan;
                decimal? k = udeo.HasValue ? Tacan(koefCeo ?? 1) * Tacan(udeo.Value) : (decimal?)null;
                ObracunCene o = obracun(k, "razdvojeno: pravac " + pr + (puno ? " puno" : " prazno"));
                if (!udeo.HasValue && o.Greska == null)
                {
                    // Bez udela deo bi dobio celu cenu (koeficijent 1), pa bi zbir delova bio dvostruk.
                    o.Cena = null;
                    o.Koeficijent = null;
                    o.Objasnjenje = null;
                    o.Upozorenja.Clear();
                    o.Greska = "Nema udela za razdvojeni deo (" + (puno ? KljucRazdvojenoPuno : KljucRazdvojenoPrazno)
                        + ", skripta OP_043): unesite ručnu cenu ili isključite „Razdvoji“.";
                }
                else if (!koefCeo.HasValue && o.Greska == null)
                    o.Upozorenja.Add("Koeficijent nije definisan (" + OpisSlucaja(SlucajPrevoza.DvaPravcaPunoPrazno) + "): deo je računat od osnovne cene.");
                delovi[pr - 1] = o;
            }

            ObracunCene pun = delovi[pravac1Puno ? 0 : 1], prazan = delovi[pravac1Puno ? 1 : 0];
            bool zbirJeCeo = udeoPun.HasValue && udeoPrazan.HasValue && Math.Abs(Tacan(udeoPun.Value) + Tacan(udeoPrazan.Value) - 1) < 0.000001m;
            if (zbirJeCeo && ceo.Cena.HasValue && pun.Cena.HasValue && prazan.Cena.HasValue)
            {
                decimal ostatak = ceo.Cena.Value - pun.Cena.Value, bilo = prazan.Cena.Value;
                string kraj = KrajObjasnjenja(bilo, prazan.Valuta);
                if (ostatak != bilo && Math.Abs(ostatak - bilo) <= 1 && prazan.Objasnjenje != null && prazan.Objasnjenje.EndsWith(kraj))
                {
                    prazan.Cena = ostatak;
                    prazan.Objasnjenje = prazan.Objasnjenje.Substring(0, prazan.Objasnjenje.Length - kraj.Length) + KrajObjasnjenja(ostatak, prazan.Valuta)
                        + " (cela cena " + Broj(ceo.Cena.Value, 0) + " minus pun deo " + Broj(pun.Cena.Value, 0) + ")";
                }
            }
            return delovi;
        }

        // Parametar ima četiri decimale (0,6667; 1,3333), pa se vrednost koja je trećina računa kao tačna trećina:
        // 2/3 od 14.932,61 je 9.955, a 0,6667 bi dalo 9.956.
        internal static decimal Tacan(decimal k)
        {
            decimal t = k * 3, ceo = Math.Round(t, 0, MidpointRounding.AwayFromZero);
            return Math.Abs(t - ceo) <= 0.0003m ? ceo / 3 : k;
        }

        private static string TekstKoeficijenta(decimal k)
        {
            decimal t = k * 3, ceo = Math.Round(t, 0, MidpointRounding.AwayFromZero);
            if (Math.Abs(t - ceo) < 0.000001m && ceo % 3 != 0) return ceo.ToString("0") + "/3";
            return Broj(k, 4).TrimEnd('0').TrimEnd(',', '.');
        }

        private static string Broj(decimal v, int decimala)
        {
            return v.ToString("N" + decimala, CultureInfo.CurrentCulture);
        }
    }
}
