using DeskPortals.Core.Control;
using Xunit;

namespace DeskPortals.Core.Tests;

public class ErrorLogTests
{
    [Fact]
    public void KeepsOnlyTheMostRecentEntries_OldestFirst()
    {
        var log = new ErrorLog(capacity: 3);
        for (int i = 1; i <= 5; i++) log.Add($"e{i}");

        Assert.Equal(new[] { "e3", "e4", "e5" }, log.Snapshot().Select(e => e.Message));
    }

    [Fact]
    public void Add_RaisesChanged_AndUsesClock()
    {
        var time = new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);
        var log = new ErrorLog(clock: () => time);
        int changed = 0;
        log.Changed += () => changed++;

        log.Add("boom");

        Assert.Equal(1, changed);
        Assert.Equal(time, log.Snapshot().Single().Time);
    }
}

public class FrameResolverTests
{
    private static readonly Guid A = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid B = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid C = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly List<(Guid, string)> Frames = new() { (A, "Docs"), (B, "Photos"), (C, "photos") };

    [Fact]
    public void ById() => Assert.Equal(B, FrameResolver.Resolve(Frames, B.ToString()).Id);

    [Fact]
    public void ByName_CaseInsensitive() => Assert.Equal(A, FrameResolver.Resolve(Frames, "docs").Id);

    [Fact]
    public void UnknownId_IsError()
    {
        var (id, error) = FrameResolver.Resolve(Frames, Guid.Empty.ToString());
        Assert.Null(id);
        Assert.Contains("No frame has id", error);
    }

    [Fact]
    public void UnknownName_IsError() => Assert.Contains("No frame is named \"Music\"", FrameResolver.Resolve(Frames, "Music").Error);

    [Fact]
    public void AmbiguousName_ListsIds()
    {
        var (id, error) = FrameResolver.Resolve(Frames, "Photos");
        Assert.Null(id);
        Assert.Contains(B.ToString(), error);
        Assert.Contains(C.ToString(), error);
    }
}

public class CliParserTests
{
    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("--help")]
    public void Help(params string[] args) => Assert.True(CliParser.Parse(args).Help);

    [Fact]
    public void State_WithJson()
    {
        var p = CliParser.Parse(new[] { "state", "--json" });
        Assert.Equal(Commands.State, p.Request!.Command);
        Assert.True(p.Json);
    }

    [Fact]
    public void Move_ParsesInvariantNumbers()
    {
        var r = CliParser.Parse(new[] { "frame", "move", "Docs", "120.5", "-40" }).Request!;
        Assert.Equal(Commands.Move, r.Command);
        Assert.Equal("Docs", r.Frame);
        Assert.Equal(120.5, r.X);
        Assert.Equal(-40, r.Y);
    }

    [Fact]
    public void Resize()
    {
        var r = CliParser.Parse(new[] { "frame", "resize", "Docs", "300", "250" }).Request!;
        Assert.Equal(Commands.Resize, r.Command);
        Assert.Equal(300, r.Width);
        Assert.Equal(250, r.Height);
    }

    [Theory]
    [InlineData("lock", Commands.Lock)]
    [InlineData("unlock", Commands.Unlock)]
    [InlineData("minimize", Commands.Minimize)]
    [InlineData("restore", Commands.Restore)]
    public void FrameToggles(string verb, string command) =>
        Assert.Equal(command, CliParser.Parse(new[] { "frame", verb, "Docs" }).Request!.Command);

    [Theory]
    [InlineData("frame", "move", "Docs", "1")]
    [InlineData("frame", "move", "Docs", "x", "2")]
    [InlineData("frame", "move", "Docs", "NaN", "2")]
    [InlineData("frame", "resize", "Docs", "0", "100")]
    [InlineData("frame", "lock", "Docs", "extra")]
    [InlineData("frame", "fly", "Docs")]
    [InlineData("frame", "lock")]
    [InlineData("state", "extra")]
    [InlineData("dance")]
    public void Invalid_IsError(params string[] args)
    {
        var p = CliParser.Parse(args);
        Assert.Null(p.Request);
        Assert.NotNull(p.Error);
    }

    [Fact]
    public void OnlyStateIsReadOnly()
    {
        Assert.False(Commands.IsWrite(Commands.State));
        Assert.True(Commands.IsWrite(Commands.Move));
        Assert.True(Commands.IsWrite(Commands.Reload));
        Assert.True(Commands.IsKnown(Commands.Restore));
        Assert.False(Commands.IsKnown("frame.fly"));
    }
}

