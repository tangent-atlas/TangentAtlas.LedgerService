// <copyright file="NewHousehold.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Community;

    /// <summary>
    /// What a new customer starts with: a household of their own, empty but for the currencies every tenant holds, and
    /// themselves as its user.  Their portfolios and accounts are theirs to add.
    /// </summary>
    internal static class NewHousehold
    {
        /// <summary>The household's name, which its pages never show.</summary>
        private const string Name = "Household";

        /// <summary>
        /// The tenant made for a person.  It comes from their identity, so signing in from two places at once makes one
        /// household.  Knowing it lets nobody in: the ledger answers only a tenant's users.
        /// </summary>
        /// <param name="person">The person.</param>
        /// <returns>The tenant's key.</returns>
        public static Guid TenantOf(PersonIdentity person) => SecurityKeys.Named("Household", person.Issuer, person.Subject);

        /// <summary>Writes the household.  The tenant must be empty, and its lock held.</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="person">Whose it is.</param>
        /// <returns>The commit's sequence.</returns>
        public static long Write(LedgerPartition partition, PersonIdentity person)
        {
            using var transaction = partition.BeginTransaction();
            transaction.InsertNode(Node.FromInsert(new NodeDto { NodeId = Guid.CreateVersion7(), DisplayName = Name, FullName = Name, NodeStatus = NodeStatus.Active, NodeType = NodeType.Household }));
            transaction.InsertUser(User.FromInsert(new UserDto { UserId = Guid.CreateVersion7(), IdentityIssuer = person.Issuer, IdentitySubject = person.Subject }));
            foreach (var (assetId, code, name) in CurrencyAssets.All)
            {
                transaction.InsertNode(Node.FromInsert(new NodeDto { NodeId = assetId, DisplayName = code, FullName = name, NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset }));
                transaction.InsertAsset(Asset.FromInsert(new AssetDto { AssetId = assetId, AssetType = AssetType.Cash, QuoteCurrency = code, QuantityFactor = ValueFactor.One, PriceFactor = ValueFactor.One }));
                transaction.InsertCash(Cash.FromInsert(new CashDto { AssetId = assetId, CashType = CashType.Currency, CurrencyCode = code }));
                transaction.InsertSymbol(Symbol.FromInsert(new SymbolDto { Scheme = SymbolScheme.Currency, Code = code, Currency = code, NodeId = assetId }));
            }

            return transaction.Commit();
        }
    }
}
