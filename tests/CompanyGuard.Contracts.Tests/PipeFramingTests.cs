using CompanyGuard.Contracts;
using Xunit;

namespace CompanyGuard.Contracts.Tests;

public sealed class PipeFramingTests
{
    [Fact]
    public async Task FramesRoundTrip()
    {
        var message = new NotificationMessage("n-1", "Contrat à renouveler", "Le contrat arrive à échéance.", "/contracts/42", null);
        using var stream = new MemoryStream();

        await PipeFraming.WriteFrameAsync(stream, PipeMessages.Serialize(message), CancellationToken.None);
        stream.Position = 0;
        var frame = await PipeFraming.ReadFrameAsync(stream, CancellationToken.None);

        Assert.NotNull(frame);
        var decoded = PipeMessages.Deserialize<NotificationMessage>(frame);
        Assert.Equal(message, decoded);
    }

    [Fact]
    public async Task SeveralFramesStayInOrder()
    {
        using var stream = new MemoryStream();
        for (var index = 0; index < 100; index++)
        {
            var message = new NotificationMessage($"n-{index}", $"Titre {index}", "Corps", null, null);
            await PipeFraming.WriteFrameAsync(stream, PipeMessages.Serialize(message), CancellationToken.None);
        }

        stream.Position = 0;
        for (var index = 0; index < 100; index++)
        {
            var frame = await PipeFraming.ReadFrameAsync(stream, CancellationToken.None);
            Assert.NotNull(frame);
            var decoded = PipeMessages.Deserialize<NotificationMessage>(frame);
            Assert.Equal($"n-{index}", decoded!.Id);
        }

        Assert.Null(await PipeFraming.ReadFrameAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task AnOversizedFrameIsRefused()
    {
        using var stream = new MemoryStream();
        var tooLarge = new byte[PipeFraming.MaxFrameBytes + 1];

        await Assert.ThrowsAsync<FrameTooLargeException>(() => PipeFraming.WriteFrameAsync(stream, tooLarge, CancellationToken.None));
    }

    [Fact]
    public async Task AFrameClosedInTheMiddleIsAnError()
    {
        using var stream = new MemoryStream();
        var message = new NotificationMessage("n-1", "Titre", "Corps", null, null);
        await PipeFraming.WriteFrameAsync(stream, PipeMessages.Serialize(message), CancellationToken.None);

        stream.SetLength(stream.Length - 4);
        stream.Position = 0;

        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeFraming.ReadFrameAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ANegativeLengthIsRefused()
    {
        using var stream = new MemoryStream();
        await stream.WriteAsync(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, CancellationToken.None);
        stream.Position = 0;

        await Assert.ThrowsAsync<FrameTooLargeException>(() => PipeFraming.ReadFrameAsync(stream, CancellationToken.None));
    }
}
