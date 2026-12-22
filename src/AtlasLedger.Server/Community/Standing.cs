// <copyright file="Standing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using AtlasLedger.Model;

    /// <summary>An entry as a board has it.</summary>
    /// <param name="Profile">Whose it is, as they are known now.</param>
    /// <param name="PublicName">What they call the portfolio now.</param>
    /// <param name="Figures">What was measured; no returns if it was published since the board was posted.</param>
    /// <param name="ScoreBefore">Its score a week before; null if it had none.</param>
    public sealed record Standing(StoredProfile Profile, string PublicName, PerformanceFigures Figures, decimal? ScoreBefore);
}
