// <copyright file="Program.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.ScriptLoader
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Client;
    using AtlasLedger.Client.Api;
    using AtlasLedger.Client.TestData;
    using AtlasLedger.Model;

    /// <summary>
    /// script-loader: loads a JSON script into a tenant.
    /// </summary>
    internal static class Program
    {
        private const string Usage = """
            Usage: script-loader <tenant> <script.json> [--pause <seconds>] [--server <url>]
                   script-loader sample-people load|publish|unpublish [--only <name>]... [--server <url>]

            Reads the script and sends it to the server, into the tenant. A table script goes in as one batch
            (several, if it is larger than the server's batch limit): every operation commits, or none does. A
            transaction script goes to the event log: each transaction commits or is refused by itself, and loading
            it again changes nothing.

              <tenant>          The tenant's ID (a GUID). A new ID makes a new tenant.
              <script.json>     A table script: { "operations": [ { "action": "Insert", "table": "Node", "row": { ... } } ] }
                                or a transaction script: [ { "transactionId": ..., "events": [ { "eventId": ...,
                                "eventType": "Trade", ..., "payload": { ... } } ] } ], or the same as JSON Lines (.jsonl:
                                one transaction per line).
              --pause <seconds> For a transaction script, wait between transactions, to watch each arrive in
                                the website (default 0).

            sample-people is ten made-up people, each with a household, a portfolio and a Play Money account of their own
            (AtlasLedger.Client's SamplePeople): load makes them, and can be run again; publish puts them on the
            leaderboard, and unpublish takes them off, leaving their households trading.  --only names one of them
            ("Quiet Tern"); it can be given more than once.

              --server <url>    The server (default: ATLAS_LEDGER_SERVER, else the settings file's, else
                                http://127.0.0.1:5180).

            Sign-in: to the settings file's server (%APPDATA%\TangentAtlas\ledger-client.json, written by
            TangentAtlas.Platform's Deploy-EntraApplications.ps1) as the Script Loader, with the tools' certificate;
            to any other server, development sign-in.

            Exit codes: 0 loaded; 1 the server refused the script or could not be reached; 2 the command line or the
            script file is wrong.
            """;

        private static async Task<int> Main(string[] args)
        {
            string? server = null;
            var pause = TimeSpan.Zero;
            var only = new List<string>();
            var positional = new List<string>();
            for (var index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--server" when index + 1 < args.Length: server = args[++index]; break;
                    case "--pause" when index + 1 < args.Length && double.TryParse(args[index + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds >= 0 && seconds <= 600:
                        pause = TimeSpan.FromSeconds(seconds);
                        index++;
                        break;
                    case "--only" when index + 1 < args.Length: only.Add(args[++index]); break;
                    case "--help" or "-h" or "-?": Console.WriteLine(Usage); return 0;
                    default: positional.Add(args[index]); break;
                }
            }

            var tenantId = Guid.Empty;
            var isSample = positional is ["sample-people", "load" or "publish" or "unpublish"];
            var people = SamplePeople.All.Where(person => only.Count == 0 || only.Contains(person.DisplayName, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (isSample ? only.Count > 0 && people.Length != only.Distinct(StringComparer.OrdinalIgnoreCase).Count() : only.Count > 0 || positional.Count != 2 || !Guid.TryParse(positional[0], out tenantId))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            using var cancellation = new CancellationTokenSource();
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            };

            try
            {
                using var connection = ClientConnection.Open(ClientProgram.ScriptLoader, server);
                if (isSample)
                {
                    await (positional[1] switch
                    {
                        "load" => SamplePeople.LoadAsync(connection.Api, people, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MarketCalendar.Zone).DateTime), Console.Out, cancellation.Token),
                        "publish" => SamplePeople.PublishAsync(connection.Api, people, Console.Out, cancellation.Token),
                        _ => SamplePeople.UnpublishAsync(connection.Api, people, Console.Out, cancellation.Token),
                    }).ConfigureAwait(false);
                    return 0;
                }

                await Commands.LoadAsync(connection.Api, tenantId, positional[1], Console.Out, cancellation.Token, pause).ConfigureAwait(false);
                return 0;
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or InvalidDataException or System.Text.Json.JsonException)
            {
                Console.Error.WriteLine($"Cannot read the script {positional[1]}: {exception.Message}");
                return 2;
            }
            catch (LedgerApiException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
            catch (HttpRequestException exception)
            {
                Console.Error.WriteLine($"Cannot reach the ledger server: {exception.Message}");
                return 1;
            }
            catch (InvalidOperationException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }
    }
}
