// <copyright file="BrokerFault.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    /// <summary>Ways a driven broker can be made to misbehave in a conformance test.</summary>
    public enum BrokerFault
    {
        /// <summary>The next order placed is rejected.</summary>
        RejectNextOrder,

        /// <summary>The next order placed fills only in part.</summary>
        FillNextOrderPartly,

        /// <summary>The next request is carried out and its answer lost.</summary>
        LoseNextAnswer,

        /// <summary>The next request is turned away as one too many.</summary>
        TooManyRequests,

        /// <summary>The sign-in runs out.</summary>
        ExpireSignIn,
    }
}
