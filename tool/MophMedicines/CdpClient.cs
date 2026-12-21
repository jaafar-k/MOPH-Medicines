using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace MophMedicines;

internal sealed class CdpClient : IAsyncDisposable
{
    private readonly ClientWebSocket socket = new();
    private readonly Dictionary<int, TaskCompletionSource<JsonElement>> pending = new();
    private readonly CancellationTokenSource readerStop = new();
    private int nextId = 1;
    private string? sessionId;

    public async Task ConnectAsync(string debuggerUrl, CancellationToken cancellationToken)
    {
        await socket.ConnectAsync(new Uri(debuggerUrl), cancellationToken);
        _ = Task.Run(() => ReadLoopAsync(readerStop.Token), CancellationToken.None);
    }

    public async Task AttachToPageAsync(CancellationToken cancellationToken)
    {
        var targets = await SendAsync("Target.getTargets", null, null, cancellationToken);
        string? targetId = null;
        foreach (var target in targets.GetProperty("targetInfos").EnumerateArray())
        {
            if (target.GetProperty("type").GetString() == "page")
            {
                targetId = target.GetProperty("targetId").GetString();
                break;
            }
        }

        if (targetId == null)
        {
            var created = await SendAsync("Target.createTarget", new { url = "about:blank" }, null, cancellationToken);
            targetId = created.GetProperty("targetId").GetString();
        }

        var attached = await SendAsync(
            "Target.attachToTarget",
            new { targetId, flatten = true },
            null,
            cancellationToken);
        sessionId = attached.GetProperty("sessionId").GetString();
        await SendAsync("Page.enable", null, sessionId, cancellationToken);
        await SendAsync("Runtime.enable", null, sessionId, cancellationToken);
    }

    public Task NavigateAsync(string url, CancellationToken cancellationToken)
    {
        return SendAsync("Page.navigate", new { url }, sessionId, cancellationToken);
    }

    public Task BringToFrontAsync(CancellationToken cancellationToken)
    {
        return SendAsync("Page.bringToFront", null, sessionId, cancellationToken);
    }

    public async Task<JsonElement> EvaluateAsync(string expression, CancellationToken cancellationToken)
    {
        var result = await SendAsync(
            "Runtime.evaluate",
            new { expression, awaitPromise = true, returnByValue = true },
            sessionId,
            cancellationToken);
        if (result.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException("تعذّرت قراءة الصفحة.");
        }

        return result.GetProperty("result").GetProperty("value");
    }

    public async ValueTask DisposeAsync()
    {
        readerStop.Cancel();
        if (socket.State == WebSocketState.Open)
        {
            try
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
            }
            catch
            {
                // The browser may already have closed the socket.
            }
        }

        socket.Dispose();
        readerStop.Dispose();
    }

    private async Task<JsonElement> SendAsync(string method, object? parameters, string? session, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (pending)
        {
            pending[id] = completion;
        }

        var payload = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["method"] = method,
        };
        if (parameters != null)
        {
            payload["params"] = parameters;
        }
        if (session != null)
        {
            payload["sessionId"] = session;
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken);

        await using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        var response = await completion.Task.WaitAsync(cancellationToken);
        if (response.TryGetProperty("error", out var error))
        {
            throw new InvalidOperationException("تعذّر الاتصال بالمتصفح.");
        }

        return response.GetProperty("result");
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        var message = new MemoryStream();
        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var read = await socket.ReceiveAsync(buffer, cancellationToken);
                if (read.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                message.Write(buffer, 0, read.Count);
                if (!read.EndOfMessage)
                {
                    continue;
                }

                using var document = JsonDocument.Parse(message.ToArray());
                message.SetLength(0);
                var root = document.RootElement;
                if (!root.TryGetProperty("id", out var idProperty))
                {
                    continue;
                }

                var id = idProperty.GetInt32();
                TaskCompletionSource<JsonElement>? completion;
                lock (pending)
                {
                    pending.Remove(id, out completion);
                }

                completion?.TrySetResult(root.Clone());
            }
        }
        catch (OperationCanceledException)
        {
            // Closing the client cancels the reader.
        }
        catch (Exception ex)
        {
            FailAll(ex);
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                FailAll(new InvalidOperationException("أُغلق المتصفح."));
            }
        }
    }

    private void FailAll(Exception ex)
    {
        lock (pending)
        {
            foreach (var completion in pending.Values)
            {
                completion.TrySetException(ex);
            }
            pending.Clear();
        }
    }
}
