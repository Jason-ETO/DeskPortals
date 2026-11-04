using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DeskPortals.Core.Control;

/// <summary>
/// Named pipe server for control requests. Only the current user can connect (PipeOptions.CurrentUserOnly).
/// On Windows the pipe is \\.\pipe\{pipeName}.
/// </summary>
public static class PipeServer
{
    /// <summary>Serves until the token is cancelled. The handler runs on a thread-pool thread.</summary>
    public static async Task RunAsync(string pipeName, Func<ControlRequest, ControlResponse> handler, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await server.WaitForConnectionAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                server.Dispose();
                break;
            }
            _ = ServeOneAsync(server, handler, cancellationToken);
        }
    }

    private static async Task ServeOneAsync(NamedPipeServerStream server, Func<ControlRequest, ControlResponse> handler, CancellationToken cancellationToken)
    {
        using (server)
        {
            try
            {
                var reader = new StreamReader(server, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                var writer = new StreamWriter(server, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
                string? line = await reader.ReadLineAsync(cancellationToken);
                ControlResponse response;
                try
                {
                    ControlRequest? request = line == null ? null : JsonSerializer.Deserialize(line, CompactJson.Default.ControlRequest);
                    response = request == null ? ControlResponse.Failure("Empty request.") : handler(request);
                }
                catch (JsonException ex)
                {
                    response = ControlResponse.Failure($"Invalid request: {ex.Message}");
                }
                catch (Exception ex)
                {
                    response = ControlResponse.Failure(ex.Message);
                }
                await writer.WriteLineAsync(JsonSerializer.Serialize(response, CompactJson.Default.ControlResponse));
            }
            catch (IOException)
            {
                // Client went away.
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}

public static class PipeClient
{
    /// <exception cref="TimeoutException">No server answered (the app is not running).</exception>
    public static ControlResponse Send(string pipeName, ControlRequest request, int timeoutMs = 3000)
    {
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        client.Connect(timeoutMs);
        var writer = new StreamWriter(client, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
        var reader = new StreamReader(client, new UTF8Encoding(false), false, 4096, leaveOpen: true);
        writer.WriteLine(JsonSerializer.Serialize(request, CompactJson.Default.ControlRequest));
        string? line = reader.ReadLine();
        if (line == null) throw new IOException("deskportals closed the connection without a reply.");
        return JsonSerializer.Deserialize(line, CompactJson.Default.ControlResponse)
            ?? throw new IOException("deskportals sent an empty reply.");
    }
}
