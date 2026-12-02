// <copyright file="RankingCandidate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    /// <summary>
    /// One listing's ranking inputs at a ranking day's close (TA500 rules; the forward test's <c>rules.Candidate</c>).
    /// </summary>
    /// <param name="Code">Its ticker (BRK-B).</param>
    /// <param name="Cik">The company's SEC CIK, without leading zeros: share classes of one company share it.</param>
    /// <param name="Name">The company's name.</param>
    /// <param name="SecurityType">What the vendor calls it ("Common Stock"; "Depositary Receipt" for an ADR).</param>
    /// <param name="Country">The head office's country: "US", another country as the vendor names it, or empty.</param>
    /// <param name="Exchange">The exchange it is listed on (NYSE, NASDAQ).</param>
    /// <param name="Close">Its closing price that day.</param>
    /// <param name="Volume">Shares traded that day.</param>
    /// <param name="Shares">Shares outstanding as last reported on or before the day, in the units of this listing's price.</param>
    /// <param name="IsSeasoned">Whether it had traded for twelve months by the day.</param>
    public sealed record RankingCandidate(
        string Code,
        string Cik,
        string Name,
        string SecurityType,
        string Country,
        string Exchange,
        decimal Close,
        decimal Volume,
        decimal Shares,
        bool IsSeasoned)
    {
        /// <summary>Gets its full market value: shares outstanding × the close.</summary>
        public decimal Value => this.Close * this.Shares;

        /// <summary>Gets the value traded that day: the close × the volume.</summary>
        public decimal DollarVolume => this.Close * this.Volume;
    }
}
