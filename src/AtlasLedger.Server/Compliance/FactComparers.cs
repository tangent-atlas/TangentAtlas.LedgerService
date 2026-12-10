// <copyright file="FactComparers.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using System;
    using System.Linq;
    using System.Reflection;
    using NRules;

    /// <summary>
    /// Makes one compiled rule set safe for many tenants' engines at once.
    /// </summary>
    /// <remarks>
    /// Every session of a compiled rule set shares one cache of comparers, one for each type of fact, which NRules (1.0.4)
    /// fills the first time it meets a type, in an ordinary dictionary with no lock.  Two tenants' engines doing that at once
    /// can corrupt it, and then every tenant's rules fail on every cycle until the server is restarted.  So the cache is
    /// filled here, before there is a session: from then on it is only read.
    /// </remarks>
    internal static class FactComparers
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>Fills the cache with every type of fact the rules use.</summary>
        /// <param name="factory">The compiled rules, not yet in use.</param>
        /// <returns>The same rules.</returns>
        public static ISessionFactory Fill(ISessionFactory factory)
        {
            // The cache has no public way in.  If a later NRules moves it, fail at startup, not in some tenant's cycle.
            var comparer = factory.GetType().GetField("_factIdentityComparer", Instance)?.GetValue(factory) as IFactIdentityComparer
                ?? throw new InvalidOperationException("This version of NRules keeps its fact comparers elsewhere: check whether sharing compiled rules between tenants is safe in it, and change or remove FactComparers.");
            var get = typeof(IFactIdentityComparer).GetMethod(nameof(IFactIdentityComparer.GetComparer))!;
            var types = factory.GetSchema().Nodes
                .Select(node => node.OutputType)
                .OfType<Type>()
                .SelectMany(type => type.IsGenericType ? type.GetGenericArguments().Prepend(type) : [type])
                .Distinct();
            foreach (var type in types)
            {
                get.MakeGenericMethod(type).Invoke(comparer, null);
            }

            return factory;
        }
    }
}
