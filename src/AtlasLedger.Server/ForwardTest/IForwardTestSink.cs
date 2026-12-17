// <copyright file="IForwardTestSink.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.ForwardTest
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>Where the forward test's record goes: a blob container in Azure, or memory in a test.</summary>
    public interface IForwardTestSink
    {
        /// <summary>Writes a file, replacing what was there.</summary>
        /// <param name="name">Its name, such as &lt;tenant&gt;/2026-12-31.json.</param>
        /// <param name="json">Its contents.</param>
        /// <param name="cancellationToken">Stops the write.</param>
        /// <returns>A task that completes when it is written.</returns>
        Task WriteAsync(string name, string json, CancellationToken cancellationToken);
    }
}
