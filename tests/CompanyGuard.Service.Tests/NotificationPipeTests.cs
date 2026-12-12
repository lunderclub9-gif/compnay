using System.IO.Pipes;
using CompanyGuard.Contracts;
using CompanyGuard.Service.Ipc;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class NotificationPipeTests
{
    [Fact]
    public async Task ANotificationTravelsToTheNotifierAndTheAckComesBack()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");
        var received = new List<NotificationMessage>();

        await using var server = new NamedPipeNotificationServer(
            pipeName,
            message =>
            {
                received.Add(message);
                return Task.FromResult(true);
            },
            NullLogger.Instance);
        server.Start();

        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, CancellationToken.None);

        var message = new NotificationMessage("n-42", "Contrat à renouveler", "Échéance dans 7 jours.", "/contracts/42", null);
        await PipeFraming.WriteFrameAsync(client, PipeMessages.Serialize(message), CancellationToken.None);

        var frame = await PipeFraming.ReadFrameAsync(client, CancellationToken.None);
        Assert.NotNull(frame);
        var ack = PipeMessages.Deserialize<NotificationAck>(frame);

        Assert.NotNull(ack);
        Assert.Equal("n-42", ack!.Id);
        Assert.True(ack.Delivered);
        Assert.Single(received);
        Assert.Equal("Contrat à renouveler", received[0].Title);
    }

    [Fact]
    public async Task AFailedDeliveryIsReportedInTheAck()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");

        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(false),
            NullLogger.Instance);
        server.Start();

        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, CancellationToken.None);

        await PipeFraming.WriteFrameAsync(
            client,
            PipeMessages.Serialize(new NotificationMessage("n-7", "Rappel", "Corps", null, null)),
            CancellationToken.None);

        var frame = await PipeFraming.ReadFrameAsync(client, CancellationToken.None);
        var ack = PipeMessages.Deserialize<NotificationAck>(frame!);

        Assert.False(ack!.Delivered);
        Assert.False(string.IsNullOrEmpty(ack.Error));
    }

    [Fact]
    public async Task AnInvalidFrameClosesOnlyThatConnection()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");

        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(true),
            NullLogger.Instance);
        server.Start();

        using (var bad = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await bad.ConnectAsync(5000, CancellationToken.None);
            await PipeFraming.WriteFrameAsync(bad, "pas du json"u8.ToArray(), CancellationToken.None);

            // The server closes the connection on a protocol violation. Windows may report that
            // as end-of-stream or as a broken pipe; both mean the same thing to the client.
            try
            {
                var answer = await PipeFraming.ReadFrameAsync(bad, CancellationToken.None);
                Assert.Null(answer);
            }
            catch (IOException)
            {
            }
        }

        using var good = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await good.ConnectAsync(5000, CancellationToken.None);
        await PipeFraming.WriteFrameAsync(
            good,
            PipeMessages.Serialize(new NotificationMessage("n-8", "Rappel", "Corps", null, null)),
            CancellationToken.None);

        var frame = await PipeFraming.ReadFrameAsync(good, CancellationToken.None);
        Assert.True(PipeMessages.Deserialize<NotificationAck>(frame!)!.Delivered);
    }

    [Fact]
    public void ThePipeNameCarriesTheUserSid()
    {
        Assert.Equal("companyguard.notify.S-1-5-21-1", NamedPipeNotificationServer.ForUser("S-1-5-21-1"));
    }
}
