using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DoableStack.Infrastructure.Agent;

/// <summary>The app's local door for <c>ds.exe</c> (SPEC §7.4 C4): a named pipe, one JSON line in, one JSON line out.
/// The app stays the only writer of the queue; the pipe is limited to the current user.</summary>
public static class AgentPipe
{
    public static string DefaultName => $"DoableStack.Agent.{Environment.UserName}";
    private const int MaxLine = 128 * 1024;

    /// <summary>Sends a request to the running app. Null when the app is not listening (the caller then spools).</summary>
    public static async Task<AgentReply?> TrySendAsync(AgentRequest request, string? pipeName = null, int connectTimeoutMs = 400)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", pipeName ?? DefaultName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await pipe.ConnectAsync(connectTimeoutMs, cts.Token);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, AddRequest.Json) + "\n");
            await pipe.WriteAsync(bytes, cts.Token);
            await pipe.FlushAsync(cts.Token);
            var line = await ReadLine(pipe, cts.Token);
            return line is null ? null : JsonSerializer.Deserialize<AgentReply>(line, AddRequest.Json);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException or JsonException)
        {
            return null;
        }
    }

    internal static async Task<string?> ReadLine(Stream s, CancellationToken ct)
    {
        var buf = new List<byte>();
        var one = new byte[1];
        while (buf.Count < MaxLine)
        {
            if (await s.ReadAsync(one, ct) == 0) break;
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(buf.ToArray());
            buf.Add(one[0]);
        }
        return null; // closed early or too long
    }
}

/// <summary>Listens on the pipe. <paramref name="handle"/> runs for each valid request (the app marshals it to the UI thread).</summary>
public sealed class AgentPipeServer : IDisposable
{
    private readonly string _name;
    private readonly Func<AgentRequest, AgentReply> _handle;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public AgentPipeServer(Func<AgentRequest, AgentReply> handle, string? pipeName = null)
    {
        _handle = handle; _name = pipeName ?? AgentPipe.DefaultName;
        _loop = Task.Run(Listen, _stop.Token);
    }

    private async Task Listen()
    {
        while (!_stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);
                _ = Serve(pipe); // the next listener is created at once so a second client never finds the door shut
            }
            catch (OperationCanceledException)
            {
                if (pipe is not null) await pipe.DisposeAsync();
                break;
            }
            catch (IOException)
            {
                // e.g. a name clash: retry, don't die
                if (pipe is not null) await pipe.DisposeAsync();
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        await using var _ = pipe;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var line = await AgentPipe.ReadLine(pipe, cts.Token);
            var reply = Process(line);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply, AddRequest.Json) + "\n"), cts.Token);
            await pipe.FlushAsync(cts.Token);
            pipe.WaitForPipeDrain();
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { /* client went away */ }
    }

    private AgentReply Process(string? line)
    {
        AgentRequest? req;
        try { req = line is null ? null : JsonSerializer.Deserialize<AgentRequest>(line, AddRequest.Json); }
        catch (JsonException) { req = null; }
        if (req is null) return new AgentReply(false, "Unreadable request.");

        // Validate here so the handler only ever sees clean requests.
        var (clean, error) = req.Check();
        if (clean is null) return new AgentReply(false, error);
        req = clean;

        try { return _handle(req); }
        catch (Exception ex) { return new AgentReply(false, ex.Message); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        // The loop ends on the cancellation; waiting is bounded so quitting the app never hangs on a stuck pipe.
        try { _loop.Wait(TimeSpan.FromSeconds(1), CancellationToken.None); }
        catch (AggregateException) { /* the loop's own failure does not matter when shutting down */ }
        _stop.Dispose();
    }
}
