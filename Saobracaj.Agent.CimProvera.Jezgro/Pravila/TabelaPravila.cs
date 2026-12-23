using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.8.0 (C1, S8): tabela pravila kao podatak – jedan izvor za težinu, primaoca (pošiljalac / interno), ponašanje pre overe, KP list,
    /// nečitljiv sken i skupove pravila koji su do 3.7.0 bili u kodu (SamoKp, UvekVazi, ZavisiOdVrste, SamoCim).
    /// Fajl: pravila\tabela_pravila.csv (pored cim_validation_rules.json). Test V380C proverava tabelu prema JSON-u i odlukama korisnika.
    /// </summary>
    internal static class TabelaPravila
    {
        internal sealed class Red
        {
            public string Id, Tezina, Primalac, PreOvere, KpList, Sken, Napomena;
            public bool SamoKp, UvekVazi, ZavisiOdVrste, SamoCim;
        }

        internal static string Fajl = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "pravila", "tabela_pravila.csv");

        private static Dictionary<string, Red> redovi;
        private static readonly object zakljucavanje = new object();

        internal static Dictionary<string, Red> Redovi
        {
            get
            {
                lock (zakljucavanje) return redovi ?? (redovi = Ucitaj(Fajl));
            }
        }

        internal static Dictionary<string, Red> Ucitaj(string fajl)
        {
            if (!File.Exists(fajl)) throw new FileNotFoundException("Tabela pravila nije nađena (v3.8.0 C1): " + fajl, fajl);
            var rez = new Dictionary<string, Red>(StringComparer.OrdinalIgnoreCase);
            var linije = File.ReadAllLines(fajl);
            var zag = linije[0].Split(';').Select(x => x.Trim().ToLowerInvariant()).ToList();
            int K(string ime) { var i = zag.IndexOf(ime); if (i < 0) throw new InvalidDataException("Tabela pravila: nema kolone " + ime); return i; }
            int id = K("id"), tz = K("tezina"), pr = K("primalac"), po = K("pre_overe"), kp = K("kp_list"), sk = K("sken"),
                skp = K("samo_kp"), uv = K("uvek_vazi"), zv = K("zavisi_od_vrste"), sc = K("samo_cim"), np = K("napomena");
            foreach (var l in linije.Skip(1).Where(x => x.Trim().Length > 0))
            {
                var c = l.Split(';');
                string V(int i) => i < c.Length ? c[i].Trim() : "";
                bool B(int i) => V(i) == "da";
                rez[V(id)] = new Red
                {
                    Id = V(id), Tezina = V(tz), Primalac = V(pr), PreOvere = V(po), KpList = V(kp), Sken = V(sk), Napomena = V(np),
                    SamoKp = B(skp), UvekVazi = B(uv), ZavisiOdVrste = B(zv), SamoCim = B(sc),
                };
            }
            return rez;
        }

        internal static HashSet<string> Skup(Func<Red, bool> uslov) =>
            new HashSet<string>(Redovi.Values.Where(uslov).Select(r => r.Id), StringComparer.OrdinalIgnoreCase);

        /// <summary>Pravilo čiji nalaz nikad ne ide pošiljaocu (primalac = interno).</summary>
        internal static bool SamoInterno(string id) => id != null && Redovi.TryGetValue(id, out var r) && r.Primalac == "interno";
    }
}
