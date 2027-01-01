using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentMath.Distribution;
using Xunit;

namespace FluentMath.Distribution
{
    // stands in for the update check, which needs WinUI:
    // ReleaseCatalog asks it for the http client and the two versions only
    internal sealed class UpdateService
    {
        public static UpdateService Instance { get; } = new UpdateService();

        public static HttpClient Http { get; } = new HttpClient(Tests.FakeGitHub.Instance);
        public static string CurrentVersion => "2.4.1";

        public Release? LatestRelease => null;

        internal sealed record Release(string Version);
    }
}

namespace FluentMath.Tests
{
    // sends Answer back for every request and counts them; null is a computer without a network
    internal sealed class FakeGitHub : HttpMessageHandler
    {
        public static readonly FakeGitHub Instance = new FakeGitHub();

        public string? Answer { get; set; }
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (Answer == null) throw new HttpRequestException("no network");

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Answer) });
        }
    }


    // the release catalog: when it asks GitHub again
    [Collection(AppDataTestFolder.Collection)]
    public class ReleaseCatalogTests
    {
        private static string Release(string tag) =>
            $"[{{\"tag_name\":\"{tag}\",\"name\":\"{tag}\",\"body\":\"\",\"published_at\":\"2026-12-01T00:00:00Z\"}}]";

        // one test for the whole run of the app, since the catalog is one for the process:
        // opened offline, online, and once more
        [Fact]
        public async Task AFailedFetchIsTriedAgainAndASuccessfulOneIsNot()
        {
            FakeGitHub gitHub = FakeGitHub.Instance;
            ReleaseCatalog catalog = ReleaseCatalog.Instance;

            gitHub.Answer = null;
            Assert.Null(await catalog.EnsureCurrentAsync());
            Assert.Empty(catalog.Releases);

            // the catalog still misses 2.4.0, so only the fetch that succeeded stops the next one
            gitHub.Answer = Release("v2.3.0");
            IReadOnlyList<ReleaseEntry>? fresh = await catalog.EnsureCurrentAsync();
            Assert.NotNull(fresh);
            Assert.Equal("2.3.0", Assert.Single(fresh).Version);

            Assert.Null(await catalog.EnsureCurrentAsync());
            Assert.Equal(2, gitHub.Requests);
            Assert.Single(catalog.Releases);
        }
    }
}
