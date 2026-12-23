using System.Text.Json;

#pragma warning disable ASPDEPR008
#pragma warning disable ASPDEPR004
public class GraphQlControllerTests
{
    static QueryExecutor executor;
    static HttpClient client;

    static GraphQlControllerTests()
    {
        var server = GetTestServer();
        client = server.CreateClient();
        executor = new(client);
    }

    [Test]
    public Task GetIntrospection() =>
        Verify(executor.ExecuteGet(IntrospectionQuery));

    [Test]
    public Task PostIntrospection() =>
        Verify(executor.ExecutePost(IntrospectionQuery));

    [Test]
    public Task Get()
    {
        var query = """
                    {
                      noAttachment (argument: "argumentValue")
                      {
                        argument
                      }
                    }
                    """;
        return Verify(executor.ExecuteGet(query));
    }

    [Test]
    [Arguments("a&b")]
    [Arguments("a#b")]
    [Arguments("1+1")]
    [Arguments("100%25")]
    [Arguments("a : b,  (c)")]
    public async Task Get_round_trips_text(string text)
    {
        var query = $$"""
                      query ($text: String!)
                      {
                        # a comment
                        variable: noAttachment (argument: $text) { argument }
                        literal: noAttachment (argument: "{{text}}") { argument }
                      }
                      """;
        await using var result = await executor.ExecuteGet(
            new GetRequest(query)
            {
                Variables = new
                {
                    text
                }
            });
        using var document = await JsonDocument.ParseAsync(result.Stream);
        var data = document.RootElement.GetProperty("data");
        await Assert.That(data.GetProperty("variable").GetProperty("argument").GetString()).IsEqualTo(text);
        await Assert.That(data.GetProperty("literal").GetProperty("argument").GetString()).IsEqualTo(text);
    }

    [Test]
    public Task Get_with_attachment()
    {
        var query = """
                    {
                      withAttachment (argument: "argumentValue")
                      {
                        argument
                      }
                    }
                    """;
        return Verify(executor.ExecuteGet(query));
    }

    [Test]
    public async Task Post()
    {
        var mutation = """
                       mutation
                       {
                         withAttachment (argument: "argumentValue")
                         {
                           argument
                         }
                       }
                       """;
        using var content = new MultipartFormDataContent();
        content.AddQueryAndVariables(mutation);
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_with_attachment()
    {
        var mutation = """
                       mutation
                       {
                         withAttachment (argument: "argumentValue")
                         {
                           argument
                         }
                       }
                       """;

        using var content = new MultipartFormDataContent();
        content.AddQueryAndVariables(mutation);
        content.AddContent("key", "foo");
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_with_multiple_attachment()
    {
        var mutation = """
                       mutation
                       {
                         withAttachment (argument: "argumentValue")
                         {
                           argument
                         }
                       }
                       """;

        using var content = new MultipartFormDataContent();
        content.AddQueryAndVariables(mutation);
        content.AddContent("key1", "foo1");
        content.AddContent("key2", "foo2");
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_with_duplicate_file_names()
    {
        using var content = new MultipartFormDataContent();
        content.AddQueryAndVariables("""mutation { withAttachment (argument: "argumentValue") { argument } }""");
        content.AddContent("image.jpg", "foo1");
        content.AddContent("image.jpg", "foo2");
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_multipart_request()
    {
        // Files with the same name, since that is possible when they are selected from different directories
        using var content = new MultipartFormDataContent
        {
            {
                new StringContent(
                    """
                    {
                      "operationName": "Upload",
                      "variables": {"first": null, "second": null},
                      "query": "mutation Upload($first: Upload!, $second: Upload!) { first: upload(file: $first) { argument } second: upload(file: $second) { argument } }"
                    }
                    """),
                "operations"
            },
            {
                new StringContent("""{"1": ["variables.first"], "2": ["variables.second"]}"""), "map"
            },
            {
                new StringContent("content1"), "1", "image.jpg"
            },
            {
                new StringContent("content2"), "2", "image.jpg"
            }
        };
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_upload_as_string()
    {
        using var content = new StringContent(
            """
            {
              "variables": {"file": "notAFile"},
              "query": "mutation ($file: Upload!) { upload(file: $file) { argument } }"
            }
            """);
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    [Test]
    public async Task Post_upload_as_literal()
    {
        using var content = new StringContent("""{"query": "mutation { upload(file: 5) { argument } }"}""");
        using var response = await client.PostAsync("graphql", content);
        await Verify(response.ProcessResponse());
    }

    static TestServer GetTestServer()
    {
        var hostBuilder = new WebHostBuilder();
        hostBuilder.UseStartup<Startup>();
        return new(hostBuilder);
    }

    public static readonly string IntrospectionQuery =
        """
          query IntrospectionQuery {
            __schema {
              description
              queryType { name }
              mutationType { name }
              subscriptionType { name }
              types {
                ...FullType
              }
              directives {
                name
                description
                locations
                args {
                  ...InputValue
                }
              }
            }
          }

          fragment FullType on __Type {
            kind
            name
            description
            fields(includeDeprecated: true) {
              name
              description
              args {
                ...InputValue
              }
              type {
                ...TypeRef
              }
              isDeprecated
              deprecationReason
            }
            inputFields {
              ...InputValue
            }
            interfaces {
              ...TypeRef
            }
            enumValues(includeDeprecated: true) {
              name
              description
              isDeprecated
              deprecationReason
            }
            possibleTypes {
              ...TypeRef
            }
          }

          fragment InputValue on __InputValue {
            name
            description
            type { ...TypeRef }
            defaultValue
          }

          fragment TypeRef on __Type {
            kind
            name
            ofType {
              kind
              name
              ofType {
                kind
                name
                ofType {
                  kind
                  name
                  ofType {
                    kind
                    name
                    ofType {
                      kind
                      name
                      ofType {
                        kind
                        name
                        ofType {
                          kind
                          name
                        }
                      }
                    }
                  }
                }
              }
            }
          }

        """;
}
