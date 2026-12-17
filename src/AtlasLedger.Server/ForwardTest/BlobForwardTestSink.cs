// <copyright file="BlobForwardTestSink.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.ForwardTest
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Azure.Identity;
    using Azure.Storage.Blobs;

    /// <summary>
    /// Writes the record to a blob container, signed in as the server's identity (AZURE_CLIENT_ID names its user-assigned
    /// identity in Azure; on a developer's computer, whoever az login or Visual Studio signed in).  No key is kept.
    /// </summary>
    /// <param name="containerUri">The container.</param>
    public sealed class BlobForwardTestSink(Uri containerUri) : IForwardTestSink
    {
        private readonly BlobContainerClient container = new(containerUri, new DefaultAzureCredential());

        /// <inheritdoc/>
        public async Task WriteAsync(string name, string json, CancellationToken cancellationToken) =>
            await this.container.GetBlobClient(name).UploadAsync(BinaryData.FromString(json), overwrite: true, cancellationToken).ConfigureAwait(false);
    }
}
