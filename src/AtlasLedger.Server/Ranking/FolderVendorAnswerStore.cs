// <copyright file="FolderVendorAnswerStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The vendors' answers in a folder, in the forward test's format (<c>forward/answers.py</c>, and what
    /// TangentAtlas.ForwardTest's <c>tools/Export-LedgerAnswers.ps1</c> writes from <c>market.VendorAnswer</c>):
    /// <c>index.tsv</c>, one line per request (the request, when it was fetched, its file), and each body gzipped in a file
    /// named by the SHA-256 of its request.  One folder per source: the EODHD answers of a ranking day
    /// (<c>answers/2026-12-11</c>), or the SEC's (<c>answers/2026-12-11-sec</c>).  It lets the ledger rank from exactly
    /// the answers the forward test kept: the parity check, run the other way.
    /// </summary>
    public sealed class FolderVendorAnswerStore : IVendorAnswerStore
    {
        /// <summary>The index's name.</summary>
        public const string IndexName = "index.tsv";

        private readonly string folder;

        private readonly string source;

        private readonly Dictionary<string, (DateTime FetchedAt, string File)> index = new(StringComparer.Ordinal);

        /// <summary>Initializes a new instance of the <see cref="FolderVendorAnswerStore"/> class.</summary>
        /// <param name="folder">The folder (created when an answer is kept).</param>
        /// <param name="source">The source its answers are from ("EODHD", "SEC"): another source's requests aren't in it.</param>
        public FolderVendorAnswerStore(string folder, string source)
        {
            ArgumentException.ThrowIfNullOrEmpty(folder);
            ArgumentException.ThrowIfNullOrEmpty(source);
            this.folder = folder;
            this.source = source;
            var path = Path.Combine(folder, IndexName);
            if (!File.Exists(path))
            {
                return;
            }

            foreach (var line in File.ReadLines(path, Encoding.UTF8))
            {
                var parts = line.Split('\t');
                if (parts.Length == 3)
                {
                    var fetchedAt = DateTime.SpecifyKind(DateTime.Parse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), DateTimeKind.Utc);
                    if (!this.index.TryGetValue(parts[0], out var known) || known.FetchedAt <= fetchedAt)
                    {
                        this.index[parts[0]] = (fetchedAt, parts[2]);
                    }
                }
            }
        }

        /// <summary>Gets the number of requests the folder holds.</summary>
        public int Count
        {
            get
            {
                lock (this.index)
                {
                    return this.index.Count;
                }
            }
        }

        /// <summary>A request's file: the SHA-256 of the request, gzipped.</summary>
        /// <param name="request">The request.</param>
        /// <returns>The file's name.</returns>
        public static string FileName(string request) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request))) + ".gz";

        /// <inheritdoc/>
        public async Task<(DateTime FetchedAt, byte[] Body)?> LatestAsync(string source, string request, CancellationToken cancellationToken)
        {
            (DateTime FetchedAt, string File) found;
            lock (this.index)
            {
                if (source != this.source || !this.index.TryGetValue(request, out found))
                {
                    return null;
                }
            }

            var kept = await File.ReadAllBytesAsync(Path.Combine(this.folder, found.File), cancellationToken).ConfigureAwait(false);
            return (found.FetchedAt, SqlVendorAnswerStore.Decompress(kept));
        }

        /// <inheritdoc/>
        public async Task SaveAsync(string source, string request, DateTime fetchedAt, byte[] body, CancellationToken cancellationToken)
        {
            if (source != this.source)
            {
                throw new InvalidOperationException($"This folder keeps {this.source}'s answers, not {source}'s.");
            }

            Directory.CreateDirectory(this.folder);
            var file = FileName(request);
            await File.WriteAllBytesAsync(Path.Combine(this.folder, file), SqlVendorAnswerStore.Compress(body), cancellationToken).ConfigureAwait(false);
            var line = string.Create(CultureInfo.InvariantCulture, $"{request}\t{fetchedAt:yyyy-MM-ddTHH:mm:ss.fff}\t{file}\n");
            lock (this.index)
            {
                File.AppendAllText(Path.Combine(this.folder, IndexName), line, new UTF8Encoding(false));
                this.index[request] = (fetchedAt, file);
            }
        }
    }
}
