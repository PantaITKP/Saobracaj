using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>v3.8.5 (A1, N150): primljen zahtev za OM broj ili odgovor – čuva se 30 dana, da bi se RID uporedio sa tovarnim listom i kada list stigne kasnije.</summary>
    internal sealed class OmZahtev
    {
        public long Uid { get; set; }
        public string Fajl { get; set; } = "";
        public string Izvor { get; set; } = "";
        public DateTime Primljeno { get; set; }
        public int? DokId { get; set; }
        /// <summary>Posao za koji je obrazac vezan; 0 = posao još nije nađen (pokušava se ponovo uz svaki mail koji upiše posao).</summary>
        public int Posao { get; set; }
        public int Grupa { get; set; }
        public ObrazacOm Obrazac { get; set; }
        /// <summary>Već javljene razlike (potpis) – ista poruka se ne ponavlja.</summary>
        public List<string> Javljeno { get; set; } = new List<string>();

        public const string ImeFajla = "om_zahtevi.json";
        public const int Dana = 30;

        public static List<OmZahtev> Ucitaj(string folder)
        {
            try
            {
                var f = Path.Combine(folder ?? "", ImeFajla);
                return File.Exists(f) ? JsonConvert.DeserializeObject<List<OmZahtev>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<OmZahtev>() : new List<OmZahtev>();
            }
            catch (Exception) { return new List<OmZahtev>(); }
        }

        public static void Sacuvaj(string folder, List<OmZahtev> l, DateTime sada)
        {
            Directory.CreateDirectory(folder);
            var f = Path.Combine(folder, ImeFajla);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(l.Where(x => x.Primljeno >= sada.AddDays(-Dana)).ToList(), Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }

        /// <summary>
        /// Kola čiji se RID u zahtevu za OM ne slaže sa tovarnim listom istih kola, ili čiji UN broj ne postoji. <paramref name="listovi"/>: kola (prvih 11 cifara; prazno = list ne
        /// navodi kola, važi za sva kola grupe koja nisu na drugom listu) i RID lista. List bez RID-a se ne poredi. Čista funkcija.
        /// </summary>
        internal static List<(string kola, string zahtev, string list, bool nepostojeci)> Razlike(IEnumerable<KolaOm> kola, IEnumerable<(HashSet<string> kola, string rid)> listovi)
        {
            var rez = new List<(string, string, string, bool)>();
            var l = (listovi ?? Enumerable.Empty<(HashSet<string>, string)>()).Where(x => RidSpisak.Razdvoji(x.rid).Count > 0).ToList();
            foreach (var k in kola ?? Enumerable.Empty<KolaOm>())
            {
                var un = RidSpisak.UnBroj(k.Rid);
                if (un.Length == 0) continue;
                var c = BrojKolaUic.Cifre(k.Broj); if (c.Length != 12) continue;
                var njegovi = l.Where(x => x.kola.Contains(c.Substring(0, 11))).ToList();
                if (njegovi.Count == 0) njegovi = l.Where(x => x.kola.Count == 0).ToList();
                var rid = RidSpisak.Razliciti(njegovi.Select(x => x.rid));
                var istiUn = rid.Where(x => RidSpisak.UnBroj(x) == un).ToList();
                var kem = RidSpisak.Kemler(k.Rid);
                var drugiKemler = istiUn.Count > 0 && kem.Length > 0 && istiUn.All(x => RidSpisak.Kemler(x).Length > 0 && RidSpisak.Kemler(x) != kem);
                var nema = !UnBrojevi.Postoji(un);
                if (rid.Count > 0 && (istiUn.Count == 0 || drugiKemler) || nema)
                    rez.Add((BrojKolaUic.ZaTeretnicu(c), RidSpisak.Oblik(k.Rid), istiUn.Count > 0 && !drugiKemler ? "" : string.Join(";", rid), nema));
            }
            return rez;
        }

        /// <summary>„HITNO – …“ za INTERNO: kola, UN u zahtevu, UN na listu; null kada razlike nema.</summary>
        internal static string Poruka(string fajl, string voz, string om, int posao, int grupa, List<(string kola, string zahtev, string list, bool nepostojeci)> razlike, int ukupno)
        {
            if (razlike.Count == 0) return null;
            var delovi = razlike.GroupBy(x => (x.zahtev, x.list, x.nepostojeci)).Select(g =>
                "u zahtevu " + g.Key.zahtev + (g.Key.nepostojeci ? " (UN " + RidSpisak.UnBroj(g.Key.zahtev) + " ne postoji u spisku RID)" : "") + ", na tovarnom listu " + (g.Key.list.Length > 0 ? g.Key.list : "još nema podatka")
                + " – kola (" + g.Count() + "): " + string.Join(", ", g.Select(x => x.kola)));
            return "HITNO – RID u zahtevu za OM broj nije isti kao na tovarnom listu: „" + fajl + "“" + (om.Length > 0 ? " (OM " + om + ")" : "") + (voz.Length > 0 ? ", voz " + voz : "")
                   + (posao > 0 ? ", posao " + posao + " pravac " + grupa : "") + ", " + razlike.Count + " od " + ukupno + " kola; " + string.Join("; ", delovi) + ". Ispraviti zahtev za OM pre polaska; za posao i SDS važi tovarni list.";
        }
    }
}
