using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Craft.Emails.Tests;

public sealed class SmtpTransportTests
{
    [Theory]
    [InlineData(SmtpSecurity.StartTls, false)]
    [InlineData(SmtpSecurity.SslOnConnect, true)]
    public async Task Smtp_AcceptsOverTlsAndKeepsBccOutOfTransmittedHeaders(SmtpSecurity security, bool authenticate)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        CancellationToken token = timeout.Token;
        using RSA key = RSA.Create(2048);
        CertificateRequest certificateRequest = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName("localhost");
        certificateRequest.CertificateExtensions.Add(names.Build());
        certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        certificateRequest.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        certificateRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        using X509Certificate2 generated = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));

        // Schannel needs an imported server private key rather than the transient RSA handle.
        // The user key is temporary and will be removed when the certificate is disposed.
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pkcs12),
            null, OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet);
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();

        SmtpEmailOptions settings = new();
        MailServiceTests.SetValidOptions(settings);
        settings.Host = "localhost";
        settings.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        settings.Security = security;
        if (authenticate)
        {
            settings.UserName = "test-user";
            settings.Password = "test-password";
        }

        SmtpEmailProvider provider = new(Options.Create(settings), NullLogger<SmtpEmailProvider>.Instance);
        using SmtpClient client = new();
        // Pin this test-only certificate; the real provider never overrides certificate validation.
        client.ServerCertificateValidationCallback = (_, remote, _, _) =>
            remote is not null && remote.GetRawCertData().AsSpan().SequenceEqual(certificate.RawData);
        Task<ReceivedMail> server = ReceiveAsync(listener, certificate, security, authenticate, token);
        MailRequest message = new(["to@example.test"], "TLS test")
        {
            Cc = ["cc@example.test"],
            Bcc = ["bcc@example.test"],
            TextBody = "Plain body",
            HtmlBody = "<p>HTML body</p>",
            Attachments = [new("example.txt", [1, 2, 3])]
        };
        Guid id = Guid.NewGuid();

        try
        {
            await provider.SendAsync(message, id, client, token);
        }
        catch
        {
            // Report the test server's original failure rather than only the client's connection error.
            if (server.IsFaulted)
                await server;

            throw;
        }

        ReceivedMail received = await server;

        Assert.Contains(received.Commands, command => command.Contains("RCPT TO:<bcc@example.test>", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(received.Commands, command => command.Contains("RCPT TO:<cc@example.test>", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(authenticate, received.Authenticated);
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(received.Data));
        using MimeMessage delivered = await MimeMessage.LoadAsync(stream, token);
        Assert.Equal($"{id:N}@example.test", delivered.MessageId);
        Assert.Empty(delivered.Bcc);
        Assert.Equal(message.Subject, delivered.Subject);
        Assert.Equal(message.TextBody, delivered.TextBody?.TrimEnd('\r', '\n'));
        Assert.Single(delivered.Attachments);
    }

    [Fact]
    public async Task Smtp_RefusesPlaintextDowngradeBeforeSendingCredentialsOrMail()
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        CancellationToken token = timeout.Token;
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        SmtpEmailOptions settings = new();
        MailServiceTests.SetValidOptions(settings);
        settings.Host = "localhost";
        settings.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        settings.UserName = "test-user";
        settings.Password = "test-password";

        Task<string> server = RefuseTlsAsync(listener, token);
        SmtpEmailProvider provider = new(Options.Create(settings), NullLogger<SmtpEmailProvider>.Instance);
        MailService service = new(provider, NullLogger<MailService>.Instance);

        Assert.True((await service.SendAsync(new MailRequest(["to@example.test"], "Test") { TextBody = "Never sent" },
            cancellationToken: token)).IsFailure);
        string commands = await server;
        Assert.Contains("EHLO", commands);
        Assert.DoesNotContain("AUTH ", commands);
        Assert.DoesNotContain("MAIL FROM:", commands);
    }

    private static async Task<ReceivedMail> ReceiveAsync(TcpListener listener, X509Certificate2 certificate,
        SmtpSecurity security, bool authenticate, CancellationToken token)
    {
        using TcpClient socket = await listener.AcceptTcpClientAsync(token);
        using NetworkStream network = socket.GetStream();
        if (security == SmtpSecurity.StartTls)
        {
            using StreamReader plainReader = Reader(network);
            using StreamWriter plainWriter = Writer(network);
            await plainWriter.WriteLineAsync("220 localhost ESMTP".AsMemory(), token);
            Assert.StartsWith("EHLO ", await plainReader.ReadLineAsync(token));
            await plainWriter.WriteLineAsync("250-localhost".AsMemory(), token);
            await plainWriter.WriteLineAsync("250 STARTTLS".AsMemory(), token);
            Assert.Equal("STARTTLS", await plainReader.ReadLineAsync(token));
            await plainWriter.WriteLineAsync("220 Ready for TLS".AsMemory(), token);
        }

        using SslStream tls = new(network, leaveInnerStreamOpen: true);
        await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, token);
        using StreamReader reader = Reader(tls);
        using StreamWriter writer = Writer(tls);
        if (security == SmtpSecurity.SslOnConnect)
            await writer.WriteLineAsync("220 localhost ESMTP".AsMemory(), token);

        Assert.StartsWith("EHLO ", await reader.ReadLineAsync(token));
        if (authenticate)
        {
            await writer.WriteLineAsync("250-localhost".AsMemory(), token);
            await writer.WriteLineAsync("250 AUTH PLAIN".AsMemory(), token);
            string? auth = await reader.ReadLineAsync(token);
            Assert.StartsWith("AUTH PLAIN", auth);
            if (auth == "AUTH PLAIN")
            {
                await writer.WriteLineAsync("334 ".AsMemory(), token);
                auth += " " + await reader.ReadLineAsync(token);
            }

            Assert.Equal("\0test-user\0test-password", Encoding.UTF8.GetString(Convert.FromBase64String(auth!["AUTH PLAIN ".Length..])));
            await writer.WriteLineAsync("235 Authentication successful".AsMemory(), token);
        }
        else
            await writer.WriteLineAsync("250 localhost".AsMemory(), token);

        List<string> commands = [];
        StringBuilder data = new();
        while (await reader.ReadLineAsync(token) is { } command)
        {
            commands.Add(command);
            if (command == "DATA")
            {
                await writer.WriteLineAsync("354 End data with <CRLF>.<CRLF>".AsMemory(), token);
                while (await reader.ReadLineAsync(token) is { } line && line != ".")
                    data.Append(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line).Append("\r\n");

                await writer.WriteLineAsync("250 Accepted".AsMemory(), token);
            }
            else if (command == "QUIT")
            {
                await writer.WriteLineAsync("221 Bye".AsMemory(), token);
                break;
            }
            else
                await writer.WriteLineAsync("250 OK".AsMemory(), token);
        }

        return new ReceivedMail(commands, data.ToString(), authenticate);
    }

    private static async Task<string> RefuseTlsAsync(TcpListener listener, CancellationToken token)
    {
        using TcpClient socket = await listener.AcceptTcpClientAsync(token);
        using NetworkStream network = socket.GetStream();
        using StreamReader reader = Reader(network);
        using StreamWriter writer = Writer(network);
        await writer.WriteLineAsync("220 localhost ESMTP".AsMemory(), token);
        StringBuilder commands = new();
        while (await reader.ReadLineAsync(token) is { } command)
        {
            commands.AppendLine(command);
            await writer.WriteLineAsync("250 localhost".AsMemory(), token);
        }
        return commands.ToString();
    }

    private static StreamReader Reader(Stream stream) => new(stream, Encoding.ASCII, leaveOpen: true);

    private static StreamWriter Writer(Stream stream) => new(stream, new UTF8Encoding(false), leaveOpen: true)
    {
        AutoFlush = true,
        NewLine = "\r\n"
    };

    private sealed record ReceivedMail(IReadOnlyList<string> Commands, string Data, bool Authenticated);
}
