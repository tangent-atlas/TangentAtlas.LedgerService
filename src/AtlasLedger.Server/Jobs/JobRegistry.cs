// <copyright file="JobRegistry.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;

    /// <summary>
    /// The jobs the server knows: every class in its own assembly with a <see cref="JobAttribute"/> that is a task or a
    /// service.  A schedule's job is resolved only among these, never by type name, so data can't choose what code runs.
    /// </summary>
    public sealed class JobRegistry
    {
        private readonly Dictionary<string, JobDescriptor> jobs;

        /// <summary>
        /// Initializes a new instance of the <see cref="JobRegistry"/> class.
        /// </summary>
        /// <param name="jobs">The jobs.</param>
        public JobRegistry(IEnumerable<JobDescriptor> jobs)
        {
            ArgumentNullException.ThrowIfNull(jobs);
            this.jobs = new Dictionary<string, JobDescriptor>(StringComparer.Ordinal);
            foreach (var job in jobs)
            {
                if (!this.jobs.TryAdd(job.Key, job))
                {
                    throw new InvalidOperationException($"Two jobs claim the key \"{job.Key}\": {this.jobs[job.Key].Type.FullName} and {job.Type.FullName}.");
                }
            }
        }

        /// <summary>
        /// Gets the jobs.
        /// </summary>
        public IReadOnlyCollection<JobDescriptor> All => this.jobs.Values;

        /// <summary>
        /// Gets the jobs' keys, in order.
        /// </summary>
        public string Keys => string.Join(", ", this.jobs.Keys.Order(StringComparer.Ordinal));

        /// <summary>
        /// Finds every job in an assembly.
        /// </summary>
        /// <param name="assembly">The assembly.</param>
        /// <returns>The registry.</returns>
        public static JobRegistry Discover(Assembly assembly)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            return new JobRegistry(assembly.GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false })
                .Select(type => (Type: type, Attribute: type.GetCustomAttribute<JobAttribute>()))
                .Where(item => item.Attribute is not null)
                .Select(item => new JobDescriptor(item.Attribute!.Key, item.Type, item.Attribute.MarketDaysOnly)));
        }

        /// <summary>
        /// Finds a job by its key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>The job, or null if there is none by that key.</returns>
        public JobDescriptor? Find(string key) => this.jobs.GetValueOrDefault(key);
    }
}
