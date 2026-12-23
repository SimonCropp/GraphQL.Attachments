using GraphQL.Types;
using GraphQLParser.AST;

namespace GraphQL.Attachments;

/// <summary>
/// The <c>Upload</c> scalar from https://github.com/jaydenseric/graphql-multipart-request-spec.
/// Allows a file to be passed as a variable, and read as an <see cref="AttachmentStream"/>.
/// </summary>
public class UploadGraphType :
    ScalarGraphType
{
    public UploadGraphType()
    {
        Name = "Upload";
        Description = "A file sent using a GraphQL multipart request.";
    }

    public override object? ParseValue(object? value)
    {
        if (value is null or AttachmentStream)
        {
            return value;
        }

        return ThrowValueConversionError(value);
    }

    public override object? ParseLiteral(GraphQLValue value)
    {
        if (value is GraphQLNullValue)
        {
            return null;
        }

        return ThrowLiteralConversionError(value, "A file can only be passed as a variable.");
    }

    public override object? Serialize(object? value)
    {
        if (value is null)
        {
            return null;
        }

        return ThrowSerializationError(value);
    }
}
