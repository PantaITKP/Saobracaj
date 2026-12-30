using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Jedan red u danu osobe.
    internal sealed class StavkaDana
    {
        internal DateTime Od, Do;
        internal string Sta;
        internal int? ZadatakRB, VoznjaRB;
        internal bool Put, Ceka, Upozorenje;
    }

    // Jedna smena: od polaska iz OJ do povratka.
    internal sealed class DanOsobe
    {
        internal List<StavkaDana> Stavke = new List<StavkaDana>();
        internal DateTime Od { get { return Stavke[0].Od; } }
        internal DateTime Do { get { return Stavke.Max(s => s.Do); } }
        internal double Sati { get { return (Do - Od).TotalHours; } }
    }

    // Prevoz osoblja za tabelu, tekst i gantogram (dorada v4, odeljak 6), bez ekrana.
    internal static class TmpPrikazPrevoza
    {
        private const double NovaSmenaH = 8;

        internal static string Ime(VoznjaAuta v, int? sifra)
        {
            PutnikVoznje p = v.Putnici.FirstOrDefault(q => q.DeSifra == sifra);
            return p == null ? "" : p.Osoba;
        }

        internal static string Vozaci(VoznjaAuta v) { return string.Join(", ", v.Mesta.Where(m => m.VozacID.HasValue).Select(m => m.VozacID.Value).Distinct().Select(x => Ime(v, x))); }

        internal static string Putnici(VoznjaAuta v) { return string.Join(", ", v.Putnici.Where(p => v.Mesta.All(m => m.VozacID != p.DeSifra)).Select(p => p.Osoba).Distinct()); }

        // Ko izlazi i ulazi u usputnoj stanici.
        internal static string Izmene(VoznjaAuta v, int i)
        {
            string izlazi = string.Join(", ", v.Putnici.Where(p => p.DoRB == i + 1).Select(p => p.Osoba)), ulazi = string.Join(", ", v.Putnici.Where(p => p.OdRB == i + 1).Select(p => p.Osoba));
            return string.Join(", ", new[] { izlazi.Length > 0 ? "izlazi " + izlazi : null, ulazi.Length > 0 ? "ulazi " + ulazi : null }.Where(x => x != null));
        }

        internal static string Preko(VoznjaAuta v, Func<int, string> naziv)
        {
            return string.Join("; ", Enumerable.Range(1, Math.Max(0, v.Mesta.Count - 2)).Select(i => { string x = Izmene(v, i); return naziv(v.Mesta[i].StanicaID) + " " + v.Mesta[i].Dolazak.ToString("HH:mm") + (x.Length > 0 ? " (" + x + ")" : ""); }));
        }

        internal static string Svrha(PlanTmp p, VoznjaAuta v)
        {
            List<string> s = p.Putovanja.Where(q => q.VoznjaRB == v.RB).Select(q => q.Svrha).ToList();
            bool dolazak = s.Contains(SvrhaPuta.Dolazak), prelaz = s.Contains(SvrhaPuta.Prelaz), povratak = s.Contains(SvrhaPuta.Povratak);
            var d = new List<string>();
            if (dolazak) d.Add("dolazak");
            if (prelaz) d.Add("prelaz na drugu lokomotivu");
            if (povratak) d.Add("povratak");
            return d.Count == 0 ? "vraćanje auta" : d.Count == 1 ? d[0] : string.Join(", ", d.Take(d.Count - 1)) + " i " + d[d.Count - 1];
        }

        internal static string Ostaje(PlanTmp p, VoznjaAuta v, Func<int, string> naziv)
        {
            // Ako isti automobil odmah vozi dalje, i dalje je tu ostavljen do te vožnje.
            VoznjaAuta n = Sledeca(p, v);
            return naziv(v.DoID) + (n == null ? "" : " do " + n.Polazak.ToString("dd.MM. HH:mm"));
        }

        private static bool Isti(VoznjaAuta a, VoznjaAuta b) { return a.VoziloID == b.VoziloID && a.VlasnikID == b.VlasnikID; }

        private static VoznjaAuta Sledeca(PlanTmp p, VoznjaAuta v) { return p.Voznje.Where(q => q != v && Isti(q, v) && q.Polazak >= v.Dolazak).OrderBy(q => q.Polazak).FirstOrDefault(); }

        internal static VoznjaAuta Voznja(PlanTmp p, int? rb) { return rb.HasValue ? p.Voznje.FirstOrDefault(v => v.RB == rb.Value) : null; }

        internal static DateTime Kraj(PlanTmp p, MestoOsoblja m)
        {
            ZadatakPlana z = p.Zadatak(m.ZadatakRB);
            return m.LokomotivaID.HasValue && z != null && z.Dolazak < m.Do ? z.Dolazak : m.Do;
        }

        // „autom BG-1620-RV“, „našim vozom (lok. 185-681)“; prazno kad je čovek već tu.
        internal static string Cime(PlanTmp p, PutovanjeOsobe x)
        {
            switch (x.Nacin)
            {
                case NacinPuta.Tu: return "";
                case NacinPuta.Voz: { LokomotivaPlana l = x.LokomotivaID.HasValue ? p.Lok(x.LokomotivaID.Value) : null; return "našim vozom" + (l == null ? "" : " (lok. " + l.OznakaTekst + ")"); }
                case NacinPuta.Svoj: return "svojim autom (predlog)";
                case NacinPuta.Nema: return "BEZ PREVOZA";
                default: { VoznjaAuta v = Voznja(p, x.VoznjaRB); return "autom" + (v == null ? "" : " " + v.Oznaka); }
            }
        }

        // Drugi deo puta sa presedanjem (dorada v7): ista osoba i svrha, nastavlja iz stanice do koje je stigla, a između ne radi.
        private const double NastavakMaxH = 3;
        private static bool Nastavlja(PlanTmp p, PutovanjeOsobe a, PutovanjeOsobe b)
        {
            return a != b && a.DeSifra == b.DeSifra && a.Svrha == b.Svrha && a.Svrha != SvrhaPuta.Vozi && a.DoID == b.OdID && a.OdID != a.DoID && b.OdID != b.DoID && Vozi(a) && Vozi(b) && b.Polazak >= a.Dolazak.AddMinutes(-1) && (b.Polazak - a.Dolazak).TotalHours <= NastavakMaxH
                && !p.Osoblje.Any(m => m.DeSifra == a.DeSifra && !m.Nedostaje && m.Od >= a.Dolazak.AddMinutes(-1) && m.Od < b.Polazak.AddMinutes(1));
        }

        private static bool Vozi(PutovanjeOsobe x) { return x.Nacin != NacinPuta.Nema && x.Nacin != NacinPuta.Tu; }

        internal static PutovanjeOsobe Nastavak(PlanTmp p, PutovanjeOsobe x) { return p.Putovanja.Where(q => Nastavlja(p, x, q)).OrderBy(q => q.Polazak).FirstOrDefault(); }

        internal static PutovanjeOsobe Prethodno(PlanTmp p, PutovanjeOsobe x) { return p.Putovanja.Where(q => Nastavlja(p, q, x)).OrderByDescending(q => q.Dolazak).FirstOrDefault(); }

        // „autom BG-1620-RV do Novog Sada, dalje autom BG-1744-AB“
        internal static string CimeSve(PlanTmp p, PutovanjeOsobe x, Func<int, string> genitiv)
        {
            PutovanjeOsobe a = Prethodno(p, x) ?? x, b = Nastavak(p, a);
            return Cime(p, a) + (b == null ? "" : " do " + genitiv(a.DoID) + ", dalje " + Cime(p, b));
        }

        // Razlog zašto nema prevoza, bez ponavljanja „nema povratka iz st. X“.
        internal static string Razlog(PutovanjeOsobe x)
        {
            string s = x.Nacin == NacinPuta.Nema ? x.Napomena ?? "" : "";
            int i = s.StartsWith("nema ") ? s.IndexOf(": ") : -1;
            return i < 0 ? s : s.Substring(i + 2);
        }

        private static string Relacija(int od, int doS, Func<int, string> naziv) { return naziv(od) + (od == doS ? "" : " – " + naziv(doS)); }

        // Ceo rad i put jedne osobe, po smenama; rupe između su čekanje.
        internal static List<DanOsobe> Dan(PlanTmp p, int sifra, Func<int, string> naziv)
        {
            var l = new List<StavkaDana>();
            var kraj = new Dictionary<StavkaDana, int>();
            foreach (PutovanjeOsobe x in p.Putovanja.Where(q => q.DeSifra == sifra && q.Nacin != NacinPuta.Tu))
            {
                string cime = Cime(p, x);
                bool nema = x.Nacin == NacinPuta.Nema;
                var s = new StavkaDana { Od = x.Polazak, Do = x.Dolazak, Put = true, Upozorenje = nema, ZadatakRB = x.ZadatakRB, VoznjaRB = x.VoznjaRB,
                    Sta = (x.Svrha == SvrhaPuta.Dolazak ? "dolazak " : x.Svrha == SvrhaPuta.Prelaz ? "prelaz " : x.Svrha == SvrhaPuta.Povratak ? "povratak " : "vozi kolege ") + Relacija(x.OdID, x.DoID, naziv) + ", " + (nema ? "NEMA PREVOZA" + (Razlog(x).Length == 0 ? "" : ": " + Razlog(x)) : x.Nacin == NacinPuta.Auto ? "službenim " + cime : cime)
                        + (x.Nacin == NacinPuta.Kolega ? ", vozi kolega" : "") + (nema || string.IsNullOrEmpty(x.Napomena) ? "" : " (" + x.Napomena + ")") };
                l.Add(s);
                kraj[s] = nema ? x.OdID : x.DoID;
            }
            foreach (MestoOsoblja m in p.Osoblje.Where(q => q.DeSifra == sifra && !q.Nedostaje))
            {
                ZadatakPlana z = p.Zadatak(m.ZadatakRB);
                LokomotivaPlana lok = m.LokomotivaID.HasValue ? p.Lok(m.LokomotivaID.Value) : z != null && z.Vucna.HasValue ? p.Lok(z.Vucna.Value) : null;
                var s = new StavkaDana { Od = m.Od, Do = Kraj(p, m), ZadatakRB = m.ZadatakRB,
                    Sta = MestoOsoblja.NazivUloge(m.Uloga) + (lok == null ? "" : ", lok. " + lok.Oznaka) + ": " + (z == null ? "" : VrstaZadatka.Naziv(z.Vrsta).ToLowerInvariant() + " ") + Relacija(m.StanicaOdID, m.StanicaDoID, naziv)
                        + (z == null || z.Poslovi.Count == 0 ? "" : ", posao " + string.Join(", ", z.Poslovi.Select(j => j.Kljuc))) };
                l.Add(s);
                kraj[s] = m.StanicaDoID;
            }
            var r = new List<DanOsobe>();
            DanOsobe o = null;
            DateTime doV = DateTime.MinValue;
            StavkaDana pre = null;
            foreach (StavkaDana s in l.OrderBy(q => q.Od).ThenBy(q => q.Do).ThenBy(q => q.Put ? 1 : 0))
            {
                if (o == null || (s.Od - doV).TotalHours >= NovaSmenaH) { r.Add(o = new DanOsobe()); doV = s.Od; pre = null; }
                if (pre != null && (s.Od - doV).TotalMinutes >= 1)
                    o.Stavke.Add(new StavkaDana { Od = doV, Do = s.Od, Ceka = true, Sta = (pre.Put && !s.Put ? "preuzimanje i čekanje" : !pre.Put && s.Put ? "predaja i čekanje" : "čekanje") + " u st. " + naziv(kraj[pre]) });
                o.Stavke.Add(s);
                if (s.Do >= doV) { doV = s.Do; pre = s; }
            }
            return r;
        }
    }
}
