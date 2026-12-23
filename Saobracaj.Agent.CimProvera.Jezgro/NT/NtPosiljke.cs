using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>
    /// NT1 (A): podela dokumenata jednog maila na pošiljke i ključ pošiljke.
    /// Ključ: pozicija LKW Walter-a → jedinica + ID najave / oznaka voza → skup MRN-ova EX-a → LRN → heš prvog fajla.
    /// Jedinica sama nije ključ. Mail sa više NT-ova (UID 3443) daje po jednu pošiljku za svaki NT.
    /// </summary>
    internal static class NtPosiljke
    {
        internal static string Norm(string s) => NtPoredjenje.Norm(s);

        private static readonly Regex JedinicaRx = new Regex(@"\b(LKWA\d{7}|[A-Z]{3}U\s?\d{6}-?\d)\b", RegexOptions.Compiled);
        private static readonly Regex PozicijaRx = new Regex(@"\b\d{4}/\d{3}/\d{4}/\d{3}\b", RegexOptions.Compiled);
        private static readonly Regex CitatRx = new Regex(@"^\s*(>|From:|Von:|Od:|Sent:|Poslato:|Gesendet:|-{3,}\s*Original|_{5,})", RegexOptions.Multiline | RegexOptions.Compiled);

        internal static HashSet<string> Jedinice(string t) => new HashSet<string>(JedinicaRx.Matches(t ?? "").Cast<Match>().Select(m => Regex.Replace(m.Value, @"[\s-]", "")));
        internal static HashSet<string> Pozicije(string t) => new HashSet<string>(PozicijaRx.Matches(t ?? "").Cast<Match>().Select(m => m.Value));

        /// <summary>
        /// Zbirni mail (UID 2548 „Izrada NT-a za HER-SAD 87/ HER-SAD 89“, 3557 „Izrada NT-a za HER-SAD91“ – 10 jedinica): bez NT-a, a naslov ili tekst
        /// pre citata navodi bar dve jedinice ili dve pozicije. Njegovi dokumenti se ne skupljaju u jednu pošiljku – idu samo u postojeće pošiljke po sadržaju.
        /// Naslov sa tačno jednom jedinicom ili pozicijom nikad nije zbirni.
        /// </summary>
        /// <summary>Tekst maila pre citata ranije prepiske („From:“, „Von:“, „>“ …).</summary>
        internal static string PreCitata(string tekst)
        {
            tekst = tekst ?? "";
            var c = CitatRx.Match(tekst);
            return c.Success ? tekst.Substring(0, c.Index) : tekst;
        }

        public static bool Zbirni(NtMailUlaz u)
        {
            if (u == null || u.Dokumenti.Any(d => d.Vrsta == NtVrsta.NT) || !u.Dokumenti.Any()) return false;
            var nj = Jedinice(u.Naslov); var np = Pozicije(u.Naslov);
            if (nj.Count == 1 || np.Count == 1) return false;
            if (nj.Count >= 2 || np.Count >= 2) return true;
            var tekst = u.Tekst ?? "";
            var c = CitatRx.Match(tekst);
            if (c.Success) tekst = tekst.Substring(0, c.Index);
            return Jedinice(tekst).Count >= 2 || Pozicije(tekst).Count >= 2;
        }

        /// <summary>Grupe dokumenata maila – svaka grupa je jedna pošiljka (mail dokument ide u grupu čija je jedinica, ili u jedinu).</summary>
        public static List<List<NtDokument>> Grupisi(NtMailUlaz u) => Grupisi(u, out _, true);

        /// <summary>Kao <see cref="Grupisi(NtMailUlaz)"/>; dokumenti mail-a sa više NT-ova koji ne pripadaju nijednom NT-u idu u <paramref name="nerazvrstano"/>
        /// (kada <paramref name="ostaloKaoGrupa"/> = false) – upisuju se samo u postojeće pošiljke po sadržaju.</summary>
        public static List<List<NtDokument>> Grupisi(NtMailUlaz u, out List<NtDokument> nerazvrstano, bool ostaloKaoGrupa)
        {
            nerazvrstano = new List<NtDokument>();
            var docs = u.Dokumenti;
            var nts = docs.Where(d => d.Vrsta == NtVrsta.NT).ToList();
            var kNt = nts.Select(KljucNt).Distinct().ToList();
            if (kNt.Count <= 1) return new List<List<NtDokument>> { u.Svi.Where(d => d != null).ToList() };

            var grupe = kNt.ToDictionary(k => k, k => new List<NtDokument>());
            foreach (var nt in nts) grupe[KljucNt(nt)].Add(nt);
            var ostalo = new List<NtDokument>();
            foreach (var d in docs.Where(x => x.Vrsta != NtVrsta.NT))
            {
                var kand = kNt.Where(k => Pripada(d, grupe[k])).ToList();
                if (kand.Count == 1) grupe[kand[0]].Add(d); else ostalo.Add(d);
            }
            // EX/Ladeliste/otpremnica preko faktura koje su već u grupi
            foreach (var d in ostalo.ToList())
            {
                var kand = kNt.Where(k => grupe[k].Any(x => x.Vrsta == NtVrsta.Faktura && d.Fakture.Select(Norm).Contains(Norm(x.Broj)))).ToList();
                if (kand.Count == 1) { grupe[kand[0]].Add(d); ostalo.Remove(d); }
            }
            var rez = grupe.Values.ToList();
            if (u.Mail != null)
            {
                var jm = Norm(u.Mail.Jedinica);
                var g = jm.Length > 0 ? rez.FirstOrDefault(x => x.Any(n => n.Vrsta == NtVrsta.NT && Norm(n.Jedinica) == jm)) : null;
                if (g != null) g.Add(u.Mail);
                else if (ostalo.Count > 0) ostalo.Add(u.Mail);
            }
            if (ostalo.Any(d => d.Vrsta != NtVrsta.Mail))
            {
                if (ostaloKaoGrupa) rez.Add(ostalo);
                else nerazvrstano = ostalo.Where(d => d.Vrsta != NtVrsta.Mail).ToList();
            }
            return rez;
        }

        private static string KljucNt(NtDokument nt) => !string.IsNullOrEmpty(nt.LRN) ? "L" + nt.LRN : !string.IsNullOrEmpty(nt.MRN) ? "M" + nt.MRN : !string.IsNullOrEmpty(nt.Jedinica) ? "J" + Norm(nt.Jedinica) : "H" + nt.HashFajla + nt.StranaOd;

        private static bool Pripada(NtDokument d, List<NtDokument> ntGrupa)
        {
            var nt = ntGrupa[0];
            var fakNt = new HashSet<string>(ntGrupa.SelectMany(n => n.Fakture).Select(Norm).Where(x => x.Length > 0));
            switch (d.Vrsta)
            {
                case NtVrsta.TCD:
                    {
                        var dTcd = new string((d.Broj ?? "").Where(char.IsDigit).ToArray());
                        var dLrn = new string((nt.LRN ?? "").Where(char.IsDigit).ToArray());
                        return dTcd.Length >= 6 && dLrn.Length >= 6 && dLrn.EndsWith(dTcd.Substring(dTcd.Length - 6));
                    }
                case NtVrsta.Faktura:
                    return d.Broj != null && fakNt.Contains(Norm(d.Broj));
                default:
                    if (d.Fakture.Select(Norm).Any(fakNt.Contains)) return true;
                    if (!string.IsNullOrEmpty(d.Jedinica) && Norm(d.Jedinica) == Norm(nt.Jedinica)) return true;
                    return false;
            }
        }

        /// <summary>Ključ pošiljke (najviše 200 znakova).</summary>
        public static string Kljuc(List<NtDokument> g)
        {
            var mail = g.Where(d => d.Vrsta == NtVrsta.Mail).OrderByDescending(d => d.Primljeno ?? DateTime.MinValue).ToList();
            var poz = mail.Select(m => m.Pozicija).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            if (poz != null) return "POZ:" + poz;
            var nt = g.FirstOrDefault(d => d.Vrsta == NtVrsta.NT);
            var jed = mail.Select(m => m.Jedinica).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? nt?.Jedinica;
            var id = g.Select(d => d.IDNajave).FirstOrDefault(x => x.HasValue);
            var voz = mail.Select(m => m.OznakaVoza).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            if (!string.IsNullOrEmpty(jed) && id.HasValue) return Skrati("JED:" + Norm(jed) + "|ID:" + id.Value);
            if (!string.IsNullOrEmpty(jed) && voz != null) return Skrati("JED:" + Norm(jed) + "|VOZ:" + Norm(voz));
            var mrn = g.Where(d => d.Vrsta == NtVrsta.EX && !string.IsNullOrEmpty(d.MRN)).Select(d => d.MRN).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (mrn.Count > 0) return Skrati("MRN:" + string.Join(";", mrn));
            var lrn = g.Where(d => d.Vrsta == NtVrsta.NT && !string.IsNullOrEmpty(d.LRN)).Select(d => d.LRN).FirstOrDefault();
            if (lrn != null) return "LRN:" + lrn;
            if (!string.IsNullOrEmpty(jed)) return Skrati("JED:" + Norm(jed) + "|" + (g.Select(d => d.HashFajla).FirstOrDefault(h => h != null) ?? mail.FirstOrDefault()?.MessageID ?? Guid.NewGuid().ToString("N")));
            var h0 = g.Select(d => d.HashFajla).FirstOrDefault(h => h != null);
            return Skrati(h0 != null ? "HASH:" + h0 : "MAIL:" + (mail.FirstOrDefault()?.MessageID ?? Guid.NewGuid().ToString("N")));
        }

        private static string Skrati(string k)
        {
            if (k.Length <= 200) return k;
            using (var sha = SHA256.Create())
                return k.Substring(0, 4) + "#" + string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(k)).Select(b => b.ToString("x2")));
        }
    }
}
