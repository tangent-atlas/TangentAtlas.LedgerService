// <copyright file="WireAccount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>An account.</summary>
    /// <param name="Number">Its number.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="SettlementCurrency">Its currency.</param>
    /// <param name="IsMargin">Whether it is a margin account.</param>
    /// <param name="MarginLimit">The most it may borrow (zero for a cash account).</param>
    public sealed record WireAccount(string Number, string Name, string SettlementCurrency, bool IsMargin, decimal MarginLimit);
}
