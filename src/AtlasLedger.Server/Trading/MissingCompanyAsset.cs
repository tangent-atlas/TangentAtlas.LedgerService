// <copyright file="MissingCompanyAsset.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A company an index holds that the household has no asset for yet: the rules create its rows, keyed on what it is.
    /// </summary>
    /// <param name="AssetId">The asset's key (from the CIK and the currency).</param>
    /// <param name="Cik">The company's CIK.</param>
    /// <param name="Code">Its listing's ticker.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Currency">The currency it trades in.</param>
    public sealed record MissingCompanyAsset(Guid AssetId, string Cik, string Code, string Name, string Currency);
}
