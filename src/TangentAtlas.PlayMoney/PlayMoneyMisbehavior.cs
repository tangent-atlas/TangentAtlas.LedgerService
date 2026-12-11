// <copyright file="PlayMoneyMisbehavior.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney
{
    /// <summary>
    /// Ways a Play Money account can be told to misbehave, so a failure can be caused and seen by hand (broker-design.md §10).
    /// Each applies once, to the next request or order that it fits.
    /// </summary>
    public enum PlayMoneyMisbehavior
    {
        /// <summary>The next order placed is rejected.</summary>
        RejectNextOrder = 0,

        /// <summary>The next order placed fills only half, at the close; the rest expires.</summary>
        FillNextOrderPartly = 1,

        /// <summary>The next request is carried out, and its answer is lost.</summary>
        LoseNextAnswer = 2,

        /// <summary>The next request is turned away as one too many, with a time to wait.</summary>
        TooManyRequests = 3,

        /// <summary>The next request is turned away because the broker is unavailable.</summary>
        Unavailable = 4,

        /// <summary>The customer's sign-in runs out now; the customer must sign in again.</summary>
        ExpireSignIn = 5,
    }
}
