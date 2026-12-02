// <copyright file="Instruction.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What a leg of an order does, in the broker's terms.
    /// </summary>
    public enum Instruction
    {
        /// <summary>Buy.</summary>
        Buy,

        /// <summary>Sell what is held.</summary>
        Sell,

        /// <summary>Sell what isn't held: open a short.</summary>
        SellShort,

        /// <summary>Buy back a short.</summary>
        BuyToCover,

        /// <summary>An option: buy to open.</summary>
        BuyToOpen,

        /// <summary>An option: buy to close.</summary>
        BuyToClose,

        /// <summary>An option: sell to open.</summary>
        SellToOpen,

        /// <summary>An option: sell to close.</summary>
        SellToClose,
    }
}