public class StateFormatterTests
{
    [Fact]
    public void ToText_ShowsFramesMonitorsAndErrors()
    {
        var state = new StateSnapshot
        {
            App = new AppInfo { Version = "0.1.0", ProcessId = 42, Running = true },
            Frames = { new FrameState { Id = Guid.Empty, Name = "Docs", X = 120.4, Y = 40, Width = 300, Height = 250, Monitor = @"\\.\DISPLAY1", Locked = true, FolderMissing = true } },
            Monitors = { new MonitorState { DeviceName = @"\\.\DISPLAY1", Primary = true, Bounds = new RectState { Width = 2560, Height = 1440 }, WorkArea = new RectState { Width = 2560, Height = 1400 }, Dpi = 144 } },
            Errors = { new ErrorEntry { Message = "config.json failed" } },
        };

        string text = StateFormatter.ToText(state);

        Assert.Contains("deskportals 0.1.0, pid 42, running, write commands off", text);
        Assert.Contains("Docs", text);
        Assert.Contains("120", text);
        Assert.Contains("locked,folder missing", text);
        Assert.Contains("0,0 2560x1440", text);
        Assert.Contains("144", text);
        Assert.Contains("config.json failed", text);
    }

    [Fact]
    public void ToText_NoErrors() => Assert.Contains("Errors: none", StateFormatter.ToText(new StateSnapshot()));
}

public class StateStoreTests
{
    [Fact]
    public void RoundTrip_CamelCase()
    {
        var state = new StateSnapshot { App = new AppInfo { Version = "0.1.0", Running = true }, Frames = { new FrameState { Name = "Docs", X = 1.5 } } };

        string json = StateStore.Serialize(state);
        var back = StateStore.Deserialize(json)!;

        Assert.Contains("\"writeCommandsEnabled\": false", json);
        Assert.Equal("Docs", back.Frames.Single().Name);
        Assert.Equal(1.5, back.Frames.Single().X);
        Assert.Equal(json, StateStore.Serialize(back));
    }
}

public class PipeTransportTests
{
    [Fact]
    public async Task ClientAndServer_ExchangeRequestAndResponse()
    {
        string pipe = "deskportals-test-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var cts = new CancellationTokenSource();
        var received = new List<ControlRequest>();
        var server = PipeServer.RunAsync(pipe, request =>
        {
            lock (received) received.Add(request);
            return request.Command == Commands.State
                ? ControlResponse.Success(new StateSnapshot { App = new AppInfo { Version = "test" } })
                : ControlResponse.Failure("nope");
        }, cts.Token);

        var state = await Task.Run(() => PipeClient.Send(pipe, new ControlRequest { Command = Commands.State }));
        var move = await Task.Run(() => PipeClient.Send(pipe, new ControlRequest { Command = Commands.Move, Frame = "Docs", X = 10, Y = 20 }));

        Assert.True(state.Ok);
        Assert.Equal("test", state.State!.App.Version);
        Assert.False(move.Ok);
        Assert.Equal("nope", move.Error);
        Assert.Equal(10, received.Single(r => r.Command == Commands.Move).X);

        cts.Cancel();
        await server;
    }

    [Fact]
    public void Client_NoServer_TimesOut()
    {
        Assert.Throws<TimeoutException>(() =>
            PipeClient.Send("deskportals-missing-" + Guid.NewGuid().ToString("N"), new ControlRequest { Command = Commands.State }, timeoutMs: 200));
    }
}
