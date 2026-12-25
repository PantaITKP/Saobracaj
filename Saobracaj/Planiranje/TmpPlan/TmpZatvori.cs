using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal enum KolosekTelegrama { NijeZatvor, UStanici, Nepoznat, Levi, Desni, Ceo }

    // Telegrami o zatvoru po deonici i smeru vožnje: ceo zatvor i zatvoren kolosek mog pravca zaustavljaju voz, a zatvoren kolosek
    // suprotnog pravca samo produžava vožnju. Koloseci u stanici i skretnice su samo upozorenje.
    internal sealed class TmpZatvori
    {
        internal sealed class NaVezi
        {
            internal List<TelegramOP> Zatvara = new List<TelegramOP>(), Dodaje = new List<TelegramOP>();
        }

        private readonly PlanKontekst k;
        private readonly TmpParametri p;
        private readonly Dictionary<ValueTuple<int, int>, NaVezi> poVezi = new Dictionary<ValueTuple<int, int>, NaVezi>();
        // Telegrami o kolosecima stanice i skretnicama, po stanici.
        internal readonly Dictionary<int, List<TelegramOP>> UStanici = new Dictionary<int, List<TelegramOP>>();
        private readonly ILookup<int, VezaMreze> vezePruge;

        internal TmpZatvori(PlanKontekst kontekst, TmpParametri parametri)
        {
            k = kontekst;
            p = parametri;
            vezePruge = k.Veze.Where(v => v.PrugaID.HasValue).ToLookup(v => v.PrugaID.Value);
            foreach (TelegramOP t in k.Telegrami)
            {
                KolosekTelegrama kol = Kolosek(t);
                if (kol == KolosekTelegrama.NijeZatvor) continue;
                if (kol == KolosekTelegrama.UStanici)
                {
                    foreach (int s in new[] { t.OdID, t.DoID }.Where(q => q.HasValue).Select(q => q.Value).Distinct()) Dodaj(UStanici, s, t);
                    continue;
                }
                foreach (VezaMreze v in k.Veze.Where(q => Pokriva(t, q, kol)))
                    foreach (int od in new[] { v.A, v.B })
                    {
                        NaVezi n;
                        var kljuc = ValueTuple.Create(v.ID, od);
                        if (!poVezi.TryGetValue(kljuc, out n)) poVezi[kljuc] = n = new NaVezi();
                        (Zaustavlja(v, od, kol) ? n.Zatvara : n.Dodaje).Add(t);
                    }
            }
        }

        private static void Dodaj(Dictionary<int, List<TelegramOP>> d, int kljuc, TelegramOP t)
        {
            List<TelegramOP> l;
            if (!d.TryGetValue(kljuc, out l)) d[kljuc] = l = new List<TelegramOP>();
            l.Add(t);
        }

        internal static KolosekTelegrama Kolosek(TelegramOP t)
        {
            string x = (t.Kolosek ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            bool stanica = t.OdID.HasValue && t.OdID == t.DoID, zatvor = Ruta.JeZatvor(t);
            // Bez koloseka je zatvor samo kad to piše u vrsti ili napomeni; inače je telegram o nečem drugom (lagana vožnja, najava).
            if (x.Length == 0) return !zatvor && (t.Napomena ?? "").IndexOf("zatvor", StringComparison.OrdinalIgnoreCase) < 0 ? KolosekTelegrama.NijeZatvor : stanica ? KolosekTelegrama.UStanici : KolosekTelegrama.Nepoznat;
            if (x.StartsWith("skr")) return KolosekTelegrama.UStanici;
            bool levi = x.Contains("lev"), desni = x.Contains("desn");
            if ((levi && desni) || x.StartsWith("svi") || x.StartsWith("oba") || x.Contains("prug")) return KolosekTelegrama.Ceo;
            if (stanica) return KolosekTelegrama.UStanici;
            return levi ? KolosekTelegrama.Levi : desni ? KolosekTelegrama.Desni : KolosekTelegrama.Nepoznat;
        }

        private bool Pokriva(TelegramOP t, VezaMreze v, KolosekTelegrama kol)
        {
            // Zatvoreni svi koloseci jedne stanice: kroz nju se ne prolazi.
            if (t.OdID.HasValue && t.OdID == t.DoID) return v.A == t.OdID || v.B == t.OdID;
            return Ruta.Pokriva(k, t, new DeonicaRute { VezaID = v.ID, OdID = v.A, DoID = v.B, PrugaID = v.PrugaID });
        }

        // Dva koloseka: iz registra, a bez podatka sa susednih deonica iste pruge.
        internal bool? Dvokolosecna(VezaMreze v)
        {
            if (v.Dvokolosecna.HasValue || !v.PrugaID.HasValue) return v.Dvokolosecna;
            List<bool> l = vezePruge[v.PrugaID.Value].Where(q => q.Dvokolosecna.HasValue && (q.A == v.A || q.A == v.B || q.B == v.A || q.B == v.B)).Select(q => q.Dvokolosecna.Value).Distinct().ToList();
            return l.Count == 1 ? l[0] : (bool?)null;
        }

        private bool Zaustavlja(VezaMreze v, int od, KolosekTelegrama kol)
        {
            if (kol == KolosekTelegrama.Ceo) return true;
            bool? dva = Dvokolosecna(v);
            if (dva == false) return true;
            KolosekTelegrama? moj = dva == true ? Moj(v, od) : null;
            return moj.HasValue && moj == kol;
        }

        // Kolosek kojim se vozi od date stanice veze; null kad smer rasta stacionaže nije poznat.
        internal KolosekTelegrama? Moj(VezaMreze v, int od)
        {
            if (!v.PrugaID.HasValue) return null;
            int? a = k.RBNaPruzi(v.PrugaID.Value, od), b = k.RBNaPruzi(v.PrugaID.Value, v.A == od ? v.B : v.A);
            if (!a.HasValue || !b.HasValue || a == b) return null;
            return (a < b) == p.DesniKolosekRast ? KolosekTelegrama.Desni : KolosekTelegrama.Levi;
        }

        internal NaVezi Za(DeonicaRute d)
        {
            NaVezi n;
            return poVezi.TryGetValue(ValueTuple.Create(d.VezaID, d.OdID), out n) ? n : null;
        }

        // ---- vreme --------------------------------------------------------------------------------------------------------

        private readonly ConcurrentDictionary<ValueTuple<int, DateTime>, List<Interval>> poDanu = new ConcurrentDictionary<ValueTuple<int, DateTime>, List<Interval>>();

        // Isto što i Ruta.JeAktivan, ali se trajanje zatvora računa jednom po danu (na minut): pretraga pita stotine hiljada puta.
        internal List<Interval> NaDan(TelegramOP t, DateTime dan)
        {
            List<Interval> l;
            var kljuc = ValueTuple.Create(t.ID, dan);
            if (poDanu.TryGetValue(kljuc, out l)) return l;
            l = new List<Interval>();
            for (int m = 0; m < 24 * 60; m++)
            {
                DateTime od = dan.AddMinutes(m), doV = od.AddMinutes(1);
                if (!Ruta.JeAktivan(t, od.AddSeconds(1), od.AddSeconds(59))) continue;
                if (l.Count > 0 && l[l.Count - 1].Do == od) l[l.Count - 1].Do = doV; else l.Add(new Interval { Od = od, Do = doV });
            }
            return poDanu[kljuc] = l;
        }

        internal bool Aktivan(TelegramOP t, DateTime a, DateTime b)
        {
            for (DateTime dan = a.Date; dan <= b; dan = dan.AddDays(1))
                foreach (Interval x in NaDan(t, dan)) if (x.Od < b && x.Do > a) return true;
            return false;
        }

        // Kraj zatvora koji traje u datom periodu; null = važi do daljnjeg.
        internal DateTime? Kraj(TelegramOP t, DateTime a, DateTime b)
        {
            for (DateTime dan = a.Date; dan <= b; dan = dan.AddDays(1))
                foreach (Interval x in NaDan(t, dan))
                {
                    if (x.Od >= b || x.Do <= a) continue;
                    DateTime doV = x.Do;
                    for (int i = 0; i < 3 && doV == doV.Date; i++)
                    {
                        Interval n = NaDan(t, doV).FirstOrDefault(q => q.Od == doV);
                        if (n == null) return doV;
                        doV = n.Do;
                    }
                    return doV == doV.Date ? t.VaziDo : doV;
                }
            return null;
        }

        internal string Deonica(TelegramOP t)
        {
            if (!t.OdID.HasValue || !t.DoID.HasValue) return "cela pruga";
            return t.OdID == t.DoID ? "st. " + k.Naziv(t.OdID.Value) : k.Naziv(t.OdID.Value) + " – " + k.Naziv(t.DoID.Value);
        }

        // „Novi Beograd – Batajnica (telegram 269F, do 14:00)“
        internal string Opis(TelegramOP t, DateTime a, DateTime b) { return Deonica(t) + " (telegram " + (t.Broj ?? "").Trim() + ", " + DoKada(t, a, b) + ")"; }

        internal string DoKada(TelegramOP t, DateTime a, DateTime b)
        {
            DateTime? doV = Kraj(t, a, b);
            return !doV.HasValue ? "do daljnjeg" : "do " + doV.Value.ToString(doV.Value.Date == a.Date ? "HH:mm" : "dd.MM. HH:mm");
        }

        internal static string Naziv(KolosekTelegrama kol, string upisano)
        {
            switch (kol)
            {
                case KolosekTelegrama.Levi: return "zatvoren levi kolosek";
                case KolosekTelegrama.Desni: return "zatvoren desni kolosek";
                case KolosekTelegrama.Ceo: return "zatvorena pruga";
                case KolosekTelegrama.UStanici: return "zatvoreno u stanici: " + (Regex.IsMatch(upisano ?? "", @"^\s*\d") ? "kolosek " : "") + (upisano ?? "").Trim().TrimEnd('.');
                default: return "zatvoren jedan kolosek";
            }
        }

        // Zatvorene deonice u periodu, za mapu i traku sa novim telegramima.
        internal sealed class ZatvorenaVeza
        {
            internal int VezaID;
            internal bool Ceo;
            internal TelegramOP Telegram;
            internal string Opis;
        }

        internal List<ZatvorenaVeza> UPeriodu(DateTime od, DateTime doV)
        {
            var l = new List<ZatvorenaVeza>();
            foreach (var g in poVezi.GroupBy(q => q.Key.Item1))
                foreach (TelegramOP t in g.SelectMany(q => q.Value.Zatvara.Concat(q.Value.Dodaje)).Distinct().Where(q => Aktivan(q, od, doV)))
                    l.Add(new ZatvorenaVeza { VezaID = g.Key, Telegram = t, Ceo = g.All(q => q.Value.Zatvara.Contains(t)), Opis = Naziv(Kolosek(t), t.Kolosek) + ": " + Opis(t, od, doV) });
            return l;
        }
    }
}
