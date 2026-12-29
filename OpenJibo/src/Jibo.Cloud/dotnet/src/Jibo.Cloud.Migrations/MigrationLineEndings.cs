using System.Security.Cryptography;
using System.Text;

namespace Jibo.Cloud.Migrations;

internal static class MigrationLineEndings
{
    internal static bool MatchesAlternateChecksum(string scriptText, string knownChecksum)
    {
        var lf = scriptText.Replace("\r\n", "\n", StringComparison.Ordinal);
        return MatchesChecksum(lf) || MatchesChecksum(lf.Replace("\n", "\r\n", StringComparison.Ordinal));

        bool MatchesChecksum(string candidate)
        {
            var checksum = SHA256.HashData(Encoding.UTF8.GetBytes(candidate));
            return string.Equals(Convert.ToHexString(checksum), knownChecksum, StringComparison.OrdinalIgnoreCase);
        }
    }
}
