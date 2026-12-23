using GraphQL.SystemTextJson;
using GraphQLParser.AST;

public class ResponseWriterTests
{
    static HttpReaderWriter readerWriter = new(new GraphQLSerializer());

    [Test]
    public async Task ErrorsStillCleanup()
    {
        var stream = new TrackingStream();
        var cleaned = false;
        var attachments = new OutgoingAttachments();
        attachments.AddStream("key", stream, () => cleaned = true);

        var response = await Write(
            attachments,
            new()
            {
                Errors = [new("theError")]
            });

        await Assert.That(response.StatusCode).IsEqualTo(400);
        await Assert.That(response.ContentType).IsEqualTo("application/json; charset=utf-8");
        await Assert.That(stream.Disposed).IsTrue();
        await Assert.That(cleaned).IsTrue();
    }

    [Test]
    public async Task FailedFactoryStillCleansUp()
    {
        var stream = new TrackingStream();
        var attachments = new OutgoingAttachments();
        attachments.AddString("first", () => throw new("theFailure"));
        attachments.AddStream("second", stream);

        await ThrowsTask(() => Write(attachments))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Provided delegate threw an exception. Attachment: first.,
                  InnerException: {
                    $type: Exception,
                    Type: Exception,
                    Message: theFailure
                  }
                }
                """);
        await Assert.That(stream.Disposed).IsTrue();
    }

    [Test]
    public async Task FailedExecutionStillCleansUp()
    {
        var stream = new TrackingStream();
        var executer = new FailingExecuter(stream);

        await Assert.That(() => executer.ExecuteWithAttachments(new())).ThrowsExactly<OperationCanceledException>();
        await Assert.That(stream.Disposed).IsTrue();
    }

    [Test]
    public async Task ThrowingCleanupDoesNotSkipOthers()
    {
        var cleaned = false;
        var attachments = new OutgoingAttachments();
        attachments.AddString("first", "value", () => throw new("theFailure"));
        attachments.AddString("second", "value", () => cleaned = true);

        await ThrowsTask(() => Write(attachments))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Cleanup threw an exception. Attachment: first.,
                  InnerException: {
                    $type: Exception,
                    Type: Exception,
                    Message: theFailure
                  }
                }
                """);
        await Assert.That(cleaned).IsTrue();
    }

    [Test]
    public async Task MultipleThrowingCleanups()
    {
        var attachments = new OutgoingAttachments();
        attachments.AddString("first", "value", () => throw new("theFailure"));
        attachments.AddString("second", "value", () => throw new("theFailure"));

        await ThrowsTask(() => Write(attachments))
            .IgnoreStackTrace();
    }

    [Test]
    public async Task HeadersReplaceDefaults()
    {
        using var content = new ByteArrayContent([]);
        content.Headers.ContentType = new("text/csv");
        var attachments = new OutgoingAttachments();
        attachments.AddString("key", "value", headers: content.Headers);

        await using var result = await Read(await Write(attachments));
        await Assert.That(result.Attachments["key"].Headers.ContentType!.MediaType).IsEqualTo("text/csv");
    }

    [Test]
    public async Task DispositionWithNoName()
    {
        using var content = new ByteArrayContent([]);
        content.Headers.ContentDisposition = new("attachment")
        {
            FileName = "custom.txt"
        };
        var attachments = new OutgoingAttachments();
        attachments.AddString("key", "value", headers: content.Headers);

        await using var result = await Read(await Write(attachments));
        var disposition = result.Attachments["key"].Headers.ContentDisposition!;
        await Assert.That(disposition.ToString()).IsEqualTo("form-data; filename=custom.txt; name=key");
    }

    [Test]
    [Arguments("my file.txt", "my%20file.txt")]
    [Arguments("na\u00efve.txt", "na%C3%AFve.txt")]
    [Arguments("100%.txt", "100%25.txt")]
    public async Task FileNameIsEncodedOnce(string name, string encoded)
    {
        var attachments = new OutgoingAttachments();
        attachments.AddString(name, "value");

        var response = await Write(attachments);
        await Assert.That(await ReadText(response)).Contains($"; filename={encoded}; filename*=utf-8''{encoded}\r\n");

        await using var result = await Read(response);
        var disposition = result.Attachments[name].Headers.ContentDisposition!;
        await Assert.That(disposition.FileNameStar).IsEqualTo(name);
    }

    [Test]
    public async Task CancellationIsNotWrapped()
    {
        using var source = new CancelSource();
        var attachments = new OutgoingAttachments();
        attachments.AddStream(
            "key",
            async cancel =>
            {
                await source.CancelAsync();
                await Task.Delay(Timeout.Infinite, cancel);
                return new MemoryStream();
            });

        await Assert.That(() => Write(attachments, cancel: source.Token)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task MultipartHeaders()
    {
        var attachments = new OutgoingAttachments();
        attachments.AddString("key", "value");

        var headers = (await Write(attachments)).Headers;
        await Assert.That(headers.CacheControl.ToString()).IsEqualTo("no-cache");
        await Assert.That(headers.XContentTypeOptions.ToString()).IsEqualTo("nosniff");
    }

    [Test]
    [Arguments("mutation{a}", "no-store, max-age=0")]
    [Arguments("\n  mutation{a}", "no-store, max-age=0")]
    [Arguments("# comment\nmutation{a}", "no-store, max-age=0")]
    [Arguments("query mutation{a}", "no-cache")]
    [Arguments("{a}", "no-cache")]
    public async Task CacheControl(string query, string expected)
    {
        var document = GraphQLParser.Parser.Parse(query);
        var response = await Write(
            new(),
            new()
            {
                Query = query,
                Operation = (GraphQLOperationDefinition) document.Definitions[0]
            });
        await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("\n  mutation{", "no-store, max-age=0")]
    [Arguments("{", "no-cache")]
    public async Task CacheControlWhenNotParsed(string query, string expected)
    {
        var response = await Write(
            new(),
            new()
            {
                Query = query
            });
        await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo(expected);
    }

    static async Task<HttpResponse> Write(OutgoingAttachments attachments, ExecutionResult? result = null, Cancel cancel = default)
    {
        var response = new DefaultHttpContext().Response;
        response.Body = new MemoryStream();
        await readerWriter.WriteResult(response, new(result ?? new(), attachments), cancel);
        return response;
    }

    static async Task<string> ReadText(HttpResponse response)
    {
        response.Body.Position = 0;
        using var reader = new StreamReader(response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    static async Task<QueryResult> Read(HttpResponse response)
    {
        response.Body.Position = 0;
        using var message = new HttpResponseMessage();
        message.Content = new StreamContent(response.Body);
        message.Content.Headers.TryAddWithoutValidation("Content-Type", response.ContentType);
        return await message.ProcessResponse();
    }

    class FailingExecuter(Stream stream) :
        IDocumentExecuter
    {
        public Task<ExecutionResult> ExecuteAsync(ExecutionOptions options)
        {
            var context = options.UserContext.Values.OfType<AttachmentContext>().Single();
            context.Outgoing.AddStream("key", stream);
            throw new OperationCanceledException();
        }
    }

    class TrackingStream :
        MemoryStream
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
