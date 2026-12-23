using GraphQL.SystemTextJson;
using Microsoft.Extensions.Primitives;

public class MultipartRequestTests
{
    static HttpReaderWriter readerWriter = new(new GraphQLSerializer(indent: true));

    [Test]
    public async Task SingleFile()
    {
        var result = await Read(
            """{"operationName": "theOperation", "query": "theQuery", "variables": {"key": "value", "file": null}}""",
            """{"0": ["variables.file"]}""",
            "a.txt");
        await Assert.That(result.inputs!["file"]).IsSameReferenceAs(result.attachments["0"]);
        await Verify(new
        {
            result.attachments,
            key = result.inputs["key"],
            result.operation,
            result.query
        });
    }

    [Test]
    public async Task FileList()
    {
        var (_, inputs, attachments, _) = await Read(
            """{"query": "theQuery", "variables": {"files": [null, null]}}""",
            """{"0": ["variables.files.0"], "1": ["variables.files.1"]}""",
            "same.txt",
            "same.txt");
        var files = (IList<object?>) inputs!["files"]!;
        await Assert.That(files.Count).IsEqualTo(2);
        await Assert.That(files[0]).IsSameReferenceAs(attachments["0"]);
        await Assert.That(files[1]).IsSameReferenceAs(attachments["1"]);
    }

    [Test]
    public async Task Nested()
    {
        var (_, inputs, attachments, _) = await Read(
            """{"query": "theQuery", "variables": {"input": {"items": [{"file": null, "title": "theTitle"}]}}}""",
            """{"0": ["variables.input.items.0.file"]}""",
            "a.txt");
        var input = (IDictionary<string, object?>) inputs!["input"]!;
        var items = (IList<object?>) input["items"]!;
        var item = (IDictionary<string, object?>) items[0]!;
        await Assert.That(item["file"]).IsSameReferenceAs(attachments["0"]);
        await Assert.That(item["title"]).IsEqualTo("theTitle");
    }

    [Test]
    public async Task FileUsedTwice()
    {
        var (_, inputs, attachments, _) = await Read(
            """{"query": "theQuery", "variables": {"first": null, "second": null}}""",
            """{"0": ["variables.first", "variables.second"]}""",
            "a.txt");
        await Assert.That(inputs!["first"]).IsSameReferenceAs(attachments["0"]);
        await Assert.That(inputs["second"]).IsSameReferenceAs(attachments["0"]);

        var stream = attachments["0"];
        await Assert.That(await ReadText(stream)).IsEqualTo("content0");
        stream.Position = 0;
        await Assert.That(await ReadText(stream)).IsEqualTo("content0");
    }

    static async Task<string> ReadText(AttachmentStream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    [Test]
    public async Task NoFiles()
    {
        var (query, inputs, attachments, operation) = await Read("""{"query": "theQuery"}""", "{}");
        await Assert.That(query).IsEqualTo("theQuery");
        await Assert.That(inputs!.Count).IsEqualTo(0);
        await Assert.That(attachments.Count).IsEqualTo(0);
        await Assert.That(operation).IsNull();
    }

    [Test]
    [Arguments("IndexOutOfRange", """{"0": ["variables.files.1"]}""")]
    [Arguments("IndexNegative", """{"0": ["variables.files.-1"]}""")]
    [Arguments("IndexNotANumber", """{"0": ["variables.files.name"]}""")]
    [Arguments("MissingParent", """{"0": ["variables.missing.file"]}""")]
    [Arguments("ParentIsAValue", """{"0": ["variables.key.file"]}""")]
    [Arguments("NoVariableName", """{"0": ["variables"]}""")]
    [Arguments("NotAVariable", """{"0": ["query"]}""")]
    [Arguments("MissingFile", """{"1": ["variables.key"]}""")]
    [Arguments("NullMap", "null")]
    [Arguments("NullPaths", """{"0": null}""")]
    [Arguments("NullPath", """{"0": [null]}""")]
    public Task InvalidMap(string name, string map) =>
        ThrowsTask(() => Read("""{"query": "theQuery", "variables": {"key": "value", "files": [null]}}""", map, "a.txt"))
            .IgnoreStackTrace()
            .UseTextForParameters(name);

    [Test]
    public Task MissingMap() =>
        ThrowsTask(() => Read("""{"query": "theQuery"}""", null))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected to find a form value named 'map'.
                }
                """);

    static Task<(string query, Inputs? inputs, IIncomingAttachments attachments, string? operation)> Read(
        string operations,
        string? map,
        params string[] fileNames)
    {
        var files = new FormFileCollection();
        foreach (var (index, fileName) in fileNames.Index())
        {
            var bytes = Encoding.UTF8.GetBytes($"content{index}");
            files.Add(
                new FormFile(new MemoryStream(bytes), 0, bytes.Length, index.ToString(), fileName)
                {
                    Headers = new HeaderDictionary()
                });
        }

        var fields = new Dictionary<string, StringValues>
        {
            {
                "operations", operations
            }
        };
        if (map != null)
        {
            fields.Add("map", map);
        }

        return readerWriter.ReadPost(
            new MockHttpRequest
            {
                Form = new FormCollection(fields, files)
            });
    }
}
