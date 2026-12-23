using GraphQL;
using GraphQL.Attachments;
using GraphQL.Types;

public abstract class BaseRootGraph :
    ObjectGraphType
{
    protected BaseRootGraph()
    {
        Name = GetType().Name;

        Field<ResultGraph>("noAttachment")
            .Argument<NonNullGraphType<StringGraphType>>("argument")
            .Resolve(context => new Result
            {
                Argument = context.GetArgument<string>("argument"),
            });

        #region UsageInGraphs

        Field<ResultGraph>("withAttachment")
            .Argument<NonNullGraphType<StringGraphType>>("argument")
            .Resolve(context =>
            {
                var incomingAttachments = context.IncomingAttachments();
                var outgoingAttachments = context.OutgoingAttachments();

                foreach (var (name, incoming) in incomingAttachments)
                {
                    // For sample purpose echo the incoming request
                    // stream to the outgoing response stream
                    var memoryStream = new MemoryStream();
                    incoming.CopyTo(memoryStream);
                    memoryStream.Position = 0;
                    outgoingAttachments.AddStream(name, memoryStream);
                }

                return new Result
                {
                    Argument = context.GetArgument<string>("argument"),
                };
            });

        #endregion
    }
}
