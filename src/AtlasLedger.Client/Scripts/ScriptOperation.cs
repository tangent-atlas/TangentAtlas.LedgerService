// <copyright file="ScriptOperation.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Scripts
{
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One operation in a script.
    /// </summary>
    public sealed class ScriptOperation
    {
        /// <summary>
        /// Gets or sets what the operation does.
        /// </summary>
        public ScriptAction Action { get; set; }

        /// <summary>
        /// Gets or sets the table.
        /// </summary>
        public string Table { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the key of the row to update or delete, as an object naming the key columns.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Key { get; set; }

        /// <summary>
        /// Gets or sets the row to insert, or the new values of the row to update.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Row { get; set; }

        /// <summary>
        /// Gets or sets the version of the row to delete.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long RowVersion { get; set; }
    }
}
