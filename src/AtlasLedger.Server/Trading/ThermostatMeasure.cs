// <copyright file="ThermostatMeasure.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    /// <summary>
    /// The thermostat's measure, before it is settled against the share held (<see cref="InvestedShareRule"/>): as of the last
    /// close, or, while the portfolio's run is due, as of the day's prices.
    /// </summary>
    /// <param name="Share">The measure, as an invested share whose Share is the measured one.</param>
    public sealed record ThermostatMeasure(InvestedShare Share);
}
