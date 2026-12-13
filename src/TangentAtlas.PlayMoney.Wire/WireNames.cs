// <copyright file="WireNames.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;
    using System.Globalization;

    /// <summary>How the wire writes a named value: the name, first letter lower-case.</summary>
    public static class WireNames
    {
        /// <summary>Gets the header the operator's key comes in.</summary>
        public const string OperatorKeyHeader = "X-Operator-Key";

        /// <summary>Writes a value's wire name.</summary>
        /// <typeparam name="T">The value's type.</typeparam>
        /// <param name="value">The value.</param>
        /// <returns>Its name, first letter lower-case.</returns>
        public static string Of<T>(T value)
            where T : struct, Enum
        {
            var name = value.ToString();
            return string.Concat(name[..1].ToLowerInvariant(), name[1..]);
        }

        /// <summary>Reads a wire name.</summary>
        /// <typeparam name="T">The value's type.</typeparam>
        /// <param name="text">The text.</param>
        /// <param name="value">The value, if the text names one.</param>
        /// <returns>True if it did.</returns>
        public static bool TryRead<T>(string? text, out T value)
            where T : struct, Enum
        {
            value = default;
            return !string.IsNullOrEmpty(text) && !char.IsDigit(text[0]) && Enum.TryParse(text, ignoreCase: true, out value) && Enum.IsDefined(value);
        }

        /// <summary>Writes a day.</summary>
        /// <param name="day">The day.</param>
        /// <returns>yyyy-MM-dd.</returns>
        public static string Of(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Writes a time of day.</summary>
        /// <param name="time">The time.</param>
        /// <returns>HH:mm.</returns>
        public static string Of(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
    }
}
