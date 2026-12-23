public class OutgoingAttachmentsTests
{
    // The fields of a query are resolved in parallel
    [Test]
    public async Task ConcurrentAdds()
    {
        const int count = 100_000;
        var attachments = new OutgoingAttachments();

        Parallel.For(0, count, index => attachments.AddString(index.ToString(), "value"));

        await Assert.That(attachments.Names.Count).IsEqualTo(count);
    }
}
