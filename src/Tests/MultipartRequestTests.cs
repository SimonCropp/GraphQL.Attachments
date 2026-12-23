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
    [Arguments("""{"0": ["variables.files.1"]}""", "Could not find the path 'variables.files.1'")]
    [Arguments("""{"0": ["variables.files.-1"]}""", "Could not find the path 'variables.files.-1'")]
    [Arguments("""{"0": ["variables.files.name"]}""", "Could not find the path 'variables.files.name'")]
    [Arguments("""{"0": ["variables.missing.file"]}""", "Could not find the path 'variables.missing.file'")]
    [Arguments("""{"0": ["variables.key.file"]}""", "Could not find the path 'variables.key.file'")]
    [Arguments("""{"0": ["variables"]}""", "start with 'variables.', but found 'variables'")]
    [Arguments("""{"0": ["query"]}""", "start with 'variables.', but found 'query'")]
    [Arguments("""{"1": ["variables.key"]}""", "Expected to find a file named '1'")]
    [Arguments("null", "Expected 'map' to not be null")]
    [Arguments("""{"0": null}""", "Expected the paths for '0', in 'map', to not be null")]
    [Arguments("""{"0": [null]}""", "Expected the paths for '0', in 'map', to not contain null")]
    public async Task InvalidMap(string map, string expected)
    {
        var exception = await Assert
            .That(() => Read("""{"query": "theQuery", "variables": {"key": "value", "files": [null]}}""", map, "a.txt"))
            .ThrowsExactly<Exception>();
        await Assert.That(exception!.Message).Contains(expected);
    }

    [Test]
    public async Task MissingMap()
    {
        var exception = await Assert
            .That(() => Read("""{"query": "theQuery"}""", null))
            .ThrowsExactly<Exception>();
        await Assert.That(exception!.Message).Contains("Expected to find a form value named 'map'");
    }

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
