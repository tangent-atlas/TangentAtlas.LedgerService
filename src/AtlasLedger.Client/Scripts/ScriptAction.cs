// <copyright file="ScriptAction.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Scripts
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// What a script operation does to its row.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ScriptAction
    {
        /// <summary>Inserts a row.</summary>
        Insert,

        /// <summary>Updates the row with the given key, at the version in the row.</summary>
        Update,

        /// <summary>Deletes the row with the given key, at the given version.</summary>
        Delete,
    }
}
