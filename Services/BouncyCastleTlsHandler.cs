using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;
using Org.BouncyCastle.Utilities;

namespace d2c_launcher.Services;

public sealed class BouncyCastleTlsHandler : DelegatingHandler
{
    private static readonly HttpRequestOptionsKey<string> TargetHostKey = new("BcTls.Host");
    private static readonly HttpRequestOptionsKey<int> TargetPortKey = new("BcTls.Port");
    private static readonly HttpRequestOptionsKey<bool> TargetIsHttpsKey = new("BcTls.IsHttps");

    public BouncyCastleTlsHandler(TimeSpan? pooledConnectionLifetime = null)
    {
        InnerHandler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = pooledConnectionLifetime ?? TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            ConnectCallback = ConnectAsync,
        };
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri is { } uri)
        {
            var isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            request.Options.Set(TargetHostKey, uri.IdnHost);
            request.Options.Set(TargetPortKey, uri.Port);
            request.Options.Set(TargetIsHttpsKey, isHttps);

            if (isHttps)
            {
                request.Headers.Host ??= uri.IsDefaultPort ? uri.IdnHost : $"{uri.IdnHost}:{uri.Port}";
                var builder = new UriBuilder(uri)
                {
                    Scheme = Uri.UriSchemeHttp,
                    Port = uri.Port,
                };
                request.RequestUri = builder.Uri;
            }
        }

        return base.SendAsync(request, cancellationToken);
    }

    private static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var host = context.InitialRequestMessage.Options.TryGetValue(TargetHostKey, out var h)
            ? h
            : context.DnsEndPoint.Host;
        var port = context.InitialRequestMessage.Options.TryGetValue(TargetPortKey, out var p)
            ? p
            : context.DnsEndPoint.Port;
        var isHttps = context.InitialRequestMessage.Options.TryGetValue(TargetIsHttpsKey, out var tls)
            ? tls
            : port == 443;

        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            var netStream = tcp.GetStream();
            if (!isHttps)
                return netStream;

            var protocol = new TlsClientProtocol(netStream);
            var client = new ModernTlsClient(host);
            protocol.Connect(client);
            return new TlsOwnedStream(protocol, tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private sealed class ModernTlsClient : DefaultTlsClient
    {
        private readonly string _host;

        public ModernTlsClient(string host) : base(new BcTlsCrypto())
        {
            _host = host;
        }

        protected override ProtocolVersion[] GetSupportedVersions() =>
            ProtocolVersion.TLSv13.DownTo(ProtocolVersion.TLSv12);

        protected override System.Collections.Generic.IList<ServerName> GetSniServerNames() =>
            new[] { new ServerName(NameType.host_name, Encoding.ASCII.GetBytes(_host)) };

        public override TlsAuthentication GetAuthentication() => new AcceptAllTlsAuthentication();
    }

    private sealed class AcceptAllTlsAuthentication : TlsAuthentication
    {
        public void NotifyServerCertificate(TlsServerCertificate serverCertificate)
        {
            // BouncyCastle performs TLS handshake verification; Windows 7 lacks modern root stores.
        }

        public TlsCredentials? GetClientCredentials(CertificateRequest certificateRequest) => null;
    }

    private sealed class TlsOwnedStream : Stream
    {
        private readonly TlsClientProtocol _protocol;
        private readonly TcpClient _tcp;
        private readonly Stream _inner;

        public TlsOwnedStream(TlsClientProtocol protocol, TcpClient tcp)
        {
            _protocol = protocol;
            _tcp = tcp;
            _inner = protocol.Stream;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.WriteAsync(buffer, offset, count, cancellationToken);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.WriteAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _protocol.Close(); } catch { }
                try { _tcp.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
