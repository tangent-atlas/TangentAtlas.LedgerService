// <copyright file="CreditCorporateActionsRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Jobs;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Credits a paper account the corporate actions it is owed, once their date has come: the paper broker's dividends and
    /// splits, as events in the log.  The event's key is made from the action, so it is recorded once.
    /// </summary>
    [Name("Holdings.CreditCorporateActions")]
    public sealed class CreditCorporateActionsRule : Rule
    {
        /// <summary>
        /// Records the events for the actions whose date has come.
        /// </summary>
        /// <param name="actions">Where the rules' decisions go.</param>
        /// <param name="history">The account's history.</param>
        /// <param name="now">The time now.</param>
        public static void Credit(LedgerRuleActions actions, AccountHistorySet history, DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(actions);
            ArgumentNullException.ThrowIfNull(history);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);
            foreach (var due in history.Due.Where(item => item.Date <= today))
            {
                if (AccountHistoryFold.Event(due) is not { } value)
                {
                    continue;
                }

                var row = EventRows.Row(value, AccountHistoryFold.EventId(due.SourceId), EventSource.Simulator, due.SourceId, AccountHistoryFold.OpenTime(due.Date), enteredTime: now);
                actions.Add(transaction => transaction.InsertEvent(row));
            }
        }

        /// <inheritdoc/>
        public override void Define()
        {
            ClockFact clock = default!;
            AccountHistorySet history = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => clock)
                .Match(() => history, candidate => candidate.Due.Count > 0);
            this.Then()
                .Do(_ => Credit(actions, history, clock.Now));
        }
    }
}
