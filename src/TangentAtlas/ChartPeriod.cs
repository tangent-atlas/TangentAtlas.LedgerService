// <copyright file="ChartPeriod.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The window a chart shows, as investment sites offer them.  Stored as a number: never renumber.
    /// </summary>
    public enum ChartPeriod
    {
        /// <summary>One year back from the last close: the default (a full year whatever the date).</summary>
        OneYear = 0,

        /// <summary>One month back from the last close.</summary>
        OneMonth = 1,

        /// <summary>Three months back from the last close.</summary>
        ThreeMonths = 2,

        /// <summary>From the last close of the year before.</summary>
        YearToDate = 3,

        /// <summary>Three years back from the last close.</summary>
        ThreeYears = 4,

        /// <summary>Five years back from the last close.</summary>
        FiveYears = 5,

        /// <summary>Everything every member has.</summary>
        All = 6,
    }
}
