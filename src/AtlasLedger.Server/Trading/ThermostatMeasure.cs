// <copyright file="ThermostatMeasure.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    /// <summary>
    /// The thermostat's measure after a close, before it is settled against the share held (<see cref="InvestedShareRule"/>):
    /// it reads closes and the holdings' history, never prices, so a tick doesn't touch it.
    /// </summary>
    /// <param name="Share">The measure, as an invested share whose Share is the measured one.</param>
    public sealed record ThermostatMeasure(InvestedShare Share);
}
