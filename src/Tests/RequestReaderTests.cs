using GraphQL.SystemTextJson;
using Microsoft.Extensions.Primitives;
using Argon;

public class RequestReaderTests
{
    static HttpReaderWriter readerWriter = new(new GraphQLSerializer(indent: true));

    [Test]
    public Task Parsing() =>
        Parse("{\"query\":\"{\\n  noAttachment\\n  {\\n    argument\\n  }\\n}\",\"variables\":null,\"operationName\":\"theOperation\"}");

    [Test]
    public Task ParsingMinimal() =>
        Parse("{\"query\":\"{foo}\"}");

    [Test]
    public Task ParsingIntrospectionQuery() =>
        Parse("{\"query\":\"\\n    query IntrospectionQuery {\\n      __schema {\\n        queryType { name }\\n        mutationType { name }\\n        subscriptionType { name }\\n        types {\\n          ...FullType\\n        }\\n        directives {\\n          name\\n          description\\n          locations\\n          args {\\n            ...InputValue\\n          }\\n        }\\n      }\\n    }\\n\\n    fragment FullType on __Type {\\n      kind\\n      name\\n      description\\n      fields(includeDeprecated: true) {\\n        name\\n        description\\n        args {\\n          ...InputValue\\n        }\\n        type {\\n          ...TypeRef\\n        }\\n        isDeprecated\\n        deprecationReason\\n      }\\n      inputFields {\\n        ...InputValue\\n      }\\n      interfaces {\\n        ...TypeRef\\n      }\\n      enumValues(includeDeprecated: true) {\\n        name\\n        description\\n        isDeprecated\\n        deprecationReason\\n      }\\n      possibleTypes {\\n        ...TypeRef\\n      }\\n    }\\n\\n    fragment InputValue on __InputValue {\\n      name\\n      description\\n      type { ...TypeRef }\\n      defaultValue\\n    }\\n\\n    fragment TypeRef on __Type {\\n      kind\\n      name\\n      ofType {\\n        kind\\n        name\\n        ofType {\\n          kind\\n          name\\n          ofType {\\n            kind\\n            name\\n            ofType {\\n              kind\\n              name\\n              ofType {\\n                kind\\n                name\\n                ofType {\\n                  kind\\n                  name\\n                  ofType {\\n                    kind\\n                    name\\n                  }\\n                }\\n              }\\n            }\\n          }\\n        }\\n      }\\n    }\\n  \",\"operationName\":\"IntrospectionQuery\"}");

    [Test]
    public Task ParsingWithVariables() =>
        Parse("{\"query\":\"{\\n  noAttachment\\n  {\\n    argument\\n  }\\n}\",\"variables\":{\"key\":\"value\"},\"operationName\":\"theOperation\"}");

