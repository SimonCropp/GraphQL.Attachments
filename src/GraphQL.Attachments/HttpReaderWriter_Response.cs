using GraphQLParser.AST;

namespace GraphQL.Attachments;

public partial class HttpReaderWriter
{
    /// <summary>
    /// Writes <paramref name="result"/> to <paramref name="response"/>.
    /// Attachments are not written when the result has errors, but are always cleaned up.
    /// </summary>
    public async Task WriteResult(HttpResponse response, AttachmentExecutionResult result, Cancel cancel = default)
    {
        var executionResult = result.ExecutionResult;
        var attachments = (OutgoingAttachments) result.Attachments;
        try
        {
            if (response.StatusCode == (int) HttpStatusCode.OK &&
                executionResult.Errors?.Count > 0)
            {
                response.StatusCode = (int) HttpStatusCode.BadRequest;
                await WriteStream(executionResult, response, cancel);
                return;
            }

            if (attachments.HasPendingAttachments)
            {
                await WriteMultipart(response, executionResult, attachments, cancel);
                return;
            }

            await WriteStream(executionResult, response, cancel);
        }
        finally
        {
            attachments.Cleanup();
        }
    }

    async Task WriteMultipart(
        HttpResponse response,
        ExecutionResult result,
        OutgoingAttachments attachments,
        Cancel cancel)
    {
        var contentStream = new MemoryStream();
        await serializer.WriteAsync(contentStream, result, cancel);
        contentStream.Position = 0;
        using var multipart = new MultipartFormDataContent
        {
            {
                new StreamContent(contentStream), "result"
            }
        };

        foreach (var (name, outgoing) in attachments.Inner)
        {
            await AddAttachment(name, outgoing, multipart, cancel);
        }

        SetHeaders(response, result);
        response.ContentLength = multipart.Headers.ContentLength;
        response.ContentType = multipart.Headers.ContentType?.ToString()!;
        await multipart.CopyToAsync(response.Body, cancel);
    }

    static async Task AddAttachment(
        string name,
        Outgoing outgoing,
        MultipartFormDataContent multipart,
        Cancel cancel)
    {
        var content = await outgoing.ContentBuilder(cancel);
        // Added before the headers are set, so that content is disposed if one of them is invalid.
        multipart.Add(content);

        var headers = content.Headers;
        if (outgoing.Headers != null)
        {
            foreach (var (key, value) in outgoing.Headers)
            {
                // Replace any default. For example StringContent has a Content-Type.
                headers.Remove(key);
                headers.Add(key, value);
            }
        }

        // The parts of a form are required to be form-data, and to have a name.
        var disposition = headers.ContentDisposition ??= new("form-data");
        disposition.DispositionType = "form-data";
        disposition.Name ??= name;
        if (disposition.FileName == null &&
            disposition.FileNameStar == null)
        {
            disposition.FileName = Uri.EscapeDataString(name);
            // Encoded by the setter
            disposition.FileNameStar = name;
        }
    }

    Task WriteStream(
        ExecutionResult result,
        HttpResponse response,
        Cancel cancel)
    {
        SetHeaders(response, result);
        response.Headers.ContentType = "application/json; charset=utf-8";
        return serializer.WriteAsync(response.Body, result, cancel);
    }

    static void SetHeaders(HttpResponse response, ExecutionResult result)
    {
        var headers = response.Headers;
        if (IsMutation(result))
        {
            headers.CacheControl = "no-store, max-age=0";
        }
        else
        {
            headers.CacheControl = "no-cache";
        }

        headers.XContentTypeOptions = "nosniff";
    }

    static bool IsMutation(ExecutionResult result)
    {
        if (result.Operation != null)
        {
            return result.Operation.Operation == OperationType.Mutation;
        }

        // There is no operation when the query could not be parsed.
        return result.Query.Span.TrimStart().StartsWith("mutation");
    }
}
