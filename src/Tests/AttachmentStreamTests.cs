public class AttachmentStreamTests
{
    static byte[] bytes = [1, 2, 3, 4];

    [Test]
    public async Task EqualsSelf()
    {
        var stream = new AttachmentStream("key", new MemoryStream());
        var other = new AttachmentStream("key", new MemoryStream());

        await Assert.That(stream.Equals(stream)).IsTrue();
        await Assert.That(stream.Equals(other)).IsFalse();
        await Assert.That(new HashSet<AttachmentStream>
        {
            stream,
            stream,
            other
        }.Count).IsEqualTo(2);
    }

    [Test]
    public async Task IsReadOnly()
    {
        var inner = new MemoryStream(bytes.ToArray());
        var stream = new AttachmentStream("key", inner);

        await Assert.That(() => stream.Write(new ReadOnlySpan<byte>([9]))).Throws<NotImplementedException>();
        await Assert.That(async () => await stream.WriteAsync(new ReadOnlyMemory<byte>([9]))).Throws<NotImplementedException>();
        await Assert.That(inner.ToArray()).IsEquivalentTo(bytes);
    }

    // The length can be passed in, so can be wrong
    [Test]
    [Arguments(null)]
    [Arguments(0)]
    [Arguments(2)]
    [Arguments(4)]
    [Arguments(10)]
    public async Task ToArray(int? length)
    {
        var stream = new AttachmentStream("key", new MemoryStream(bytes), length);
        await Assert.That(await stream.ToArray()).IsEquivalentTo(bytes);
    }

    [Test]
    public async Task ToArray_FromPosition()
    {
        var stream = new AttachmentStream("key", new MemoryStream(bytes))
        {
            Position = 3
        };
        await Assert.That(await stream.ToArray()).IsEquivalentTo(new byte[]
        {
            4
        });
        await Assert.That(await stream.ToArray()).IsEmpty();
    }

    [Test]
    public async Task ToArray_NotSeekable()
    {
        var stream = new AttachmentStream("key", new NotSeekableStream(bytes), bytes.Length);
        await Assert.That(await stream.ToArray()).IsEquivalentTo(bytes);
    }

    class NotSeekableStream(byte[] bytes) :
        MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }
}