    static async Task Parse(string chars)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chars))
        {
            Position = 0
        };
        var (query, inputs, operation) = await readerWriter.ReadBody(stream, Cancel.None);
        await Verify(new
        {
            query,
            inputs,
            operation
        });
    }

    [Test]
    public async Task NullBody_Throws()
    {
        await using var stream = new MemoryStream("null"u8.ToArray());
        await ThrowsTask(() => readerWriter.ReadBody(stream, Cancel.None))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected the request body to not be null.
                }
                """);
    }

    [Test]
    public async Task ReadPost_DuplicateFileNames()
    {
        string[] names = ["a.txt", "a.txt", "a (2).txt", "a.txt", "none", "none"];
        var files = new FormFileCollection();
        foreach (var (index, name) in names.Index())
        {
            files.Add(
                new FormFile(new MemoryStream([(byte) index]), 0, 1, "files[]", name)
                {
                    Headers = new HeaderDictionary()
                });
        }

        var result = await readerWriter.ReadPost(
            new MockHttpRequest
            {
                Form = new FormCollection(
                    new()
                    {
                        {
                            "query", new("theQuery")
                        }
                    },
                    files)
            });

        var attachments = result.attachments;
        await Assert.That(attachments.Keys).IsEquivalentTo(["a.txt", "a (3).txt", "a (2).txt", "a (4).txt", "none", "none (2)"]);
        await Assert.That(attachments["a (2).txt"].ReadByte()).IsEqualTo(2);
        await Assert.That(attachments["a (4).txt"].Name).IsEqualTo("a.txt");
        await Assert.That(attachments["a (4).txt"].ReadByte()).IsEqualTo(3);
    }

    [Test]
    public async Task ReadPostMinimal()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(
                new()
                {
                    {
                        "query", new("theQuery")
                    }
                },
                new FormFileCollection()),
        };
        var result = await readerWriter.ReadPost(mockHttpRequest);
        await Verify(new
        {
            result.attachments,
            result.inputs,
            result.operation,
            result.query
        })
        .Snapshot(
            """
            {
              query: theQuery
            }
            """);
    }

    [Test]
    public async Task ReadGetMinimal()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Query = new QueryCollection(
                new Dictionary<string, StringValues>
                {
                    {
                        "query", new("theQuery")
                    }
                })
        };
        var result = readerWriter.ReadGet(mockHttpRequest);
        await Verify(new
        {
            result.inputs,
            result.operation,
            result.query
        })
        .Snapshot(
            """
            {
              query: theQuery
            }
            """);
    }

    [Test]
    public async Task ReadGet()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Query = new QueryCollection(
                new Dictionary<string, StringValues>
                {
                    {
                        "query", new("theQuery")
                    },
                    {
                        "operationName", new("theOperation")
                    },
                    {
                        "variables", new(JsonConvert.SerializeObject(
                            new Inputs(
                                new Dictionary<string, object?>
                                {
                                    {
                                        "key", "value"
                                    }
                                })))
                    }
                })
        };
        var result = readerWriter.ReadGet(mockHttpRequest);
        await Verify(new
        {
            result.inputs,
            result.operation,
            result.query
        })
        .Snapshot(
            """
            {
              inputs: {
                key: value
              },
              operation: theOperation,
              query: theQuery
            }
            """);
    }

    [Test]
    public Task ReadPost_MissingQuery_Throws()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(new(), new FormFileCollection()),
        };
        return ThrowsTask(() => readerWriter.ReadPost(mockHttpRequest))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected to find a form value named 'query'.
                }
                """);
    }

    [Test]
    public Task ReadPost_MultipleQueryValues_Throws()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(
                new()
                {
                    {
                        "query", new(["one", "two"])
                    }
                },
                new FormFileCollection()),
        };
        return ThrowsTask(() => readerWriter.ReadPost(mockHttpRequest))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected 'query' to have a single value, but found 2 values.
                }
                """);
    }

    [Test]
    public Task ReadPost_MultipleOperationNameValues_Throws()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(
                new()
                {
                    {
                        "query", new("theQuery")
                    },
                    {
                        "operationName", new(["one", "two"])
                    }
                },
                new FormFileCollection()),
        };
        return ThrowsTask(() => readerWriter.ReadPost(mockHttpRequest))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected 'operationName' to have a single value, but found 2 values.
                }
                """);
    }

    [Test]
    public Task ReadPost_MultipleVariablesValues_Throws()
    {
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(
                new()
                {
                    {
                        "query", new("theQuery")
                    },
                    {
                        "variables", new(["one", "two"])
                    }
                },
                new FormFileCollection()),
        };
        return ThrowsTask(() => readerWriter.ReadPost(mockHttpRequest))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Expected 'variables' to have a single value, but found 2 values.
                }
                """);
    }

    [Test]
    public async Task ReadPost()
    {
        var attachment1Bytes = "Attachment1 Text"u8.ToArray();
        var attachment2Bytes = "Attachment2 Text"u8.ToArray();
        var mockHttpRequest = new MockHttpRequest
        {
            Form = new FormCollection(
                new()
                {
                    {
                        "query", new("theQuery")
                    },
                    {
                        "operationName", new("theOperation")
                    },
                    {
                        "variables", new(JsonConvert.SerializeObject(
                            new Inputs(new Dictionary<string, object?>
                            {
                                {
                                    "key", "value"
                                }
                            })))
                    }
                },
                new FormFileCollection
                {
                    new FormFile(new MemoryStream(attachment1Bytes), 0, attachment1Bytes.Length, "attachment1", "attachment1.txt")
                    {
                        Headers = new HeaderDictionary
                        {
                            {
                                "file1Header", "file1HeaderValue"
                            }
                        }
                    },
                    new FormFile(new MemoryStream(attachment2Bytes), 0, attachment2Bytes.Length, "attachment2", "attachment2.txt")
                    {
                        Headers = new HeaderDictionary
                        {
                            {
                                "file2Header", "file2HeaderValue"
                            }
                        }
                    },
                }),
        };
        var result = await readerWriter.ReadPost(mockHttpRequest);
        await Verify(new
        {
            result.attachments,
            result.inputs,
            result.operation,
            result.query
        });
    }
}
