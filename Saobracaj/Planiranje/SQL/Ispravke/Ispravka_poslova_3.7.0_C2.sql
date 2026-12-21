-- Ispravka 3.7.0, odeljak C2 (M6 – događaji): nevezani događaji ranijih poruka iste niti vezuju se za posao niti (isto pravilo kao kod 3.7.0 – DogadjajiNiti).
-- Izvor liste: Claude Code 21.12.2026. – rezultati.jsonl servera (1.11.–21.12.) → mail događaja (tip + rečenica + vreme obrade), zaglavlja arhiva\INBOX\<UID>.eml
-- (Message-ID / In-Reply-To / References), naslov niti bez RE/FW. Posao se vezuje samo kada SVE poruke niti (±14 dana) imaju TAČNO JEDAN posao (pripojen → posao kome je pripojen):
--   veza po Message-ID (odgovor u niti) ili po istom naslovu niti koji nije opšti (dnevni avizo, plan nedelje, „Kopija Nova najava KP.xlsx“ – samo uz oznaku voza);
--   dodatno jedina oznaka voza naslova = referenca posla (SAD-HER 88 → 2023). Naslov sa dve oznake voza („HER-SAD 95 / SAD-HER 94“) se ne vezuje.
-- Menja samo planiranje.tmpJobsDogadjaj.JobID (polja poslova se ne menjaju); samo redovi JobID IS NULL, Izvor Agent; posao aktivan (nije PRIPOJEN), bez NajavaID.
-- Rezervna kopija: planiranje.bkp_370_C2_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @L TABLE (DogadjajID int PRIMARY KEY, JobID int, UID int, Razlog nvarchar(60));
INSERT @L VALUES
(3889, 1734, 911, N'message-id'),
(3890, 1734, 911, N'message-id'),
(3908, 1794, 957, N'message-id'),
(3910, 1794, 964, N'message-id'),
(3911, 3477, 970, N'message-id'),
(3974, 1794, 1035, N'message-id'),
(4091, 8752, 1048, N'message-id'),
(4092, 8752, 1048, N'message-id'),
(4265, 3482, 1067, N'naslov'),
(4295, 3482, 1149, N'naslov'),
(4300, 1735, 1158, N'message-id'),
(4307, 1932, 1164, N'message-id'),
(4308, 1932, 1164, N'message-id'),
(4309, 1932, 1165, N'message-id'),
(4310, 1871, 1167, N'message-id'),
(4316, 1932, 1181, N'message-id'),
(4317, 1932, 1181, N'message-id'),
(4534, 1963, 1235, N'message-id'),
(4727, 4892, 1265, N'naslov'),
(4737, 1871, 1281, N'message-id'),
(4738, 1871, 1281, N'message-id'),
(5278, 3482, 1441, N'message-id'),
(5279, 3482, 1441, N'message-id'),
(5678, 4892, 1472, N'naslov'),
(5686, 1735, 1485, N'message-id'),
(5687, 1735, 1485, N'message-id'),
(5692, 2407, 1504, N'message-id'),
(5693, 2407, 1504, N'message-id'),
(5694, 3477, 1506, N'message-id'),
(5706, 1858, 1546, N'message-id'),
(5707, 1858, 1547, N'message-id'),
(5709, 2407, 1552, N'message-id'),
(5721, 3482, 1597, N'message-id'),
(5726, 3482, 1652, N'message-id'),
(5731, 1937, 1675, N'message-id'),
(5732, 3472, 1681, N'naslov'),
(5733, 3472, 1681, N'naslov'),
(5896, 1735, 1741, N'message-id'),
(5913, 1735, 1759, N'message-id'),
(5940, 3478, 1802, N'message-id'),
(7281, 2612, 1882, N'message-id'),
(7288, 1735, 1896, N'message-id'),
(7297, 2612, 1922, N'message-id'),
(7305, 2546, 1952, N'message-id'),
(7316, 2612, 1967, N'message-id'),
(7955, 1735, 2006, N'message-id'),
(7966, 4048, 2047, N'message-id'),
(7967, 4048, 2047, N'message-id'),
(7968, 4048, 2047, N'message-id'),
(7970, 3477, 2059, N'message-id'),
(7971, 3477, 2059, N'message-id'),
(7972, 3477, 2059, N'message-id'),
(7973, 3477, 2059, N'message-id'),
(7978, 1731, 2072, N'message-id'),
(7986, 1731, 2104, N'message-id'),
(8017, 4788, 2188, N'message-id'),
(8027, 2612, 2225, N'message-id'),
(8694, 4892, 2533, N'message-id'),
(8711, 1937, 2611, N'message-id'),
(8740, 8650, 2727, N'naslov'),
(8743, 8649, 2745, N'message-id'),
(8744, 8649, 2745, N'message-id'),
(8749, 3481, 2766, N'message-id'),
(8750, 3481, 2766, N'message-id'),
(9460, 4892, 2801, N'message-id'),
(9465, 3481, 2809, N'message-id'),
(9466, 3481, 2809, N'message-id'),
(9467, 3481, 2809, N'message-id'),
(9469, 4892, 2812, N'message-id'),
(9470, 4892, 2812, N'message-id'),
(9482, 3471, 2830, N'naslov'),
(10333, 8650, 2948, N'naslov'),
(10408, 1937, 3132, N'message-id'),
(10409, 1937, 3132, N'message-id'),
(10410, 1937, 3132, N'message-id'),
(10411, 1937, 3132, N'message-id'),
(10412, 1937, 3132, N'message-id'),
(10724, 5813, 3205, N'message-id'),
(10725, 5813, 3205, N'message-id'),
(10985, 2546, 3348, N'message-id'),
(11511, 2546, 3399, N'message-id'),
(11512, 2546, 3399, N'message-id'),
(11518, 5103, 3443, N'naslov'),
(11520, 8650, 3449, N'naslov'),
(11534, 2546, 3478, N'message-id'),
(11535, 2546, 3478, N'message-id'),
(12156, 3710, 3558, N'message-id'),
(12162, 8650, 3605, N'naslov'),
(12164, 4934, 3611, N'message-id'),
(12165, 4934, 3611, N'message-id'),
(12180, 3710, 3672, N'message-id'),
(13322, 4934, 3768, N'message-id'),
(13323, 4934, 3768, N'message-id'),
(13822, 4550, 3855, N'message-id'),
(13826, 4934, 3876, N'message-id'),
(13827, 4934, 3876, N'message-id'),
(14398, 3484, 4017, N'message-id'),
(14400, 8649, 4052, N'message-id'),
(14712, 8652, 4116, N'message-id'),
(14713, 8652, 4116, N'message-id'),
(14981, 8650, 4206, N'naslov'),
(14982, 8650, 4206, N'naslov'),
(14984, 8650, 4211, N'naslov'),
(14985, 8650, 4211, N'naslov'),
(14988, 8650, 4230, N'naslov'),
(14989, 8650, 4231, N'naslov'),
(14990, 8650, 4231, N'naslov'),
(15581, 5105, 4368, N'message-id'),
(15582, 7554, 4371, N'message-id'),
(15689, 8752, 4495, N'message-id'),
(3886, 1794, 903, N'oznaka SADHER83'),
(8019, 2023, 2198, N'oznaka SADHER88'),
(8068, 2023, 2368, N'oznaka SADHER88'),
(9455, 3710, 2797, N'oznaka HERSAD91'),
(9456, 3710, 2797, N'oznaka HERSAD91'),
(14977, 5105, 4172, N'oznaka SADHER94'),
(15579, 5105, 4367, N'oznaka SADHER94'),
(15580, 5105, 4367, N'oznaka SADHER94');

