using System;
using Estranged.Lfs.Data;
using Xunit;

namespace Estranged.Lfs.Tests.Data
{
    public class LfsProjectTests
    {
        private const string Oid = "d53de494a038b6a8ede0aea08c38bde00244b155924bf4c463d1de208faecee8";

        [Theory]
        [InlineData("lfs-selftest")]
        [InlineData("ab")]
        [InlineData("0game")]
        [InlineData("my-game-2")]
        [InlineData("a23456789012345678901234567890123456789012345678901234567890123")] // 63 chars
        public void ValidProjectNames(string project) => Assert.True(LfsProject.IsValid(project));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("a")] // too short
        [InlineData("a234567890123456789012345678901234567890123456789012345678901234")] // 64 chars
        [InlineData("Bad_Name")]
        [InlineData("UPPER")]
        [InlineData("-leading-dash")]
        [InlineData("has space")]
        [InlineData("dot.name")]
        [InlineData("slash/name")]
        [InlineData("..")]
        [InlineData("game\n")]
        public void InvalidProjectNames(string project) => Assert.False(LfsProject.IsValid(project));

        [Fact]
        public void ObjectKeyIsProjectSlashOid() => Assert.Equal($"my-game/{Oid}", LfsProject.ObjectKey("my-game", Oid));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Bad_Name")]
        public void ObjectKeyRejectsInvalidProject(string project) => Assert.Throws<ArgumentException>(() => LfsProject.ObjectKey(project, Oid));

        [Theory]
        [InlineData(null)]
        [InlineData("wibble")]
        [InlineData("../other-project/d53de494a038b6a8ede0aea08c38bde00244b155924bf4c463d1de208f")]
        [InlineData("D53DE494A038B6A8EDE0AEA08C38BDE00244B155924BF4C463D1DE208FAECEE8")]
        public void ObjectKeyRejectsInvalidOid(string oid) => Assert.Throws<ArgumentException>(() => LfsProject.ObjectKey("my-game", oid));
    }
}
