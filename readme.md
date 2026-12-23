# <img src="https://raw.githubusercontent.com/SimonCropp/GraphQL.Attachments/master/src/icon.png" height="40px"> GraphQL.Attachments

[![Build status](https://github.com/SimonCropp/GraphQL.Attachments/actions/workflows/build.yml/badge.svg)](https://github.com/SimonCropp/GraphQL.Attachments/actions/workflows/build.yml)
[![NuGet Status](https://img.shields.io/nuget/v/GraphQL.Attachments.svg)](https://www.nuget.org/packages/GraphQL.Attachments/)

Provides access to a HTTP stream (via JavaScript on a web page) in [GraphQL](https://graphql-dotnet.github.io/) [Mutations](https://graphql-dotnet.github.io/docs/getting-started/mutations/) or [Queries](https://graphql-dotnet.github.io/docs/getting-started/queries). Attachments are transferred via a [multipart form](https://developer.mozilla.org/en-US/docs/Web/HTTP/Headers/Content-Disposition).

**See [Milestones](../../milestones?state=closed) for release notes.**


### Powered by

[![JetBrains logo.](https://raw.githubusercontent.com/SimonCropp/GraphQL.Attachments/main/docs/jetbrains.png)](https://jb.gg/OpenSourceSupport)


## NuGet package

https://nuget.org/packages/GraphQL.Attachments/

    PM> Install-Package GraphQL.Attachments


## Usage in Graphs

Incoming and Outgoing attachments can be accessed via the `ResolveFieldContext`:

<!-- snippet: UsageInGraphs -->
<a id='snippet-UsageInGraphs'></a>
```cs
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
```
<sup><a href='/src/Shared/Graphs/BaseRootGraph.cs#L19-L44' title='Snippet source file'>snippet source</a> | <a href='#snippet-UsageInGraphs' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

Notes:

 * The key of an incoming attachment is the file name. When several files have the same name, a number is added to the key of each file after the first. For example `image.jpg` and `image (2).jpg`. The original file name is `AttachmentStream.Name`.
 * When the result has errors, outgoing attachments are not sent. Their streams are still disposed, and their `cleanup` actions are still called.


## Server-side Middleware

### RequestReader instead of binding

When using Attachments the incoming request also requires the incoming form data to be parse. To facilitate this [RequestReader](/src/GraphQL.Attachments/RequestReader.cs) is used.:

<!-- snippet: Invoke -->
<a id='snippet-Invoke'></a>
```cs
public async Task InvokeAsync(HttpContext context, RequestDelegate next)
{
    var cancel = context.RequestAborted;
    var response = context.Response;
    var request = context.Request;
    var isGet = HttpMethods.IsGet(request.Method);
    var isPost = HttpMethods.IsPost(request.Method);

    if (isGet)
    {
        var (query, inputs, operation) = readerWriter.ReadGet(request);
        await Execute(response, query, operation, null, inputs, cancel);
        return;
    }

    if (isPost)
    {
        var (query, inputs, attachments, operation) = await readerWriter.ReadPost(request, cancel);
        await Execute(response, query, operation, attachments, inputs, cancel);
        return;
    }

    response.Headers.Allow = "GET, POST";
    response.StatusCode = (int) HttpStatusCode.BadRequest;
}
```
<sup><a href='/src/SampleWeb/GraphQlMiddleware.cs#L12-L40' title='Snippet source file'>snippet source</a> | <a href='#snippet-Invoke' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


### Query Execution

To expose the attachments to the queries, the attachment context needs to be added to the `IDocumentExecuter`. This is done using `AttachmentsExtensions.ExecuteWithAttachments`:

<!-- snippet: ExecuteWithAttachments -->
<a id='snippet-ExecuteWithAttachments'></a>
```cs
var result = await executer.ExecuteWithAttachments(options, attachments);
```
<sup><a href='/src/SampleWeb/GraphQlMiddleware.cs#L63-L67' title='Snippet source file'>snippet source</a> | <a href='#snippet-ExecuteWithAttachments' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


### Result Writing

As with RequestReader for the incoming data, the outgoing data needs to be written with any resulting attachments. To facilitate this [ResponseWriter](/src/GraphQL.Attachments/ResponseWriter.cs) is used.

<!-- snippet: ResponseWriter -->
<a id='snippet-ResponseWriter'></a>
```cs
await readerWriter.WriteResult(response, result, cancel);
```
<sup><a href='/src/SampleWeb/GraphQlMiddleware.cs#L69-L73' title='Snippet source file'>snippet source</a> | <a href='#snippet-ResponseWriter' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


## Client - JavaScript

The JavaScript that submits the query does so through by building up a [FormData](https://developer.mozilla.org/en-US/docs/Web/API/FormData) object and [POSTing](https://developer.mozilla.org/en-US/docs/Learn/HTML/Forms/Sending_and_retrieving_form_data#The_POST_method) that via the [Fetch API](https://developer.mozilla.org/en-US/docs/Web/API/Fetch_API).

#### Helper method for builgin post settings

<!-- snippet: BuildPostSettings -->
<a id='snippet-BuildPostSettings'></a>
```html
function BuildPostSettings() {
    var data = new FormData();
    var files = document.getElementById("files").files;
    for (var i = 0; i < files.length; i++) {
        data.append('files[]', files[i], files[i].name);
    }
    data.append(
        "query",
        'mutation{ withAttachment (argument: "argumentValue"){argument}}'
    );

    return {
        method: 'POST',
        body: data
    };
}
```
<sup><a href='/src/SampleWeb/test.html#L44-L61' title='Snippet source file'>snippet source</a> | <a href='#snippet-BuildPostSettings' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


#### Post mutation and download result

<!-- snippet: PostMutationAndDownloadFile -->
<a id='snippet-PostMutationAndDownloadFile'></a>
```html
function PostMutationAndDownloadFile() {

    var postSettings = BuildPostSettings();
    return fetch('graphql', postSettings)
        .then(function (data) {
            return data.formData().then(x => {
                var resultContent = '';
                x.forEach(e => {
                    // This is the attachments
                    if (e.name) {
                        var a = document.createElement('a');
                        var blob = new Blob([e]);
                        a.href = window.URL.createObjectURL(blob);
                        a.download = e.name;
                        a.click();
                    }
                    else {
                        resultContent += JSON.stringify(e);
                    }
                });
                result.innerHTML = resultContent;
            });
        });
}
```
<sup><a href='/src/SampleWeb/test.html#L17-L42' title='Snippet source file'>snippet source</a> | <a href='#snippet-PostMutationAndDownloadFile' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


#### Post mutation and display text result

<!-- snippet: PostMutationWithTextResult -->
<a id='snippet-PostMutationWithTextResult'></a>
```html
function PostMutationWithTextResult() {
    var postSettings = BuildPostSettings();
    return fetch('graphql', postSettings)
        .then(function (data) {
            return data.text().then(x => {
                result.innerHTML = x;
            });
        });
}
```
<sup><a href='/src/SampleWeb/test.html#L5-L15' title='Snippet source file'>snippet source</a> | <a href='#snippet-PostMutationWithTextResult' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->


## Client - Apollo

Apollo clients send files as variables, using the [GraphQL multipart request specification](https://github.com/jaydenseric/graphql-multipart-request-spec). `HttpReaderWriter.ReadPost` detects those requests, so the middleware above handles them with no changes.


### Usage in Graphs

Use `UploadGraphType` as the argument type, and read the argument as an `AttachmentStream`:

<!-- snippet: UploadInGraphs -->
<a id='snippet-UploadInGraphs'></a>
```cs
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
```
<sup><a href='/src/Shared/Graphs/Mutation.cs#L10-L25' title='Snippet source file'>snippet source</a> | <a href='#snippet-UploadInGraphs' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

`UploadGraphType` needs to be registered in the service provider used by the schema:

```cs
services.AddSingleton<UploadGraphType>();
```

Notes:

 * The files are also available via `context.IncomingAttachments()`. The key is the name of the multipart field, since several files can have the same file name. The file name is `AttachmentStream.Name`.
 * When the same file is used for several variables, it is sent once, and those variables share an `AttachmentStream`. To read it more than once, leave it open and set `Position` to 0 before each read.
 * Apollo clients expect a JSON response, so avoid outgoing attachments in fields used by those clients.
 * Batched requests are not supported.


### Apollo Client

Use [apollo-upload-client](https://github.com/jaydenseric/apollo-upload-client):

```js
import { ApolloClient, InMemoryCache } from "@apollo/client";
import UploadHttpLink from "apollo-upload-client/UploadHttpLink.mjs";

const client = new ApolloClient({
  cache: new InMemoryCache(),
  link: new UploadHttpLink({ uri: "/graphql" }),
});
```

Then pass a [File](https://developer.mozilla.org/en-US/docs/Web/API/File) as a variable:

```js
import { gql } from "@apollo/client";

client.mutate({
  mutation: gql`
    mutation ($file: Upload!) {
      upload(file: $file) {
        argument
      }
    }
  `,
  variables: { file },
});
```


### Apollo Angular

Follow the [Apollo Angular file upload documentation](https://the-guild.dev/graphql/apollo-angular/docs/data/network#file-upload). It requires the `extractFiles` option on `HttpLink`, and `useMultipart: true` in the `context` of each mutation that sends a file.


## Client - .NET

Creating and posting a multipart form can be done using a combination of [MultipartFormDataContent](https://msdn.microsoft.com/en-us/library/system.net.http.multipartformdatacontent.aspx) and [HttpClient.PostAsync](https://msdn.microsoft.com/en-us/library/system.net.http.httpclient.postasync.aspx). To simplify this action the `ClientQueryExecutor` class can be used:

<!-- snippet: QueryExecutor.cs -->
<a id='snippet-QueryExecutor.cs'></a>
```cs
namespace GraphQL.Attachments;

public class QueryExecutor
{
    HttpClient client;
    string uri;

    public QueryExecutor(HttpClient client, string uri = "graphql")
    {
        Guard.AgainstNullWhiteSpace(uri);

        this.client = client;
        this.uri = uri;
    }

    public Task<QueryResult> ExecutePost(string query, Cancel cancel = default)
    {
        Guard.AgainstNullWhiteSpace(query);
        return ExecutePost(new PostRequest(query), cancel);
    }

    public async Task<QueryResult> ExecutePost(PostRequest request, Cancel cancel = default)
    {
        using var content = new MultipartFormDataContent();
        content.AddQueryAndVariables(request.Query, request.Variables, request.OperationName);

        if (request.Action != null)
        {
            var postContext = new PostContext(content);
            request.Action?.Invoke(postContext);
            postContext.HeadersAction?.Invoke(content.Headers);
        }

        var response = await client.PostAsync(uri, content, cancel);
        var result = await response.ProcessResponse(cancel);
        return new(result.Stream, result.Attachments, response.Content.Headers, response.Headers, response.StatusCode);
    }

    public Task<QueryResult> ExecuteGet(string query, Cancel cancel = default)
    {
        Guard.AgainstNullWhiteSpace(query);
        return ExecuteGet(new GetRequest(query), cancel);
    }

    public async Task<QueryResult> ExecuteGet(GetRequest request, Cancel cancel = default)
    {
        var compressed = Compress.Query(request.Query);
        var variablesString = RequestAppender.ToJson(request.Variables);
        var getUri = UriBuilder.GetUri(uri, variablesString, compressed, request.OperationName);

        using var getRequest = new HttpRequestMessage(HttpMethod.Get, getUri);
        request.HeadersAction?.Invoke(getRequest.Headers);
        var response = await client.SendAsync(getRequest, cancel);
        return await response.ProcessResponse(cancel);
    }
}
```
<sup><a href='/src/GraphQL.Attachments.Client/QueryExecutor.cs#L1-L56' title='Snippet source file'>snippet source</a> | <a href='#snippet-QueryExecutor.cs' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

This can be useful when performing [Integration testing in ASP.NET Core](https://docs.microsoft.com/en-us/aspnet/core/testing/integration-testing).


## Icon

<a href="https://thenounproject.com/term/database/1631008/" target="_blank">memory</a> designed by H Alberto Gongora from [The Noun Project](https://thenounproject.com)
