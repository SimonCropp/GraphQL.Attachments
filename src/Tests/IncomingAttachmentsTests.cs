public class IncomingAttachmentsTests
{
    [Test]
    public async Task GetValue_Single_Returns()
    {
        var attachments = new IncomingAttachments();
        var stream = new AttachmentStream("key", new MemoryStream(), 0, new HeaderDictionary());
        attachments.Add("key", stream);

        await Assert.That(attachments.GetValue()).IsSameReferenceAs(stream);
    }

    [Test]
    public Task GetValue_Empty_Throws()
    {
        var attachments = new IncomingAttachments();

        return Throws(() => attachments.GetValue())
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Reading an attachment with no name requires a single attachment to exist, but none were found.
                }
                """);
    }

    [Test]
    public Task GetValue_Multiple_Throws()
    {
        var attachments = new IncomingAttachments
        {
            {
                "first", new("first", new MemoryStream(), 0, new HeaderDictionary())
            },
            {
                "second", new("second", new MemoryStream(), 0, new HeaderDictionary())
            }
        };

        return Throws(() => attachments.GetValue())
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Reading an attachment with no name is only supported when there is a single attachment. Found 2 attachments: first, second.
                }
                """);
    }

    [Test]
    public async Task TryGetValue_Empty_ReturnsFalse()
    {
        var attachments = new IncomingAttachments();

        await Assert.That(attachments.TryGetValue(out var stream)).IsFalse();
        await Assert.That(stream).IsNull();
    }

    [Test]
    public async Task TryGetValue_Single_ReturnsTrue()
    {
        var attachments = new IncomingAttachments();
        var stream = new AttachmentStream("key", new MemoryStream(), 0, new HeaderDictionary());
        attachments.Add("key", stream);

        await Assert.That(attachments.TryGetValue(out var found)).IsTrue();
        await Assert.That(found).IsSameReferenceAs(stream);
    }

    [Test]
    public Task TryGetValue_Multiple_Throws()
    {
        var attachments = new IncomingAttachments
        {
            {
                "first", new("first", new MemoryStream(), 0, new HeaderDictionary())
            },
            {
                "second", new("second", new MemoryStream(), 0, new HeaderDictionary())
            }
        };

        return Throws(() => attachments.TryGetValue(out _))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Reading an attachment with no name is only supported when there is a single attachment. Found 2 attachments: first, second.
                }
                """);
    }

    [Test]
    public async Task GetValueByName_Found_Returns()
    {
        var attachments = new IncomingAttachments();
        var stream = new AttachmentStream("key", new MemoryStream(), 0, new HeaderDictionary());
        attachments.Add("key", stream);

        await Assert.That(attachments.GetValue("key")).IsSameReferenceAs(stream);
    }

    [Test]
    public Task GetValueByName_Empty_Throws()
    {
        var attachments = new IncomingAttachments();

        return Throws(() => attachments.GetValue("missing"))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Attachment 'missing' not found. No attachments are available.
                }
                """);
    }

    [Test]
    public Task GetValueByName_NotFound_ListsAvailable()
    {
        var attachments = new IncomingAttachments
        {
            {
                "first", new("first", new MemoryStream(), 0, new HeaderDictionary())
            },
            {
                "second", new("second", new MemoryStream(), 0, new HeaderDictionary())
            }
        };

        return Throws(() => attachments.GetValue("missing"))
            .IgnoreStackTrace()
            .Snapshot(
                """
                {
                  Type: Exception,
                  Message: Attachment 'missing' not found. Available attachments: first, second.
                }
                """);
    }
}
