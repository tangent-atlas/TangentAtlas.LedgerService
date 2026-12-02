// <copyright file="JobDescriptor.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;

    /// <summary>
    /// A job the server knows.  Its kind follows from its class: a task implements <see cref="ITenantJob"/>, a service
    /// <see cref="ITenantService"/>; never both.
    /// </summary>
    public sealed record JobDescriptor
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="JobDescriptor"/> class.
        /// </summary>
        /// <param name="key">Its key.</param>
        /// <param name="type">Its class.</param>
        /// <param name="marketDaysOnly">Whether its schedules skip market holidays.</param>
        public JobDescriptor(string key, Type type, bool marketDaysOnly)
        {
            ArgumentNullException.ThrowIfNull(type);
            var isTask = typeof(ITenantJob).IsAssignableFrom(type);
            var isService = typeof(ITenantService).IsAssignableFrom(type);
            if (isTask == isService)
            {
                throw new InvalidOperationException($"The job \"{key}\" ({type.FullName}) must be either a task (ITenantJob) or a service (ITenantService).");
            }

            this.Key = key;
            this.Type = type;
            this.Kind = isService ? JobKind.Service : JobKind.Task;
            this.MarketDaysOnly = marketDaysOnly;
        }

        /// <summary>Gets its key.</summary>
        public string Key { get; }

        /// <summary>Gets its class.</summary>
        public Type Type { get; }

        /// <summary>Gets whether it is a task or a service.</summary>
        public JobKind Kind { get; }

        /// <summary>Gets a value indicating whether its schedules skip market holidays.</summary>
        public bool MarketDaysOnly { get; }
    }
}
