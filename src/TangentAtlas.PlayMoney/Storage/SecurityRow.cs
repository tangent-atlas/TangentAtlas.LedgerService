// <copyright file="SecurityRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    /// <summary>A row of the Security table.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Symbol">Its symbol.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Kind">Its kind, as a number.</param>
    /// <param name="Exchange">Its exchange.</param>
    /// <param name="Currency">Its currency.</param>
    public sealed record SecurityRow(string SecurityId, string Symbol, string Name, int Kind, string Exchange, string Currency);
}
