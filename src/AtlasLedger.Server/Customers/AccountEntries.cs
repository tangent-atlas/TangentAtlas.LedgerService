// <copyright file="AccountEntries.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Customers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Trading;
    using TangentAtlas.Brokers;

    /// <summary>
    /// Writes what a person enters by hand in a Play Money account: its opening balance, and what it should hold.  The
    /// person says what they want; which events that takes, and whether the account may be entered by hand at all, is
    /// decided here.  An account at a real institution is never entered by hand: its records are the institution's.
    /// </summary>
    public static class AccountEntries
    {
        /// <summary>The most an account can open with.</summary>
        public const decimal MaximumOpeningBalance = 100_000_000m;

        /// <summary>The most shares, or cash, a holding can have.</summary>
        public const decimal MaximumQuantity = 1_000_000_000m;

        private const int QuantityPlaces = 6;

        /// <summary>Writes an account's opening balance, once: only an account with nothing in the log yet has one.</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">The balance.</param>
        /// <param name="now">The time.</param>
        /// <param name="hasBroker">Whether the ledger reaches a broker.</param>
        /// <returns>What became of it, or what to send to the broker; null when the tenant has no such account.</returns>
        public static EntryDecision? Open(LedgerPartition partition, Guid accountId, OpeningBalanceRequest request, DateTimeOffset now, Func<EventSource, bool> hasBroker)
        {
            ArgumentNullException.ThrowIfNull(hasBroker);
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(request);
            lock (partition.SyncRoot)
            {
                if (partition.FindAccount(accountId) is not { } account)
                {
                    return null;
                }

                var activity = ActivityOf(partition, accountId);
                if (Sent(partition, request.TransactionId, activity) is { } sent)
                {
                    return Decided(sent);
                }

                if (NotByHand(account, activity) is { } reason)
                {
                    return Decided(Refused(request.TransactionId, reason));
                }

                if (request.Amount <= 0m || request.Amount > MaximumOpeningBalance || decimal.Round(request.Amount, 2) != request.Amount)
                {
                    return Decided(Refused(request.TransactionId, $"An opening balance is above zero, at most {MaximumOpeningBalance:N0}, to the cent."));
                }

                if (activity.Length > 0)
                {
                    return Decided(Refused(request.TransactionId, "The account already has entries: only a new account has an opening balance.", isConflict: true));
                }

                if (CashOf(partition) is not { } cashId)
                {
                    return Decided(Refused(request.TransactionId, "The household has no Play Money to hold."));
                }

                // A Play Money brokerage account is held at the Play Money Brokerage: its opening balance is a deposit there.
                if (IsAtBroker(account))
                {
                    return ToBroker(account, hasBroker) is { } refused
                        ? Decided(Refused(request.TransactionId, refused))
                        : new EntryDecision(null, account.ExternalAccountId, account.Node.DisplayName, [new BrokerTransfer($"{request.TransactionId:N}/cash", null, request.Amount)]);
                }

                // What a card or a loan owes is held below zero.
                var amount = account.AccountType is AccountType.CreditCard or AccountType.Loan ? -request.Amount : request.Amount;
                return Decided(Write(partition, request.TransactionId, [Cash(account, cashId, amount, now)], now));
            }
        }

        /// <summary>
        /// Whether a Play Money brokerage account may be opened at its broker, with nothing in it (founder, December 17: the
        /// account is opened first, with no opening balance; once it has its number there, what the person put in is added as a
        /// holding, cash, by <see cref="Change"/>).
        /// </summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="hasBroker">Whether the ledger reaches a broker.</param>
        /// <returns>Why it can't be (Problem), or the account's number and name at the broker; null when the tenant has no such account.</returns>
        public static (string? Problem, string Number, string Name)? OpenAtBroker(LedgerPartition partition, Guid accountId, Func<EventSource, bool> hasBroker)
        {
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(hasBroker);
            lock (partition.SyncRoot)
            {
                if (partition.FindAccount(accountId) is not { } account)
                {
                    return null;
                }

                if (NotByHand(account, ActivityOf(partition, accountId)) is { } reason)
                {
                    return (reason, string.Empty, string.Empty);
                }

                if (!IsAtBroker(account))
                {
                    return ("Only a Play Money brokerage account is held at the Play Money Brokerage.", string.Empty, string.Empty);
                }

                return ToBroker(account, hasBroker) is { } refused
                    ? (refused, string.Empty, string.Empty)
                    : (null, account.ExternalAccountId!, account.Node.DisplayName);
            }
        }

        /// <summary>Writes what it takes for an account to hold what its owner entered.</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">What it should hold.</param>
        /// <param name="now">The time.</param>
        /// <param name="hasBroker">Whether the ledger reaches a broker.</param>
        /// <param name="isListed">Whether the US list, which the Play Money Brokerage offers, has a ticker; null while it isn't loaded, and then not checked.</param>
        /// <returns>What became of it, or what to send to the broker; null when the tenant has no such account.</returns>
        /// <remarks>
        /// What the account holds now is added up from the log, under the tenant's lock, not read from the Position table:
        /// that is the rules' and can be a cycle behind, and a second change sent at once would be measured from the holdings
        /// before the first.
        /// </remarks>
        public static EntryDecision? Change(LedgerPartition partition, Guid accountId, HoldingsChangeRequest request, DateTimeOffset now, Func<EventSource, bool> hasBroker, Func<string, bool>? isListed = null)
        {
            ArgumentNullException.ThrowIfNull(hasBroker);
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(request);
            var wanted = request.Holdings ?? [];
            lock (partition.SyncRoot)
            {
                if (partition.FindAccount(accountId) is not { } account)
                {
                    return null;
                }

                var activity = ActivityOf(partition, accountId);
                if (Sent(partition, request.TransactionId, activity) is { } sent)
                {
                    return Decided(sent);
                }

                if (NotByHand(account, activity) is { } reason)
                {
                    return Decided(Refused(request.TransactionId, reason));
                }

                var held = HeldOf(partition, accountId, activity, now);
                var cashId = CashOf(partition);
                var problems = Problems(partition, account, wanted, request.Cash, held, cashId, isListed);
                if (problems.Count > 0)
                {
                    return Decided(new TransactionOutcome(new TransactionResult(request.TransactionId, TransactionStatus.Refused, null, problems)));
                }

                // A Play Money brokerage account's shares and cash move at the Play Money Brokerage, and come back from it.
                if (IsAtBroker(account))
                {
                    return ToBroker(account, hasBroker) is { } refused
                        ? Decided(Refused(request.TransactionId, refused))
                        : MovesAtBroker(partition, account, request, wanted, held, cashId);
                }

                // Shares come in and go out as transfers (in kind: a flow, not a gain or loss), at the latest price if there is one.
                var moves = wanted
                    .Select(holding => (holding.AssetId, Change: holding.Quantity - held.GetValueOrDefault(holding.AssetId)))
                    .Where(move => move.Change != 0m)
                    .Select(move => Item(partition.FindAsset(move.AssetId)!, move.Change))
                    .ToArray();
                var day = TradingWindow.DayOf(now);
                var events = new List<AccountActivityEvent>();
                if (moves.Where(item => item.Quantity > 0m).ToArray() is { Length: > 0 } incoming)
                {
                    events.Add(new ReceiveAndDeliverEvent { AccountId = accountId, TradeDate = day, Reason = DeliveryReason.TransferIn, Items = incoming });
                }

                if (moves.Where(item => item.Quantity < 0m).ToArray() is { Length: > 0 } outgoing)
                {
                    events.Add(new ReceiveAndDeliverEvent { AccountId = accountId, TradeDate = day, Reason = DeliveryReason.TransferOut, Items = outgoing });
                }

                if (request.Cash is { } cash && cash - held.GetValueOrDefault(cashId!.Value) is var moved and not 0m)
                {
                    events.Add(Cash(account, cashId.Value, moved, now));
                }

                // Already as asked: nothing to write.
                return Decided(events.Count == 0
                    ? new TransactionOutcome(new TransactionResult(request.TransactionId, TransactionStatus.AlreadyCommitted, null, []))
                    : Write(partition, request.TransactionId, events, now));
            }
        }

        /// <summary>Whether an account's activity is the broker's: a brokerage account, not one entered as a balance.</summary>
        private static bool IsAtBroker(Account account) => account.AccountType == AccountType.Brokerage && !account.IsReadOnly;

        /// <summary>Why a brokerage account's entry can't go to its broker; null when it can.</summary>
        private static string? ToBroker(Account account, Func<EventSource, bool> hasBroker)
        {
            if (!hasBroker(account.Institution!.Source))
            {
                return "The Play Money Brokerage isn't reached from here: nothing was entered.";
            }

            return account.ExternalAccountId is { Length: > 0 } ? null : "The account has no number at the Play Money Brokerage.";
        }

        /// <summary>The transfers that make a broker's account hold what was entered, each keyed on the request so a retry moves it once.</summary>
        private static EntryDecision MovesAtBroker(LedgerPartition partition, Account account, HoldingsChangeRequest request, IReadOnlyList<HoldingQuantity> wanted, Dictionary<Guid, decimal> held, Guid? cashId)
        {
            var moves = new List<BrokerTransfer>();
            var problems = new List<string>();
            foreach (var holding in wanted.Where(holding => holding.Quantity != held.GetValueOrDefault(holding.AssetId)))
            {
                if (partition.Symbols.FirstOrDefault(symbol => symbol.NodeId == holding.AssetId && symbol.Scheme == SymbolScheme.Ticker)?.Code is not { } ticker)
                {
                    problems.Add($"Asset {holding.AssetId} has no ticker: the broker can't hold it.");
                    continue;
                }

                // The two IDs run together: 64 characters, the most the Brokerage keeps (PlayMoneyBook.MaximumRequestKeyLength).
                moves.Add(new BrokerTransfer($"{request.TransactionId:N}{holding.AssetId:N}", ticker, holding.Quantity - held.GetValueOrDefault(holding.AssetId)));
            }

            if (request.Cash is { } cash && cash - held.GetValueOrDefault(cashId!.Value) is var moved and not 0m)
            {
                moves.Add(new BrokerTransfer($"{request.TransactionId:N}/cash", null, moved));
            }

            if (problems.Count > 0)
            {
                return Decided(new TransactionOutcome(new TransactionResult(request.TransactionId, TransactionStatus.Refused, null, problems)));
            }

            return moves.Count == 0
                ? Decided(new TransactionOutcome(new TransactionResult(request.TransactionId, TransactionStatus.AlreadyCommitted, null, [])))
                : new EntryDecision(null, account.ExternalAccountId, account.Node.DisplayName, moves);
        }

        private static EntryDecision Decided(TransactionOutcome outcome) => new(outcome, null, null, []);

        private static List<string> Problems(LedgerPartition partition, Account account, IReadOnlyList<HoldingQuantity> wanted, decimal? cash, Dictionary<Guid, decimal> held, Guid? cashId, Func<string, bool>? isListed)
        {
            var problems = new List<string>();
            if (account.IsReadOnly && wanted.Any(holding => holding.Quantity != 0m))
            {
                problems.Add("The account holds only cash: its balance.");
            }

            problems.AddRange(wanted.GroupBy(holding => holding.AssetId).Where(group => group.Count() > 1).Select(group => $"Asset {group.Key} is listed twice."));
            foreach (var holding in wanted)
            {
                if (partition.FindAsset(holding.AssetId) is not { } asset)
                {
                    problems.Add($"Asset {holding.AssetId} isn't one of the tenant's assets.");
                }
                else if (asset.AssetType == AssetType.Cash)
                {
                    problems.Add($"Asset {holding.AssetId} is cash: send it as the account's cash.");
                }
                else if (asset.QuoteCurrency != CurrencyCode.PlayMoney && held.GetValueOrDefault(holding.AssetId) == 0m)
                {
                    problems.Add($"Asset {holding.AssetId} isn't a Play Money listing.");
                }
                else if (holding.Quantity > 0m && held.GetValueOrDefault(holding.AssetId) == 0m && isListed is not null && !IsOffered(account, asset, isListed))
                {
                    // Only what its broker lists can be added; anything else is Not Found (founder, December 15 and 27); what it holds already stays, and can be changed.
                    problems.Add($"{TickerOf(asset) ?? asset.Node.DisplayName}: Not Found.");
                }

                if (holding.Quantity < 0m || holding.Quantity > MaximumQuantity || decimal.Round(holding.Quantity, QuantityPlaces) != holding.Quantity)
                {
                    problems.Add($"Asset {holding.AssetId}: a quantity from 0 to {MaximumQuantity:N0}, to at most {QuantityPlaces} decimal places.");
                }
            }

            if (cash is { } amount)
            {
                if (cashId is null)
                {
                    problems.Add("The household has no Play Money to hold.");
                }

                if (Math.Abs(amount) > MaximumQuantity || decimal.Round(amount, 2) != amount)
                {
                    problems.Add($"Cash: at most {MaximumQuantity:N0}, to the cent.");
                }
                else if (!account.IsReadOnly && amount < 0m)
                {
                    problems.Add("A brokerage account's cash can't be below zero.");
                }
            }

            return problems;
        }

        /// <summary>Whether an account's broker offers an asset: one of its own listings, or on the US list by its ticker.</summary>
        private static bool IsOffered(Account account, Asset asset, Func<string, bool> isListed) =>
            account.Institution!.Listings.Any(listing => listing.AssetId == asset.AssetId) || (TickerOf(asset) is { } ticker && isListed(ticker));

        private static string? TickerOf(Asset asset) =>
            asset.Node.Symbols.Where(symbol => symbol.Scheme == SymbolScheme.Ticker).Select(symbol => symbol.Code).Order(StringComparer.Ordinal).FirstOrDefault();

        /// <summary>
        /// Why an account isn't entered by hand; null when it is.  Its institution is the Play Money broker, and nothing in the
        /// log came to it from a real one: the log can't be changed, so an account moved to the Play Money broker afterwards
        /// is still refused.
        /// </summary>
        private static string? NotByHand(Account account, IReadOnlyList<AccountActivityEvent> activity) =>
            account.Institution?.Source != EventSource.Simulator || activity.Any(item => item.Envelope.Source is EventSource.Schwab or EventSource.Plaid)
                ? "Only a Play Money account is entered by hand: the others come from their institution."
                : null;

        /// <summary>A request already taken, by its key; a key used for something else is a conflict.</summary>
        private static TransactionOutcome? Sent(LedgerPartition partition, Guid transactionId, IReadOnlyList<AccountActivityEvent> activity)
        {
            var rows = partition.Events.Where(row => row.TransactionId == transactionId).ToArray();
            if (rows.Length == 0)
            {
                return null;
            }

            var own = activity.Select(item => item.EventId).ToHashSet();
            return rows.All(row => own.Contains(row.EventId))
                ? new TransactionOutcome(new TransactionResult(transactionId, TransactionStatus.AlreadyCommitted, rows.Max(row => row.RowVersion), []))
                : Refused(transactionId, $"Transaction {transactionId} was already used for something else.", isConflict: true);
        }

        private static AccountActivityEvent[] ActivityOf(LedgerPartition partition, Guid accountId) =>
        [
            .. partition.Events.Select(EventRows.Read).OfType<AccountActivityEvent>()
                .Where(item => item.AccountId == accountId || (item is JournalEvent journal && journal.ToAccountId == accountId)),
        ];

        /// <summary>What an account holds, added up as the rules add it up: no corrected event, none with a problem, and overrides only while in force.</summary>
        private static Dictionary<Guid, decimal> HeldOf(LedgerPartition partition, Guid accountId, IReadOnlyList<AccountActivityEvent> activity, DateTimeOffset now)
        {
            var corrected = partition.Events.Where(row => row.EventType == EventType.Correction).Select(EventRows.Read).OfType<CorrectionEvent>().Select(item => item.Corrects).ToHashSet();
            var held = new Dictionary<Guid, decimal>();
            var lines = activity
                .Where(item => !corrected.Contains(item.EventId))
                .Where(item => !item.MustBalance || HoldingFold.IsBalanced(item.Items))
                .Where(item => item is not PositionOverrideEvent overriding || HoldingFold.IsInForce(item.Envelope.EffectiveTime, overriding.ExpiresTime, now))
                .SelectMany(HoldingFold.Lines)
                .Where(line => line.AccountId == accountId)
                .OrderBy(HoldingFold.ProcessingOrder);
            foreach (var line in lines)
            {
                held[line.AssetId] = line.Effect == LineEffect.SetTo ? line.Quantity : held.GetValueOrDefault(line.AssetId) + line.Quantity;
            }

            return held;
        }

        private static Guid? CashOf(LedgerPartition partition) => partition.FindSymbol(SymbolScheme.Currency, CurrencyCode.PlayMoney, CurrencyCode.PlayMoney)?.NodeId;

        private static ActivityItem Item(Asset asset, decimal change)
        {
            var price = asset.EffectivePrice?.Price;
            return new ActivityItem(asset.AssetId, change, price is { } known ? decimal.Round(change * asset.QuantityFactor * known * asset.PriceFactor, 2) : null, price);
        }

        private static CashMovementEvent Cash(Account account, Guid cashId, decimal amount, DateTimeOffset now) => new()
        {
            AccountId = account.AccountId,
            TradeDate = TradingWindow.DayOf(now),
            Method = account.IsReadOnly ? CashMethod.Other : CashMethod.Ach,
            Items = [new ActivityItem(cashId, amount, amount)],
        };

        private static TransactionOutcome Write(LedgerPartition partition, Guid transactionId, IReadOnlyList<AccountActivityEvent> events, DateTimeOffset now) =>
            EventTransactions.Write(partition, new TransactionMessage
            {
                TransactionId = transactionId,
                Events = events.Select((item, index) =>
                {
                    var eventId = SecurityKeys.Named("ByHand", transactionId, index);
                    return EventMessages.From(item, eventId, EventSource.Simulator, $"play-money-by-hand-{eventId:N}", now, now);
                }).ToArray(),
            });

        private static TransactionOutcome Refused(Guid transactionId, string problem, bool isConflict = false) =>
            new(new TransactionResult(transactionId, TransactionStatus.Refused, null, [problem]), isConflict);
    }
}
