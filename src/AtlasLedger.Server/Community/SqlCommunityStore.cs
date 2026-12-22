// <copyright file="SqlCommunityStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Ranking;
    using Microsoft.Data.SqlClient;

    /// <summary>
    /// Profiles and entries in the ledger's database (the <c>community</c> schema, created by the schema's migrations).  Every
    /// change takes one lock for the whole schema first, held to the end of its transaction, so each is decided on what the one
    /// before it left: two people asking for one name, or publishing one portfolio, can't both get it.  Changes are rare and
    /// take milliseconds, so taking turns costs nothing that anyone would notice, and it holds when a deployment has two
    /// servers running for a moment.
    /// </summary>
    public sealed class SqlCommunityStore : ICommunityStore
    {
        /// <summary>Takes down an entry with everything measured from it.</summary>
        private const string DeleteEntry = """
            DELETE community.Entry WHERE ProfileId = @profile;
            DELETE community.EntryDay WHERE ProfileId = @profile;
            DELETE community.Standing WHERE ProfileId = @profile;
            """;

        /// <summary>The wait before trying again when the database isn't answering: short, because a person is waiting.</summary>
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

        private readonly string connectionString;

        /// <summary>Initializes a new instance of the <see cref="SqlCommunityStore"/> class.</summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlCommunityStore(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <inheritdoc/>
        public Task<StoredProfile?> FindProfileAsync(PersonIdentity person, CancellationToken cancellationToken) =>
            this.ReadAsync(connection => FindProfileAsync(connection, null, person, cancellationToken), cancellationToken);

        /// <inheritdoc/>
        public Task<(DisplayNameOutcome Outcome, StoredProfile? Profile)> SetDisplayNameAsync(PersonIdentity person, string displayName, DateTimeOffset now, CancellationToken cancellationToken) =>
            this.ChangeAsync(
                async (connection, transaction) =>
                {
                    var profile = await FindProfileAsync(connection, transaction, person, cancellationToken).ConfigureAwait(false);
                    if (profile?.DisplayName == displayName)
                    {
                        return (DisplayNameOutcome.Set, profile);
                    }

                    var key = DisplayNameRules.KeyOf(displayName);
                    var outcome = CommunityRules.DecideName(profile, await FindClaimAsync(connection, transaction, key, cancellationToken).ConfigureAwait(false), now);
                    if (outcome != DisplayNameOutcome.Set)
                    {
                        return (outcome, profile);
                    }

                    if (profile == null)
                    {
                        profile = new StoredProfile(Guid.NewGuid(), displayName, null, now);
                        await using var insert = Command(
                            connection,
                            transaction,
                            """
                            INSERT community.Profile (ProfileId, DisplayName, AvatarId, CreatedAt, NameChangedAt) VALUES (@profile, @name, NULL, @now, @now);
                            INSERT community.ProfileIdentity (Issuer, Subject, ProfileId) VALUES (@issuer, @subject, @profile);
                            """);
                        AddPerson(insert, person);
                        insert.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                        insert.Parameters.Add("@name", SqlDbType.NVarChar, DisplayNameRules.LongestDisplayName).Value = displayName;
                        insert.Parameters.Add("@now", SqlDbType.DateTimeOffset).Value = now;
                        await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await SaveClaimAsync(connection, transaction, DisplayNameRules.KeyOf(profile.DisplayName), new NameClaim(profile.ProfileId, now + CommunityRules.NameReservation), cancellationToken).ConfigureAwait(false);
                        profile = profile with { DisplayName = displayName, NameChangedAt = now };
                        await using var update = Command(connection, transaction, "UPDATE community.Profile SET DisplayName = @name, NameChangedAt = @now WHERE ProfileId = @profile;");
                        update.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                        update.Parameters.Add("@name", SqlDbType.NVarChar, DisplayNameRules.LongestDisplayName).Value = displayName;
                        update.Parameters.Add("@now", SqlDbType.DateTimeOffset).Value = now;
                        await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    // After the old name is given up, because a new spelling of the same name has the same key.
                    await SaveClaimAsync(connection, transaction, key, new NameClaim(profile.ProfileId, null), cancellationToken).ConfigureAwait(false);
                    return (outcome, (StoredProfile?)profile);
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<StoredProfile?> SetAvatarAsync(PersonIdentity person, byte[]? png, DateTimeOffset now, CancellationToken cancellationToken) =>
            this.ChangeAsync(
                async (connection, transaction) =>
                {
                    if (await FindProfileAsync(connection, transaction, person, cancellationToken).ConfigureAwait(false) is not { } profile)
                    {
                        return null;
                    }

                    await using var command = Command(
                        connection,
                        transaction,
                        """
                        DELETE community.Avatar WHERE AvatarId = @before;
                        IF @avatar IS NOT NULL INSERT community.Avatar (AvatarId, ProfileId, Png, UploadedAt) VALUES (@avatar, @profile, @png, @now);
                        UPDATE community.Profile SET AvatarId = @avatar WHERE ProfileId = @profile;
                        """);
                    command.Parameters.Add("@before", SqlDbType.UniqueIdentifier).Value = (object?)profile.AvatarId ?? DBNull.Value;
                    profile = profile with { AvatarId = png == null ? null : Guid.NewGuid() };
                    command.Parameters.Add("@avatar", SqlDbType.UniqueIdentifier).Value = (object?)profile.AvatarId ?? DBNull.Value;
                    command.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                    command.Parameters.Add("@png", SqlDbType.VarBinary, -1).Value = (object?)png ?? DBNull.Value;
                    command.Parameters.Add("@now", SqlDbType.DateTimeOffset).Value = now;
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    return (StoredProfile?)profile;
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<byte[]?> ReadAvatarAsync(Guid avatarId, CancellationToken cancellationToken) =>
            this.ReadAsync(
                async connection =>
                {
                    await using var command = Command(connection, null, "SELECT Png FROM community.Avatar WHERE AvatarId = @avatar;");
                    command.Parameters.Add("@avatar", SqlDbType.UniqueIdentifier).Value = avatarId;
                    return (byte[]?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<LeaderboardEntry?> FindEntryAsync(PersonIdentity person, CancellationToken cancellationToken) =>
            this.ReadAsync(
                async connection => await FindProfileAsync(connection, null, person, cancellationToken).ConfigureAwait(false) is { } profile
                    ? await FindEntryAsync(connection, null, profile.ProfileId, cancellationToken).ConfigureAwait(false)
                    : null,
                cancellationToken);

        /// <inheritdoc/>
        public Task<(PublishOutcome Outcome, LeaderboardEntry? Entry)> PublishAsync(PersonIdentity person, LeaderboardEntry requested, string wording, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(requested);
            return this.ChangeAsync(
                async (connection, transaction) =>
                {
                    if (await FindProfileAsync(connection, transaction, person, cancellationToken).ConfigureAwait(false) is not { } profile)
                    {
                        return (PublishOutcome.NoProfile, null);
                    }

                    await using (var others = Command(connection, transaction, "SELECT COUNT(*) FROM community.Entry WHERE TenantId = @tenant AND PortfolioId = @portfolio AND ProfileId <> @profile;"))
                    {
                        others.Parameters.Add("@tenant", SqlDbType.UniqueIdentifier).Value = requested.TenantId;
                        others.Parameters.Add("@portfolio", SqlDbType.UniqueIdentifier).Value = requested.PortfolioId;
                        others.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                        if ((int)(await others.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))! > 0)
                        {
                            return (PublishOutcome.PublishedByAnother, null);
                        }
                    }

                    var current = await FindEntryAsync(connection, transaction, profile.ProfileId, cancellationToken).ConfigureAwait(false);
                    var (entry, consent) = CommunityRules.Publish(current, requested, wording);

                    // Only a new start loses what was measured: a new name doesn't.
                    var delete = entry.PublishedAt == current?.PublishedAt ? "DELETE community.Entry WHERE ProfileId = @profile;" : DeleteEntry;
                    await using (var save = Command(connection, transaction, delete + " INSERT community.Entry (ProfileId, TenantId, PortfolioId, PublicName, PublishedAt) VALUES (@profile, @tenant, @portfolio, @name, @published);"))
                    {
                        save.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                        save.Parameters.Add("@tenant", SqlDbType.UniqueIdentifier).Value = entry.TenantId;
                        save.Parameters.Add("@portfolio", SqlDbType.UniqueIdentifier).Value = entry.PortfolioId;
                        save.Parameters.Add("@name", SqlDbType.NVarChar, DisplayNameRules.LongestPortfolioName).Value = entry.PublicName;
                        save.Parameters.Add("@published", SqlDbType.DateTimeOffset).Value = entry.PublishedAt;
                        await save.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    foreach (var record in consent)
                    {
                        await LogConsentAsync(connection, transaction, profile.ProfileId, record, cancellationToken).ConfigureAwait(false);
                    }

                    return (PublishOutcome.Published, (LeaderboardEntry?)entry);
                },
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveEntryAsync(PersonIdentity person, DateTimeOffset now, CancellationToken cancellationToken) =>
            this.ChangeAsync(
                async (connection, transaction) =>
                {
                    if (await FindProfileAsync(connection, transaction, person, cancellationToken).ConfigureAwait(false) is not { } profile
                        || await FindEntryAsync(connection, transaction, profile.ProfileId, cancellationToken).ConfigureAwait(false) is not { } entry)
                    {
                        return false;
                    }

                    await using var delete = Command(connection, transaction, DeleteEntry);
                    delete.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profile.ProfileId;
                    await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    await LogConsentAsync(connection, transaction, profile.ProfileId, new ConsentRecord(ConsentAction.Removed, entry, now, null), cancellationToken).ConfigureAwait(false);
                    return true;
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<PublishedEntry>> ListEntriesAsync(CancellationToken cancellationToken) =>
            this.ReadAsync(
                async connection =>
                {
                    await using var command = Command(
                        connection,
                        null,
                        """
                        SELECT entry.ProfileId, entry.TenantId, entry.PortfolioId, entry.PublicName, entry.PublishedAt, identified.Issuer, identified.Subject
                        FROM community.Entry AS entry JOIN community.ProfileIdentity AS identified ON identified.ProfileId = entry.ProfileId;
                        """);
                    var rows = await ListAsync(
                        command,
                        row => (ProfileId: row.GetGuid(0), Entry: new LeaderboardEntry(row.GetGuid(1), row.GetGuid(2), row.GetString(3), row.GetDateTimeOffset(4)), Person: new PersonIdentity(row.GetString(5), row.GetString(6))),
                        cancellationToken).ConfigureAwait(false);
                    return (IReadOnlyList<PublishedEntry>)[.. rows.GroupBy(row => (row.ProfileId, row.Entry)).Select(group => new PublishedEntry(group.Key.ProfileId, group.Key.Entry, [.. group.Select(row => row.Person)]))];
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<BoardDay?> FindLatestBoardAsync(CancellationToken cancellationToken) =>
            this.ReadAsync(connection => FindBoardAsync(connection, null, null, cancellationToken), cancellationToken);

        /// <inheritdoc/>
        public Task PostBoardAsync(BoardDay board, IReadOnlyList<(PublishedEntry Entry, IReadOnlyList<EntryDay> Days)> entries, IReadOnlyList<PublishedEntry> ended, DateTimeOffset now, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(board);
            ArgumentNullException.ThrowIfNull(entries);
            ArgumentNullException.ThrowIfNull(ended);
            return this.ChangeAsync(
                async (connection, transaction) =>
                {
                    if (await FindBoardAsync(connection, transaction, board.Date, cancellationToken).ConfigureAwait(false) is { IsFinal: true })
                    {
                        return false;
                    }

                    foreach (var gone in ended)
                    {
                        if (await IsUnchangedAsync(gone).ConfigureAwait(false))
                        {
                            await using var delete = Command(connection, transaction, DeleteEntry);
                            delete.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = gone.ProfileId;
                            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            await LogConsentAsync(connection, transaction, gone.ProfileId, new ConsentRecord(ConsentAction.Ended, gone.Entry, now, null), cancellationToken).ConfigureAwait(false);
                        }
                    }

                    var posted = await ReadDaysAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
                    foreach (var (entry, days) in entries)
                    {
                        var there = posted[entry.ProfileId].Select(day => day.Date).ToHashSet();
                        var writes = days.Where(day => LeaderboardRules.Writes(day, there.Contains(day.Date), board)).ToArray();
                        if (writes.Length == 0 || !await IsUnchangedAsync(entry).ConfigureAwait(false))
                        {
                            continue;
                        }

                        foreach (var day in writes)
                        {
                            await using var write = Command(
                                connection,
                                transaction,
                                """
                                DELETE community.EntryDay WHERE ProfileId = @profile AND Date = @date;
                                INSERT community.EntryDay (ProfileId, Date, [Return], RiskFreeReturn) VALUES (@profile, @date, @return, @riskFree);
                                """);
                            write.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = entry.ProfileId;
                            write.Parameters.Add("@date", SqlDbType.Date).Value = day.Date;
                            write.Parameters.Add("@return", SqlDbType.Decimal).Value = day.Return;
                            write.Parameters.Add("@riskFree", SqlDbType.Decimal).Value = day.RiskFreeReturn;
                            await write.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                        }
                    }

                    // Every entry there is, from the days as they now are, so the board agrees with them whatever was written.
                    await using (var replace = Command(
                        connection,
                        transaction,
                        """
                        DELETE community.Standing WHERE BoardDate = @date;
                        DELETE community.Board WHERE BoardDate = @date;
                        INSERT community.Board (BoardDate, IsFinal, PostedAt) VALUES (@date, @final, @now);
                        """))
                    {
                        replace.Parameters.Add("@date", SqlDbType.Date).Value = board.Date;
                        replace.Parameters.Add("@final", SqlDbType.Bit).Value = board.IsFinal;
                        replace.Parameters.Add("@now", SqlDbType.DateTimeOffset).Value = now;
                        await replace.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    posted = await ReadDaysAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
                    await using var profiles = Command(connection, transaction, "SELECT ProfileId FROM community.Entry;");
                    foreach (var profileId in await ListAsync(profiles, row => row.GetGuid(0), cancellationToken).ConfigureAwait(false))
                    {
                        var figures = LeaderboardRules.Score([.. posted[profileId]]);
                        await using var insert = Command(
                            connection,
                            transaction,
                            """
                            INSERT community.Standing (BoardDate, ProfileId, SharpeRatio, TotalReturn, Volatility, MaximumDrawdown, Days)
                            VALUES (@date, @profile, @sharpe, @return, @volatility, @drawdown, @days);
                            """);
                        insert.Parameters.Add("@date", SqlDbType.Date).Value = board.Date;
                        insert.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profileId;
                        insert.Parameters.Add("@sharpe", SqlDbType.Decimal).Value = (object?)figures.SharpeRatio ?? DBNull.Value;
                        insert.Parameters.Add("@return", SqlDbType.Decimal).Value = (object?)figures.TotalReturn ?? DBNull.Value;
                        insert.Parameters.Add("@volatility", SqlDbType.Decimal).Value = (object?)figures.Volatility ?? DBNull.Value;
                        insert.Parameters.Add("@drawdown", SqlDbType.Decimal).Value = (object?)figures.MaximumDrawdown ?? DBNull.Value;
                        insert.Parameters.Add("@days", SqlDbType.Int).Value = figures.Returns;
                        await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    return true;

                    async Task<bool> IsUnchangedAsync(PublishedEntry listed) =>
                        await FindEntryAsync(connection, transaction, listed.ProfileId, cancellationToken).ConfigureAwait(false) is { } entry
                        && entry with { PublicName = listed.Entry.PublicName } == listed.Entry;
                },
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<(BoardDay? Board, IReadOnlyList<Standing> Standings)> ReadBoardAsync(CancellationToken cancellationToken) =>
            this.ReadAsync(
                async connection =>
                {
                    var board = await FindBoardAsync(connection, null, null, cancellationToken).ConfigureAwait(false);
                    await using var command = Command(
                        connection,
                        null,
                        """
                        SELECT profile.ProfileId, profile.DisplayName, profile.AvatarId, profile.NameChangedAt, entry.PublicName,
                            standing.Days, standing.TotalReturn, standing.Volatility, standing.SharpeRatio, standing.MaximumDrawdown, earlier.SharpeRatio
                        FROM community.Entry AS entry
                            JOIN community.Profile AS profile ON profile.ProfileId = entry.ProfileId
                            LEFT JOIN community.Standing AS standing ON standing.BoardDate = @date AND standing.ProfileId = entry.ProfileId
                            LEFT JOIN community.Standing AS earlier ON earlier.BoardDate = (SELECT MAX(BoardDate) FROM community.Board WHERE BoardDate <= DATEADD(day, -@week, @date)) AND earlier.ProfileId = entry.ProfileId;
                        """);
                    command.Parameters.Add("@date", SqlDbType.Date).Value = (object?)board?.Date ?? DBNull.Value;
                    command.Parameters.Add("@week", SqlDbType.Int).Value = LeaderboardRules.DaysInAWeek;
                    var standings = await ListAsync(
                        command,
                        row => new Standing(
                            new StoredProfile(row.GetGuid(0), row.GetString(1), row.IsDBNull(2) ? null : row.GetGuid(2), row.GetDateTimeOffset(3)),
                            row.GetString(4),
                            new PerformanceFigures(row.IsDBNull(5) ? 0 : row.GetInt32(5), Number(row, 6), null, Number(row, 7), Number(row, 8), Number(row, 9)),
                            Number(row, 10)),
                        cancellationToken).ConfigureAwait(false);
                    return (board, (IReadOnlyList<Standing>)standings);
                },
                cancellationToken);

        private static decimal? Number(SqlDataReader row, int column) => row.IsDBNull(column) ? null : row.GetDecimal(column);

        private static async Task<List<T>> ListAsync<T>(SqlCommand command, Func<SqlDataReader, T> read, CancellationToken cancellationToken)
        {
            var rows = new List<T>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(read(reader));
            }

            return rows;
        }

        /// <summary>Finds a day's board, or the latest.</summary>
        private static async Task<BoardDay?> FindBoardAsync(SqlConnection connection, SqlTransaction? transaction, DateOnly? date, CancellationToken cancellationToken)
        {
            await using var command = Command(connection, transaction, "SELECT TOP (1) BoardDate, IsFinal FROM community.Board WHERE @date IS NULL OR BoardDate = @date ORDER BY BoardDate DESC;");
            command.Parameters.Add("@date", SqlDbType.Date).Value = (object?)date ?? DBNull.Value;
            return (await ListAsync(command, row => new BoardDay(row.GetFieldValue<DateOnly>(0), row.GetBoolean(1)), cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        }

        /// <summary>Reads every entry's posted days, oldest first.</summary>
        private static async Task<ILookup<Guid, EntryDay>> ReadDaysAsync(SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
        {
            await using var command = Command(connection, transaction, "SELECT ProfileId, Date, [Return], RiskFreeReturn FROM community.EntryDay ORDER BY ProfileId, Date;");
            var rows = await ListAsync(command, row => (ProfileId: row.GetGuid(0), Day: new EntryDay(row.GetFieldValue<DateOnly>(1), row.GetDecimal(2), row.GetDecimal(3))), cancellationToken).ConfigureAwait(false);
            return rows.ToLookup(row => row.ProfileId, row => row.Day);
        }

        private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string sql) => new(sql, connection, transaction);

        private static void AddPerson(SqlCommand command, PersonIdentity person)
        {
            command.Parameters.Add("@issuer", SqlDbType.NVarChar, 256).Value = person.Issuer;
            command.Parameters.Add("@subject", SqlDbType.NVarChar, 128).Value = person.Subject;
        }

        private static async Task<StoredProfile?> FindProfileAsync(SqlConnection connection, SqlTransaction? transaction, PersonIdentity person, CancellationToken cancellationToken)
        {
            await using var command = Command(
                connection,
                transaction,
                """
                SELECT profile.ProfileId, profile.DisplayName, profile.AvatarId, profile.NameChangedAt
                FROM community.ProfileIdentity AS identified JOIN community.Profile AS profile ON profile.ProfileId = identified.ProfileId
                WHERE identified.Issuer = @issuer AND identified.Subject = @subject;
                """);
            AddPerson(command, person);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                ? new StoredProfile(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetDateTimeOffset(3))
                : null;
        }

        private static async Task<NameClaim?> FindClaimAsync(SqlConnection connection, SqlTransaction transaction, string key, CancellationToken cancellationToken)
        {
            await using var command = Command(connection, transaction, "SELECT ProfileId, ReservedUntil FROM community.NameClaim WHERE NameKey = @key;");
            command.Parameters.Add("@key", SqlDbType.NVarChar, DisplayNameRules.LongestKey).Value = key;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                ? new NameClaim(reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetDateTimeOffset(1))
                : null;
        }

        private static async Task SaveClaimAsync(SqlConnection connection, SqlTransaction transaction, string key, NameClaim claim, CancellationToken cancellationToken)
        {
            await using var command = Command(
                connection,
                transaction,
                """
                DELETE community.NameClaim WHERE NameKey = @key;
                INSERT community.NameClaim (NameKey, ProfileId, ReservedUntil) VALUES (@key, @profile, @until);
                """);
            command.Parameters.Add("@key", SqlDbType.NVarChar, DisplayNameRules.LongestKey).Value = key;
            command.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = claim.ProfileId;
            command.Parameters.Add("@until", SqlDbType.DateTimeOffset).Value = (object?)claim.ReservedUntil ?? DBNull.Value;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task<LeaderboardEntry?> FindEntryAsync(SqlConnection connection, SqlTransaction? transaction, Guid profileId, CancellationToken cancellationToken)
        {
            await using var command = Command(connection, transaction, "SELECT TenantId, PortfolioId, PublicName, PublishedAt FROM community.Entry WHERE ProfileId = @profile;");
            command.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profileId;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                ? new LeaderboardEntry(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetDateTimeOffset(3))
                : null;
        }

        private static async Task LogConsentAsync(SqlConnection connection, SqlTransaction transaction, Guid profileId, ConsentRecord record, CancellationToken cancellationToken)
        {
            await using var command = Command(
                connection,
                transaction,
                """
                INSERT community.ConsentLog (ConsentLogId, ProfileId, OccurredAt, Action, TenantId, PortfolioId, PublicName, Wording)
                VALUES (@log, @profile, @at, @action, @tenant, @portfolio, @name, @wording);
                """);
            command.Parameters.Add("@log", SqlDbType.UniqueIdentifier).Value = Guid.CreateVersion7(record.OccurredAt);
            command.Parameters.Add("@profile", SqlDbType.UniqueIdentifier).Value = profileId;
            command.Parameters.Add("@at", SqlDbType.DateTimeOffset).Value = record.OccurredAt;
            command.Parameters.Add("@action", SqlDbType.NVarChar, 16).Value = record.Action.ToString();
            command.Parameters.Add("@tenant", SqlDbType.UniqueIdentifier).Value = record.Entry.TenantId;
            command.Parameters.Add("@portfolio", SqlDbType.UniqueIdentifier).Value = record.Entry.PortfolioId;
            command.Parameters.Add("@name", SqlDbType.NVarChar, DisplayNameRules.LongestPortfolioName).Value = record.Entry.PublicName;
            command.Parameters.Add("@wording", SqlDbType.NVarChar, 32).Value = (object?)record.Wording ?? DBNull.Value;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private Task<T> ReadAsync<T>(Func<SqlConnection, Task<T>> read, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = new SqlConnection(this.connectionString);
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    return await read(connection).ConfigureAwait(false);
                },
                RetryDelay,
                cancellationToken);

        /// <summary>
        /// Makes a change in a transaction, one at a time across the schema.  A change that was committed but whose answer was
        /// lost is tried again harmlessly: asking for what is already so changes nothing.
        /// </summary>
        private Task<T> ChangeAsync<T>(Func<SqlConnection, SqlTransaction, Task<T>> change, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = new SqlConnection(this.connectionString);
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                    await using (var turn = Command(connection, transaction, "DECLARE @result int; EXEC @result = sp_getapplock @Resource = 'community', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; IF @result < 0 THROW 50000, 'The community schema is busy.', 1;"))
                    {
                        await turn.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    var result = await change(connection, transaction).ConfigureAwait(false);
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return result;
                },
                RetryDelay,
                cancellationToken);
    }
}
