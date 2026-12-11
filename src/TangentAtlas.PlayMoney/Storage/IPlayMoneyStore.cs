// <copyright file="IPlayMoneyStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>Where the Brokerage's books are kept: its own database.</summary>
    public interface IPlayMoneyStore
    {
        /// <summary>Loads every row.</summary>
        /// <param name="cancellationToken">Cancels the load.</param>
        /// <returns>The rows.</returns>
        Task<PlayMoneySnapshot> LoadAsync(CancellationToken cancellationToken);

        /// <summary>Saves changed rows, all or none.</summary>
        /// <param name="changes">The rows.</param>
        /// <param name="cancellationToken">Cancels the save.</param>
        /// <returns>A task that completes when they are durable.</returns>
        Task SaveAsync(PlayMoneySnapshot changes, CancellationToken cancellationToken);
    }
}
