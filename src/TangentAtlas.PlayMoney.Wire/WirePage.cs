// <copyright file="WirePage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System.Collections.Generic;

    /// <summary>A page of a list.</summary>
    /// <typeparam name="T">What the list is of.</typeparam>
    /// <param name="Items">The items.</param>
    /// <param name="NextPageToken">The next page's token, or null.</param>
    public sealed record WirePage<T>(IReadOnlyList<T> Items, string? NextPageToken);
}
