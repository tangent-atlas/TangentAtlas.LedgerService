// <copyright file="ArchivedDividend.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>A cash dividend as EODHD gave it (eodhd.Dividend).</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Exchange">EODHD's exchange.</param>
    /// <param name="ExDate">The ex-dividend day.</param>
    /// <param name="Value">The amount a share, adjusted for later splits.</param>
    /// <param name="UnadjustedValue">The amount a share as declared.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="DeclarationDate">The day it was declared, if given.</param>
    /// <param name="RecordDate">The record day, if given.</param>
    /// <param name="PaymentDate">The payment day, if given.</param>
    /// <param name="Period">EODHD's period, if given.</param>
    public sealed record ArchivedDividend(string Code, string Exchange, DateOnly ExDate, decimal Value, decimal UnadjustedValue, string Currency, DateOnly? DeclarationDate, DateOnly? RecordDate, DateOnly? PaymentDate, string? Period);
}
