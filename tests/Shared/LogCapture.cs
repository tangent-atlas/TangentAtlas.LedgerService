// <copyright file="LogCapture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Testing
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// What a server hosted by a test logs, kept in memory instead of written to the console: a passing run prints nothing,
    /// and a test that provokes a warning or an error asserts on the entries it expects.
    /// </summary>
    /// <remarks>
    /// Shared by the test projects (each links this file).  The capture replaces every other logging provider of the host it
    /// is added to, and takes entries from Information up whatever the host's settings say, so a test sees what the server
    /// would have logged in production.
    /// </remarks>
    public sealed class LogCapture : ILoggerProvider
    {
        private readonly ConcurrentQueue<Entry> entries = new();

        /// <summary>
        /// Gets every entry so far, in the order they were logged.
        /// </summary>
        public IReadOnlyList<Entry> Entries => this.entries.ToArray();

        /// <summary>
        /// Gets the entries at Warning and above: what a passing test must account for.
        /// </summary>
        public IReadOnlyList<Entry> Problems => this.entries.Where(entry => entry.Level >= LogLevel.Warning).ToArray();

        /// <summary>
        /// Gets the entries logged after the first <paramref name="count"/>: what one test caused, on a server its class shares.
        /// </summary>
        /// <param name="count">How many entries there were before (<c>Entries.Count</c>, read when the test began).</param>
        /// <returns>The entries since.</returns>
        public IReadOnlyList<Entry> Since(int count) => this.entries.Skip(count).ToArray();

        /// <summary>
        /// Makes this capture the only logging provider of the host whose services these are.
        /// </summary>
        /// <param name="services">The host's services, before the host is built.</param>
        public void ReplaceProviders(IServiceCollection services)
        {
            services.RemoveAll<ILoggerProvider>();
            services.AddSingleton<ILoggerProvider>(this);
            services.Configure<LoggerFilterOptions>(options => options.AddFilter<LogCapture>(null, LogLevel.Information));
        }

        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        /// <inheritdoc/>
        public void Dispose() => GC.SuppressFinalize(this);

        /// <summary>
        /// One entry: who logged it, how severe it is, and what it said.
        /// </summary>
        public sealed class Entry
        {
            internal Entry(string category, LogLevel level, EventId eventId, string message, Exception? exception)
            {
                this.Category = category;
                this.Level = level;
                this.EventId = eventId;
                this.Message = message;
                this.Exception = exception;
            }

            /// <summary>Gets the logger's category (its class's full name, usually).</summary>
            public string Category { get; }

            /// <summary>Gets the entry's level.</summary>
            public LogLevel Level { get; }

            /// <summary>Gets the entry's event ID.</summary>
            public EventId EventId { get; }

            /// <summary>Gets the formatted message.</summary>
            public string Message { get; }

            /// <summary>Gets the exception logged with the entry, if any.</summary>
            public Exception? Exception { get; }

            /// <inheritdoc/>
            public override string ToString() => $"{this.Level} {this.Category}: {this.Message}{(this.Exception is null ? string.Empty : $" ({this.Exception.GetType().Name}: {this.Exception.Message})")}";
        }

        private sealed class Logger(LogCapture capture, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                ArgumentNullException.ThrowIfNull(formatter);
                capture.entries.Enqueue(new Entry(category, logLevel, eventId, formatter(state, exception), exception));
            }
        }
    }
}
