/* =====================================================================
   OP_004_Provera.sql
   Provera posle punjenja. Ništa ne menja, samo čita.
   Svaki upit ima naslov u prvoj koloni; prazan rezultat znači "u redu".
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
GO

-- 1. Broj redova: izvor prema OP tabeli
SELECT N'1. Brojevi' AS Provera, x.Tabela, x.Izvor, x.OP
FROM (
    SELECT N'Stanice' AS Tabela, (SELECT COUNT(*) FROM dbo.stanice) AS Izvor, (SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE IzvorniID IS NOT NULL) AS OP
    UNION ALL SELECT N'Lokomotive (Mesta.Lokomotiva=1)', (SELECT COUNT(*) FROM dbo.Mesta WHERE Lokomotiva = 1), (SELECT COUNT(*) FROM planiranje.OP_Lokomotive WHERE IzvorniSmSifra IS NOT NULL)
    UNION ALL SELECT N'Pruge', (SELECT COUNT(*) FROM dbo.Pruga), (SELECT COUNT(*) FROM planiranje.OP_Pruga WHERE IzvorniID IS NOT NULL)
    UNION ALL SELECT N'Trase (OperativniPlanTrasa)', (SELECT COUNT(*) FROM dbo.OperativniPlanTrasa), (SELECT COUNT(*) FROM planiranje.OP_Trase WHERE IzvorniRouteID IS NOT NULL)
    UNION ALL SELECT N'Osoblje u planiranju (OP_OsobljePlan, Aktivan = 1)', NULL, (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE Aktivan = 1)
    UNION ALL SELECT N'Mesta na pruzi (OP)', NULL, (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto)
    UNION ALL SELECT N'Veze mreže (OP)', NULL, (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza)
) x;

-- 2. Lokomotive bez serije (serija se dodeljuje u formi Lokomotive)
SELECT N'2. Lokomotiva bez serije' AS Provera, ID, Broj, Naziv FROM planiranje.OP_Lokomotive WHERE SerijaID IS NULL ORDER BY Broj;

-- 3. Serije bez vrste vuče
SELECT N'3. Serija bez vrste vuče' AS Provera, ID, Oznaka, Opis FROM planiranje.OP_SerijeLokomotiva WHERE VrstaVuce IS NULL;

-- 4. Trase sa greškom (nepoznata stanica, nema vremena)
SELECT N'4. Trasa sa greškom' AS Provera, t.ID, v.Naziv AS Verzija, t.BrojVoza, t.PocetnaNaziv, t.KrajnjaNaziv, t.Greska
FROM planiranje.OP_Trase t JOIN planiranje.OP_TraseVerzija v ON v.ID = t.VerzijaID
WHERE t.Greska IS NOT NULL AND v.Status = N'VAZECA'
ORDER BY t.BrojVoza;

-- 5. Nazivi stanica iz trasa koji nisu prepoznati (za ručno povezivanje)
SELECT N'5. Nepoznat naziv stanice u trasama' AS Provera, x.Naziv, COUNT(*) AS BrojTrasa
FROM (
    SELECT PocetnaNaziv AS Naziv FROM planiranje.OP_Trase WHERE PocetnaStanicaID IS NULL
    UNION ALL SELECT KrajnjaNaziv FROM planiranje.OP_Trase WHERE KrajnjaStanicaID IS NULL
) x GROUP BY x.Naziv ORDER BY COUNT(*) DESC;

-- 6. Duplikati trasa u važećoj verziji (isti broj voza i relacija)
SELECT N'6. Duplikat trase' AS Provera, t.VerzijaID, t.BrojVoza, t.PocetnaNaziv, t.KrajnjaNaziv, COUNT(*) AS Broj
FROM planiranje.OP_Trase t JOIN planiranje.OP_TraseVerzija v ON v.ID = t.VerzijaID AND v.Status = N'VAZECA'
GROUP BY t.VerzijaID, t.BrojVoza, t.PocetnaNaziv, t.KrajnjaNaziv HAVING COUNT(*) > 1;

-- 7. Više važećih verzija za istu godinu (ne bi smelo, štiti indeks)
SELECT N'7. Više važećih verzija' AS Provera, Godina, COUNT(*) FROM planiranje.OP_TraseVerzija WHERE Status = N'VAZECA' GROUP BY Godina HAVING COUNT(*) > 1;

-- 8. Mesta na pruzi bez stanice
SELECT N'8. Mesto na pruzi bez stanice' AS Provera, p.Naziv AS Pruga, pm.RB, pm.Naziv
FROM planiranje.OP_PrugaMesto pm JOIN planiranje.OP_Pruga p ON p.ID = pm.PrugaID
WHERE pm.StanicaID IS NULL ORDER BY p.Naziv, pm.RB;

-- 9. Stanice bez UIC šifre koje se nalaze na nekoj pruzi
SELECT DISTINCT N'9. Stanica na pruzi bez UIC' AS Provera, s.ID, s.Naziv
FROM planiranje.OP_Stanice s JOIN planiranje.OP_PrugaMesto pm ON pm.StanicaID = s.ID
WHERE s.UIC IS NULL ORDER BY s.Naziv;

-- 10. UIC šifra koja se ponavlja (moguća greška u Kod -> UIC)
SELECT N'10. Ponovljen UIC' AS Provera, s.UIC, COUNT(*) AS Broj,
       STUFF((SELECT N', ' + x.Naziv FROM planiranje.OP_Stanice x WHERE x.UIC = s.UIC FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS Stanice
FROM planiranje.OP_Stanice s WHERE s.UIC IS NOT NULL GROUP BY s.UIC HAVING COUNT(*) > 1;

-- 11. Stanice bez koordinata (prazna vožnja ne može da se izračuna)
SELECT N'11. Stanica bez koordinata' AS Provera, s.ID, s.Naziv, s.Izvor
FROM planiranje.OP_Stanice s
WHERE (s.Latitude IS NULL OR s.Longitude IS NULL)
  AND EXISTS (SELECT 1 FROM planiranje.OP_Trase t WHERE t.PocetnaStanicaID = s.ID OR t.KrajnjaStanicaID = s.ID)
ORDER BY s.Naziv;

-- 12. Mašinovođe bez kvalifikacije (serija: OP_OsobljeLokomotiva.LokomotivaID = ID serije, dorada 2)
SELECT N'12. Mašinovođa bez kvalifikacije' AS Provera, o.DeSifra, o.Naziv,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva k WHERE k.DeSifra = o.DeSifra) AS Serija,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga k WHERE k.DeSifra = o.DeSifra) AS Pruga
FROM planiranje.OP_vOsoblje o
WHERE o.Masinovodja = 1 AND o.Aktivan = 1
  AND (NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeLokomotiva k WHERE k.DeSifra = o.DeSifra)
    OR NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga k WHERE k.DeSifra = o.DeSifra))
ORDER BY o.Naziv;

-- 13. Aktivan radnik sa ulogom bez matične stanice (šest uloga iz OP_OsobljePlan)
SELECT N'13. Radnik sa ulogom bez matične stanice' AS Provera, o.DeSifra, o.Naziv
FROM planiranje.OP_vOsoblje o
WHERE o.MaticnaStanicaID IS NULL AND o.Aktivan = 1
  AND (o.Masinovodja = 1 OR o.PregledacKola = 1 OR o.Vozovodja = 1 OR o.Manevrista = 1 OR o.PomocnikMasinovodje = 1 OR o.MasinovodjaManevre = 1)
ORDER BY o.Naziv;

-- 14. Ostrva u mreži: stanice iz trasa bez ijedne veze
SELECT DISTINCT N'14. Stanica iz trase bez veze u mreži' AS Provera, s.ID, s.Naziv
FROM planiranje.OP_Stanice s
WHERE EXISTS (SELECT 1 FROM planiranje.OP_Trase t WHERE t.PocetnaStanicaID = s.ID OR t.KrajnjaStanicaID = s.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v WHERE v.StanicaAID = s.ID OR v.StanicaBID = s.ID)
ORDER BY s.Naziv;

-- 15. Poznavanje pruge: Od/Do nije stanica sa te pruge ili nije uneto
SELECT N'15. Deo pruge van pruge ili bez Od/Do' AS Provera, k.DeSifra, o.Naziv, k.PrugaID, p.Naziv AS Pruga, k.OdStanicaID, k.DoStanicaID
FROM planiranje.OP_OsobljePruga k
JOIN planiranje.OP_Pruga p ON p.ID = k.PrugaID
LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = k.DeSifra
WHERE k.OdStanicaID IS NULL OR k.DoStanicaID IS NULL
   OR NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = k.PrugaID AND m.StanicaID = k.OdStanicaID)
   OR NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = k.PrugaID AND m.StanicaID = k.DoStanicaID)
ORDER BY o.Naziv, p.Naziv;

-- 16. Poznavanje pruge: Od = Do (dozvoljeno, npr. industrijski kolosek; samo za pregled)
SELECT N'16. Od = Do (za pregled)' AS Provera, k.DeSifra, o.Naziv, p.Naziv AS Pruga, s.Naziv AS Stanica
FROM planiranje.OP_OsobljePruga k
JOIN planiranje.OP_Pruga p ON p.ID = k.PrugaID
LEFT JOIN planiranje.OP_Stanice s ON s.ID = k.OdStanicaID
LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = k.DeSifra
WHERE k.OdStanicaID = k.DoStanicaID;

-- 17. Poznavanje pruge iz neaktuelne verzije registra
SELECT N'17. Pruga van važeće verzije registra' AS Provera, k.DeSifra, o.Naziv, p.Naziv AS Pruga, v.Naziv AS Verzija
FROM planiranje.OP_OsobljePruga k
JOIN planiranje.OP_Pruga p ON p.ID = k.PrugaID
JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID
LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = k.DeSifra
WHERE v.Status <> N'VAZECA';

-- 18. Poznavanje neaktivne serije (ostaje u bazi, ali se ne vidi u matrici)
SELECT N'18. Znanje neaktivne serije' AS Provera, k.DeSifra, o.Naziv, s.Oznaka
FROM planiranje.OP_OsobljeLokomotiva k
JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = k.LokomotivaID
LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = k.DeSifra
WHERE s.Aktivna = 0;

-- 19. Stanica na terenu bez oznake Teren (ne bi smelo, štiti CHECK iz OP_042)
SELECT N'19. Stanica na terenu bez oznake Teren' AS Provera, DeSifra FROM planiranje.OP_OsobljePlan WHERE Teren = 0 AND TerenStanicaID IS NOT NULL;

-- 20. UPlaniranju različito od Aktivan (program ih drži jednakim)
SELECT N'20. UPlaniranju <> Aktivan' AS Provera, DeSifra, Aktivan, UPlaniranju FROM planiranje.OP_OsobljePlan WHERE UPlaniranju <> Aktivan;

-- 21. Aktivan u planu, a u Delavci status P (samo za pregled; odluka 3.12.)
SELECT N'21. Aktivan u planu, status P u Delavci' AS Provera, DeSifra, Naziv, StatusDelavci FROM planiranje.OP_vOsoblje WHERE Aktivan = 1 AND StatusDelavci = N'P' ORDER BY Naziv;

-- ---------- OP_060: turnusi po pravilima (samo čitanje; tabele / kolone koje nedostaju se preskaču) ----------
-- Provere odsečaka (OP_TurnusKorak) i preklapanja dodela sa početkom turnusa (OP_OsobljeTurnus) su uklonjene:
-- tab Osobe više ne upisuje dodelu sa početkom, a odsečke je zamenila OP_TurnusStavka.

-- 22. Aktivan turnus bez stavki
IF OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NOT NULL
    EXEC (N'SELECT N''22. Turnus bez stavki'' AS Provera, t.ID, t.Naziv FROM planiranje.OP_Turnus t
            WHERE t.Aktivan = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s WHERE s.TurnusID = t.ID) ORDER BY t.Naziv;');

-- 23. Aktivan turnus bez mesečnog pravila (grupe)
IF COL_LENGTH(N'planiranje.OP_Turnus', N'MesecPraviloID') IS NOT NULL
    EXEC (N'SELECT N''23. Turnus bez mesečnog pravila'' AS Provera, t.ID, t.Naziv FROM planiranje.OP_Turnus t
            WHERE t.Aktivan = 1 AND t.MesecPraviloID IS NULL ORDER BY t.Naziv;');

-- 24. Aktivan turnus koji u kalendarskom mesecu od 30 ili 31 dan daje manje smena od minimuma.
--     KP-26-12-14: BrojSmena mesečnog pravila je minimum za CEO kalendarski mesec („20/15“ i „30/15“ = najmanje 15 smena u mesecu);
--     BrojDana se za minimum ne koristi. Mesec počinje prvom stavkom; turnus sa stavkom „jednom u periodu“ (blok kod kuće, jedan po
--     kalendarskom mesecu): te stavke jednom, ostali dani su osnovni ciklus (stavke koje se ponavljaju). Smena se broji prvog dana stavke
--     sa Smena = 1 ili tipa I. Isto kao forma Turnusi, tab Pravila (TurnusStavke.SmenaUMesecu).
IF OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_Turnus', N'MesecPraviloID') IS NOT NULL
   AND COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NOT NULL
    EXEC (N'SELECT N''24. Manje smena od minimuma u mesecu'' AS Provera, t.ID, t.Naziv, m.Naziv AS MesecnoPravilo, m.BrojSmena AS Minimum,
                   x.Smena30 AS SmenaMesec30, x.Smena31 AS SmenaMesec31
            FROM (SELECT z.TurnusID,
                         SUM(CASE WHEN z.Jednom = 1 THEN z.Broji
                                  WHEN z.Broji = 1 AND z.R > 0 AND z.PocR < 30 - z.Blok THEN (30 - z.Blok - 1 - z.PocR) / z.R + 1 ELSE 0 END) AS Smena30,
                         SUM(CASE WHEN z.Jednom = 1 THEN z.Broji
                                  WHEN z.Broji = 1 AND z.R > 0 AND z.PocR < 31 - z.Blok THEN (31 - z.Blok - 1 - z.PocR) / z.R + 1 ELSE 0 END) AS Smena31
                  FROM (SELECT s.TurnusID, CASE WHEN s.JednomUPeriodu = 1 THEN 1 ELSE 0 END AS Jednom,
                               CASE WHEN d.Smena = 1 OR d.Tip = ''I'' THEN 1 ELSE 0 END AS Broji,
                               ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                                       JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID
                                       WHERE s2.TurnusID = s.TurnusID AND s2.RB < s.RB AND s2.JednomUPeriodu = 0), 0) AS PocR,
                               ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                                       JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID
                                       WHERE s2.TurnusID = s.TurnusID AND s2.JednomUPeriodu = 0), 0) AS R,
                               ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                                       JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID
                                       WHERE s2.TurnusID = s.TurnusID AND s2.JednomUPeriodu = 1), 0) AS Blok
                        FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID) z
                  GROUP BY z.TurnusID) x
            JOIN planiranje.OP_Turnus t ON t.ID = x.TurnusID
            JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID
            WHERE t.Aktivan = 1 AND (x.Smena30 < m.BrojSmena OR x.Smena31 < m.BrojSmena)
            ORDER BY t.Naziv;');

-- 25. Radnik sa turnusom koji nije aktivan (OP_OsobljePlan.TurnusID)
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NOT NULL
    EXEC (N'SELECT N''25. Radnik sa neaktivnim turnusom'' AS Provera, p.DeSifra, o.Naziv, t.ID AS TurnusID, t.Naziv AS Turnus
            FROM planiranje.OP_OsobljePlan p JOIN planiranje.OP_Turnus t ON t.ID = p.TurnusID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE t.Aktivan = 0 ORDER BY o.Naziv;');

-- 26. Teren = 1 bez zapisa TEREN u OP_OsobljeStanica koji važi danas ili kasnije (teren bez perioda ili period je istekao)
IF OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''26. Teren bez važećeg perioda TEREN'' AS Provera, p.DeSifra, o.Naziv, p.TerenStanicaID FROM planiranje.OP_OsobljePlan p
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE p.Teren = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeStanica x WHERE x.DeSifra = p.DeSifra AND x.Vrsta = N''TEREN''
                  AND (x.[Do] IS NULL OR x.[Do] >= CAST(GETDATE() AS date))) ORDER BY o.Naziv;');

-- 27. Period premeštaja ili terena sa Do < Od (ne bi smelo, štiti CK_OP_OsobljeStanica_Period)
IF OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''27. Period sa Do < Od'' AS Provera, x.ID, x.DeSifra, x.Vrsta, x.[Od], x.[Do] FROM planiranje.OP_OsobljeStanica x WHERE x.[Do] < x.[Od];');

-- 28. Stanica na terenu (OP_OsobljePlan) različita od stanice zapisa TEREN koji važi danas
IF OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''28. Stanica na terenu <> period TEREN danas'' AS Provera, p.DeSifra, o.Naziv, p.TerenStanicaID, x.StanicaID AS StanicaPerioda, x.[Od], x.[Do]
            FROM planiranje.OP_OsobljePlan p JOIN planiranje.OP_OsobljeStanica x ON x.DeSifra = p.DeSifra AND x.Vrsta = N''TEREN''
                 AND x.[Od] <= CAST(GETDATE() AS date) AND (x.[Do] IS NULL OR x.[Do] >= CAST(GETDATE() AS date))
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE p.Teren = 1 AND ISNULL(p.TerenStanicaID, -1) <> x.StanicaID;');

-- ---------- OP_061: ograničenja turnusa i smena po izboru (samo čitanje; bez tabela / kolona se preskače) ----------

-- 29. Pravilo tipa I (dan ili noć) bez obe varijante, sa varijantom koja nije D/N ili bez podrazumevane; varijante kod drugog tipa
IF COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaAID') IS NOT NULL
    EXEC (N'SELECT N''29. Dan ili noć: varijanta nedostaje ili nije D/N'' AS Provera, i.ID, i.Naziv, i.Tip, i.VarijantaAID, a.Tip AS TipA, i.VarijantaBID, b.Tip AS TipB, i.Podrazumevana
            FROM planiranje.OP_TurnusPraviloDan i
            LEFT JOIN planiranje.OP_TurnusPraviloDan a ON a.ID = i.VarijantaAID
            LEFT JOIN planiranje.OP_TurnusPraviloDan b ON b.ID = i.VarijantaBID
            WHERE (i.Tip = ''I'' AND (a.ID IS NULL OR b.ID IS NULL OR a.Tip NOT IN (''D'', ''N'') OR b.Tip NOT IN (''D'', ''N'')
                                      OR ISNULL(i.Podrazumevana, '''') NOT IN (''A'', ''B'')))
               OR (i.Tip <> ''I'' AND (i.VarijantaAID IS NOT NULL OR i.VarijantaBID IS NOT NULL))
            ORDER BY i.Naziv;');

-- 30. Ograničenje sa nepopunjenim obaveznim poljem (MS: broj smena i dana; OP / MO / MD: sati) ili bez naziva
IF OBJECT_ID(N'planiranje.OP_TurnusOgranicenje', N'U') IS NOT NULL
    EXEC (N'SELECT N''30. Ograničenje bez obaveznog polja'' AS Provera, o.ID, o.Naziv, o.Tip, o.BrojSmena, o.BrojDana, o.Sati
            FROM planiranje.OP_TurnusOgranicenje o
            WHERE (o.Tip = ''MS'' AND (o.BrojSmena IS NULL OR o.BrojDana IS NULL))
               OR (o.Tip IN (''OP'', ''MO'', ''MD'') AND o.Sati IS NULL)
               OR o.Tip NOT IN (''MS'', ''OP'', ''MO'', ''MD'') OR LTRIM(RTRIM(o.Naziv)) = N''''
            ORDER BY o.Naziv;');

-- 31. Aktivan turnus koji krši čekirano ograničenje MS (najviše BrojSmena smena u bilo kojih BrojDana dana).
--     Od OP_065 iz šablona perioda (OP_vTurnusSablon): za svaki početni dan W ciklusa broje se prvi dani smena (Smena = 1 ili tip I)
--     u danima W … W + BrojDana − 1 ponovljenog ciklusa. Isto pravilo kao forma Turnusi (TurnusStavke.ProveriOgranicenja, MS).
IF OBJECT_ID(N'planiranje.OP_vTurnusSablon', N'V') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusOgranicenjeVeza', N'U') IS NOT NULL
    EXEC (N'SELECT N''31. Turnus krši MS (najviše smena u danima)'' AS Provera, x.TurnusID, t.Naziv, o.Naziv AS Ogranicenje, o.BrojSmena AS Najvise, o.BrojDana,
                   MAX(x.Smena) AS NajviseUProzoru, COUNT(*) AS ProzoraSaPrekrsajem, MIN(x.W) + 1 AS PrviDanProzora
            FROM (SELECT c.TurnusID, c.OgranicenjeID, c.W, SUM(CASE WHEN v.Prvi = 1 AND v.Broji = 1 THEN 1 ELSE 0 END) AS Smena
                  FROM (SELECT DISTINCT s.TurnusID, s.Ciklus, vz.OgranicenjeID, oo.BrojDana, w.number AS W
                        FROM planiranje.OP_vTurnusSablon s
                        JOIN planiranje.OP_TurnusOgranicenjeVeza vz ON vz.TurnusID = s.TurnusID
                        JOIN planiranje.OP_TurnusOgranicenje oo ON oo.ID = vz.OgranicenjeID AND oo.Tip = ''MS'' AND oo.BrojSmena IS NOT NULL AND oo.BrojDana IS NOT NULL
                        JOIN master.dbo.spt_values w ON w.type = ''P'' AND w.number < s.Ciklus) c
                  JOIN master.dbo.spt_values n ON n.type = ''P'' AND n.number >= c.W AND n.number < c.W + c.BrojDana
                  JOIN planiranje.OP_vTurnusSablon v ON v.TurnusID = c.TurnusID AND v.Dan = n.number % c.Ciklus
                  GROUP BY c.TurnusID, c.OgranicenjeID, c.W) x
            JOIN planiranje.OP_Turnus t ON t.ID = x.TurnusID
            JOIN planiranje.OP_TurnusOgranicenje o ON o.ID = x.OgranicenjeID
            WHERE t.Aktivan = 1 AND x.Smena > o.BrojSmena
            GROUP BY x.TurnusID, t.Naziv, o.Naziv, o.BrojSmena, o.BrojDana
            ORDER BY t.Naziv;');
ELSE IF OBJECT_ID(N'planiranje.OP_TurnusOgranicenjeVeza', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NOT NULL
    EXEC (N'SELECT N''31. Turnus krši MS (najviše smena u danima)'' AS Provera, x.TurnusID, t.Naziv, o.Naziv AS Ogranicenje, o.BrojSmena AS Najvise, o.BrojDana,
                   MAX(x.Smena) AS NajviseUProzoru, COUNT(*) AS ProzoraSaPrekrsajem, MIN(x.Dan) + 1 AS PrviDanProzora
            FROM (SELECT z.TurnusID, v.OgranicenjeID, n.number AS Dan,
                         SUM(CASE WHEN z.Broji = 1
                                  THEN (n.number + oo.BrojDana - 1 - z.Pomak + z.Ciklus) / z.Ciklus - (n.number - 1 - z.Pomak + z.Ciklus) / z.Ciklus
                                  ELSE 0 END) AS Smena
                  FROM (SELECT s.TurnusID, CASE WHEN d.Smena = 1 OR d.Tip = ''I'' THEN 1 ELSE 0 END AS Broji,
                               (SELECT ISNULL(SUM(d2.BrojDana), 0) FROM planiranje.OP_TurnusStavka s2 JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID
                                WHERE s2.TurnusID = s.TurnusID AND s2.RB < s.RB) AS Pomak,
                               (SELECT SUM(d3.BrojDana) FROM planiranje.OP_TurnusStavka s3 JOIN planiranje.OP_TurnusPraviloDan d3 ON d3.ID = s3.PraviloDanID
                                WHERE s3.TurnusID = s.TurnusID) AS Ciklus
                        FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID) z
                  JOIN planiranje.OP_TurnusOgranicenjeVeza v ON v.TurnusID = z.TurnusID
                  JOIN planiranje.OP_TurnusOgranicenje oo ON oo.ID = v.OgranicenjeID AND oo.Tip = ''MS'' AND oo.BrojSmena IS NOT NULL AND oo.BrojDana IS NOT NULL
                  JOIN master.dbo.spt_values n ON n.type = ''P'' AND n.number < z.Ciklus
                  GROUP BY z.TurnusID, v.OgranicenjeID, n.number) x
            JOIN planiranje.OP_Turnus t ON t.ID = x.TurnusID
            JOIN planiranje.OP_TurnusOgranicenje o ON o.ID = x.OgranicenjeID
            WHERE t.Aktivan = 1 AND x.Smena > o.BrojSmena
            GROUP BY x.TurnusID, t.Naziv, o.Naziv, o.BrojSmena, o.BrojDana
            ORDER BY t.Naziv;');
-- Ograničenja OP, MO i MD (odmor i sati u vremenu, sa kombinacijama varijanti) se proveravaju samo na formi Turnusi.

-- ---------- OP_062: plan turnusa po matičnoj stanici (samo čitanje; bez tabela / kolona se preskače) ----------

-- 32. Aktivan radnik sa turnusom u stanici koja ima plan (OP_TurnusStanica), a nema nijedan dan plana u tekućem ili sledećem
--     mesecu (mesec se proverava samo ako ga plan pokriva, tj. DatumPocetka <= kraj meseca). Rešenje: forma Turnusi, Generisanje.
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''32. Radnik sa turnusom bez plana za mesec'' AS Provera, p.DeSifra, o.Naziv, p.MaticnaStanicaID, ts.DatumPocetka,
                   DATEADD(month, m.n, DATEADD(month, DATEDIFF(month, 0, GETDATE()), 0)) AS Mesec
            FROM planiranje.OP_OsobljePlan p
            JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
            JOIN (SELECT 0 AS n UNION ALL SELECT 1) m ON ts.DatumPocetka < DATEADD(month, m.n + 1, DATEADD(month, DATEDIFF(month, 0, GETDATE()), 0))
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE p.Aktivan = 1 AND p.TurnusID IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan pd WHERE pd.DeSifra = p.DeSifra
                                AND pd.Datum >= DATEADD(month, m.n, DATEADD(month, DATEDIFF(month, 0, GETDATE()), 0))
                                AND pd.Datum <  DATEADD(month, m.n + 1, DATEADD(month, DATEDIFF(month, 0, GETDATE()), 0)))
            ORDER BY o.Naziv, m.n;');

-- 33. Red plana sa izabranom varijantom, a pravilo dana nije tipa I (varijanta postoji samo kod smene po izboru)
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL
    EXEC (N'SELECT N''33. Varijanta kod pravila koje nije I'' AS Provera, pd.ID, pd.DeSifra, o.Naziv, pd.Datum, pd.PraviloDanID, d.Naziv AS Pravilo, d.Tip, pd.Varijanta
            FROM planiranje.OP_TurnusPlanDan pd
            JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = pd.PraviloDanID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE pd.Varijanta IS NOT NULL AND d.Tip <> ''I''
            ORDER BY pd.Datum, o.Naziv;');

-- 34. Smena iz turnusa (OP_Smena, Izvor TURNUS) vezana za otkazan dan plana (Status X) – otkazan dan ne sme da ima smenu
IF COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NOT NULL
    EXEC (N'SELECT N''34. Smena TURNUS za otkazan dan plana'' AS Provera, s.ID AS SmenaID, s.DeSifra, o.Naziv, s.Datum, s.Vrsta, s.PlanDanID, pd.Status
            FROM planiranje.OP_Smena s
            JOIN planiranje.OP_TurnusPlanDan pd ON pd.ID = s.PlanDanID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = s.DeSifra
            WHERE s.Izvor = N''TURNUS'' AND pd.Status = ''X''
            ORDER BY s.Datum, o.Naziv;');

-- 35. Aktivan radnik sa turnusom bez pomaka (TurnusPomak) u stanici koja ima plan (dobija ga pri sledećem generisanju / dopuni)
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPomak') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''35. Radnik sa turnusom bez pomaka'' AS Provera, p.DeSifra, o.Naziv, p.MaticnaStanicaID, p.TurnusID
            FROM planiranje.OP_OsobljePlan p
            JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE p.Aktivan = 1 AND p.TurnusID IS NOT NULL AND p.TurnusPomak IS NULL
            ORDER BY o.Naziv;');

-- 36. Izmena turnusa (OP_TurnusPomakPromena, OP_063) sa turnusom koji nije aktivan
IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NOT NULL
    EXEC (N'SELECT N''36. Izmena turnusa sa neaktivnim turnusom'' AS Provera, pp.ID, pp.DeSifra, o.Naziv, pp.OdDatuma, pp.TurnusID, t.Naziv AS Turnus, pp.Razlog
            FROM planiranje.OP_TurnusPomakPromena pp
            JOIN planiranje.OP_Turnus t ON t.ID = pp.TurnusID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pp.DeSifra
            WHERE t.Aktivan = 0
            ORDER BY o.Naziv, pp.OdDatuma;');

-- 37. Dva reda izmene za istog radnika i dan (ne bi smelo, štiti UX_OP_TurnusPomakPromena)
IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NOT NULL
    EXEC (N'SELECT N''37. Dupla izmena turnusa (radnik + dan)'' AS Provera, pp.DeSifra, o.Naziv, pp.OdDatuma, COUNT(*) AS Redova
            FROM planiranje.OP_TurnusPomakPromena pp
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pp.DeSifra
            GROUP BY pp.DeSifra, o.Naziv, pp.OdDatuma
            HAVING COUNT(*) > 1;');

-- 38. Budući red generatora (PromenioUloga G, Status P) koji se ne slaže sa onim što bi generator sada dao (znak da preračunavanje
--     posle izmene nije prošlo, ili da je turnus promenjen – npr. stavka „jednom u periodu“, OP_065 – a plan nije ponovo generisan).
--     Važi poslednji red izmene sa OdDatuma <= Datum, inače OP_OsobljePlan.TurnusID / TurnusPomak od datuma početka stanice;
--     dan perioda / ciklusa = (dana od osnove + pomak) mod ciklus; sadržaj dana iz šablona OP_vTurnusSablon (StavkaRB = redni broj
--     stavke po RB). Današnji dan čija je smena počela se preskače (generator ga više ne menja).
--     Od OP_066 turnus sa blokom „kod kuće“ (stavka jednom u periodu) se ovde ne proverava – njegov plan daje simulacija po
--     kalendarskom mesecu, a pravilo bloka proveravaju provere 49–53.
IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_vTurnusSablon', N'V') IS NOT NULL
    EXEC (N'SELECT N''38. Dan generatora ne odgovara turnusu'' AS Provera, x.ID AS PlanDanID, x.DeSifra, o.Naziv, x.Datum,
                   x.TurnusID AS TurnusPlana, x.StavkaRB AS StavkaPlana, x.PraviloDanID AS PraviloPlana,
                   x.TurnusE AS TurnusPredloga, s.Poz AS StavkaPredloga, s.PraviloDanID AS PraviloPredloga, x.DanCiklusa
            FROM (
                SELECT y.*, ((DATEDIFF(day, y.Osnova, y.Datum) + y.PomakE) % y.Ciklus + y.Ciklus) % y.Ciklus AS DanCiklusa
                FROM (
                    SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID,
                           ISNULL(pp.TurnusID, p.TurnusID) AS TurnusE,
                           CASE WHEN pp.ID IS NULL THEN ts.DatumPocetka ELSE pp.OdDatuma END AS Osnova,
                           CASE WHEN pp.ID IS NULL THEN p.TurnusPomak ELSE pp.Pomak END AS PomakE,
                           (SELECT MAX(v.Ciklus) FROM planiranje.OP_vTurnusSablon v WHERE v.TurnusID = ISNULL(pp.TurnusID, p.TurnusID)) AS Ciklus
                    FROM planiranje.OP_TurnusPlanDan pd
                    JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = pd.DeSifra
                    LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
                    LEFT JOIN planiranje.OP_TurnusPomakPromena pp ON pp.ID =
                        (SELECT TOP 1 z.ID FROM planiranje.OP_TurnusPomakPromena z WHERE z.DeSifra = pd.DeSifra AND z.OdDatuma <= pd.Datum ORDER BY z.OdDatuma DESC)
                    WHERE pd.PromenioUloga = ''G'' AND pd.Status = ''P'' AND p.Aktivan = 1 AND p.TurnusID IS NOT NULL
                      AND (pd.Datum > CAST(GETDATE() AS date) OR (pd.Datum = CAST(GETDATE() AS date) AND (pd.[Od] IS NULL OR pd.[Od] > GETDATE())))
                ) y
                WHERE y.Osnova IS NOT NULL AND y.PomakE IS NOT NULL AND y.Ciklus > 0
            ) x
            LEFT JOIN planiranje.OP_vTurnusSablon s ON s.TurnusID = x.TurnusE AND s.Dan = x.DanCiklusa
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = x.DeSifra
            WHERE (s.TurnusID IS NULL OR x.TurnusID <> x.TurnusE OR x.StavkaRB <> s.Poz OR x.PraviloDanID <> s.PraviloDanID)
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka kk WHERE kk.TurnusID = x.TurnusE AND kk.JednomUPeriodu = 1)
            ORDER BY o.Naziv, x.Datum;');
ELSE IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NOT NULL
    EXEC (N'SELECT N''38. Dan generatora ne odgovara turnusu'' AS Provera, x.ID AS PlanDanID, x.DeSifra, o.Naziv, x.Datum,
                   x.TurnusID AS TurnusPlana, x.StavkaRB AS StavkaPlana, x.PraviloDanID AS PraviloPlana,
                   x.TurnusE AS TurnusPredloga, s.Poz AS StavkaPredloga, s.PraviloDanID AS PraviloPredloga, x.DanCiklusa
            FROM (
                SELECT y.*, ((DATEDIFF(day, y.Osnova, y.Datum) + y.PomakE) % y.Ciklus + y.Ciklus) % y.Ciklus AS DanCiklusa
                FROM (
                    SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID,
                           ISNULL(pp.TurnusID, p.TurnusID) AS TurnusE,
                           CASE WHEN pp.ID IS NULL THEN ts.DatumPocetka ELSE pp.OdDatuma END AS Osnova,
                           CASE WHEN pp.ID IS NULL THEN p.TurnusPomak ELSE pp.Pomak END AS PomakE,
                           (SELECT SUM(CASE WHEN r.BrojDana > 1 THEN r.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka st
                            JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = st.PraviloDanID WHERE st.TurnusID = ISNULL(pp.TurnusID, p.TurnusID)) AS Ciklus
                    FROM planiranje.OP_TurnusPlanDan pd
                    JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = pd.DeSifra
                    LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
                    LEFT JOIN planiranje.OP_TurnusPomakPromena pp ON pp.ID =
                        (SELECT TOP 1 z.ID FROM planiranje.OP_TurnusPomakPromena z WHERE z.DeSifra = pd.DeSifra AND z.OdDatuma <= pd.Datum ORDER BY z.OdDatuma DESC)
                    WHERE pd.PromenioUloga = ''G'' AND pd.Status = ''P'' AND p.Aktivan = 1 AND p.TurnusID IS NOT NULL
                      AND (pd.Datum > CAST(GETDATE() AS date) OR (pd.Datum = CAST(GETDATE() AS date) AND (pd.[Od] IS NULL OR pd.[Od] > GETDATE())))
                ) y
                WHERE y.Osnova IS NOT NULL AND y.PomakE IS NOT NULL AND y.Ciklus > 0
            ) x
            LEFT JOIN (
                SELECT st.TurnusID, st.PraviloDanID,
                       (SELECT COUNT(*) FROM planiranje.OP_TurnusStavka s2 WHERE s2.TurnusID = st.TurnusID AND s2.RB <= st.RB) AS Poz,
                       ISNULL((SELECT SUM(CASE WHEN r2.BrojDana > 1 THEN r2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                               JOIN planiranje.OP_TurnusPraviloDan r2 ON r2.ID = s2.PraviloDanID WHERE s2.TurnusID = st.TurnusID AND s2.RB < st.RB), 0) AS PocetniDan,
                       CASE WHEN r.BrojDana > 1 THEN r.BrojDana ELSE 1 END AS Dana
                FROM planiranje.OP_TurnusStavka st JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = st.PraviloDanID
            ) s ON s.TurnusID = x.TurnusE AND x.DanCiklusa >= s.PocetniDan AND x.DanCiklusa < s.PocetniDan + s.Dana
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = x.DeSifra
            WHERE s.TurnusID IS NULL OR x.TurnusID <> x.TurnusE OR x.StavkaRB <> s.Poz OR x.PraviloDanID <> s.PraviloDanID
            ORDER BY o.Naziv, x.Datum;');

-- 39. Samo informacija: dan u narednih 30 dana kada stanica sa planom nema nijednog radnika na dnevnoj (D) ili noćnoj (N) smeni
--     (planirana ili potvrđena smena iz plana turnusa, bez otkazanih; od OP_064 i bez dana odsustva). Može biti namerno (turnus bez noćnih).
DECLARE @prisutan nvarchar(100);
SET @prisutan = CASE WHEN COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NULL THEN N'' ELSE N' AND pd.Odsustvo IS NULL' END;
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NOT NULL
    EXEC (N'SELECT N''39. Info: dan bez D ili N u stanici'' AS Provera, ts.MaticnaStanicaID, st.Naziv AS Stanica, d.Datum,
                   SUM(CASE WHEN pd.Tip = ''D'' THEN 1 ELSE 0 END) AS Dnevnih, SUM(CASE WHEN pd.Tip = ''N'' THEN 1 ELSE 0 END) AS Nocnih
            FROM planiranje.OP_TurnusStanica ts
            JOIN planiranje.OP_Stanice st ON st.ID = ts.MaticnaStanicaID
            JOIN (SELECT DATEADD(day, v.number, CAST(GETDATE() AS date)) AS Datum FROM master.dbo.spt_values v WHERE v.type = ''P'' AND v.number BETWEEN 0 AND 29) d ON 1 = 1
            LEFT JOIN planiranje.OP_TurnusPlanDan pd ON pd.MaticnaStanicaID = ts.MaticnaStanicaID AND pd.Datum = d.Datum AND pd.Status <> ''X''
                                                     AND pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL' + @prisutan + N'
                                                     AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusPraviloDan r WHERE r.ID = pd.PraviloDanID AND (r.Smena = 1 OR r.Tip = ''I''))
            WHERE EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan x WHERE x.MaticnaStanicaID = ts.MaticnaStanicaID AND x.Datum = d.Datum)
            GROUP BY ts.MaticnaStanicaID, st.Naziv, d.Datum
            HAVING SUM(CASE WHEN pd.Tip = ''D'' THEN 1 ELSE 0 END) = 0 OR SUM(CASE WHEN pd.Tip = ''N'' THEN 1 ELSE 0 END) = 0
            ORDER BY st.Naziv, d.Datum;');

-- ---------- OP_064: odsustva u planu turnusa (samo čitanje; bez pogleda / kolone se preskače) ----------
-- Odsustvo blokira smenu: ceo dan (bez vremena) na dan smene; lekarski sa vremenom blokira smenu koja se preklapa sa
-- [Od + OdVreme - 1 h, Do + DoVreme + 1 h] (isto pravilo kao forma Turnusi, OdsustvoDana.Blokira).
-- Istek lekarskog = poslednji pregled iz dbo.ZdravPreg + ZpObdobjPreglM meseci (bez roka = nema isteka); na dan isteka još važi.

-- 40. Preklapanje odsustava istog radnika (OP_vOdsustvoPlan): par u kome je bar jedno ručno (PLANIRANJE) ili traje danas ili kasnije.
--     Stara preklapanja iz kadrovske evidencije (dbo.Bolovanje / dbo.DopustStavke) se ne prikazuju.
IF OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NOT NULL
    EXEC (N'SELECT N''40. Preklapanje odsustava'' AS Provera, a.DeSifra, o.Naziv, a.Izvor AS Izvor1, a.IzvorID AS ID1, a.Kod AS Kod1, a.[Od] AS Od1, a.[Do] AS Do1,
                   b.Izvor AS Izvor2, b.IzvorID AS ID2, b.Kod AS Kod2, b.[Od] AS Od2, b.[Do] AS Do2
            FROM planiranje.OP_vOdsustvoPlan a
            JOIN planiranje.OP_vOdsustvoPlan b ON b.DeSifra = a.DeSifra AND b.[Od] <= a.[Do] AND b.[Do] >= a.[Od]
                 AND (b.Izvor > a.Izvor OR (b.Izvor = a.Izvor AND b.IzvorID > a.IzvorID))
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = a.DeSifra
            WHERE a.Izvor = N''PLANIRANJE'' OR b.Izvor = N''PLANIRANJE'' OR (a.[Do] >= CAST(GETDATE() AS date) AND b.[Do] >= CAST(GETDATE() AS date))
            ORDER BY o.Naziv, a.[Od];');

-- Od OP_065 pogled ima i zahteve (izvor ZAHTEV) i nepotvrđena odsustva (Potvrdjeno = 0: zahtevano, ne blokira smenu) –
-- provere 41, 42, 45 i 46 gledaju samo potvrđena.
DECLARE @potvrdjeno nvarchar(100);
SET @potvrdjeno = CASE WHEN COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'Potvrdjeno') IS NULL THEN N'' ELSE N' AND a.Potvrdjeno = 1' END;

-- 41. Smena iz turnusa (OP_Smena, Izvor TURNUS) na dan odsustva ili istekao lekarski (oznaka u planu) – generator je morao da je ukloni.
-- 42. Ručna smena (OP_Smena, Izvor RUCNO) na dan odsustva – ne briše se sama, korisnik odlučuje (sukob).
IF OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
BEGIN
    EXEC (N'SELECT CASE WHEN s.Izvor = N''TURNUS'' THEN N''41. Smena iz turnusa na dan odsustva'' ELSE N''42. Ručna smena na dan odsustva'' END AS Provera,
                   s.ID AS SmenaID, s.DeSifra, o.Naziv, s.Datum, s.Vrsta, s.[Od], s.[Do], s.Izvor, s.PlanDanID,
                   ISNULL(pd.Odsustvo, (SELECT TOP 1 a.Kod FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = s.DeSifra' + @potvrdjeno + N'
                        AND ((a.OdVreme IS NULL AND s.Datum >= a.[Od] AND s.Datum <= a.[Do])
                          OR (a.OdVreme IS NOT NULL AND s.[Od] < DATEADD(hour, 1, CAST(a.[Do] AS datetime) + CAST(a.DoVreme AS datetime))
                                                    AND s.[Do] > DATEADD(hour, -1, CAST(a.[Od] AS datetime) + CAST(a.OdVreme AS datetime)))))) AS Odsustvo
            FROM planiranje.OP_Smena s
            LEFT JOIN planiranje.OP_TurnusPlanDan pd ON pd.ID = s.PlanDanID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = s.DeSifra
            WHERE pd.Odsustvo IS NOT NULL
               OR EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = s.DeSifra' + @potvrdjeno + N'
                        AND ((a.OdVreme IS NULL AND s.Datum >= a.[Od] AND s.Datum <= a.[Do])
                          OR (a.OdVreme IS NOT NULL AND s.[Od] < DATEADD(hour, 1, CAST(a.[Do] AS datetime) + CAST(a.DoVreme AS datetime))
                                                    AND s.[Do] > DATEADD(hour, -1, CAST(a.[Od] AS datetime) + CAST(a.OdVreme AS datetime)))))
            ORDER BY CASE WHEN s.Izvor = N''TURNUS'' THEN 0 ELSE 1 END, o.Naziv, s.Datum;');
END

-- 43. Red plana sa smenom (D/N, nije otkazan, bez oznake odsustva) posle isteka lekarskog pregleda.
-- 44. Samo informacija: lekarski pregled aktivnog radnika u planu ističe u narednih 30 dana.
IF OBJECT_ID(N'dbo.ZdravPreg', N'U') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
BEGIN
    EXEC (N'SELECT N''43. Smena posle isteka lekarskog'' AS Provera, pd.ID AS PlanDanID, pd.DeSifra, o.Naziv, pd.Datum, pd.Tip, pd.Status, pd.PromenioUloga, x.Istek
            FROM planiranje.OP_TurnusPlanDan pd
            JOIN (SELECT p.DeSifra, (SELECT TOP 1 CASE WHEN z.ZpObdobjPreglM > 0 THEN CAST(DATEADD(month, z.ZpObdobjPreglM, z.ZpDatPregleda) AS date) END
                                     FROM dbo.ZdravPreg z WHERE z.ZpSifDe = p.DeSifra ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS Istek
                  FROM planiranje.OP_OsobljePlan p) x ON x.DeSifra = pd.DeSifra
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE x.Istek IS NOT NULL AND pd.Datum > x.Istek AND pd.Odsustvo IS NULL AND pd.Status <> ''X'' AND pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL
            ORDER BY o.Naziv, pd.Datum;');
    EXEC (N'SELECT N''44. Info: lekarski ističe u 30 dana'' AS Provera, x.DeSifra, o.Naziv, x.Istek, DATEDIFF(day, CAST(GETDATE() AS date), x.Istek) AS PreostaloDana
            FROM (SELECT p.DeSifra, (SELECT TOP 1 CASE WHEN z.ZpObdobjPreglM > 0 THEN CAST(DATEADD(month, z.ZpObdobjPreglM, z.ZpDatPregleda) AS date) END
                                     FROM dbo.ZdravPreg z WHERE z.ZpSifDe = p.DeSifra ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS Istek
                  FROM planiranje.OP_OsobljePlan p WHERE p.Aktivan = 1 AND p.TurnusID IS NOT NULL) x
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = x.DeSifra
            WHERE x.Istek >= CAST(GETDATE() AS date) AND x.Istek <= DATEADD(day, 30, CAST(GETDATE() AS date))
            ORDER BY x.Istek, o.Naziv;');
END

-- 45. Dan plana sa oznakom odsustva (GO/SD/LP/BO/OS/SL) za koji više nema potvrđenog odsustva u evidenciji (brisano, skraćeno ili
--     vraćeno u zahtevano u kadrovskoj, a plan nije usklađen). Rešenje: Turnusi, Generisanje – Osveži odsustva.
-- 46. Budući dan plana bez oznake (nije otkazan), a radnik ima potvrđeno odsustvo celog dana (uneto posle generisanja).
--     Red generatora (G) usklađivanje ispravlja samo; ručno menjan red (P / R) se samo navodi.
IF OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
BEGIN
    EXEC (N'SELECT N''45. Oznaka odsustva bez odsustva'' AS Provera, pd.ID AS PlanDanID, pd.DeSifra, o.Naziv, pd.Datum, pd.Odsustvo, pd.Status, pd.PromenioUloga
            FROM planiranje.OP_TurnusPlanDan pd
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE pd.Odsustvo IN (''GO'', ''SD'', ''LP'', ''BO'', ''OS'', ''SL'')
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = pd.DeSifra AND pd.Datum >= a.[Od] AND pd.Datum <= a.[Do]' + @potvrdjeno + N')
            ORDER BY o.Naziv, pd.Datum;');
    EXEC (N'SELECT N''46. Odsustvo nije u planu'' AS Provera, pd.ID AS PlanDanID, pd.DeSifra, o.Naziv, pd.Datum, pd.Tip, pd.PromenioUloga,
                   (SELECT TOP 1 a.Kod FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = pd.DeSifra AND a.OdVreme IS NULL AND pd.Datum >= a.[Od] AND pd.Datum <= a.[Do]' + @potvrdjeno + N') AS Odsustvo
            FROM planiranje.OP_TurnusPlanDan pd
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE pd.Odsustvo IS NULL AND pd.Status <> ''X'' AND pd.Datum >= CAST(GETDATE() AS date)
              AND EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = pd.DeSifra AND a.OdVreme IS NULL AND pd.Datum >= a.[Od] AND pd.Datum <= a.[Do]' + @potvrdjeno + N')
            ORDER BY o.Naziv, pd.Datum;');
END

-- ---------- OP_065: period turnusa (stavka jednom u periodu) i promena tipa dana (samo čitanje) ----------

-- 47. Turnus sa stavkom „jednom u periodu“ koji ne može da napravi period: nema mesečnog pravila (period = BrojDana), zbir dana
--     stavki jednom >= period, ili nema nijedne stavke koja se ponavlja. Forma Turnusi takav turnus ne čuva.
IF COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NOT NULL
    EXEC (N'SELECT N''47. Turnus sa stavkom jednom u periodu nije ispravan'' AS Provera, t.ID, t.Naziv, t.Aktivan, m.BrojDana AS Period, j.DanaJednom, j.Ponavlja,
                   CASE WHEN m.ID IS NULL THEN N''nema mesečnog pravila'' WHEN j.Ponavlja = 0 THEN N''nema stavke koja se ponavlja''
                        ELSE N''zbir dana stavki jednom >= period'' END AS Razlog
            FROM (SELECT s.TurnusID, SUM(CASE WHEN s.JednomUPeriodu = 1 THEN CASE WHEN d.BrojDana > 1 THEN d.BrojDana ELSE 1 END ELSE 0 END) AS DanaJednom,
                         SUM(CASE WHEN s.JednomUPeriodu = 0 THEN 1 ELSE 0 END) AS Ponavlja
                  FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID
                  GROUP BY s.TurnusID HAVING MAX(CAST(s.JednomUPeriodu AS int)) = 1) j
            JOIN planiranje.OP_Turnus t ON t.ID = j.TurnusID
            LEFT JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID
            WHERE m.ID IS NULL OR j.Ponavlja = 0 OR j.DanaJednom >= m.BrojDana
            ORDER BY t.Naziv;');

-- 48. Samo informacija: turnus čiji budući redovi generatora ne odgovaraju šablonu (broj dana po turnusu) – treba ga ponovo
--     generisati (Turnusi, Generisanje). Detalj po danu je provera 38.
IF OBJECT_ID(N'planiranje.OP_vTurnusSablon', N'V') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NOT NULL
    EXEC (N'SELECT N''48. Info: plan za ponovno generisanje'' AS Provera, x.TurnusE AS TurnusID, t.Naziv, COUNT(*) AS DanaRazlicito, COUNT(DISTINCT x.DeSifra) AS Radnika,
                   MIN(x.Datum) AS PrviDan
            FROM (
                SELECT y.*, ((DATEDIFF(day, y.Osnova, y.Datum) + y.PomakE) % y.Ciklus + y.Ciklus) % y.Ciklus AS DanCiklusa
                FROM (
                    SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID,
                           ISNULL(pp.TurnusID, p.TurnusID) AS TurnusE,
                           CASE WHEN pp.ID IS NULL THEN ts.DatumPocetka ELSE pp.OdDatuma END AS Osnova,
                           CASE WHEN pp.ID IS NULL THEN p.TurnusPomak ELSE pp.Pomak END AS PomakE,
                           (SELECT MAX(v.Ciklus) FROM planiranje.OP_vTurnusSablon v WHERE v.TurnusID = ISNULL(pp.TurnusID, p.TurnusID)) AS Ciklus
                    FROM planiranje.OP_TurnusPlanDan pd
                    JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = pd.DeSifra
                    LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
                    LEFT JOIN planiranje.OP_TurnusPomakPromena pp ON pp.ID =
                        (SELECT TOP 1 z.ID FROM planiranje.OP_TurnusPomakPromena z WHERE z.DeSifra = pd.DeSifra AND z.OdDatuma <= pd.Datum ORDER BY z.OdDatuma DESC)
                    WHERE pd.PromenioUloga = ''G'' AND pd.Status = ''P'' AND p.Aktivan = 1 AND p.TurnusID IS NOT NULL AND pd.Datum > CAST(GETDATE() AS date)
                ) y
                WHERE y.Osnova IS NOT NULL AND y.PomakE IS NOT NULL AND y.Ciklus > 0
            ) x
            LEFT JOIN planiranje.OP_vTurnusSablon s ON s.TurnusID = x.TurnusE AND s.Dan = x.DanCiklusa
            JOIN planiranje.OP_Turnus t ON t.ID = x.TurnusE
            WHERE (s.TurnusID IS NULL OR x.TurnusID <> x.TurnusE OR x.StavkaRB <> s.Poz OR x.PraviloDanID <> s.PraviloDanID)
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka kk WHERE kk.TurnusID = x.TurnusE AND kk.JednomUPeriodu = 1)
            GROUP BY x.TurnusE, t.Naziv
            ORDER BY t.Naziv;');
-- ---------- OP_066: „kod kuće“ po kalendarskom mesecu, potvrda smene, prošli dani, OJ (samo čitanje) ----------
-- Turnus „kod kuće“ = ima stavku jednom u periodu (blok) i bar jednu koja se ponavlja (osnovni ciklus). Dan bloka = dan plana tog
-- turnusa čiji je tip jednak tipu stavke bloka (npr. K). Blok = uzastopni dani bloka istog radnika; pripada mesecu u kome počinje.
-- L = zbir dana stavki bloka, C = zbir dana stavki osnovnog ciklusa.
-- 49. Dva početka bloka u istom kalendarskom mesecu.
-- 50. Mesec koji plan radnika pokriva ceo, a u njemu ne počinje blok.
-- 51. Blok čija dužina nije L (samo blok sa planom i pre i posle – inače je odsečen krajem plana).
-- 52. Dva bloka bez celog osnovnog ciklusa rada između (manje od C dana između kraja jednog i početka sledećeg; 0 = zaredom).
-- 53. Blok koji ne počinje dan posle noćne (dan pre bloka postoji i nije N; OP_077: ni R – odmor iz noćne – posle N).
IF COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL
    EXEC (N'SET NOCOUNT ON;
            SELECT t.TurnusID,
                   SUM(CASE WHEN t.JednomUPeriodu = 1 THEN CASE WHEN r.BrojDana > 1 THEN r.BrojDana ELSE 1 END ELSE 0 END) AS L,
                   SUM(CASE WHEN t.JednomUPeriodu = 0 THEN CASE WHEN r.BrojDana > 1 THEN r.BrojDana ELSE 1 END ELSE 0 END) AS C
            INTO #kkTurnus
            FROM planiranje.OP_TurnusStavka t JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = t.PraviloDanID
            GROUP BY t.TurnusID
            HAVING MAX(CAST(t.JednomUPeriodu AS int)) = 1 AND MIN(CAST(t.JednomUPeriodu AS int)) = 0;

            SELECT pd.DeSifra, pd.TurnusID, pd.Datum
            INTO #kkDan
            FROM planiranje.OP_TurnusPlanDan pd
            JOIN #kkTurnus k ON k.TurnusID = pd.TurnusID
            WHERE EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = s.PraviloDanID
                          WHERE s.TurnusID = pd.TurnusID AND s.JednomUPeriodu = 1 AND r.Tip = pd.Tip);

            SELECT a.DeSifra, a.TurnusID, a.Datum AS Pocetak,
                   (SELECT MIN(e.Datum) FROM #kkDan e WHERE e.DeSifra = a.DeSifra AND e.Datum >= a.Datum
                       AND NOT EXISTS (SELECT 1 FROM #kkDan f WHERE f.DeSifra = e.DeSifra AND f.Datum = DATEADD(day, 1, e.Datum))) AS Kraj
            INTO #kkBlok
            FROM #kkDan a
            WHERE NOT EXISTS (SELECT 1 FROM #kkDan b WHERE b.DeSifra = a.DeSifra AND b.Datum = DATEADD(day, -1, a.Datum));

            SELECT N''49. Kod kuće: dva početka bloka u istom mesecu'' AS Provera, b.DeSifra, o.Naziv, YEAR(b.Pocetak) AS Godina, MONTH(b.Pocetak) AS Mesec,
                   COUNT(*) AS Pocetaka, MIN(b.Pocetak) AS Prvi, MAX(b.Pocetak) AS Poslednji
            FROM #kkBlok b LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = b.DeSifra
            GROUP BY b.DeSifra, o.Naziv, YEAR(b.Pocetak), MONTH(b.Pocetak)
            HAVING COUNT(*) > 1
            ORDER BY o.Naziv, YEAR(b.Pocetak), MONTH(b.Pocetak);

            SELECT N''50. Kod kuće: mesec bez bloka'' AS Provera, m.DeSifra, o.Naziv, m.Godina, m.Mesec, m.Dana
            FROM (SELECT pd.DeSifra, YEAR(pd.Datum) AS Godina, MONTH(pd.Datum) AS Mesec, COUNT(DISTINCT pd.Datum) AS Dana,
                         DAY(DATEADD(day, -1, DATEADD(month, 1, DATEADD(day, 1 - DAY(MIN(pd.Datum)), MIN(pd.Datum))))) AS DanaUMesecu
                  FROM planiranje.OP_TurnusPlanDan pd JOIN #kkTurnus k ON k.TurnusID = pd.TurnusID
                  GROUP BY pd.DeSifra, YEAR(pd.Datum), MONTH(pd.Datum)) m
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = m.DeSifra
            WHERE m.Dana = m.DanaUMesecu
              AND NOT EXISTS (SELECT 1 FROM #kkBlok b WHERE b.DeSifra = m.DeSifra AND YEAR(b.Pocetak) = m.Godina AND MONTH(b.Pocetak) = m.Mesec)
            ORDER BY o.Naziv, m.Godina, m.Mesec;

            SELECT N''51. Kod kuće: blok nije dug L dana'' AS Provera, b.DeSifra, o.Naziv, b.Pocetak, b.Kraj, DATEDIFF(day, b.Pocetak, b.Kraj) + 1 AS Dana, k.L AS Treba
            FROM #kkBlok b JOIN #kkTurnus k ON k.TurnusID = b.TurnusID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = b.DeSifra
            WHERE DATEDIFF(day, b.Pocetak, b.Kraj) + 1 <> k.L
              AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan x WHERE x.DeSifra = b.DeSifra AND x.Datum = DATEADD(day, -1, b.Pocetak))
              AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan x WHERE x.DeSifra = b.DeSifra AND x.Datum = DATEADD(day, 1, b.Kraj))
            ORDER BY o.Naziv, b.Pocetak;

            SELECT N''52. Kod kuće: dva bloka bez celog ciklusa rada između'' AS Provera, a.DeSifra, o.Naziv, a.Pocetak AS Blok1Od, a.Kraj AS Blok1Do,
                   n.Pocetak AS Blok2Od, n.Kraj AS Blok2Do, DATEDIFF(day, a.Kraj, n.Pocetak) - 1 AS DanaRada, k.C AS Treba
            FROM #kkBlok a
            JOIN #kkBlok n ON n.DeSifra = a.DeSifra AND n.Pocetak = (SELECT MIN(z.Pocetak) FROM #kkBlok z WHERE z.DeSifra = a.DeSifra AND z.Pocetak > a.Kraj)
            JOIN #kkTurnus k ON k.TurnusID = n.TurnusID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = a.DeSifra
            WHERE DATEDIFF(day, a.Kraj, n.Pocetak) - 1 < k.C
            ORDER BY o.Naziv, a.Pocetak;

            SELECT N''53. Kod kuće: blok ne počinje posle noćne'' AS Provera, b.DeSifra, o.Naziv, b.Pocetak, b.Kraj, x.Tip AS TipDanPre
            FROM #kkBlok b
            JOIN planiranje.OP_TurnusPlanDan x ON x.DeSifra = b.DeSifra AND x.Datum = DATEADD(day, -1, b.Pocetak)
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = b.DeSifra
            WHERE x.Tip <> ''N''
              AND NOT (x.Tip = ''R'' AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan y WHERE y.DeSifra = b.DeSifra AND y.Datum = DATEADD(day, -2, b.Pocetak) AND y.Tip = ''N''))
            ORDER BY o.Naziv, b.Pocetak;

            DROP TABLE #kkBlok; DROP TABLE #kkDan; DROP TABLE #kkTurnus;');

-- 54. Prošli dan menjan: zapis istorije čija je izmena (Promenjeno) posle kraja tog dana – plan prošlog dana se ne sme menjati
--     (od OP_066 i okidač TR_OP_TurnusPlanDan_ProsliDani).
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NOT NULL
    EXEC (N'SELECT N''54. Prošli dan menjan posle svog datuma'' AS Provera, h.ID AS IstorijaID, h.PlanDanID, h.DeSifra, o.Naziv, h.Datum, h.Promenjeno, h.Promenio, h.Radnja
            FROM planiranje.OP_TurnusPlanDanIstorija h
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = h.DeSifra
            WHERE h.Promenjeno >= DATEADD(day, 1, CAST(h.Datum AS datetime))
            ORDER BY h.Promenjeno DESC;');

-- 55. Potvrđen red (Status V) bez radne smene: nije D / N sa vremenom, otkazan je, odsustvo, ili dan / noć bez izabrane varijante.
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
    EXEC (N'SELECT N''55. Potvrđen dan bez radne smene'' AS Provera, pd.ID AS PlanDanID, pd.DeSifra, o.Naziv, pd.Datum, pd.Tip, pd.Varijanta, pd.Odsustvo, r.Tip AS TipPravila
            FROM planiranje.OP_TurnusPlanDan pd
            LEFT JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = pd.PraviloDanID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE pd.Status = ''V''
              AND NOT (pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL AND pd.Odsustvo IS NULL AND (r.Tip IS NULL OR r.Tip <> ''I'' OR pd.Varijanta IS NOT NULL))
            ORDER BY o.Naziv, pd.Datum;');

-- 56. Samo informacija: aktivan radnik u planiranju bez OJ (OP_OsobljePlan.OJStanicaID).
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'OJStanicaID') IS NOT NULL
    EXEC (N'SELECT N''56. Info: radnik bez OJ'' AS Provera, COUNT(*) AS Radnika,
                   SUM(CASE WHEN p.TurnusID IS NOT NULL THEN 1 ELSE 0 END) AS SaTurnusom
            FROM planiranje.OP_OsobljePlan p
            WHERE p.Aktivan = 1 AND p.OJStanicaID IS NULL
            HAVING COUNT(*) > 0;');

-- 57. Radnik i kalendarski mesec sa manje smena od mesečnog minimuma u planu (KP-26-12-14; isto kao kraj reda gantograma i prozor
--     Turnus radnika – TurnusPlan.MesecniMinimum): minimum = BrojSmena × (dani plana u mesecu − dani odsustva) / dani u mesecu, naniže.
--     Odsustvo koje smanjuje minimum: GO, SD, BO, OS, SL (krsna slava, OP_068) i lekarski celog dana (LP bez vremena u OP_vOdsustvoPlan); kod kuće, IL i IP ne.
--     Smena = D / N sa vremenom, pravilo se broji (Smena = 1 ili tip I), nije otkazana, bez odsustva. Turnus meseca = turnus poslednjeg dana plana.
--     OP_077: noćna se broji 0,5 dana početka i 0,5 sledećeg dana (i u sledećem mesecu) – isto kao TurnusPlan.UdeoUMesecu; zbir može biti npr. 15,5.
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
   AND OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'Potvrdjeno') IS NOT NULL
    EXEC (N'SELECT N''57. Ispod mesečnog minimuma (plan)'' AS Provera, x.DeSifra, o.Naziv, x.Godina, x.Mesec, t.Naziv AS Turnus, m.BrojSmena AS MinimumPravila,
                   x.DanaPlana, x.DanaOdsustva, ISNULL(s.Smena, 0) AS Smena, m.BrojSmena * (x.DanaPlana - x.DanaOdsustva) / x.DanaUMesecu AS Minimum
            FROM (SELECT y.DeSifra, y.Godina, y.Mesec, MAX(y.Datum) AS Poslednji, COUNT(*) AS DanaPlana,
                         DAY(DATEADD(day, -1, DATEADD(month, DATEDIFF(month, 0, MIN(y.Datum)) + 1, 0))) AS DanaUMesecu,
                         SUM(y.Odsutan) AS DanaOdsustva, SUM(y.Smena) AS Smena
                  FROM (SELECT pd.DeSifra, YEAR(pd.Datum) AS Godina, MONTH(pd.Datum) AS Mesec, CAST(pd.Datum AS datetime) AS Datum,
                               CASE WHEN pd.Odsustvo IN (''GO'', ''SD'', ''BO'', ''OS'', ''SL'') THEN 1
                                    WHEN pd.Odsustvo = ''LP''
                                         AND (EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = pd.DeSifra AND a.Kod = ''LP'' AND a.Potvrdjeno = 1
                                                      AND a.[Od] <= pd.Datum AND a.[Do] >= pd.Datum AND (a.OdVreme IS NULL OR a.DoVreme IS NULL))
                                              OR NOT EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan a WHERE a.DeSifra = pd.DeSifra AND a.Kod = ''LP'' AND a.Potvrdjeno = 1
                                                      AND a.[Od] <= pd.Datum AND a.[Do] >= pd.Datum)) THEN 1
                                    ELSE 0 END AS Odsutan,
                               CASE WHEN pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL AND pd.[Do] IS NOT NULL AND pd.Status <> ''X'' AND pd.Odsustvo IS NULL
                                         AND (r.Smena = 1 OR r.Tip = ''I'') THEN 1 ELSE 0 END AS Smena
                        FROM planiranje.OP_TurnusPlanDan pd
                        JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = pd.PraviloDanID) y
                  GROUP BY y.DeSifra, y.Godina, y.Mesec) x
            JOIN planiranje.OP_TurnusPlanDan p ON p.DeSifra = x.DeSifra AND p.Datum = x.Poslednji
            JOIN planiranje.OP_Turnus t ON t.ID = p.TurnusID
            JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = x.DeSifra
            LEFT JOIN (SELECT u.DeSifra, u.Godina, u.Mesec, SUM(u.Udeo) AS Smena
                       FROM (SELECT pd.DeSifra, YEAR(pd.Datum) AS Godina, MONTH(pd.Datum) AS Mesec, CASE WHEN pd.Tip = ''N'' THEN 0.5 ELSE 1.0 END AS Udeo
                             FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = pd.PraviloDanID
                             WHERE pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL AND pd.[Do] IS NOT NULL AND pd.Status <> ''X'' AND pd.Odsustvo IS NULL AND (r.Smena = 1 OR r.Tip = ''I'')
                             UNION ALL
                             SELECT pd.DeSifra, YEAR(DATEADD(day, 1, pd.Datum)), MONTH(DATEADD(day, 1, pd.Datum)), 0.5
                             FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.OP_TurnusPraviloDan r ON r.ID = pd.PraviloDanID
                             WHERE pd.Tip = ''N'' AND pd.[Od] IS NOT NULL AND pd.[Do] IS NOT NULL AND pd.Status <> ''X'' AND pd.Odsustvo IS NULL AND (r.Smena = 1 OR r.Tip = ''I'')) u
                       GROUP BY u.DeSifra, u.Godina, u.Mesec) s ON s.DeSifra = x.DeSifra AND s.Godina = x.Godina AND s.Mesec = x.Mesec
            WHERE ISNULL(s.Smena, 0) < m.BrojSmena * (x.DanaPlana - x.DanaOdsustva) / x.DanaUMesecu
            ORDER BY x.Godina, x.Mesec, o.Naziv;');

-- 58. Samo informacija: aktivan radnik u planiranju sa turnusom bez krsne slave (OP_068, forma Krsne slave).
IF OBJECT_ID(N'planiranje.OP_OsobljeSlava', N'U') IS NOT NULL
    EXEC (N'SELECT N''58. Info: radnik sa turnusom bez slave'' AS Provera, p.DeSifra, o.Naziv, p.TurnusID
            FROM planiranje.OP_OsobljePlan p
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = p.DeSifra
            WHERE p.Aktivan = 1 AND p.TurnusID IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeSlava s WHERE s.DeSifra = p.DeSifra)
            ORDER BY o.Naziv;');

-- 59. Slava sa neispravnim datumom ili bez datuma i bez pokretnog praznika (CHECK CK_OP_Slava_Datum to ne dozvoljava; provera i
--     za pokretni praznik bez reda u OP_SlavaPokretna i za datum koji funkcija ne može da izračuna ove godine).
IF OBJECT_ID(N'planiranje.OP_Slava', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_fDatumSlave', N'FN') IS NOT NULL
    EXEC (N'SELECT N''59. Slava bez ispravnog datuma'' AS Provera, s.ID, s.Naziv, s.Dan, s.Mesec, s.Pokretna, s.Aktivna,
                   (SELECT COUNT(*) FROM planiranje.OP_OsobljeSlava os WHERE os.SlavaID = s.ID) AS Radnika
            FROM planiranje.OP_Slava s
            WHERE (s.Pokretna IS NULL AND (s.Dan IS NULL OR s.Mesec IS NULL OR s.Mesec NOT BETWEEN 1 AND 12
                     OR s.Dan NOT BETWEEN 1 AND CASE WHEN s.Mesec = 2 THEN 28 WHEN s.Mesec IN (4, 6, 9, 11) THEN 30 ELSE 31 END))
               OR (s.Pokretna IS NOT NULL AND (s.Dan IS NOT NULL OR s.Mesec IS NOT NULL
                     OR NOT EXISTS (SELECT 1 FROM planiranje.OP_SlavaPokretna p WHERE p.Kod = s.Pokretna)))
               OR planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE())) IS NULL
            ORDER BY s.Naziv;');

-- 60. Smena u planu na dan slave radnika (dan slave je neradni dan, Kod SL; OP_068). Rešenje: Turnusi, Generisanje – Osveži odsustva
--     (red generatora se usklađuje sam; ručno menjan ili potvrđen dan se samo navodi).
IF OBJECT_ID(N'planiranje.OP_OsobljeSlava', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NOT NULL
   AND COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NOT NULL
    EXEC (N'SELECT N''60. Smena na dan slave'' AS Provera, pd.ID AS PlanDanID, pd.DeSifra, o.Naziv, pd.Datum, pd.Tip, pd.Status, pd.PromenioUloga,
                   pd.Odsustvo, a.Napomena AS Slava
            FROM planiranje.OP_TurnusPlanDan pd
            JOIN planiranje.OP_vOdsustvoPlan a ON a.Izvor = N''SLAVA'' AND a.DeSifra = pd.DeSifra AND a.[Od] = pd.Datum
            LEFT JOIN planiranje.OP_vOsoblje o ON o.DeSifra = pd.DeSifra
            WHERE pd.Tip IN (''D'', ''N'') AND pd.[Od] IS NOT NULL AND pd.Status <> ''X'' AND pd.Odsustvo IS NULL
            ORDER BY o.Naziv, pd.Datum;');

-- 61. Samo informacija (OP_077): stavka turnusa sa noćnom (tip N, ne „jednom u periodu“) posle koje (ciklično) ne sledi odmor iz noćne
--     (tip R). Forma Turnusi pri čuvanju samo upozorava; dan posle noćne je tada sledeća stavka turnusa.
IF COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NOT NULL
    EXEC (N'SELECT N''61. Info: noćna bez odmora iz noćne posle'' AS Provera, t.ID AS TurnusID, t.Naziv AS Turnus, t.Aktivan, s.RB, p.Naziv AS Pravilo,
                   (SELECT p2.Naziv FROM planiranje.OP_TurnusStavka s2 JOIN planiranje.OP_TurnusPraviloDan p2 ON p2.ID = s2.PraviloDanID
                    WHERE s2.TurnusID = s.TurnusID AND s2.RB = CASE WHEN s.RB = (SELECT MAX(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID)
                                                                   THEN (SELECT MIN(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID)
                                                                   ELSE (SELECT MIN(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID AND x.RB > s.RB) END) AS Sledeca
            FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_Turnus t ON t.ID = s.TurnusID JOIN planiranje.OP_TurnusPraviloDan p ON p.ID = s.PraviloDanID
            WHERE p.Tip = ''N'' AND s.JednomUPeriodu = 0
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s2 JOIN planiranje.OP_TurnusPraviloDan p2 ON p2.ID = s2.PraviloDanID
                              WHERE s2.TurnusID = s.TurnusID AND p2.Tip = ''R''
                                AND s2.RB = CASE WHEN s.RB = (SELECT MAX(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID)
                                                 THEN (SELECT MIN(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID)
                                                 ELSE (SELECT MIN(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID AND x.RB > s.RB) END)
            ORDER BY t.Naziv, s.RB;');
GO