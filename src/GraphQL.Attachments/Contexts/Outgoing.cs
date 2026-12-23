class Outgoing(Func<Cancel, Task<HttpContent>> contentBuilder, Action? cleanup, HttpContentHeaders? headers, Stream? stream = null)
{
    public Func<Cancel, Task<HttpContent>> ContentBuilder { get; } = contentBuilder;
    public HttpContentHeaders? Headers { get; } = headers;

    /// <summary>
    /// Disposes the stream, since it is not owned by any content when the attachment is never written.
    /// </summary>
    public void Cleanup()
    {
        try
        {
            stream?.Dispose();
        }
        finally
        {
            cleanup?.Invoke();
        }
    }
}
