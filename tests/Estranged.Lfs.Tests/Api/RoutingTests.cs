using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Estranged.Lfs.Api;
using Estranged.Lfs.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Estranged.Lfs.Tests.Api
{
    /// <summary>
    /// toxic-lfs routing: /&lt;project&gt;/objects/batch and /&lt;project&gt;/locks/*, exercised through an in-memory server
    /// with the same API registration the Lambda host uses (AddLfsApi + dictionary auth).
    /// </summary>
    public class RoutingTests : IAsyncLifetime
    {
        private const string Oid = "d53de494a038b6a8ede0aea08c38bde00244b155924bf4c463d1de208faecee8";
        private const string LfsJson = "application/vnd.git-lfs+json";

        private readonly Mock<IBlobAdapter> blobAdapter = new Mock<IBlobAdapter>(MockBehavior.Strict);
        private WebApplication app;
        private HttpClient client;

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddSingleton(blobAdapter.Object);
            builder.Services.AddLfsDictionaryAuthenticator(new Dictionary<string, string> { { "toxic", "correcthorse" } });
            builder.Services.AddLfsApi();

            app = builder.Build();
            app.UseRouting();
            app.MapControllers();
            await app.StartAsync();

            client = app.GetTestClient();
        }

        public async Task DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }

        private static HttpRequestMessage Request(HttpMethod method, string path, string password = "correcthorse", string body = null)
        {
            var request = new HttpRequestMessage(method, path);
            if (password != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"toxic:{password}")));
            }
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(LfsJson));
            if (body != null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, LfsJson);
            }
            return request;
        }

        private static string BatchBody(string operation) => $"{{\"operation\":\"{operation}\",\"transfers\":[\"basic\"],\"objects\":[{{\"oid\":\"{Oid}\",\"size\":10}}]}}";

        [Fact]
        public async Task UploadBatchSignsProjectPrefixedKey()
        {
            blobAdapter.Setup(x => x.UriForUpload($"my-game/{Oid}", 10, It.IsAny<CancellationToken>()))
                       .ReturnsAsync(new SignedBlob { Uri = new Uri("https://example.com/put"), Expiry = TimeSpan.FromHours(1) });

            var response = await client.SendAsync(Request(HttpMethod.Post, "/my-game/objects/batch", body: BatchBody("upload")));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("https://example.com/put", (string)json["objects"][0]["actions"]["upload"]["href"]);
            blobAdapter.VerifyAll();
        }

        [Fact]
        public async Task DownloadBatchSignsProjectPrefixedKey()
        {
            blobAdapter.Setup(x => x.UriForDownload($"my-game/{Oid}", It.IsAny<CancellationToken>()))
                       .ReturnsAsync(new SignedBlob { Uri = new Uri("https://example.com/get"), Size = 10, Expiry = TimeSpan.FromHours(1) });

            var response = await client.SendAsync(Request(HttpMethod.Post, "/my-game/objects/batch", body: BatchBody("download")));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("https://example.com/get", (string)json["objects"][0]["actions"]["download"]["href"]);
            blobAdapter.VerifyAll();
        }

        [Fact]
        public async Task BatchWithoutProjectIsRejected()
        {
            // The pre-toxic-lfs route. No route matches, so nothing can be written to the bucket root.
            var response = await client.SendAsync(Request(HttpMethod.Post, "/objects/batch", body: BatchBody("upload")));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        [Theory]
        [InlineData("/Bad_Name/objects/batch")]
        [InlineData("/UPPER/objects/batch")]
        [InlineData("/a/objects/batch")]
        [InlineData("/-dash/objects/batch")]
        [InlineData("/Bad_Name/locks/verify")]
        public async Task BadProjectNameIsRejected(string path)
        {
            var response = await client.SendAsync(Request(HttpMethod.Post, path, body: BatchBody("upload")));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("Invalid project name", (string)JObject.Parse(await response.Content.ReadAsStringAsync())["message"]);
        }

        [Theory]
        [InlineData("POST", "/my-game/locks/verify")]
        [InlineData("POST", "/my-game/locks")]
        [InlineData("GET", "/my-game/locks")]
        [InlineData("GET", "/my-game/locks?path=foo.uasset")]
        [InlineData("POST", "/my-game/locks/123/unlock")]
        public async Task LockRoutesReturn501(string method, string path)
        {
            var response = await client.SendAsync(Request(new HttpMethod(method), path, body: method == "POST" ? "{}" : null));

            Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
            Assert.Equal(LfsJson, response.Content.Headers.ContentType?.MediaType);
            Assert.False(string.IsNullOrEmpty((string)JObject.Parse(await response.Content.ReadAsStringAsync())["message"]));
        }

        [Fact]
        public async Task LockVerifyWithoutProjectIsNotRouted()
        {
            var response = await client.SendAsync(Request(HttpMethod.Post, "/locks/verify", body: "{}"));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        [Theory]
        [InlineData("wrong-password")]
        [InlineData(null)]
        public async Task BadCredentialsGet401(string password)
        {
            var response = await client.SendAsync(Request(HttpMethod.Post, "/my-game/objects/batch", password: password, body: BatchBody("upload")));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task AuthIsCheckedBeforeProjectValidation()
        {
            // An unauthenticated caller must not be able to probe project-name rules.
            var response = await client.SendAsync(Request(HttpMethod.Post, "/Bad_Name/objects/batch", password: "wrong-password", body: BatchBody("upload")));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
