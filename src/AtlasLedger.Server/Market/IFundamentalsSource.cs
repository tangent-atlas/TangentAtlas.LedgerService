// <copyright file="IFundamentalsSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>A security's fundamentals from the vendor.</summary>
    public interface IFundamentalsSource
    {
        /// <summary>Asks the vendor for a US security's fundamentals.</summary>
        /// <param name="ticker">Its ticker.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Its fundamentals; null when the vendor has none for it.</returns>
        Task<SecurityFundamentalsDto?> GetAsync(string ticker, CancellationToken cancellationToken);
    }
}
