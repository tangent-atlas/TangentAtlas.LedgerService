// <copyright file="CashDividend.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// A cash dividend per share.
    /// </summary>
    /// <param name="ExDate">The first day the shares trade without it.</param>
    /// <param name="PaymentDate">The day it is paid, if known.</param>
    /// <param name="Amount">The amount per share.</param>
    /// <param name="Currency">Its currency.</param>
    public sealed record CashDividend(DateOnly ExDate, DateOnly? PaymentDate, decimal Amount, string Currency);
}
