static class Compress
{
    const string blockQuote = "\"\"\"";

    /// <summary>
    /// Removes comments, and any whitespace that is not required. The contents of strings are not changed.
    /// </summary>
    public static string Query(string query)
    {
        var builder = new StringBuilder(query.Length);
        var pendingSpace = false;
        var index = 0;
        while (index < query.Length)
        {
            var ch = query[index];
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = true;
                index++;
                continue;
            }

            if (ch == '#')
            {
                pendingSpace = true;
                index = FindCommentEnd(query, index);
                continue;
            }

            if (pendingSpace &&
                builder.Length > 0 &&
                !IsPunctuation(ch) &&
                !IsPunctuation(builder[^1]))
            {
                builder.Append(' ');
            }

            pendingSpace = false;

            var end = index + 1;
            if (ch == '"')
            {
                end = FindStringEnd(query, index);
            }

            builder.Append(query, index, end - index);
            index = end;
        }

        return builder.ToString();
    }

    static bool IsPunctuation(char ch) =>
        ch is '[' or ']' or '{' or '}' or '(' or ')' or ':' or ',';

    static int FindCommentEnd(string query, int start)
    {
        var end = query.AsSpan(start).IndexOfAny('\r', '\n');
        if (end < 0)
        {
            return query.Length;
        }

        return start + end;
    }

    static int FindStringEnd(string query, int start)
    {
        if (query.AsSpan(start).StartsWith(blockQuote))
        {
            return FindBlockStringEnd(query, start);
        }

        for (var index = start + 1; index < query.Length; index++)
        {
            if (query[index] == '\\')
            {
                // Skip the escaped character
                index++;
                continue;
            }

            if (query[index] == '"')
            {
                return index + 1;
            }
        }

        return query.Length;
    }

    static int FindBlockStringEnd(string query, int start)
    {
        var index = start + blockQuote.Length;
        while (true)
        {
            index = query.IndexOf(blockQuote, index, StringComparison.Ordinal);
            if (index < 0)
            {
                return query.Length;
            }

            var end = index + blockQuote.Length;
            // The only escape in a block string is \"""
            if (query[index - 1] != '\\')
            {
                return end;
            }

            index = end;
        }
    }
}
