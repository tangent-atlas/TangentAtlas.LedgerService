// <copyright file="WireError.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>The body of every refusal.</summary>
    /// <param name="Kind">"refused", "tryLater", "needsSignIn".</param>
    /// <param name="Reason">Why.</param>
    /// <param name="RetryAfterSeconds">For "tryLater", how long to wait, if known.</param>
    public sealed record WireError(string Kind, string Reason, int? RetryAfterSeconds);
}
