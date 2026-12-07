using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Estranged.Lfs.Data;
using Estranged.Lfs.Data.Entities;
using Moq;
using Xunit;

namespace Estranged.Lfs.Tests.Data
{
    public class ObjectManagerTests : IDisposable
    {
        private const string Oid = "d53de494a038b6a8ede0aea08c38bde00244b155924bf4c463d1de208faecee8";

        private readonly MockRepository mockRepository = new MockRepository(MockBehavior.Strict);

        public void Dispose() => mockRepository.VerifyAll();

        [Fact]
        public async Task UploadUsesProjectPrefixedKey()
        {
            var adapter = mockRepository.Create<IBlobAdapter>();
            adapter.Setup(x => x.UriForUpload($"my-game/{Oid}", 10, CancellationToken.None))
                   .ReturnsAsync(new SignedBlob { Uri = new Uri("https://www.example.com/"), Expiry = TimeSpan.FromHours(1) });

            var result = (await new ObjectManager(adapter.Object).UploadObjects("my-game", new List<RequestObject> { new RequestObject { Oid = Oid, Size = 10 } }, CancellationToken.None)).Single();

            Assert.Equal(Oid, result.Oid);
            Assert.Null(result.Error);
            Assert.Equal("https://www.example.com/", result.Actions.Upload.Href.ToString());
        }

        [Fact]
        public async Task DownloadUsesProjectPrefixedKey()
        {
            var adapter = mockRepository.Create<IBlobAdapter>();
            adapter.Setup(x => x.UriForDownload($"my-game/{Oid}", CancellationToken.None))
                   .ReturnsAsync(new SignedBlob { Uri = new Uri("https://www.example.com/"), Size = 10, Expiry = TimeSpan.FromHours(1) });

            var result = (await new ObjectManager(adapter.Object).DownloadObjects("my-game", new List<RequestObject> { new RequestObject { Oid = Oid, Size = 10 } }, CancellationToken.None)).Single();

            Assert.Equal(Oid, result.Oid);
            Assert.Null(result.Error);
            Assert.Equal("https://www.example.com/", result.Actions.Download.Href.ToString());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Bad_Name")]
        public async Task RejectsInvalidProjectWithoutTouchingStorage(string project)
        {
            // Strict mock with no setups: any adapter call fails the test.
            var manager = new ObjectManager(mockRepository.Create<IBlobAdapter>().Object);
            var objects = new List<RequestObject> { new RequestObject { Oid = Oid, Size = 10 } };

            await Assert.ThrowsAsync<ArgumentException>(() => manager.UploadObjects(project, objects, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() => manager.DownloadObjects(project, objects, CancellationToken.None));
        }

        [Fact]
        public async Task InvalidOidGetsPerObjectErrorWithoutTouchingStorage()
        {
            var manager = new ObjectManager(mockRepository.Create<IBlobAdapter>().Object);
            var objects = new List<RequestObject> { new RequestObject { Oid = "../escape", Size = 10 } };

            var upload = (await manager.UploadObjects("my-game", objects, CancellationToken.None)).Single();
            var download = (await manager.DownloadObjects("my-game", objects, CancellationToken.None)).Single();

            Assert.Equal(422, upload.Error.Code);
            Assert.Null(upload.Actions?.Upload);
            Assert.Equal(422, download.Error.Code);
            Assert.Null(download.Actions?.Download);
        }
    }
}
