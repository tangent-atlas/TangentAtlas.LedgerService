// <copyright file="ForwardTestOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.ForwardTest
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Where the forward test's record is written (founder, December 17, 2026): the ledger writes the forward test's accounts
    /// after each close to a blob container, which the forward test's GitHub job reads.  Off until ContainerUri is set
    /// (TangentAtlas.Platform's Deploy-ForwardTestStorage.ps1 sets it).
    /// </summary>
    public sealed class ForwardTestOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "ForwardTest";

        /// <summary>
        /// The forward test's tenant as test-data forward-test and tools\New-ForwardTest.ps1 make it (a key derived from its
        /// name, as AtlasLedger.Client's ForwardTestHousehold.DefaultTenantId).
        /// </summary>
        public static readonly Guid DefaultTenantId = DerivedKey("tangent-atlas/test-data/forward-test/tenant");

        /// <summary>Gets or sets the container the record is written to (https://&lt;account&gt;.blob.core.windows.net/forward-test); null for none.</summary>
        public Uri? ContainerUri { get; set; }

        /// <summary>Gets or sets the tenants whose accounts are written: the forward test's, and a dry run's.</summary>
        public IList<Guid> TenantIds { get; set; } = [DefaultTenantId];

        /// <summary>Gets or sets how often the writer looks for a newer snapshot to write.</summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(30);

        private static Guid DerivedKey(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}
