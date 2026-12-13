// <copyright file="BreachReconciler.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// Reconciles the breaches with the stored alerts, once a cycle in the cycle's transaction (state-machine design §9): a
    /// breach with no alert opens one; an alert whose breach is gone is removed; an unchanged breach changes nothing, so a
    /// breach that lasts weeks is one record.  An alert's key is made from its rule and subject.
    /// </summary>
    public static class BreachReconciler
    {
        /// <summary>The changes that bring the alerts in line with the breaches.</summary>
        /// <param name="breaches">The breaches the network holds.</param>
        /// <param name="alerts">The stored alerts.</param>
        /// <returns>The change to apply; null when there is none.</returns>
        public static Action<LedgerTransaction>? Reconcile(IEnumerable<Breach> breaches, IEnumerable<AlertFact> alerts)
        {
            ArgumentNullException.ThrowIfNull(breaches);
            ArgumentNullException.ThrowIfNull(alerts);
            var wanted = breaches
                .Select(Fitted)
                .GroupBy(breach => (breach.NodeId, breach.Rule))
                .ToDictionary(group => group.Key, group => group.OrderBy(breach => breach.Message, StringComparer.Ordinal).First());
            var stored = alerts.ToDictionary(alert => (alert.NodeId, alert.Rule));
            var removed = stored.Where(pair => !wanted.TryGetValue(pair.Key, out var breach) || !Matches(pair.Value, breach)).Select(pair => (pair.Value.AlertId, pair.Value.RowVersion)).ToArray();
            var added = wanted.Where(pair => !stored.TryGetValue(pair.Key, out var alert) || !Matches(alert, pair.Value)).Select(pair => pair.Value).OrderBy(breach => breach.NodeId).ThenBy(breach => breach.Rule, StringComparer.Ordinal).ToArray();
            if (removed.Length == 0 && added.Length == 0)
            {
                return null;
            }

            return transaction =>
            {
                foreach (var (alertId, rowVersion) in removed)
                {
                    transaction.DeleteAlert(alertId, rowVersion);
                }

                foreach (var breach in added)
                {
                    transaction.InsertAlert(new Alert { AlertId = SecurityKeys.Named("Alert", breach.Rule, breach.NodeId), NodeId = breach.NodeId, Rule = breach.Rule, Severity = breach.Severity, Message = breach.Message, Detail = breach.Detail });
                }
            };
        }

        private static bool Matches(AlertFact alert, Breach breach) =>
            alert.Severity == breach.Severity && alert.Message == breach.Message && alert.Detail == breach.Detail;

        private static Breach Fitted(Breach breach) => breach with
        {
            Rule = Cut(breach.Rule, 64)!,
            Message = Cut(breach.Message, 256)!,
            Detail = Cut(breach.Detail, 1024),
        };

        private static string? Cut(string? text, int length) => text is { } value && value.Length > length ? value[..length] : text;
    }
}
