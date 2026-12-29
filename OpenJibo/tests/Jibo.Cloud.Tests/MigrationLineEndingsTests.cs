extern alias MigrationRunner;

using System.Security.Cryptography;
using System.Text;
using MigrationRunner::Jibo.Cloud.Migrations;
using Xunit;

namespace Jibo.Cloud.Tests;

public class MigrationLineEndingsTests
{
    [Fact]
    public void ProductionMigration017MatchesTheLegacyImageChecksum()
    {
        const string legacyChecksum = "49da717d886745cc82064843811e923ee0cd994ac11a09308b16cb035bb154aa";
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "Migrations", "PostgreSql",
            "017_hub_token_replay_admission.state.sql");

        var script = File.ReadAllText(scriptPath);

        Assert.True(MigrationLineEndings.MatchesAlternateChecksum(script, legacyChecksum));
        Assert.False(MigrationLineEndings.MatchesAlternateChecksum(script + "SELECT 1;\n", legacyChecksum));
    }

    [Theory]
    [InlineData("SELECT 1;\nSELECT 2;\n", "SELECT 1;\r\nSELECT 2;\r\n", true)]
    [InlineData("SELECT 1;\r\nSELECT 2;\r\n", "SELECT 1;\nSELECT 2;\n", true)]
    [InlineData("SELECT 1;\nSELECT 2;\n", "SELECT 1;\r\nSELECT 3;\r\n", false)]
    [InlineData("SELECT 1;\nSELECT 2;\n", "SELECT 1;\r\nSELECT 2;", false)]
    [InlineData("SELECT 'a\r';\n", "SELECT 'a\n';\n", false)]
    public void OnlyLineEndingChangesAreCompatible(string current, string applied, bool compatible)
    {
        var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(applied)));

        Assert.Equal(compatible, MigrationLineEndings.MatchesAlternateChecksum(current, checksum));
    }
}
