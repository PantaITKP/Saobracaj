using System;
using System.IO;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// Jedini koren ulaza testova (čišćenje 24.12.2026, G4): promenljiva CIMPROVERA_TESTIRANJE, podrazumevano share servera.
    /// Izlazi testova se ne pišu ovde, nego u C:\CimProvera_rad.
    /// </summary>
    internal static class Putanje
    {
        internal static string Koren => Promenljiva("CIMPROVERA_TESTIRANJE", @"S:\Agenti\CimProvera\Testiranje");
        /// <summary>Originali mailova: arhiva\INBOX\&lt;UID&gt;.eml (samo čitanje).</summary>
        internal static string Arhiva => Promenljiva("CIMPROVERA_ARHIVA", @"S:\Agenti\CimProvera\arhiva\INBOX");

        internal static string U(string relativno) => Path.Combine(Koren, relativno);
        internal static string Eml(int uid) => Path.Combine(Arhiva, uid + ".eml");

        private static string Promenljiva(string ime, string podrazumevano) =>
            Environment.GetEnvironmentVariable(ime) is string v && v.Trim().Length > 0 ? v.Trim() : podrazumevano;
    }
}