IF OBJECT_ID('planiranje.bkp_370_C2_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_370_C2_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.ID IN (SELECT DogadjajID FROM @L);

SELECT N'PRE' Stanje, COUNT(*) Ukupno, SUM(CASE WHEN JobID IS NOT NULL THEN 1 ELSE 0 END) Vezani FROM planiranje.tmpJobsDogadjaj;

BEGIN TRANSACTION;
-- posao mora postojati, biti aktivan i bez najave; inače se taj red preskače
DELETE l FROM @L l WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs j WHERE j.ID = l.JobID AND j.Izvor = 'Agent' AND ISNULL(j.StanjeGrupe1, '') <> N'PRIPOJEN'
                                     AND j.PripojenPoslu IS NULL AND j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL);
DECLARE @lista int = (SELECT COUNT(*) FROM @L);
UPDATE e SET JobID = l.JobID FROM planiranje.tmpJobsDogadjaj e JOIN @L l ON l.DogadjajID = e.ID WHERE e.JobID IS NULL AND e.Izvor = 'Agent';
DECLARE @n int = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT l.JobID, NULL, NULL, NULL, NULL, NULL, 'ISPRAVKA', N'Ispravka 3.7.0 (C2): naknadno vezano ' + CAST(COUNT(*) AS nvarchar(10)) + N' događaja iz niti (UID ' + CAST(l.UID AS nvarchar(10)) + N', ' + MIN(l.Razlog) + N')', SYSDATETIME(), 'Agent'
FROM @L l JOIN planiranje.tmpJobsDogadjaj e ON e.ID = l.DogadjajID AND e.JobID = l.JobID GROUP BY l.JobID, l.UID;
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj e JOIN @L l ON l.DogadjajID = e.ID WHERE ISNULL(e.JobID, 0) <> l.JobID);
SELECT N'POSLE' Stanje, COUNT(*) Ukupno, SUM(CASE WHEN JobID IS NOT NULL THEN 1 ELSE 0 END) Vezani, @lista Lista, @n Vezano, @e1 Razlika FROM planiranje.tmpJobsDogadjaj;
IF @n <> @lista OR @e1 <> 0 OR @n > 118
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
