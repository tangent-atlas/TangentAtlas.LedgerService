// <copyright file="BrokerException.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>A broker call that failed as a whole.</summary>
    public sealed class BrokerException : Exception
    {
        /// <summary>Initializes a new instance of the <see cref="BrokerException"/> class.</summary>
        public BrokerException()
            : this(new BrokerFailure(BrokerFailureKind.Unknown, "The broker call failed."))
        {
        }

        /// <summary>Initializes a new instance of the <see cref="BrokerException"/> class.</summary>
        /// <param name="message">The reason.</param>
        public BrokerException(string message)
            : this(new BrokerFailure(BrokerFailureKind.Unknown, message))
        {
        }

        /// <summary>Initializes a new instance of the <see cref="BrokerException"/> class.</summary>
        /// <param name="message">The reason.</param>
        /// <param name="innerException">What went wrong underneath.</param>
        public BrokerException(string message, Exception innerException)
            : this(new BrokerFailure(BrokerFailureKind.Unknown, message), innerException)
        {
        }

        /// <summary>Initializes a new instance of the <see cref="BrokerException"/> class.</summary>
        /// <param name="failure">The failure.</param>
        /// <param name="innerException">What went wrong underneath, if anything.</param>
        public BrokerException(BrokerFailure failure, Exception? innerException = null)
            : base(failure?.Reason, innerException)
        {
            ArgumentNullException.ThrowIfNull(failure);
            this.Failure = failure;
        }

        /// <summary>Gets the failure.</summary>
        public BrokerFailure Failure { get; }

        /// <summary>Gets which of the four kinds it is.</summary>
        public BrokerFailureKind Kind => this.Failure.Kind;
    }
}
