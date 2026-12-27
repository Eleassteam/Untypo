using System.Net.Http.Json;

// The response may arrive after the user has cancelled or edited a field.
internal sealed class PendingChat : HttpMessageHandler
{
    private readonly TaskCompletionSource<HttpResponseMessage> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationToken chatToken;
    public bool Cancelled => chatToken.IsCancellationRequested;
    public int Requests { get; private set; }
    public void Timeout() => reply.SetException(new TaskCanceledException("Chat timed out"));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests++;
        if (request.RequestUri?.AbsolutePath == "/api/tags")
            return Task.FromResult(new HttpResponseMessage
            {
                Content = JsonContent.Create(new { models = new[] { new { name = "local", size = 1000 } } })
            });
        if (request.RequestUri?.AbsolutePath != "/api/chat") throw new InvalidOperationException("Unexpected endpoint");
        chatToken = token;
        return reply.Task;
    }

    public void Complete() => reply.SetResult(new HttpResponseMessage
    {
        Content = JsonContent.Create(new { done = true, message = new { role = "assistant", content = "Я не смогу приехать завтра в 15:40." } })
    });
}
