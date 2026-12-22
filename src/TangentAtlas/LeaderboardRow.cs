// <copyright file="LeaderboardRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// One published portfolio on the leaderboard: everything about it that others see, and nothing else.  Its household, its
    /// own key and its value are never here.
    /// </summary>
    /// <param name="ProfileId">Whose it is, by their public key.</param>
    /// <param name="DisplayName">Their public name.</param>
    /// <param name="AvatarId">Their picture (<c>v1/avatars/{avatarId}</c>), or null.</param>
    /// <param name="PublicName">What they call the portfolio.</param>
    /// <param name="Rank">Its place, shared by equal scores; null while it has no score.</param>
    /// <param name="Moved">How many places it has risen since a week before (fallen, if negative); null if it had no place then.</param>
    /// <param name="SharpeRatio">Its score; null if it can't be measured, as are the other figures.</param>
    /// <param name="TotalReturn">Its return over the days measured, as a fraction.</param>
    /// <param name="Volatility">Its volatility over them, annualized, as a fraction.</param>
    /// <param name="MaximumDrawdown">Its worst fall from a peak over them, as a fraction.</param>
    /// <param name="Days">How many daily returns were measured.</param>
    public sealed record LeaderboardRow(Guid ProfileId, string DisplayName, Guid? AvatarId, string PublicName, int? Rank, int? Moved, decimal? SharpeRatio, decimal? TotalReturn, decimal? Volatility, decimal? MaximumDrawdown, int Days);
}
