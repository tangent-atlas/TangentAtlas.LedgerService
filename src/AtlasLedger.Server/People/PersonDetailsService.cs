// <copyright file="PersonDetailsService.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Community;
    using Microsoft.AspNetCore.DataProtection;

    /// <summary>
    /// Reads and keeps people's details, encrypting them whole before they reach the database, so a copy of it says nothing
    /// about anyone.  Each is encrypted for its own person: one person's row put in another's place can't be read.
    /// </summary>
    public sealed class PersonDetailsService
    {
        private readonly IPersonDetailsStore store;

        private readonly IDataProtectionProvider protection;

        private readonly TimeProvider timeProvider;

        /// <summary>Initializes a new instance of the <see cref="PersonDetailsService"/> class.</summary>
        /// <param name="store">Where they are kept.</param>
        /// <param name="protection">What encrypts them.</param>
        /// <param name="timeProvider">The clock.</param>
        public PersonDetailsService(IPersonDetailsStore store, IDataProtectionProvider protection, TimeProvider timeProvider)
        {
            this.store = store;
            this.protection = protection;
            this.timeProvider = timeProvider;
        }

        /// <summary>Reads a person's details, numbers and all.</summary>
        /// <param name="person">The person.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>The details; empty, version 0, before they give any.</returns>
        public async Task<PersonDetails> ReadAsync(PersonIdentity person, CancellationToken cancellationToken)
        {
            if (await this.store.FindAsync(person, cancellationToken).ConfigureAwait(false) is not { } row)
            {
                return new PersonDetails();
            }

            return JsonSerializer.Deserialize<PersonDetails>(this.ProtectorOf(person).Unprotect(row.Encrypted))! with { Version = row.Version };
        }

        /// <summary>Keeps a person's details.</summary>
        /// <param name="person">The person.</param>
        /// <param name="details">The details, whole; their version is the one they were changed from.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>The details as kept; null if they have changed since that version, and nothing was kept.</returns>
        public async Task<PersonDetails?> SaveAsync(PersonIdentity person, PersonDetails details, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(details);
            var encrypted = this.ProtectorOf(person).Protect(JsonSerializer.SerializeToUtf8Bytes(details));
            return await this.store.SaveAsync(person, details.Version, encrypted, this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false)
                ? details with { Version = details.Version + 1 }
                : null;
        }

        private IDataProtector ProtectorOf(PersonIdentity person) => this.protection.CreateProtector("PersonDetails", person.Issuer, person.Subject);
    }
}
