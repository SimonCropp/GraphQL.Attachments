namespace GraphQL.Attachments;

public static class UriBuilder
{
    /// <summary>
    /// Builds a uri for a GET request. The values are escaped, so should not already be.
    /// </summary>
    public static string GetUri(string root, string? variables, string compressed, string? operationName)
    {
        Guard.AgainstNullWhiteSpace(root);
        Guard.AgainstNullWhiteSpace(compressed);
        var getUri = $"{root}?query={Uri.EscapeDataString(compressed)}";

        if (variables != null)
        {
            getUri += $"&variables={Uri.EscapeDataString(variables)}";
        }

        if (operationName != null)
        {
            getUri += $"&operationName={Uri.EscapeDataString(operationName)}";
        }

        return getUri;
    }
}
