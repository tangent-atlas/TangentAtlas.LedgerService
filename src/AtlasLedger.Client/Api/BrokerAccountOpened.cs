// <copyright file="BrokerAccountOpened.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    /// <summary>
    /// A Play Money brokerage account as the Play Money Brokerage has it, once opened.
    /// </summary>
    /// <param name="AccountNumber">Its number there.</param>
    /// <param name="Name">Its name there.</param>
    public sealed record BrokerAccountOpened(string AccountNumber, string Name);
}
