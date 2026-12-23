using GraphQL;
using GraphQL.Attachments;
using GraphQL.Types;

public class Mutation :
    BaseRootGraph
{
    public Mutation() =>

        #region UploadInGraphs

        Field<ResultGraph>("upload")
            .Argument<NonNullGraphType<UploadGraphType>>("file")
            .ResolveAsync(async context =>
            {
                var file = context.GetArgument<AttachmentStream>("file");
                using var reader = new StreamReader(file, leaveOpen: true);
                var content = await reader.ReadToEndAsync(context.CancellationToken);
                return new Result
                {
                    Argument = $"{file.Name}: {content}"
                };
            });

    #endregion
}
