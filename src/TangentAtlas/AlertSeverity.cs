// <copyright file="AlertSeverity.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How serious an alert is (founder, November 28: clear the errors and warnings before looking at the statistics).
    /// Stored as a number: never renumber.
    /// </summary>
    public enum AlertSeverity
    {
        /// <summary>Something to look at; the household's rules are still carried out.</summary>
        Warning = 0,

        /// <summary>Something is wrong and stops a rule from being carried out (an order refused, a price missing).</summary>
        Error = 1,

        /// <summary>Something the person should know; nothing is wrong.</summary>
        Information = 2,
    }
}
