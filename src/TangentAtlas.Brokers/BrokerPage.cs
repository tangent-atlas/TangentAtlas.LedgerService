// <copyright file="BrokerPage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System.Collections.Generic;

    /// <summary>A page of a list.</summary>
    /// <typeparam name="T">What the list is of.</typeparam>
    /// <param name="Items">This page's items.</param>
    /// <param name="NextPageToken">The token for the next page, or null if this is the last.</param>
    public sealed record BrokerPage<T>(IReadOnlyList<T> Items, string? NextPageToken);
}
