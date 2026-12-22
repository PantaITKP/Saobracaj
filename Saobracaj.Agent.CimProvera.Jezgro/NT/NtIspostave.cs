using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>Šifra ispostave nađena u dokumentima pošiljke.</summary>
    internal sealed class NtNadjenaIspostava
    {
        public string Sifra, Naziv, Izvor;
        public NtDokument Dokument;
        public bool Potvrdjena;     // tekst (ili mail), ili ista šifra na dva mesta
        public int Mesta;
    }

    /// <summary>Postojeći red planiranje.OP_CarinskeIspostave.</summary>
    internal sealed class NtPostojecaIspostava
    {
        public string Stanje, Naziv, NazivPredlog;
        public bool RucnoIzmenjeno;
    }

    internal enum NtIspostavaAkcija { Nista, Nova, SamoVreme, Naziv, Predlog }

    /// <summary>
    /// NT1 (H) – pravila šifarnika carinskih ispostava (bez baze, da se mogu testirati – T12):
    /// šifra iz svakog dokumenta (NT 17 03/17 05, EX 17 01/17 02, T1, tekst maila); OCR šifra samo kada je potvrđena na drugom mestu;
    /// potvrđen ili ručno menjan red se ne prepisuje (drugačiji naziv → NazivPredlog, jednom); ODBACENO se ne vraća u NOVO; brisanja nema.
    /// Nepoznata ispostava nikad nije razlog za crveno (poređenje je ne koristi za ocenu).
    /// </summary>
    internal static class NtIspostave
    {
        public static string Norm(string s) => string.IsNullOrEmpty(s) ? null : s.Replace(" ", "").ToUpperInvariant();
        public static bool Ispravna(string s) => s != null && Regex.IsMatch(s, @"^[A-Z]{2}[A-Z0-9]{6}$") && (!s.StartsWith("RS") || Regex.IsMatch(s, @"^RS\d{6}$"));

        public static List<NtNadjenaIspostava> Nadji(IEnumerable<NtDokument> dokumenti)
        {
            var rez = new Dictionary<string, NtNadjenaIspostava>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in dokumenti)
                foreach (var kv in d.Ispostave)
                {
                    var s = Norm(kv.Key);
                    if (!Ispravna(s)) continue;
                    var tekst = d.Nacin == "TEKST" || d.Vrsta == NtVrsta.Mail;
                    var izv = d.Vrsta + (s == Norm(d.OdredisnaIspostava) ? " odredišna" : s == Norm(d.PolaznaIspostava) ? " polazna" : s == Norm(d.IzlaznaIspostava) ? " izlazna" : "");
                    if (!rez.TryGetValue(s, out var n)) rez[s] = n = new NtNadjenaIspostava { Sifra = s, Izvor = izv, Dokument = d };
                    n.Mesta++;
                    if (tekst && !n.Potvrdjena) { n.Potvrdjena = true; n.Izvor = izv; n.Dokument = d; }
                    if (string.IsNullOrEmpty(n.Naziv) && !string.IsNullOrWhiteSpace(kv.Value)) n.Naziv = kv.Value.Trim();
                }
            foreach (var n in rez.Values) if (n.Mesta >= 2) n.Potvrdjena = true;
            return rez.Values.OrderBy(x => x.Sifra, StringComparer.Ordinal).ToList();
        }

        public static NtIspostavaAkcija Akcija(NtNadjenaIspostava n, NtPostojecaIspostava p)
        {
            if (!n.Potvrdjena) return NtIspostavaAkcija.Nista;              // OCR šifra sa jednog mesta – ne upisuje se
            if (p == null) return NtIspostavaAkcija.Nova;
            var naziv = (n.Naziv ?? "").Trim();
            if (p.Stanje == "NOVO" && !p.RucnoIzmenjeno && string.IsNullOrEmpty(p.Naziv) && naziv.Length > 0) return NtIspostavaAkcija.Naziv;
            if ((p.Stanje != "NOVO" || p.RucnoIzmenjeno) && naziv.Length > 0 && !string.Equals(p.Naziv ?? "", naziv, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(p.NazivPredlog))
                return NtIspostavaAkcija.Predlog;
            return NtIspostavaAkcija.SamoVreme;
        }
    }
}
