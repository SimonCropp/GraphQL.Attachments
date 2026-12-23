// ReSharper disable AutoPropertyCanBeMadeGetOnly.Local

namespace GraphQL.Attachments;

public partial class HttpReaderWriter
{
    /// <summary>
    /// Parse a <see cref="HttpRequest"/> Get into the corresponding query, <see cref="Inputs"/>, and operation.
    /// </summary>
    public (string query, Inputs? inputs, string? operation) ReadGet(HttpRequest request) =>
        ReadParams(request.Query.TryGetValue);

    /// <summary>
    /// Parse a <see cref="HttpRequest"/> Post into the corresponding query, <see cref="Inputs"/>, operation, and <see cref="IIncomingAttachments"/>.
    /// Also supports https://github.com/jaydenseric/graphql-multipart-request-spec, as used by Apollo clients. See <see cref="UploadGraphType"/>.
    /// </summary>
    public async Task<(string query, Inputs? inputs, IIncomingAttachments attachments, string? operation)> ReadPost(
        HttpRequest request,
        Cancel cancel = default)
    {
        if (request.HasFormContentType)
        {
            return await ReadForm(request, cancel);
        }

        var (query, inputs, operation) = await ReadBody(request.Body, cancel);
        return (query, inputs, new IncomingAttachments(), operation);
    }

    class PostBody
    {
        public string operationName { get; set; } = null!;
        public string query { get; set; } = null!;
        public Inputs? variables { get; set; }
    }

    internal async Task<(string query, Inputs? inputs, string operation)> ReadBody(
        Stream stream,
        Cancel cancel)
    {
        var postBody = (await serializer.ReadAsync<PostBody>(stream, cancellationToken: cancel))!;
        return (postBody.query, postBody.variables, postBody.operationName);
    }

    async Task<(string query, Inputs? inputs, IIncomingAttachments attachments, string? operation)> ReadForm(
        HttpRequest request,
        Cancel cancel)
    {
        var form = await request.ReadFormAsync(cancel);
        if (form.ContainsKey("operations"))
        {
            return ReadMultipartRequest(form);
        }

        var (query, inputs, operation) = ReadParams(form.TryGetValue);

        var streams = form.Files.ToDictionary(_ => _.FileName, BuildStream);
        return (query, inputs, new IncomingAttachments(streams), operation);
    }

    static AttachmentStream BuildStream(IFormFile file) =>
        new(file.FileName, file.OpenReadStream(), file.Length, file.Headers);

    delegate bool TryGetValue(string key, out StringValues value);

    (string query, Inputs? inputs, string? operation) ReadParams(TryGetValue tryGetValue)
    {
        var query = ReadRequired(tryGetValue, "query");
        var operation = ReadOperation(tryGetValue);

        return (query, GetInputs(tryGetValue), operation);
    }

    static string ReadRequired(TryGetValue tryGetValue, string key)
    {
        if (!tryGetValue(key, out var values))
        {
            throw new($"Expected to find a form value named '{key}'.");
        }

        if (values.Count != 1)
        {
            throw new($"Expected '{key}' to have a single value, but found {values.Count} values.");
        }

        return values.ToString();
    }

    static string? ReadOperation(TryGetValue tryGetValue)
    {
        if (!tryGetValue("operationName", out var operationValues))
        {
            return null;
        }

        if (operationValues.Count == 1)
        {
            return operationValues.ToString();
        }

        throw new($"Expected 'operationName' to have a single value, but found {operationValues.Count} values.");
    }

    Inputs? GetInputs(TryGetValue tryGetValue)
    {
        if (!tryGetValue("variables", out var values))
        {
            return null;
        }

        if (values.Count != 1)
        {
            throw new($"Expected 'variables' to have a single value, but found {values.Count} values.");
        }

        var json = values.ToString();
        if (json.Length == 0)
        {
            return null;
        }

        return serializer.Deserialize<Inputs>(json);
    }
}
