// <copyright file="JobAttribute.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;

    /// <summary>
    /// Names a job: the key a schedule row refers to it by.  The key is fixed here, not taken from the class, so the class
    /// can be renamed or moved without breaking a stored schedule.
    /// </summary>
    /// <param name="key">The key, such as <c>GenerateOrders</c>.</param>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class JobAttribute(string key) : Attribute
    {
        /// <summary>
        /// Gets the job's key.
        /// </summary>
        public string Key { get; } = key;

        /// <summary>
        /// Gets a value indicating whether the job runs on market days only: its schedule skips the NYSE's holidays.
        /// </summary>
        public bool MarketDaysOnly { get; init; }
    }
}
