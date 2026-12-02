// <copyright file="ClientProgram.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    /// <summary>
    /// Which program is connecting: each has its own registration and signs in its own way.
    /// </summary>
    public enum ClientProgram
    {
        /// <summary>
        /// The script loader: a tool, write-only, signing in as itself with the certificate.
        /// </summary>
        ScriptLoader,

        /// <summary>
        /// The operator console: a tool that reads, exports and switches services, signing in as itself with the
        /// certificate.
        /// </summary>
        Operator,

        /// <summary>
        /// access-test: a person, signing in through the browser.
        /// </summary>
        AccessTest,
    }
}
