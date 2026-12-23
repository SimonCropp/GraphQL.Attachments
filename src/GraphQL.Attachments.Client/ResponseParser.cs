namespace GraphQL.Attachments;

public static class ResponseParser
{
    public static async Task<QueryResult> ProcessResponse(this HttpResponseMessage response, Cancel cancel = default)
    {
        if (!response.IsMultipart())
        {
            return new(await response.Content.ReadAsStreamAsync(cancel), new Dictionary<string, Attachment>(), response.Content.Headers, response.Headers, response.StatusCode);
        }

        if (!response.Content.TryGetMultipartBoundary(out var boundary))
        {
            throw new("Expected the multipart response to declare a boundary.");
        }

        var parts = await ReadParts(response, boundary, cancel);
        var attachments = new Dictionary<string, Attachment>();

        foreach (var attachment in ReadAttachments(parts))
        {
            attachments.Add(attachment.Name, attachment);
        }

        return new(ProcessBody(parts), attachments, response.Content.Headers, response.Headers, response.StatusCode);
    }

    /// <summary>
    /// Reads every part into memory as the <see cref="HttpContent"/> it arrived as. The reader is
    /// forward-only — a section is readable only until the next one is — so buffering here is what lets
    /// an attachment be read in any order, and after this returns. The parts share one buffer. It is
    /// sized to hold the whole response, when that is known, since the parts always fit in that.
    /// </summary>
    static async Task<List<HttpContent>> ReadParts(HttpResponseMessage response, string boundary, Cancel cancel)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancel);
        await using (stream)
        {
            var capacity = 0;
            if (stream.CanSeek)
            {
                capacity = (int) stream.Length;
            }

            var buffer = new MemoryStream(capacity);
            using var reader = new MultipartReader(boundary, stream);
            var sections = new List<(Dictionary<string, string> headers, int offset, int count)>();
            while (await reader.ReadNextSectionAsync(cancel) is { } section)
            {
                var offset = (int) buffer.Length;
                await section.Body.CopyToAsync(buffer, cancel);
                sections.Add((section.Headers!, offset, (int) buffer.Length - offset));
            }

            // Only once every section is read, since the buffer is replaced if it has to grow.
            var bytes = buffer.GetBuffer();
            var parts = new List<HttpContent>();
            foreach (var (headers, offset, count) in sections)
            {
                var content = new ByteArrayContent(bytes, offset, count);
                foreach (var (key, value) in headers)
                {
                    content.Headers.TryAddWithoutValidation(key, value);
                }

                parts.Add(content);
            }

            return parts;
        }
    }

    static IEnumerable<Attachment> ReadAttachments(List<HttpContent> parts)
    {
        foreach (var content in parts.Skip(1))
        {
            var name = content.Headers.ContentDisposition!.Name!;
            yield return new(
                name: Unquote(name),
                stream: content.ReadAsStream(),
                headers: content.Headers
            );
        }
    }

    static Stream ProcessBody(List<HttpContent> parts)
    {
        var first = parts.FirstOrDefault();
        if (first == null)
        {
            throw new("Expected the multipart response have at least one part which contains the GraphQL response data.");
        }

        var name = first.Headers.ContentDisposition?.Name;
        if (name == null)
        {
            throw new("Expected the first part in the multipart response to be named.");
        }

        return first.ReadAsStream();
    }

    // A name is quoted on the wire unless every one of its characters is a token character, and the
    // two spell the same name.
    static string Unquote(string name) =>
        name.Trim('"');
}
