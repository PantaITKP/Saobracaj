using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;

namespace Saobracaj.Dokumenta
{
    // Radnik čekiran na formi Pregled učinka; radno mesto iz Delavci.DeSifDelMes (DelovnaMesta).
    internal sealed class UcinakRadnik
    {
        public int Sifra;
        public string Ime;
        public string RadnoMesto;
    }

    // Podaci za gantogram i dashboard učinka: smene (Aktivnosti) čekiranih radnika u periodu sa stavkama, jedan red po stavci.
    // Smena bez stavki daje jedan red bez aktivnosti. Period i iznos stavke kao na formi (početak smene u periodu, IznosStavke). Samo čitanje.
    internal static class UcinakPodaci
    {
        private static string Veza
        {
            get { return global::Saobracaj.Properties.Settings.Default.Perftech_BeogradConnectionString; }
        }

        internal static DataTable Ucitaj(IList<UcinakRadnik> radnici, DateTime od, DateTime doVremena)
        {
            var tabela = new DataTable();
            if (radnici.Count == 0) return tabela;
            using (var veza = new SqlConnection(Veza))
            using (var komanda = new SqlCommand { Connection = veza })
            {
                var imena = new List<string>();
                for (int i = 0; i < radnici.Count; i++)
                {
                    imena.Add("@z" + i);
                    komanda.Parameters.Add("@z" + i, SqlDbType.Int).Value = radnici[i].Sifra;
                }
                komanda.Parameters.Add("@od", SqlDbType.DateTime).Value = od;
                komanda.Parameters.Add("@do", SqlDbType.DateTime).Value = doVremena;
                komanda.CommandText =
                    "SELECT a.ID AS SmenaID, a.Zaposleni, a.VremeOd, a.VremeDo, a.Ukupno AS SatiSmene, a.Opis, " +
                    "s.ID AS StavkaID, v.Naziv AS Aktivnost, CAST(CASE WHEN v.ObracunPoSatu = 1 THEN 1 ELSE 0 END AS bit) AS PoSatu, " +
                    "s.Sati, s.BrojVagona, s.Koeficijent, v.Cena, v.FisnaCena, " +
                    "CASE WHEN s.ID IS NULL THEN 0 ELSE " + frmPregledUcinka.IznosStavke + " END AS Iznos, s.Napomena " +
                    "FROM Aktivnosti a " +
                    "LEFT JOIN AktivnostiStavke s ON s.IDNadredjena = a.ID " +
                    "LEFT JOIN VrstaAktivnosti v ON v.ID = s.VrstaAktivnostiID " +
                    "WHERE a.Zaposleni IN (" + string.Join(", ", imena) + ") AND a.VremeOd >= @od AND a.VremeOd <= @do " +
                    "ORDER BY a.Zaposleni, a.VremeOd, s.ID";
                using (var adapter = new SqlDataAdapter(komanda))
                    adapter.Fill(tabela);
            }
            return tabela;
        }

        internal static decimal Broj(DataRow r, string kolona)
        {
            return r.IsNull(kolona) ? 0m : Convert.ToDecimal(r[kolona]);
        }

        internal static string Tekst(DataRow r, string kolona)
        {
            return r.IsNull(kolona) ? "" : Convert.ToString(r[kolona]).Trim();
        }

        // Šifra → radnik, za imena i radna mesta u prikazima.
        internal static Dictionary<int, UcinakRadnik> PoSifri(IEnumerable<UcinakRadnik> radnici)
        {
            return radnici.GroupBy(r => r.Sifra).ToDictionary(g => g.Key, g => g.First());
        }
    }
}
