// <copyright file="Program.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System.Threading.Tasks;

    /// <summary>The Play Money Brokerage's program.</summary>
    public static class Program
    {
        /// <summary>Runs the Brokerage.</summary>
        /// <param name="args">The command line.</param>
        /// <returns>A task that completes when it stops.</returns>
        public static async Task Main(string[] args)
        {
            await using var app = PlayMoneyServer.Build(args);
            await app.RunAsync();
        }
    }
}
