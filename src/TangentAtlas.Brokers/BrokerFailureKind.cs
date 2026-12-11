// <copyright file="BrokerFailureKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>The four kinds of failure; every broker's errors are translated into these, and the ledger handles only these.</summary>
    public enum BrokerFailureKind
    {
        /// <summary>The broker refused it.  Repeating it gets the same answer.</summary>
        Refused = 0,

        /// <summary>Not now: too many requests, or the broker is unavailable.  Try again after the wait, if given.</summary>
        TryLater = 1,

        /// <summary>The customer's sign-in has run out.  Only this connection stops; it waits for the customer.</summary>
        NeedsSignIn = 2,

        /// <summary>The request may have arrived; the answer was lost.  Look for the result before doing anything else.</summary>
        Unknown = 3,
    }
}
