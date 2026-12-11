// <copyright file="BrokerTransactionKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>What a transaction did to an account.  A kind an adapter doesn't recognise is <see cref="Other"/>, with an alert; it is never dropped.</summary>
    public enum BrokerTransactionKind
    {
        /// <summary>A kind this list doesn't name; the description says what the broker called it.</summary>
        Other = 0,

        /// <summary>A purchase or sale.</summary>
        Trade = 1,

        /// <summary>A dividend paid in cash.</summary>
        Dividend = 2,

        /// <summary>Interest paid or charged.</summary>
        Interest = 3,

        /// <summary>Cash in.</summary>
        Deposit = 4,

        /// <summary>Cash out.</summary>
        Withdrawal = 5,

        /// <summary>Shares moved in.</summary>
        SharesIn = 6,

        /// <summary>Shares moved out.</summary>
        SharesOut = 7,

        /// <summary>A split or reverse split, with any cash in place of a fraction.</summary>
        Split = 8,

        /// <summary>A fee.</summary>
        Fee = 9,
    }
}
