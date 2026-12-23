using System.Globalization;

namespace GraphQL.Attachments;

// Implements https://github.com/jaydenseric/graphql-multipart-request-spec
// which is how Apollo clients send files as variables.
public partial class HttpReaderWriter
{
    (string query, Inputs? inputs, IIncomingAttachments attachments, string? operation) ReadMultipartRequest(IFormCollection form)
    {
        var body = ReadJson<PostBody>(form.TryGetValue, "operations");
        var map = ReadJson<Dictionary<string, List<string?>?>>(form.TryGetValue, "map");

        // Keyed by field name. File names are not unique, since the user can pick two files with the same name.
        var streams = form.Files.ToDictionary(_ => _.Name, BuildStream);

        var variables = new Dictionary<string, object?>(body.variables ?? Inputs.Empty);
        foreach (var (field, paths) in map)
        {
            if (!streams.TryGetValue(field, out var stream))
            {
                throw new($"Expected to find a file named '{field}', since it exists in 'map'.");
            }

            if (paths == null)
            {
                throw new($"Expected the paths for '{field}', in 'map', to not be null.");
            }

            foreach (var path in paths)
            {
                if (path == null)
                {
                    throw new($"Expected the paths for '{field}', in 'map', to not contain null.");
                }

                SetVariable(variables, path, stream);
            }
        }

        return (body.query, new(variables), new IncomingAttachments(streams), body.operationName);
    }

    T ReadJson<T>(TryGetValue tryGetValue, string key)
        where T : class
    {
        var value = serializer.Deserialize<T>(ReadRequired(tryGetValue, key));
        return value ?? throw new($"Expected '{key}' to not be null.");
    }

    static void SetVariable(Dictionary<string, object?> variables, string path, AttachmentStream stream)
    {
        var segments = path.Split('.');
        if (segments.Length < 2 ||
            segments[0] != "variables")
        {
            throw new($"Expected paths in 'map' to start with 'variables.', but found '{path}'.");
        }

        object? parent = variables;
        foreach (var segment in segments[1..^1])
        {
            parent = GetChild(parent, segment, path);
        }

        var last = segments[^1];
        if (parent is IDictionary<string, object?> dictionary)
        {
            dictionary[last] = stream;
            return;
        }

        var (list, index) = GetListItem(parent, last, path);
        list[index] = stream;
    }

    static object? GetChild(object? parent, string segment, string path)
    {
        if (parent is IDictionary<string, object?> dictionary)
        {
            if (dictionary.TryGetValue(segment, out var child))
            {
                return child;
            }

            throw PathNotFound(path);
        }

        var (list, index) = GetListItem(parent, segment, path);
        return list[index];
    }

    static (IList<object?> list, int index) GetListItem(object? parent, string segment, string path)
    {
        if (parent is IList<object?> list &&
            int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
            index < list.Count)
        {
            return (list, index);
        }

        throw PathNotFound(path);
    }

    static Exception PathNotFound(string path) =>
        new($"Could not find the path '{path}', from 'map', in 'operations'.");
}
