using MChub.Core.Instances;
using MChub.Core.Paths;

namespace MChub.Tests;

public sealed class InstanceManagerTests
{
    [Fact]
    public void Create_List_Delete_RoundTrip()
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            paths.EnsureSharedDirectories();
            var manager = new InstanceManager(paths);

            var created = manager.Create("MyWorld", "1.21.1");
            Assert.True(Directory.Exists(created.Directory));
            Assert.True(File.Exists(Path.Combine(created.Directory, "instance.json")));
            Assert.True(Directory.Exists(Path.Combine(created.Directory, "mods")));
            Assert.True(Directory.Exists(Path.Combine(created.Directory, "saves")));

            var list = manager.List();
            Assert.Single(list);
            Assert.Equal("MyWorld", list[0].Name);
            Assert.Equal("1.21.1", list[0].Version);
            Assert.False(list[0].IsReady);

            Assert.True(manager.Delete("MyWorld"));
            Assert.Empty(manager.List());
            Assert.False(manager.Delete("MyWorld"));
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }

    [Fact]
    public void Create_DuplicateName_Throws()
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            paths.EnsureSharedDirectories();
            var manager = new InstanceManager(paths);
            manager.Create("Dup", null);

            Assert.Throws<InvalidOperationException>(() => manager.Create("Dup", null));
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("")]
    public void Create_InvalidName_Throws(string name)
    {
        var root = TempDir.Create();
        try
        {
            var paths = new McPaths(root);
            var manager = new InstanceManager(paths);
            Assert.Throws<ArgumentException>(() => manager.Create(name, null));
        }
        finally
        {
            TempDir.Cleanup(root);
        }
    }
}
