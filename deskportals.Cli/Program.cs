using System.Text;
using System.Text.Json;
using DeskPortals.Core.Control;

// Exit codes: 0 ok, 1 deskportals reported an error, 2 usage error, 3 deskportals is not running.
const string PipeName = "deskportals";
Console.OutputEncoding = new UTF8Encoding(false);

var parsed = CliParser.Parse(args);
if (parsed.Help)
{
    Console.WriteLine(CliParser.Usage);
    return 0;
}
if (parsed.Error != null)
{
    Console.Error.WriteLine(parsed.Error);
    Console.Error.WriteLine();
    Console.Error.WriteLine(CliParser.Usage);
    return 2;
}

ControlResponse response;
try
{
    response = PipeClient.Send(PipeName, parsed.Request!);
}
catch (TimeoutException)
{
    Console.Error.WriteLine("DeskPortals is not running (no answer on \\\\.\\pipe\\deskportals).");
    return 3;
}
catch (IOException ex)
{
    Console.Error.WriteLine($"Talking to DeskPortals failed: {ex.Message}");
    return 1;
}

if (parsed.Json)
{
    // "state --json" prints the same document as state.json; other commands print the response.
    Console.WriteLine(response.Ok && response.State != null
        ? StateStore.Serialize(response.State)
        : JsonSerializer.Serialize(response, CompactJson.Default.ControlResponse));
}
else if (!response.Ok)
{
    Console.Error.WriteLine(response.Error);
}
else
{
    Console.Write(response.State != null ? StateFormatter.ToText(response.State) : "OK" + Environment.NewLine);
}
return response.Ok ? 0 : 1;
