using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using d2c_launcher.Util;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace d2c_launcher.Services;

public static class LauncherHttp
{
    private const string ProductName = "DotaLegacyLauncher";
    private const int MaxRedirects = 10;

    private static readonly AsyncLocal<bool> CurrentRequestUsesTls = new();

    private static readonly SocketsHttpHandler SocketsHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.Zero,
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(context.DnsEndPoint, cancellationToken).ConfigureAwait(false);
                var rawStream = new NetworkStream(socket, ownsSocket: true);

                var useTls = CurrentRequestUsesTls.Value || context.DnsEndPoint.Port == 443;
                if (!useTls)
                    return rawStream;

                using var cancelReg = cancellationToken.Register(() => socket.Dispose());
                var tlsProtocol = new TlsClientProtocol(rawStream);
                await Task.Run(() => tlsProtocol.Connect(new BcTlsClient(context.DnsEndPoint.Host)), cancellationToken)
                    .ConfigureAwait(false);
                return tlsProtocol.Stream;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };

    private static readonly HttpMessageHandler Handler = new BouncyCastleTlsHandler(SocketsHandler);
    private static readonly ProductInfoHeaderValue UserAgent = new(ProductName, AppVersion.Current);

    public static HttpClient Create(TimeSpan? timeout = null, Uri? baseAddress = null)
    {
        var client = new HttpClient(Handler, disposeHandler: false) { BaseAddress = baseAddress };
        if (timeout is { } t)
            client.Timeout = t;
        client.DefaultRequestHeaders.UserAgent.Add(UserAgent);
        return client;
    }

    private sealed class BouncyCastleTlsHandler : DelegatingHandler
    {
        public BouncyCastleTlsHandler(HttpMessageHandler innerHandler) : base(innerHandler) { }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var currentUri = request.RequestUri
                ?? throw new InvalidOperationException("RequestUri must not be null.");

            for (var redirectCount = 0; redirectCount <= MaxRedirects; redirectCount++)
            {
                var isHttps = string.Equals(currentUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
                var prevTls = CurrentRequestUsesTls.Value;
                CurrentRequestUsesTls.Value = isHttps;

                request.Headers.ConnectionClose = true;

                if (isHttps)
                {
                    request.Headers.Host = currentUri.IsDefaultPort
                        ? currentUri.Host
                        : $"{currentUri.Host}:{currentUri.Port}";

                    request.RequestUri = new UriBuilder(currentUri)
                    {
                        Scheme = Uri.UriSchemeHttp,
                        Port = currentUri.IsDefaultPort ? 443 : currentUri.Port
                    }.Uri;
                }
                else
                {
                    request.RequestUri = currentUri;
                }

                HttpResponseMessage response;
                try
                {
                    response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    CurrentRequestUsesTls.Value = prevTls;
                }

                if (!IsRedirect(response.StatusCode) || response.Headers.Location is not { } location)
                    return response;

                var nextUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                var statusCode = response.StatusCode;
                response.Dispose();

                if (statusCode == HttpStatusCode.SeeOther ||
                    ((statusCode == HttpStatusCode.MovedPermanently || statusCode == HttpStatusCode.Found) &&
                     request.Method == HttpMethod.Post))
                {
                    request.Method = HttpMethod.Get;
                    request.Content = null;
                }

                if (!string.Equals(currentUri.Host, nextUri.Host, StringComparison.OrdinalIgnoreCase))
                    request.Headers.Authorization = null;

                request.Headers.Host = null;
                currentUri = nextUri;
            }

            throw new HttpRequestException($"Exceeded maximum redirect limit ({MaxRedirects}).");
        }

        private static bool IsRedirect(HttpStatusCode code) =>
            code is HttpStatusCode.MovedPermanently
                or HttpStatusCode.Found
                or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect;
    }

    private sealed class BcTlsClient : DefaultTlsClient
    {
        private readonly string _host;

        public BcTlsClient(string host) : base(new BcTlsCrypto(new SecureRandom()))
        {
            _host = host;
        }

        protected override ProtocolVersion[] GetSupportedVersions() =>
            ProtocolVersion.TLSv13.DownTo(ProtocolVersion.TLSv12);

        protected override IList<ServerName> GetSniServerNames() =>
            new List<ServerName> { new(NameType.host_name, Encoding.ASCII.GetBytes(_host)) };

        public override TlsAuthentication GetAuthentication() => new AcceptAllTlsAuth();
    }

    private sealed class AcceptAllTlsAuth : TlsAuthentication
    {
        public void NotifyServerCertificate(TlsServerCertificate serverCertificate) { }
        public TlsCredentials? GetClientCredentials(CertificateRequest certificateRequest) => null;
    }
}
