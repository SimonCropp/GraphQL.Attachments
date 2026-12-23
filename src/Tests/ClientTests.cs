using System.Net;

public class ClientTests
{
    [Test]
    [Arguments("{ a }", "{a}")]
    [Arguments("  query  Name ( $b : Int ,  $c : [ Int ] )\r\n{\n  a\n  b\n}\n", "query Name($b:Int,$c:[Int]){a b}")]
    // Strings
    [Arguments("""{ a( b : "c : d,  ( e )" ) }""", """{a(b:"c : d,  ( e )")}""")]
    [Arguments("""{ a( b : "c \"  # : d" ) }""", """{a(b:"c \"  # : d")}""")]
    [Arguments("""{ a( b : "\\" , c : "" ) }""", """{a(b:"\\",c:"")}""")]
    [Arguments("{ a( b : \"\"\"c \"  :\n  \\\"\"\" # d\"\"\" , c : \"\"\"\"\"\" ) }", "{a(b:\"\"\"c \"  :\n  \\\"\"\" # d\"\"\",c:\"\"\"\"\"\")}")]
    // Not terminated
    [Arguments("{ a( b : \"c  d ) }", "{a(b:\"c  d ) }")]
    [Arguments("{ a( b : \"\"\"c  d ) }", "{a(b:\"\"\"c  d ) }")]
    // Comments
    [Arguments("{ # comment \"\n  a# comment\r\n  b }  # comment", "{a b}")]
    public async Task CompressQuery(string query, string expected) =>
        await Assert.That(Compress.Query(query)).IsEqualTo(expected);

    [Test]
    public async Task UriIsEscaped()
    {
        var uri = GraphQL.Attachments.UriBuilder.GetUri("graphql", "{\"a\":\"b&c#d+e%25\"}", "{a(b:\"&\")}", "a&b");
        await Assert.That(uri).IsEqualTo("graphql?query=%7Ba%28b%3A%22%26%22%29%7D&variables=%7B%22a%22%3A%22b%26c%23d%2Be%2525%22%7D&operationName=a%26b");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PartsAreIndependent(bool buffered)
    {
        // Large enough for the buffer to grow when the response is not buffered
        var large = new string('a', 100_000);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent("theResult"), "result");
        multipart.Add(new StringContent(large), "large");
        multipart.Add(new StringContent(""), "empty");
        multipart.Add(new StringContent("last"), "last");

        using var response = new HttpResponseMessage();
        response.Content = new ForwardOnlyContent(await multipart.ReadAsByteArrayAsync());
        response.Content.Headers.ContentType = multipart.Headers.ContentType;
        if (buffered)
        {
            await response.Content.LoadIntoBufferAsync();
        }

        await using var result = await response.ProcessResponse();
        await Assert.That(await Read(result.Attachments["last"].Stream)).IsEqualTo("last");
        await Assert.That(await Read(result.Attachments["empty"].Stream)).IsEqualTo("");
        await Assert.That(await Read(result.Attachments["large"].Stream)).IsEqualTo(large);
        await Assert.That(await Read(result.Stream)).IsEqualTo("theResult");
    }

    static async Task<string> Read(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    class ForwardOnlyContent(byte[] bytes) :
        HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(bytes, 0, bytes.Length);

        protected override Task<Stream> CreateContentReadStreamAsync() =>
            Task.FromResult<Stream>(new ForwardOnlyStream(bytes));

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    class ForwardOnlyStream(byte[] bytes) :
        MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
    }
}
