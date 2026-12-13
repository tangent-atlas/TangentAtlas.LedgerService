// <copyright file="WireMarginRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>PUT /v1/play/accounts/{number}/margin.</summary>
    /// <param name="IsMargin">Whether the account may borrow.</param>
    /// <param name="MarginLimit">The most it may borrow (zero for a cash account).</param>
    public sealed record WireMarginRequest(bool IsMargin, decimal MarginLimit);
}
