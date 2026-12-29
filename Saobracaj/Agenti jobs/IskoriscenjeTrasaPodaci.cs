using System;
using System.Collections.Generic;
using System.Data;

namespace Saobracaj.Agenti_jobs
{
    internal static class IskoriscenjeTrasaPodaci
    {
        // OperativniPlanPokretanja ostaje bez nove kolone: oznaka IŽS je na vozu koji pokazuje na pokretanje.
        private const string IzsVoz = "EXISTS(SELECT 1 FROM dbo.OperativniPlanVozovi v WHERE v.PokretanjeID=p.ID AND v.IsIZS=1)";

        internal static DataTable Ucitaj(DateTime od, DateTime doIskljucivo)
        {
            using (var connection = Db.Open())
                return Db.Table(connection, null, @"
SELECT ID,BrojTrase,adHoc," + (DispSema.Ima(connection, null) ? "CAST(CASE WHEN " + IzsVoz + " THEN 1 ELSE 0 END AS bit)" : "CAST(0 AS bit)") + @" AS IsIZS,VremePokretanja,Cena
FROM dbo.OperativniPlanPokretanja p
WHERE VremePokretanja>=@od AND VremePokretanja<@do
ORDER BY VremePokretanja,BrojTrase,ID",
                    "@od", od.Date, "@do", doIskljucivo);
        }

        internal static DataTable UcitajInfrastrukturu(DateTime od, DateTime doIskljucivo, DataTable pokretanja)
        {
            using (var c = Db.Open())
            {
                var features = Db.Table(c, null, @"SELECT
CASE WHEN OBJECT_ID('dbo.OperativniPlanRNRealizacija','U') IS NULL THEN 0 ELSE 1 END AS ImaRN,
CASE WHEN COL_LENGTH('dbo.RadniNalogLokNaTrasi','RBTrase') IS NULL THEN 0 ELSE 1 END AS ImaRB,
CASE WHEN COL_LENGTH('dbo.OperativniPlanVozovi','RootTrainID') IS NULL THEN 0 ELSE 1 END AS ImaLanac").Rows[0];
                bool imaRN = Convert.ToInt32(features["ImaRN"]) == 1;
                bool imaRB = Convert.ToInt32(features["ImaRB"]) == 1;
                bool imaLanac = Convert.ToInt32(features["ImaLanac"]) == 1;
                string cilj = imaLanac ? "CASE WHEN Dissolved=1 THEN DissolveStation ELSE [To] END AS [To]" : "[To]";
                string kraj = imaLanac ? "CASE WHEN Dissolved=1 THEN DissolvedAtLocal ELSE CompletedAtLocal END AS CompletedAtLocal" : "CompletedAtLocal";
                var vozovi = Db.Table(c, null, "SELECT " + (imaLanac ? "RootTrainID," : "CAST(NULL AS bigint) AS RootTrainID,") + "ID,Train,OriginalTrain,[From]," + cilj + ",LocomotiveNumber,StartedAtLocal," + kraj + @",PokretanjeID FROM dbo.OperativniPlanVozovi
WHERE Started=1 AND StartedAtLocal>=@od AND StartedAtLocal<@do ORDER BY StartedAtLocal,ID",
                    "@od", od, "@do", doIskljucivo);
                var realizacije = new DataTable();
                if (imaRN)
                    realizacije = Db.Table(c, null, @"SELECT p.*,RTRIM(s1.Opis) AS StanicaOdNaziv,RTRIM(s2.Opis) AS StanicaDoNaziv,
" + (imaRB ? LokomotiveSql("p.IDRadnogNaloga", "p.IDTrase", "AND l.RBTrase=p.RB") : "CAST(N'' AS nvarchar(max))") + @" AS Lokomotive
FROM dbo.OperativniPlanRNRealizacija p
LEFT JOIN dbo.stanice s1 ON s1.ID=p.StanicaOd LEFT JOIN dbo.stanice s2 ON s2.ID=p.StanicaDo
WHERE p.Polazak>=@od AND p.Polazak<@do ORDER BY p.Polazak,p.PrevozID,p.ID",
                        "@od", od, "@do", doIskljucivo);
                // Stari RN se prikazuju odvojeno, bez pogadjanja identiteta voznje po broju/danu.
                var istorija = Db.Table(c, null, @"SELECT r.IDRadnogNaloga,r.RB,r.DatumPolaskaReal,r.DatumDolaskaReal,
RTRIM(t.Voz) AS BrojVoza,RTRIM(s1.Opis) AS StanicaOdNaziv,RTRIM(s2.Opis) AS StanicaDoNaziv,
" + LokomotiveSql("r.IDRadnogNaloga", "r.IDTrase", imaRB ? "AND (l.RBTrase=r.RB OR l.RBTrase IS NULL)" : "") + @" AS Lokomotive
FROM dbo.RadniNalogTrase r LEFT JOIN dbo.Trase t ON t.ID=r.IDTrase
LEFT JOIN dbo.stanice s1 ON s1.ID=r.StanicaOd LEFT JOIN dbo.stanice s2 ON s2.ID=r.StanicaDo
WHERE ((r.DatumPolaskaReal>=@od AND r.DatumPolaskaReal<@do)
OR ((r.DatumPolaskaReal IS NULL OR r.DatumPolaskaReal<'19000102')
AND r.DatumDolaskaReal>=@od AND r.DatumDolaskaReal<@do))
" + (imaRN ? @"AND NOT EXISTS(SELECT 1 FROM dbo.OperativniPlanRNRealizacija p
WHERE p.IDRadnogNaloga=r.IDRadnogNaloga AND p.RB=r.RB)" : "") + @"
ORDER BY r.DatumPolaskaReal,r.IDRadnogNaloga,r.RB", "@od", od, "@do", doIskljucivo);
                return IskoriscenjeInfrastruktura.Slozi(pokretanja, vozovi, realizacije, istorija);
            }
        }
        private static string LokomotiveSql(string nalog, string trasa, string uslovRB)
        {
            // Argumenti su iskljucivo konstante iz upita iznad, nikada unos korisnika.
            return @"STUFF((SELECT DISTINCT N'; ' + RTRIM(l.SMSifra)
FROM dbo.RadniNalogLokNaTrasi l WHERE l.IDRadnogNaloga=" + nalog + " AND l.IDTrase=" + trasa + " " + uslovRB + @"
FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,2,N'')";
        }

        internal static void SacuvajCenu(List<CenaPokretanja> pokretanja, decimal? cena)
        {
            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                try
                {
                    string rucna = DispSema.Ima(connection, transaction) ? "(p.adHoc=1 OR " + IzsVoz + ")" : "p.adHoc=1";
                    foreach (var item in pokretanja)
                    {
                        using (var command = Db.Command(connection, transaction, @"
UPDATE p SET Cena=@cena FROM dbo.OperativniPlanPokretanja p
WHERE p.ID=@id AND " + rucna + @" AND
((p.Cena=@stara) OR (p.Cena IS NULL AND @stara IS NULL))",
                            "@cena", cena, "@id", item.ID, "@stara", item.StaraCena))
                        {
                            if (command.ExecuteNonQuery() != 1)
                                throw new DBConcurrencyException(
                                    "Neko pokretanje je obrisano ili mu je cena promenjena na drugom računaru. Nijedna cena iz grupe nije sačuvana. Ponovo učitajte period.");
                        }
                    }
                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
        }
    }
}
