-- Ten made-up people on the leaderboard, so it can be seen full before anyone has three closes behind them.  For a
-- developer's own database only: Start-LocalLedger.ps1 -SampleLeaderboard Add (or Remove) runs it, with @add 1 or 0.
-- Their households don't exist, so the ledger leaves their entries and days as they are, and scores them as it does anyone's.
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @people TABLE (Number int PRIMARY KEY, DisplayName nvarchar(24), PublicName nvarchar(32), Days int, Mean float, Deviation float);
INSERT @people VALUES
    (1, N'Quiet Tern', N'Steady 30', 23, 0.0011, 0.0043),
    (2, N'Marsh Wren', N'Low and slow', 22, 0.0008, 0.0037),
    (3, N'Bluebill', N'Big fifty', 19, 0.0016, 0.0083),
    (4, N'Old Compass', N'Personal index', 23, 0.0009, 0.0072),
    (5, N'Tall Pines', N'Index minus energy', 21, 0.0006, 0.0069),
    (6, N'Harbor Light', N'Hundred names', 14, 0.0005, 0.0052),
    (7, N'North Fork', N'Sleep well', 23, 0.0002, 0.0026),
    (8, N'Second Wind', N'Bold', 11, -0.0012, 0.0110),
    (9, N'Paper Kite', N'First try', 1, 0.0030, 0.0040),
    (10, N'Dry Creek', N'All cash', 6, 0, 0);

DECLARE @ids TABLE (Number int PRIMARY KEY, ProfileId uniqueidentifier);
INSERT @ids SELECT Number, CONVERT(uniqueidentifier, HASHBYTES('MD5', CONCAT('tangent-atlas/sample-leaderboard/', Number))) FROM @people;

DELETE community.Standing WHERE ProfileId IN (SELECT ProfileId FROM @ids);
DELETE community.EntryDay WHERE ProfileId IN (SELECT ProfileId FROM @ids);
DELETE community.Entry WHERE ProfileId IN (SELECT ProfileId FROM @ids);
DELETE community.NameClaim WHERE ProfileId IN (SELECT ProfileId FROM @ids);
DELETE community.ProfileIdentity WHERE ProfileId IN (SELECT ProfileId FROM @ids);
DELETE community.Profile WHERE ProfileId IN (SELECT ProfileId FROM @ids);

IF @add = 1
BEGIN
    DECLARE @now datetimeoffset = SYSDATETIMEOFFSET();
    DECLARE @today date = CONVERT(date, @now AT TIME ZONE 'Eastern Standard Time');
    INSERT community.Profile (ProfileId, DisplayName, AvatarId, CreatedAt, NameChangedAt) SELECT ids.ProfileId, people.DisplayName, NULL, @now, @now FROM @people AS people JOIN @ids AS ids ON ids.Number = people.Number;
    INSERT community.ProfileIdentity (Issuer, Subject, ProfileId) SELECT N'sample', CONVERT(nvarchar(36), ProfileId), ProfileId FROM @ids;
    INSERT community.Entry (ProfileId, TenantId, PortfolioId, PublicName, PublishedAt)
        SELECT ids.ProfileId, NEWID(), NEWID(), people.PublicName, DATEADD(day, -40, @now) FROM @people AS people JOIN @ids AS ids ON ids.Number = people.Number;

    -- Each one's latest weekdays before today.  The returns look random and are the same every time for a given day.
    WITH Back AS (SELECT 1 AS Offset UNION ALL SELECT Offset + 1 FROM Back WHERE Offset < 60),
        Weekdays AS (
            SELECT DATEADD(day, -Offset, @today) AS Date, ROW_NUMBER() OVER (ORDER BY Offset) AS Age
            FROM Back WHERE DATEDIFF(day, '19000101', DATEADD(day, -Offset, @today)) % 7 < 5)
    INSERT community.EntryDay (ProfileId, Date, [Return], RiskFreeReturn)
        SELECT ids.ProfileId, weekdays.Date,
            people.Mean + people.Deviation * SQRT(3) * (ABS(CONVERT(bigint, CONVERT(int, HASHBYTES('MD5', CONCAT(people.Number, '/', CONVERT(char(8), weekdays.Date, 112)))))) % 20001 / 10000.0 - 1),
            0.00015
        FROM @people AS people JOIN @ids AS ids ON ids.Number = people.Number JOIN Weekdays AS weekdays ON weekdays.Age <= people.Days;

    -- A board from just over a week ago to have moved from.
    DECLARE @before date = DATEADD(day, -8, @today);
    IF NOT EXISTS (SELECT * FROM community.Board WHERE BoardDate = @before) INSERT community.Board (BoardDate, IsFinal, PostedAt) VALUES (@before, 1, @now);
    INSERT community.Standing (BoardDate, ProfileId, SharpeRatio, TotalReturn, Volatility, MaximumDrawdown, Days)
        SELECT @before, ProfileId, AVG(CONVERT(float, [Return] - RiskFreeReturn)) / STDEV(CONVERT(float, [Return] - RiskFreeReturn)) * SQRT(252), NULL, NULL, NULL, COUNT(*)
        FROM community.EntryDay WHERE Date <= @before AND ProfileId IN (SELECT ProfileId FROM @ids)
        GROUP BY ProfileId HAVING STDEV(CONVERT(float, [Return])) > 0;

    -- The server posts the latest again when it starts.
    DELETE community.Standing WHERE BoardDate > @before;
    DELETE community.Board WHERE BoardDate > @before;
END;

COMMIT;
