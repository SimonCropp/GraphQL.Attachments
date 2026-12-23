namespace GraphQL;

/// <summary>
/// Extensions to GraphQL to enable Attachments.
/// </summary>
public static class AttachmentsExtensions
{
    /// <summary>
    /// Executes a GraphQL query and makes attachments available.
    /// </summary>
    public static async Task<AttachmentExecutionResult> ExecuteWithAttachments(
        this IDocumentExecuter executer,
        ExecutionOptions options,
        IIncomingAttachments? attachments = null)
    {
        await using var context = BuildAttachmentContext(attachments);
        options.SetAttachmentContext(context);
        try
        {
            var result = await executer.ExecuteAsync(options);
            return new(result, context.Outgoing);
        }
        catch
        {
            // With no result there is no call to WriteResult, which is what otherwise does the cleanup.
            ((OutgoingAttachments) context.Outgoing).Cleanup();
            throw;
        }
    }

    public static void AddAttachmentContext(this ExecutionOptions options, AttachmentContext context) =>
        options.SetAttachmentContext(context);

    static AttachmentContext BuildAttachmentContext(IIncomingAttachments? incoming)
    {
        if (incoming == null)
        {
            return new();
        }

        return new(incoming);
    }
}
